// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace ClmAudio {
    internal sealed class EqProfile {
        public static readonly int[] Bands={31,63,125,250,500,1000,2000,4000,8000,16000};
        public readonly int[] Gains=new int[10];
        public int CustomHz=1700, CustomGain=0, CustomQ10=10, Attenuation=-3, Compression=45;
        public bool Enabled;
        public bool Bypass;
        public EqProfile Copy(){var p=new EqProfile{CustomHz=CustomHz,CustomGain=CustomGain,CustomQ10=CustomQ10,Attenuation=Attenuation,Bypass=Bypass,Compression=Compression,Enabled=Enabled};Array.Copy(Gains,p.Gains,10);return p;}
        public void Validate(){if(Compression<0||Compression>100||Gains.Any(x=>x< -12||x>12)||CustomHz<40||CustomHz>16000||CustomGain< -12||CustomGain>12||CustomQ10<3||CustomQ10>100||Attenuation< -24||Attenuation>0)throw new InvalidDataException("El perfil incluye valores fuera del intervalo permitido.");}
        public static EqProfile Preset(int n){var p=new EqProfile();int[][] values={new[]{0,0,0,0,0,0,0,0,0,0},new[]{-5,-6,-5,-3,-1,1,3,3,0,-1},new[]{-4,-4,-3,-2,0,1,2,2,0,0},new[]{-6,-7,-6,-4,-1,2,4,4,1,-1}};Array.Copy(values[n],p.Gains,10);p.Compression=new[]{0,50,35,60}[n];return p;}
        public double Response(double hz,int rate){return Bypass?0:RawResponse(hz,rate);}
        private double RawResponse(double hz,int rate){double r=0;for(int i=0;i<10;i++)r+=PeakMagnitude(hz,Bands[i],1.4,Gains[i],rate);return r+PeakMagnitude(hz,CustomHz,CustomQ10/10.0,CustomGain,rate);}
        private static double PeakMagnitude(double hz,double fc,double q,double db,int rate){
            if(db==0||fc>=rate/2.0||hz>=rate/2.0)return 0;
            double a=Math.Pow(10,db/40),w=2*Math.PI*fc/rate,al=Math.Sin(w)/(2*q),c=Math.Cos(w),k=2*Math.PI*hz/rate;
            double n0=1+al*a,n1=-2*c,n2=1-al*a,d0=1+al/a,d1=-2*c,d2=1-al/a;
            double nr=n0+n1*Math.Cos(k)+n2*Math.Cos(2*k),ni=-n1*Math.Sin(k)-n2*Math.Sin(2*k),dr=d0+d1*Math.Cos(k)+d2*Math.Cos(2*k),di=-d1*Math.Sin(k)-d2*Math.Sin(2*k);
            return 10*Math.Log10(Math.Max(1e-20,(nr*nr+ni*ni)/(dr*dr+di*di)));
        }
        public double EstimatedBoost(){
            // Scan at multiple common device rates; include exact centers for narrow filters.
            if(Gains.All(x=>x<=0)&&CustomGain<=0)return 0;double max=0;
            foreach(int rate in new[]{44100,48000,96000,192000}){for(int i=0;i<=1024;i++)max=Math.Max(max,RawResponse(20*Math.Pow(1000,i/1024.0),rate));foreach(int f in Bands)max=Math.Max(max,RawResponse(f,rate));max=Math.Max(max,RawResponse(CustomHz,rate));}
            return Math.Ceiling(max+.5);
        }
        public double Preamp(){return -3-EstimatedBoost()+Attenuation;}
        public string ToNative(bool enabled){Validate();var values=new[]{enabled?1:0,Bypass?1:0,Compression,Attenuation,CustomHz,CustomGain,CustomQ10}.Concat(Gains);return "CLM3|"+String.Join("|",values.Select(x=>x.ToString(CultureInfo.InvariantCulture)).ToArray());}
        public static EqProfile FromNative(string data){var fields=data.Split('|');if(fields.Length!=18||fields[0]!="CLM3")throw new InvalidDataException("Perfil CLM inválido.");int[] v=fields.Skip(1).Select(x=>int.Parse(x,CultureInfo.InvariantCulture)).ToArray();if(v[0]<0||v[0]>1||v[1]<0||v[1]>1)throw new InvalidDataException("Estado inválido.");var p=new EqProfile{Enabled=v[0]==1,Bypass=v[1]==1,Compression=v[2],Attenuation=v[3],CustomHz=v[4],CustomGain=v[5],CustomQ10=v[6]};Array.Copy(v,7,p.Gains,0,10);p.Validate();return p;}
        public string Serialize(){return ToNative(false);}
        public static EqProfile Parse(string data){return FromNative(data.Trim());}
    }
}
