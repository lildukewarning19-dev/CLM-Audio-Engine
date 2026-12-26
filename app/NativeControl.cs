// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
namespace ClmAudio {
    sealed class Endpoint {
        public string Id, Name;
        public override string ToString(){return Name;}
    }
    static class NativeControl {
        [DllImport("ClmControl.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int ClmListEndpoints(StringBuilder list,int capacity);
        [DllImport("ClmControl.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int ClmGetProfile(string id,StringBuilder profile,int capacity);
        [DllImport("ClmControl.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int ClmSetProfile(string id,string profile);
        [DllImport("ClmControl.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern int ClmRenderPreview(string profile, [MarshalAs(UnmanagedType.Bool)] bool processed, [Out] float[] buffer, uint frames);
        public static float[] RenderPreview(EqProfile p,bool processed){const int frames=48000*5; var result=new float[frames*2];Check(ClmRenderPreview(p.ToNative(true),processed,result,frames));return result;}
        static void Check(int result){if(result<0)Marshal.ThrowExceptionForHR(result);}
        public static List<Endpoint> List(){var result=new List<Endpoint>();var buf=new StringBuilder(65536);Check(ClmListEndpoints(buf,buf.Capacity));foreach(var line in buf.ToString().Split('\n')){int tab=line.IndexOf('\t');if(tab>0)result.Add(new Endpoint{Id=line.Substring(0,tab),Name=line.Substring(tab+1).TrimEnd('\r')});}return result;}
        public static EqProfile Read(string id){var buf=new StringBuilder(512);Check(ClmGetProfile(id,buf,buf.Capacity));return EqProfile.FromNative(buf.ToString());}
        public static void Write(string id,EqProfile p,bool enabled){Check(ClmSetProfile(id,p.ToNative(enabled)));}
    }
}
