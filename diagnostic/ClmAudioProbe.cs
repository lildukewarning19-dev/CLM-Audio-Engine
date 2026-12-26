// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

// CLM read-only Windows 11 compatibility probe. No registration, installation,
// audio capture, service changes, network, or writes to the Windows registry.
internal static class ClmAudioProbe
{
    private static readonly IntPtr Invalid = new IntPtr(-1);
    const uint DIGCF_PRESENT = 2, DIGCF_DEVICEINTERFACE = 16, KEY_READ = 0x20019;
    const int ERROR_NO_MORE_ITEMS = 259;
    static readonly Guid Render = new Guid("65E8773E-8F56-11D0-A3B9-00A0C9223196");
    static readonly Guid Capture = new Guid("65E8773D-8F56-11D0-A3B9-00A0C9223196");
    static readonly Guid Audio = new Guid("6994AD04-93EF-11D0-A3CC-00A0C9223196");
    static readonly Guid Topology = new Guid("DDA54A40-1E4C-11D1-A050-405705C10000");
    const string Hs80 = @"USB\VID_1B1C&PID_0A88&MI_00";
    const string FxPrefix = "{D04E05A6-594B-4FB6-A80D-01AF5EED7D1D}";
    const string ModePrefix = "{D3993A3F-99C2-4402-B5EC-A92A0367664B}";
    const string EndpointPrefix = "{1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E}";
    static readonly Regex GuidPattern = new Regex(@"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}");

