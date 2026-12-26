// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ClmSetup {
    internal sealed class StageNotNewException:IOException {internal StageNotNewException(string message):base(message){}}
    internal sealed class PayloadFile {
        internal readonly string Path, Hash, Signer;
        internal PayloadFile(string path,string hash,string signer){Path=path;Hash=hash;Signer=signer;}
    }
    internal sealed class PackageSpec {
        internal readonly string Key, Inf;
        internal PackageSpec(string key,string inf){Key=key;Inf=inf;}
    }
    internal sealed class Journal {
        internal string Component="", Extension="", Pending="", Phase="prepared";
        internal static bool Oem(string name){return !String.IsNullOrEmpty(name)&&Regex.IsMatch(name,@"\Aoem[0-9]+\.inf\z",RegexOptions.IgnoreCase);}
        internal string Get(PackageSpec p){return p.Key=="component"?Component:Extension;}
        internal void Put(PackageSpec p,string value){if(value!=""&&!Oem(value))throw new InvalidDataException("Nombre OEM no válido.");if(p.Key=="component")Component=value;else Extension=value;}
        internal string Encode(string owner){return String.Join("\n",new[]{owner,Phase,Pending,Component,Extension})+"\n";}
        internal static Journal Decode(string text,string owner){
            var a=text.Replace("\r","").Split('\n');
            if(a.Length!=6||a[0]!=owner||a[5]!=""||!new[]{"prepared","staged","installed","restart","recovery"}.Contains(a[1])||!new[]{"","component","extension"}.Contains(a[2])||(a[3]!=""&&!Oem(a[3]))||(a[4]!=""&&!Oem(a[4]))||(a[3]!=""&&String.Equals(a[3],a[4],StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Registro de instalación no reconocido. No se retirará ningún controlador.");
            return new Journal{Phase=a[1],Pending=a[2],Component=a[3],Extension=a[4]};
        }
    }
    internal interface IDeployment {
        void Save(Journal state);
        string Stage(PackageSpec package);  // Must return a NEW, exact published OEM name, never adopt an existing package.
        bool Apply(PackageSpec package,string published); // true if restart required
        bool Remove(PackageSpec package,string published); // true only if verified removed; false means restart/recovery
    }
    internal static class Transaction {
        internal static readonly PackageSpec Component=new PackageSpec("component","component/CLM-ApoComponent.inf");
        internal static readonly PackageSpec Extension=new PackageSpec("extension","extension/CLM-HS80-Extension.inf");
        internal static void Install(IDeployment io,Journal j){
            if(j.Pending!=""||j.Component!=""||j.Extension!=""||j.Phase!="prepared")throw new InvalidOperationException("Hay una instalación previa o una recuperación pendiente.");
            foreach(var p in new[]{Component,Extension}){
                // Record intent BEFORE staging. If interrupted before the OEM name is durably
                // saved, stop rather than guessing which package Windows may have created.
                j.Pending=p.Key;io.Save(j);
                string n;
                try{n=io.Stage(p);}catch(StageNotNewException){j.Pending="";io.Save(j);throw;}
                if(!Journal.Oem(n)||String.Equals(n,j.Component,StringComparison.OrdinalIgnoreCase)||String.Equals(n,j.Extension,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Windows no devolvió una identidad de paquete nueva y válida.");
                j.Put(p,n);j.Pending="";io.Save(j);
            }
            j.Phase="staged";io.Save(j);
            bool restart=io.Apply(Extension,j.Extension);
            restart=io.Apply(Component,j.Component)||restart;
            j.Phase=restart?"restart":"installed";io.Save(j);
        }
        internal static bool Rollback(IDeployment io,Journal j){
            if(j.Pending!="")throw new InvalidOperationException("Operación de Driver Store interrumpida. No se puede identificar su resultado con certeza; requiere revisión.");
            j.Phase="recovery";io.Save(j);
            foreach(var p in new[]{Extension,Component}){
                var n=j.Get(p);
                if(n=="")continue;
                if(!io.Remove(p,n))return false; // Never delete a component while the extension is unresolved.
                j.Put(p,"");io.Save(j);
            }
            return true;
        }
    }
}
