// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace ClmSetup {
    internal sealed class WindowsDeployment : IDeployment {
        internal const string Target=@"USB\VID_1B1C&PID_0A88&MI_00";
        internal const string BaseInf="wdma_usb.inf";
        internal const string ArpKey=@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\CLM.AudioEngine.Native";
        internal readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"CLM Audio Engine");
        internal string Self {get{return Path.Combine(Root,"CLM-Setup.exe");}}
        internal string Panel {get{return Path.Combine(Root,"app","CLM-Audio-Engine.exe");}}
        internal string JournalPath {get{return Path.Combine(Root,"setup-state.txt");}}
        private string Shortcut {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),"CLM Audio Engine.lnk");}}
        private readonly Action<string> progress;
        internal WindowsDeployment(Action<string> step){progress=step;}
        internal static bool Admin(){return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);}
        internal static string RunningPath {get{return Assembly.GetExecutingAssembly().Location;}}
        private static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        private static string Val(ManagementBaseObject row,string key){return Convert.ToString(row[key],System.Globalization.CultureInfo.InvariantCulture);}
        internal static string Detect(bool strict){
            if(!Environment.Is64BitProcess)throw new InvalidOperationException("Se requiere Windows 11 AMD64.");
            string build="",version="",sku="";
            using(var s=new ManagementObjectSearcher("SELECT BuildNumber,Version,ProductType FROM Win32_OperatingSystem"))
            using(var rows=s.Get()){
                foreach(ManagementObject row in rows){using(row){build=Val(row,"BuildNumber");version=Val(row,"Version");sku=Val(row,"ProductType");}}
            }
            uint b;if(sku!="1"||!version.StartsWith("10.0.",StringComparison.Ordinal)||!UInt32.TryParse(build,out b)||b<22621)throw new InvalidOperationException("Se requiere Windows 11 x64 de escritorio (22H2 o posterior).");
            using(var s=new ManagementObjectSearcher("SELECT Architecture FROM Win32_Processor"))
            using(var rows=s.Get()){int n=0;foreach(ManagementObject row in rows){using(row){n++;if(Val(row,"Architecture")!="9")throw new InvalidOperationException("Sólo AMD64 ha sido preparado.");}}if(n==0)throw new InvalidOperationException("Arquitectura no verificada.");}
            if(strict&&build!=ReleaseConfig.WindowsBuild)throw new InvalidOperationException("Esta compilación de Windows no figura en la calificación firmada.");
            var ids=new List<string>();
            using(var s=new ManagementObjectSearcher("SELECT DeviceID,HardwareID,Present,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Present = TRUE"))
            using(var rows=s.Get()){foreach(ManagementObject row in rows){using(row){
                var hw=row["HardwareID"] as string[];
                if(hw!=null&&hw.Any(x=>Same(x,Target))){
                    if(Val(row,"ConfigManagerErrorCode")!="0")throw new InvalidOperationException("El dispositivo de referencia presenta un error de Windows.");
                    ids.Add(Val(row,"DeviceID"));
                }
            }}}
            if(ids.Count!=1||String.IsNullOrEmpty(ids[0]))throw new InvalidOperationException("Conecta exactamente un Corsair HS80 RGB USB de la familia verificada. No se modificó ningún dispositivo.");
            string driver="",provider="";int matches=0;bool signed=false;
            using(var s=new ManagementObjectSearcher("SELECT DeviceID,InfName,DriverProviderName,DriverVersion,IsSigned FROM Win32_PnPSignedDriver"))
            using(var rows=s.Get()){foreach(ManagementObject row in rows){using(row){if(Same(Val(row,"DeviceID"),ids[0])){
                matches++;driver=Val(row,"DriverVersion");provider=Val(row,"DriverProviderName");signed=Val(row,"IsSigned")=="True";
                if(!Same(Val(row,"InfName"),BaseInf))throw new InvalidOperationException("El controlador de base no es el Microsoft USB Audio verificado.");
            }}}}
            if(matches!=1||!Same(provider,"Microsoft")||!signed||String.IsNullOrEmpty(driver))throw new InvalidOperationException("Controlador base no verificado.");
            if(strict&&driver!=ReleaseConfig.BaseDriverVersion)throw new InvalidOperationException("Versión del controlador no incluida en la calificación.");
            return "HS80 detectado · Windows "+build+" · Microsoft USB Audio "+driver;
        }
        private static void NoReparse(string path){
            string p=Path.GetFullPath(path);
            while(!String.IsNullOrEmpty(p)){
                try{if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Se rechazó una ruta de enlace o redirección: "+p);}
                catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
                string parent=Path.GetDirectoryName(p);if(String.IsNullOrEmpty(parent)||Same(parent,p))break;p=parent;
            }
        }
        private string Local(string relative){var p=Path.Combine(Root,relative.Replace('/',Path.DirectorySeparatorChar));if(!p.StartsWith(Root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Ruta de archivo inválida.");NoReparse(p);return p;}
        private PayloadFile Expected(string relative){return ReleaseConfig.Files.Single(x=>x.Path==relative);}
        internal bool Exists(){return File.Exists(JournalPath);}
        private static void Ready(){
            if(!ReleaseConfig.Approved||!Trust.IsHash(ReleaseConfig.Owner))throw new InvalidOperationException("Instalador de desarrollo: aprobación y firma oficial pendientes.");
            if(!Admin())throw new InvalidOperationException("Se requieren permisos de administrador para instalar o retirar el APO.");
            Trust.Signed(RunningPath,ReleaseConfig.SetupSigner);
        }
        private void ValidateConfig(){
            var names=new[]{"app/CLM-Audio-Engine.exe","app/ClmControl.dll","LICENSE","component/CLM-ApoComponent.inf","component/ClmApo.dll","component/CLM-ApoComponent.cat","extension/CLM-HS80-Extension.inf","extension/CLM-HS80-Extension.cat"};
            if(ReleaseConfig.Files.Length!=names.Length||!ReleaseConfig.Files.Select(f=>f.Path).OrderBy(s=>s,StringComparer.Ordinal).SequenceEqual(names.OrderBy(s=>s,StringComparer.Ordinal)))throw new InvalidDataException("Contenido de instalación no reconocido.");
            foreach(var f in ReleaseConfig.Files){if(!Trust.IsHash(f.Hash)||((f.Path.EndsWith(".dll")||f.Path.EndsWith(".exe")||f.Path.EndsWith(".cat"))&&!Trust.IsHash(f.Signer)))throw new InvalidDataException("Contenido sin hash o firma aprobada.");}
        }
        private void CheckNoPanel(){if(Process.GetProcessesByName("CLM-Audio-Engine").Length!=0)throw new InvalidOperationException("Cierra el panel CLM antes de continuar.");}
        private void Extract(){
            for(int i=0;i<ReleaseConfig.Files.Length;i++){
                var f=ReleaseConfig.Files[i];string dest=Local(f.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));NoReparse(dest);
                using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("CLM.payload."+i)){
                    if(s==null)throw new InvalidDataException("Falta contenido firmado de CLM.");
                    if(Trust.Digest(s)!=f.Hash)throw new InvalidDataException("Contenido embebido no coincide: "+f.Path);
                    s.Position=0;using(var outFile=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){s.CopyTo(outFile);outFile.Flush(true);}
                }
                Trust.Match(dest,f.Hash);
                // CAT trust/membership were verified before embedding and Windows verifies
                // the exact package again while staging; only PE embedded signatures are checked here.
                if(f.Path.EndsWith(".exe")||f.Path.EndsWith(".dll"))Trust.Signed(dest,f.Signer);
            }
            NoReparse(Self);
            File.Copy(RunningPath,Self,false);
            Trust.Signed(Self,ReleaseConfig.SetupSigner);
            if(Trust.Digest(Self)!=Trust.Digest(RunningPath))throw new IOException("La copia del instalador no coincide.");
        }
        private void Arp(bool add){
            using(var old=Registry.LocalMachine.OpenSubKey(ArpKey)){
                if(old!=null&&(!Same(Convert.ToString(old.GetValue("InstallLocation")),Root)||Convert.ToString(old.GetValue("CLMReleaseOwner"))!=ReleaseConfig.Owner))throw new InvalidOperationException("Existe un registro de instalación ajeno o de otra versión.");
            }
            if(add){
                using(var k=Registry.LocalMachine.CreateSubKey(ArpKey)){
                    k.SetValue("DisplayName","CLM Audio Engine");
                    k.SetValue("DisplayVersion","0.3.5");
                    k.SetValue("Publisher","CLM Audio Engine (comunidad)");
                    k.SetValue("InstallLocation",Root);k.SetValue("DisplayIcon",Panel);
                    k.SetValue("UninstallString","\""+Self+"\" /uninstall");
                    k.SetValue("CLMReleaseOwner",ReleaseConfig.Owner);
                    k.SetValue("NoModify",1,RegistryValueKind.DWord);k.SetValue("NoRepair",1,RegistryValueKind.DWord);
                }
            }else Registry.LocalMachine.DeleteSubKeyTree(ArpKey,false);
        }
        private void CreateShortcut(){
            if(File.Exists(Shortcut))throw new IOException("Ya existe un acceso directo con el mismo nombre.");
            NoReparse(Shortcut);
            object shell=null,link=null;
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{Shortcut});
                link.GetType().InvokeMember("TargetPath",BindingFlags.SetProperty,null,link,new object[]{Panel});
                link.GetType().InvokeMember("WorkingDirectory",BindingFlags.SetProperty,null,link,new object[]{Path.GetDirectoryName(Panel)});
                link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,new object[0]);
            }finally{if(link!=null)Marshal.FinalReleaseComObject(link);if(shell!=null)Marshal.FinalReleaseComObject(shell);}
        }
        private void RemoveShortcut(){
            if(!File.Exists(Shortcut))return;NoReparse(Shortcut);
            object shell=null,link=null;string target="";
            try{
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{Shortcut});
                target=Convert.ToString(link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null));
            }finally{if(link!=null)Marshal.FinalReleaseComObject(link);if(shell!=null)Marshal.FinalReleaseComObject(shell);}
            if(Same(target,Panel))File.Delete(Shortcut);
        }
        public void Save(Journal j){
            NoReparse(JournalPath);string tmp=Local("setup-state.new");
            using(var s=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                byte[] bytes=new UTF8Encoding(false).GetBytes(j.Encode(ReleaseConfig.Owner));s.Write(bytes,0,bytes.Length);s.Flush(true);
            }
            if(File.Exists(JournalPath))File.Replace(tmp,JournalPath,null);else File.Move(tmp,JournalPath);
        }
        private Journal Load(){NoReparse(JournalPath);return Journal.Decode(File.ReadAllText(JournalPath),ReleaseConfig.Owner);}
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupCopyOEMInfW(string source,string media,uint type,uint style,StringBuilder result,uint capacity,out uint required,IntPtr component);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupGetInfDriverStoreLocationW(string source,IntPtr platform,string locale,StringBuilder result,uint capacity,out uint required);
        private string Store(PackageSpec p,string published){
            if(!Journal.Oem(published))throw new InvalidDataException("Nombre OEM rechazado.");
            string systemInf=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"INF",published);
            NoReparse(systemInf);Trust.Match(systemInf,Expected(p.Inf).Hash);
            var dest=new StringBuilder(32768);uint needed;
            if(!SetupGetInfDriverStoreLocationW(systemInf,IntPtr.Zero,null,dest,(uint)dest.Capacity,out needed))throw new Win32Exception(Marshal.GetLastWin32Error());
            string inf=Path.GetFullPath(dest.ToString()),store=Path.Combine(Environment.SystemDirectory,"DriverStore","FileRepository")+Path.DirectorySeparatorChar;
            if(!inf.StartsWith(store,StringComparison.OrdinalIgnoreCase)||!Same(Path.GetFileName(inf),Path.GetFileName(p.Inf)))throw new IOException("Windows devolvió una ubicación de controlador inesperada.");
            foreach(var f in ReleaseConfig.Files.Where(x=>x.Path.StartsWith(p.Key+"/",StringComparison.Ordinal))){
                string path=Path.Combine(Path.GetDirectoryName(inf),Path.GetFileName(f.Path));NoReparse(path);Trust.Match(path,f.Hash);
            }
            return inf;
        }
        public string Stage(PackageSpec p){
            progress("Preparando paquete "+p.Key+"…");
            foreach(var f in ReleaseConfig.Files.Where(x=>x.Path.StartsWith(p.Key+"/",StringComparison.Ordinal)))Trust.Match(Local(f.Path),f.Hash);
            var dest=new StringBuilder(32768);uint needed;
            // SPOST_PATH, SP_COPY_NOOVERWRITE: never take ownership of a pre-existing package.
            if(!SetupCopyOEMInfW(Local(p.Inf),null,1,8,dest,(uint)dest.Capacity,out needed,IntPtr.Zero)){
                int code=Marshal.GetLastWin32Error();
                if(code==80)throw new StageNotNewException("El paquete ya estaba en Windows. No se adoptará ni se eliminará automáticamente.");
                throw new Win32Exception(code);
            }
            string name=Path.GetFileName(dest.ToString());
            Store(p,name);
            return name;
        }
        private int Pnp(string arguments){
            var exe=Path.Combine(Environment.SystemDirectory,"pnputil.exe");NoReparse(exe);
            var info=new ProcessStartInfo(exe,arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WorkingDirectory=Root};
            using(var process=Process.Start(info)){
                var output=process.StandardOutput.ReadToEndAsync();var error=process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                string log=output.Result+"\n"+error.Result;
                // Log only exit status; avoid retaining machine-specific instance IDs.
                progress("Windows · código "+process.ExitCode);
                if(process.ExitCode!=0&&process.ExitCode!=3010)throw new IOException("PnPUtil no completó la operación (código "+process.ExitCode+"). Revisa el estado del controlador.");
                return process.ExitCode;
            }
        }
        public bool Apply(PackageSpec p,string published){
            Store(p,published);
            string inf=Local(p.Inf);
            Trust.Match(inf,Expected(p.Inf).Hash);
            progress("Solicitando instalación a Windows: "+p.Key);
            int code=Pnp("/add-driver \""+inf+"\" /install");
            Store(p,published);return code==3010;
        }
        public bool Remove(PackageSpec p,string published){
            string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"INF",published);
            try{File.GetAttributes(path);}catch(FileNotFoundException){return true;}
            Store(p,published);
            progress("Retirando sólo paquete CLM: "+p.Key);
            Pnp("/delete-driver "+published+" /uninstall"); // No /force or /reboot.
            try{File.GetAttributes(path);return false;}catch(FileNotFoundException){return true;}
        }
        private void CleanFiles(){
            RemoveShortcut();
            foreach(var f in ReleaseConfig.Files){
                string path=Local(f.Path);if(File.Exists(path)){Trust.Match(path,f.Hash);File.Delete(path);}
            }
            foreach(var d in new[]{"app","component","extension"}){
                string dir=Local(d);if(Directory.Exists(dir)&&Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir);
            }
            Arp(false);
            if(File.Exists(JournalPath))File.Delete(JournalPath);
            // Running setup cannot delete itself. Do not schedule arbitrary directories.
            if(Same(RunningPath,Self)){
                if(!MoveFileExW(Self,null,4))throw new Win32Exception(Marshal.GetLastWin32Error());
                if(Directory.GetFileSystemEntries(Root).Length==1)MoveFileExW(Root,null,4);
            }else if(File.Exists(Self)){Trust.Signed(Self,ReleaseConfig.SetupSigner);File.Delete(Self);}
            if(Directory.Exists(Root)&&Directory.GetFileSystemEntries(Root).Length==0)Directory.Delete(Root);
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true,ExactSpelling=true)]
        [return:MarshalAs(UnmanagedType.Bool)] private static extern bool MoveFileExW(string existing,string replacement,uint flags);
        private static T Exclusive<T>(Func<T> operation){
            using(var gate=new Mutex(false,@"Global\CLM.AudioEngine.Setup.Native")){
                bool acquired=false;
                try{
                    try{acquired=gate.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
                    if(!acquired)throw new InvalidOperationException("Ya hay otra operación de CLM en curso.");
                    return operation();
                }finally{if(acquired)gate.ReleaseMutex();}
            }
        }
        internal string Install(){return Exclusive(InstallCore);}
        private string InstallCore(){
            Ready();ValidateConfig();CheckNoPanel();Detect(true);NoReparse(Root);
            if(Directory.Exists(Root)||File.Exists(Root)||File.Exists(Shortcut))throw new IOException("Existe una instalación o ruta previa. No se sobrescribirá.");
            using(var k=Registry.LocalMachine.OpenSubKey(ArpKey)){if(k!=null)throw new IOException("Ya existe una instalación registrada.");}
            Directory.CreateDirectory(Root);NoReparse(Root);
            var j=new Journal();
            try{
                progress("Verificando y copiando contenido firmado…");
                Extract();Save(j);Arp(true);
                Transaction.Install(this,j);
                // Re-check the base driver if no restart is needed. Context and
                // audible processing are verified separately after device restart.
                if(j.Phase!="restart")Detect(true);
                CreateShortcut();
                return j.Phase=="restart"?"Paquetes instalados. Reinicia Windows manualmente y después abre CLM para comprobar el APO.":"Paquetes presentados a Windows. Abre CLM desde Inicio y comprueba el contexto y el efecto audible. El APO se entrega desactivado.";
            }catch(Exception ex){
                // If a stage was ambiguous, keep journal and known package IDs for review.
                try{if(j.Pending==""&&Transaction.Rollback(this,j)){CleanFiles();throw new IOException("Instalación detenida; paquetes CLM retirados. "+ex.Message,ex);}}
                catch(IOException cleanup){if(cleanup.InnerException==ex)throw;}
                catch(Exception){}
                throw new IOException("Instalación detenida. Se conserva el registro de recuperación; no se retirarán paquetes dudosos. "+ex.Message,ex);
            }
        }
        internal string Uninstall(){return Exclusive(UninstallCore);}
        private string UninstallCore(){
            Ready();ValidateConfig();CheckNoPanel();NoReparse(Root);
            if(!Exists())throw new InvalidOperationException("No hay una instalación CLM registrada para retirar.");
            var j=Load();
            if(!Transaction.Rollback(this,j))return "Windows necesita finalizar la retirada. Reinicia manualmente y vuelve a ejecutar la desinstalación.";
            CleanFiles();
            return "Paquetes CLM retirados. Conservamos tus perfiles personales y el controlador original; reinicia si Windows lo requiere.";
        }
    }
}
