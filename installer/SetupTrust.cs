// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace ClmSetup {
    internal static class Trust {
        internal static string Digest(Stream s){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
        internal static string Digest(string path){using(var s=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))return Digest(s);}
        internal static bool IsHash(string s){return s!=null&&Regex.IsMatch(s,@"\A[0-9a-f]{64}\z");}
        internal static void Match(string path,string expected){
            if(!IsHash(expected)||!String.Equals(Digest(path),expected,StringComparison.Ordinal))throw new InvalidDataException("Hash no coincide: "+Path.GetFileName(path));
        }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        private struct FileInfoTrust{internal uint cbStruct;[MarshalAs(UnmanagedType.LPWStr)] internal string path;internal IntPtr file,subject;}
        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData{
            internal uint cbStruct;internal IntPtr policy,sip;internal uint ui,revocation,choice;
            internal IntPtr file;internal uint stateAction;internal IntPtr state,url;
            internal uint flags,uiContext;internal IntPtr signatureSettings;
        }
        [DllImport("wintrust.dll",ExactSpelling=true,PreserveSig=true)]
        private static extern int WinVerifyTrust(IntPtr hwnd,[In] ref Guid policy,[In,Out] ref TrustData data);
        private static readonly Guid GenericVerify=new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        internal static void Signed(string path,string expected){
            if(!IsHash(expected))throw new InvalidDataException("Firma no autorizada.");
            var info=new FileInfoTrust{cbStruct=(uint)Marshal.SizeOf(typeof(FileInfoTrust)),path=path};
            IntPtr p=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfoTrust)));
            Marshal.StructureToPtr(info,p,false);
            var d=new TrustData{cbStruct=(uint)Marshal.SizeOf(typeof(TrustData)),ui=2,revocation=1,choice=1,file=p,stateAction=1,flags=0x80};
            Guid id=GenericVerify;
            try{
                int result=WinVerifyTrust(new IntPtr(-1),ref id,ref d);
                if(result!=0)throw new InvalidDataException("Windows no confía en la firma de "+Path.GetFileName(path)+" (0x"+result.ToString("X8")+").");
                using(var cert=new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
                using(var h=SHA256.Create()){
                    string pin=BitConverter.ToString(h.ComputeHash(cert.RawData)).Replace("-","").ToLowerInvariant();
                    if(pin!=expected)throw new InvalidDataException("El firmante no coincide con el autorizado: "+Path.GetFileName(path));
                }
            } finally {
                d.stateAction=2;WinVerifyTrust(new IntPtr(-1),ref id,ref d);
                Marshal.DestroyStructure(p,typeof(FileInfoTrust));Marshal.FreeHGlobal(p);
            }
        }
    }
}