    [StructLayout(LayoutKind.Sequential)] struct DevInfo {
        public int Size; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved;
    }
    [StructLayout(LayoutKind.Sequential)] struct InterfaceData {
        public int Size; public Guid InterfaceClassGuid; public uint Flags; public IntPtr Reserved;
    }
    [DllImport("setupapi.dll", EntryPoint="SetupDiGetClassDevsW", SetLastError=true)]
    static extern IntPtr GetClassDevs(ref Guid g, IntPtr enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", EntryPoint="SetupDiEnumDeviceInterfaces", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool EnumInterfaces(IntPtr h, IntPtr device, ref Guid g, uint index, ref InterfaceData data);
    [DllImport("setupapi.dll", EntryPoint="SetupDiGetDeviceInterfaceDetailW", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetDetailSize(IntPtr h, ref InterfaceData data, IntPtr buffer, uint size, out uint required, IntPtr dev);
    [DllImport("setupapi.dll", EntryPoint="SetupDiGetDeviceInterfaceDetailW", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetDetail(IntPtr h, ref InterfaceData data, IntPtr buffer, uint size, out uint required, ref DevInfo dev);
    [DllImport("setupapi.dll", EntryPoint="SetupDiGetDeviceRegistryPropertyW", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetProperty(IntPtr h, ref DevInfo dev, uint prop, out uint kind, [Out] byte[] buffer, uint size, out uint required);
    [DllImport("setupapi.dll", EntryPoint="SetupDiOpenDeviceInterfaceRegKey", SetLastError=true)]
    static extern IntPtr OpenInterfaceKey(IntPtr h, ref InterfaceData data, uint reserved, uint access);
    [DllImport("setupapi.dll", EntryPoint="SetupDiOpenDevRegKey", SetLastError=true)]
    static extern IntPtr OpenDriverKey(IntPtr h, ref DevInfo dev, uint scope, uint profile, uint keyType, uint access);
    [DllImport("setupapi.dll", EntryPoint="SetupDiDestroyDeviceInfoList", SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DestroyDeviceList(IntPtr h);

    static string Text(object value) {
        if (value == null) return "";
        var array = value as string[];
        return array != null ? String.Join(" | ",array) : Convert.ToString(value);
    }
    static string Line(string s) {
        if (String.IsNullOrEmpty(s)) return "(no disponible)";
        s = s.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
        return s.Length > 140 ? s.Substring(0,140) + "..." : s;
    }
    static string Prop(IntPtr h, ref DevInfo d, uint id) {
        uint type, n; byte[] b=new byte[8192];
        if(!GetProperty(h,ref d,id,out type,b,(uint)b.Length,out n) || n<2 || n>b.Length) return "";
        if(type!=1 && type!=2 && type!=7) return "";
        return Encoding.Unicode.GetString(b,0,(int)n).TrimEnd('\0');
    }
    static string Bus(string[] ids) {
        foreach(string id in ids) {
            string x=id.ToUpperInvariant();
            if(x.StartsWith("USB\\")) return "USB";
            if(x.StartsWith("HDAUDIO\\") || x.StartsWith("INTELAUDIO\\")) return "Audio integrado / jack / HDMI (segun salida)";
            if(x.StartsWith("BTH")) return "Bluetooth";
            if(x.StartsWith("PCI\\")) return "PCI";
        }
        return "Otro / no identificado";
    }
    // Only report conventional model-level IDs, never an instance path or a serial.
    static string ModelId(string id) {
        if(Regex.IsMatch(id,@"^USB\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}(?:&REV_[0-9A-F]{4})?(?:&MI_[0-9A-F]{2})?$",RegexOptions.IgnoreCase)) return id.ToUpperInvariant();
        if(Regex.IsMatch(id,@"^(HDAUDIO|INTELAUDIO)\\FUNC_[0-9A-F]{2}&VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}(?:&SUBSYS_[0-9A-F]{8})?(?:&REV_[0-9A-F]{4})?$",RegexOptions.IgnoreCase)) return id.ToUpperInvariant();
        return null;
    }
    static string RefName(string path,Guid cat) {
        string tag = cat.ToString("B");
        int p = path.LastIndexOf(tag,StringComparison.OrdinalIgnoreCase);
        if(p<0) return "(no reconocida)";
        string suffix=path.Substring(p+tag.Length);
        if(suffix.Length==0) return "(sin referencia)";
        if(suffix.StartsWith("\\")) suffix=suffix.Substring(1);
        // Report the KS reference, not the symbolic link.
        if(Regex.IsMatch(suffix,@"^[A-Za-z0-9_.-]{1,64}$")) return suffix;
        return "(referencia omitida por privacidad o formato no estandar)";
    }
    static string GuidsOnly(object v) {
        MatchCollection ms=GuidPattern.Matches(Text(v)); var a=new List<string>();
        foreach(Match m in ms) a.Add(m.Value.ToUpperInvariant());
        return a.Count==0 ? "(valor presente, sin GUID legible)" : String.Join(", ",a.ToArray());
    }
    static bool SelectedFx(string name) {
        return Regex.IsMatch(name,@"^\{D04E05A6-594B-4FB6-A80D-01AF5EED7D1D\},(0|1|2|3|4|5|6|7|8|9|13|14|15)$",RegexOptions.IgnoreCase)
            || Regex.IsMatch(name,@"^\{D3993A3F-99C2-4402-B5EC-A92A0367664B\},[0-9]+$",RegexOptions.IgnoreCase);
    }
    static void FxValues(RegistryKey key,List<string> report,string indent) {
        int known=0,other=0;
        foreach(string name in key.GetValueNames()) {
            if(!SelectedFx(name)){other++;continue;}
            known++;
            report.Add(indent+name.ToUpperInvariant()+" = "+GuidsOnly(key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames)));
        }
        report.Add(indent+"Propiedades de efectos seleccionadas: "+known+"; otras no reveladas: "+other);
    }
    static void FxTree(RegistryKey key,List<string> report) {
        bool found=false;
        foreach(string group in new string[]{"FX","MSFX","EP","MSEP"}) {
            using(RegistryKey g=key.OpenSubKey(group,false)) {
                if(g==null) continue;
                found=true; report.Add("  "+group+":");
                FxValues(g,report,"    ");
                foreach(string sub in g.GetSubKeyNames()) {
                    int num; if(!Int32.TryParse(sub,out num) || num<0 || num>999) continue;
                    using(RegistryKey slot=g.OpenSubKey(sub,false)) {
                        if(slot==null) continue;
                        report.Add("    "+group+"\\"+sub+":");
                        FxValues(slot,report,"      ");
                        foreach(string child in slot.GetSubKeyNames()) {
                            Guid ctx;
                            if(!Guid.TryParse(child,out ctx)) continue;
                            report.Add("      Contexto GUID: "+ctx.ToString("B")+" (valores privados omitidos)");
                            using(RegistryKey c=slot.OpenSubKey(child,false)) {
                                if(c!=null) {
                                    FxValues(c,report,"        ");
                                    foreach(string store in new string[]{"Default","User","Volatile"}) {
                                      using(RegistryKey k=c.OpenSubKey(store,false)) {
                                        if(k!=null) report.Add("        "+store+": presente ("+k.ValueCount+" valores no revelados)");
                                      }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }
        if(!found) report.Add("  FX/MSFX/EP/MSEP no visibles en esta interfaz; no concluyente.");
    }
    static void DriverInfo(IntPtr h,ref DevInfo dev,List<string> report) {
        IntPtr raw=OpenDriverKey(h,ref dev,1,0,2,KEY_READ);
        if(raw==Invalid || raw==IntPtr.Zero){report.Add("  Driver: no accesible ("+Marshal.GetLastWin32Error()+")");return;}
        using(var owned=new SafeRegistryHandle(raw,true))
        using(var key=RegistryKey.FromHandle(owned)) {
            foreach(string name in new string[]{"ProviderName","InfPath","InfSection","DriverVersion","MatchingDeviceId"}) {
                string value=Text(key.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames));
                // Driver matching ID may be generic; suppress any unexpected path.
                if(name=="MatchingDeviceId" && value.Length>0 && !Regex.IsMatch(value,@"^[A-Za-z0-9_&.-]+\\[A-Za-z0-9_&.-]+$")) value="(omitido)";
                report.Add("  "+name+": "+Line(value));
            }
        }
    }
    static int Scan(Guid cat,string direction,List<string> report,List<string> hs) {
        IntPtr set=GetClassDevs(ref cat,IntPtr.Zero,IntPtr.Zero,DIGCF_PRESENT|DIGCF_DEVICEINTERFACE);
        if(set==Invalid || set==IntPtr.Zero){report.Add("Categoria "+direction+" no accesible ("+Marshal.GetLastWin32Error()+")");return 0;}
        int count=0;
        try {
            for(uint i=0;i<512;i++) {
                InterfaceData d=new InterfaceData();d.Size=Marshal.SizeOf(typeof(InterfaceData));
                if(!EnumInterfaces(set,IntPtr.Zero,ref cat,i,ref d)) {
                    int err=Marshal.GetLastWin32Error();
                    if(err!=ERROR_NO_MORE_ITEMS) report.Add("Enumeracion "+direction+" incompleta: "+err);
                    break;
                }
                uint size; GetDetailSize(set,ref d,IntPtr.Zero,0,out size,IntPtr.Zero);
                if(size<8 || size>65536){report.Add("Detalle de interfaz no disponible.");continue;}
                IntPtr buf=Marshal.AllocHGlobal((int)size);
                try {
                    Marshal.WriteInt32(buf,IntPtr.Size==8?8:6);
                    DevInfo dev=new DevInfo();dev.Size=Marshal.SizeOf(typeof(DevInfo));
                    if(!GetDetail(set,ref d,buf,size,out size,ref dev)){report.Add("Detalle de interfaz: error "+Marshal.GetLastWin32Error());continue;}
                    string path=Marshal.PtrToStringUni(IntPtr.Add(buf,4))??"";
                    string[] ids=Prop(set,ref dev,1).Split(new char[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
                    bool isHs=Array.Exists(ids,x=>String.Equals(x,Hs80,StringComparison.OrdinalIgnoreCase));
                    string friendly=Prop(set,ref dev,12);
                    if(!isHs && friendly.IndexOf("Corsair HS80",StringComparison.OrdinalIgnoreCase)>=0) isHs=true;
                    // Product label for target only; other device names may include personal names.
                    var entry=new List<string>();
                    entry.Add(direction+" #"+(++count)+" | "+Bus(ids)+" | "+(isHs?"Corsair HS80 (referencia)":"Otro dispositivo"));
                    entry.Add("  Clase KS: "+cat.ToString("B"));
                    entry.Add("  Referencia KS: "+RefName(path,cat));
                    entry.Add("  Servicio: "+Line(Prop(set,ref dev,4)));
                    foreach(string id in ids){string safe=ModelId(id);if(safe!=null)entry.Add("  Modelo HWID: "+safe);}
                    if(isHs) entry.Add("  HWID objetivo exacto: "+(Array.Exists(ids,x=>String.Equals(x,Hs80,StringComparison.OrdinalIgnoreCase))?"SI":"NO / solo nombre"));
                    try{DriverInfo(set,ref dev,entry);}catch(UnauthorizedAccessException){entry.Add("  Driver: permiso de lectura insuficiente.");}
                    IntPtr raw=OpenInterfaceKey(set,ref d,0,KEY_READ);
                    if(raw==Invalid || raw==IntPtr.Zero)entry.Add("  Clave de interfaz no accesible ("+Marshal.GetLastWin32Error()+").");
                    else {
                        try {
                            using(var owned=new SafeRegistryHandle(raw,true))
                            using(var key=RegistryKey.FromHandle(owned)){FxTree(key,entry);}
                        }catch(UnauthorizedAccessException){entry.Add("  Acceso limitado a las propiedades de interfaz.");}
                    }
                    entry.Add("");
                    if(isHs) hs.AddRange(entry); else report.AddRange(entry);
                }catch(Exception e){report.Add("Interfaz no analizada: "+e.GetType().Name);}finally{Marshal.FreeHGlobal(buf);}
            }
        }finally{DestroyDeviceList(set);}
        return count;
    }
    static void EndpointReport(List<string> report) {
        const string basePath=@"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
        using(RegistryKey root=Registry.LocalMachine.OpenSubKey(basePath,false)) {
            if(root==null){report.Add("Endpoints MMDevice: clave no visible.");return;}
            int count=0;
            foreach(string id in root.GetSubKeyNames()) {
                using(RegistryKey ep=root.OpenSubKey(id,false)) {
                    if(ep==null)continue;
                    int state=0; var obj=ep.GetValue("DeviceState");
                    if(obj is int)state=(int)obj;
                    if((state&1)==0)continue;
                    using(RegistryKey props=ep.OpenSubKey("Properties",false))
                    using(RegistryKey fx=ep.OpenSubKey("FxProperties",false)) {
                        string name=props==null?"":Text(props.GetValue("{A45C254E-DF1C-4EFD-8020-67D146A850E0},14"));
                        string desc=props==null?"":Text(props.GetValue("{A45C254E-DF1C-4EFD-8020-67D146A850E0},2"));
                        bool isHs=(name+" "+desc).IndexOf("HS80",StringComparison.OrdinalIgnoreCase)>=0;
                        report.Add("Salida activa #"+(++count)+" | "+(isHs?"Corsair HS80":"Otro dispositivo"));
                        if(props!=null) {
                            object form=props.GetValue(EndpointPrefix+",0");
                            if(form is int)report.Add("  FormFactor: "+form);
                            object assoc=props.GetValue(EndpointPrefix+",2");
                            if(assoc!=null)report.Add("  Association: "+GuidsOnly(assoc));
                        }
                        if(fx!=null) FxValues(fx,report,"  ");
                        else report.Add("  FxProperties ausente/no visible; no concluyente.");
                    }
                }
            }
            report.Add("Total de endpoints de reproduccion activos: "+count);
        }
    }
    static int SelfTest() {
        if(ModelId(Hs80)!=Hs80 || ModelId(Hs80+"\\SERIAL")!=null) return 1;
        if(RefName(@"\\?\USB#VID_1B1C&PID_0A88#secret#"+Render.ToString("B")+@"\Wave",Render)!="Wave")return 2;
        if(RefName(@"\\?\USB#private#"+Render.ToString("B"),Render)!="(sin referencia)")return 3;
        if(RefName("unknown",Render)!="(no reconocida)")return 4;
        if(!SelectedFx(FxPrefix+",15")||SelectedFx("{00000000-0000-0000-0000-000000000000},0"))return 5;
        if(Bus(new string[]{Hs80})!="USB")return 6;
        Console.WriteLine("PASS: model ID filtering, reference extraction, FX key allowlist, transport classification.");return 0;
    }
    static int Main(string[] args) {
        if(args.Length==1 && args[0]=="--self-test")return SelfTest();
        if(args.Length!=1){Console.Error.WriteLine("Uso: ClmAudioProbe.exe ruta-del-informe.txt");return 2;}
        if(!Environment.Is64BitProcess){Console.Error.WriteLine("Ejecute la version x64.");return 2;}
        var report=new List<string>();
        var hs=new List<string>();var rest=new List<string>();
        report.Add("CLM AUDIO ENGINE - VERIFICACION NATIVA 0.3.3");
        report.Add("SOLO LECTURA - no se instala ni cambia el audio.");
        string build=Environment.OSVersion.Version.Build.ToString();
        try {
            using(RegistryKey os=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion",false)) {
                if(os!=null)build=Text(os.GetValue("CurrentBuildNumber",build));
            }
        }catch(UnauthorizedAccessException){}
        report.Add("Windows build: "+Line(build)+" | Arquitectura: "+Line(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")));
        report.Add("El informe omite rutas simbolicas, IDs de instancia, nombres de otros dispositivos y sus valores privados.");
        report.Add("No certifica compatibilidad; necesitamos un paquete firmado y validacion de reproduccion.");
        report.Add("");
        int nr=0,nc=0,na=0,nt=0;
        try {nr=Scan(Render,"RENDER",rest,hs);nc=Scan(Capture,"CAPTURE (NO SE MODIFICARA)",rest,hs);na=Scan(Audio,"AUDIO",rest,hs);nt=Scan(Topology,"TOPOLOGY",rest,hs);}
        catch(Exception e){report.Add("Enumeracion parcial: "+e.GetType().Name);}
        report.Add("=== PRIMER DISPOSITIVO DE REFERENCIA: CORSAIR HS80 ===");
        if(hs.Count==0)report.Add("No se encontro el HS80 en las interfaces KS visibles; resultado no concluyente.");
        else report.AddRange(hs);
        report.Add("=== RESTO DE INTERFACES (MULTIMARCA) ===");report.AddRange(rest);
        report.Add("Totales KS: render="+nr+" capture="+nc+" audio="+na+" topology="+nt);
        report.Add("");report.Add("=== ENDPOINTS ACTIVOS DE REPRODUCCION ===");
        try{EndpointReport(report);}catch(Exception e){report.Add("Lectura de endpoints parcial: "+e.GetType().Name);}
        report.Add("");report.Add("ESTADO: candidato; NO instalar un APO sin vinculacion revisada y firma valida.");
        try{File.WriteAllLines(args[0],report.ToArray(),new UTF8Encoding(true));}
        catch(Exception e){Console.Error.WriteLine("No se pudo guardar el informe: "+e.GetType().Name);return 3;}
        Console.WriteLine("Informe generado correctamente.");return 0;
    }
}
