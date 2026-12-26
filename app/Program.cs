// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Windows.Forms;

namespace ClmAudio {
    static class Program {
        [STAThread] static int Main(string[] args){
            try{Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);Application.Run(new MainForm());return 0;}
            catch(Exception e){try{File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"error-arranque.txt"),e.ToString());}catch{}MessageBox.Show(e.Message,"CLM Audio Engine",MessageBoxButtons.OK,MessageBoxIcon.Error);return 1;}
        }
    }
    sealed class MainForm : Form {
        private readonly Color bg=Color.FromArgb(12,18,29),surface=Color.FromArgb(22,31,46),fg=Color.FromArgb(233,242,250),muted=Color.FromArgb(151,168,188),accent=Color.FromArgb(48,218,209);
        private readonly TrackBar[] bands=new TrackBar[10];private readonly Label[] gains=new Label[10];
        private readonly NumericUpDown customHz=new NumericUpDown(),customGain=new NumericUpDown(),customQ=new NumericUpDown(),attenuation=new NumericUpDown(),compression=new NumericUpDown();
        private readonly ComboBox endpoints=new ComboBox();
        private readonly Button connect=new Button(),restore=new Button(),locate=new Button();private readonly CheckBox bypass=new CheckBox();private readonly Label backend=new Label(),preamp=new Label(),status=new Label();private readonly EqGraph graph=new EqGraph();private readonly Timer debounce=new Timer();
        private SoundPlayer previewPlayer; private MemoryStream previewStream;
        private bool live,loading=true,contextReady;private string activeEndpoint;private string profileName="Resurgence";
        public MainForm(){
            Text="CLM Audio Engine · Native 0.3.5 (desarrollo)";BackColor=bg;ForeColor=fg;Font=new Font("Segoe UI",10);AutoScaleMode=AutoScaleMode.Dpi;ClientSize=new Size(970,822);FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
            LabelAt(this,"CLM",24,15,95,45,23,accent,true);LabelAt(this,"AUDIO ENGINE",125,15,445,45,23,fg,true);LabelAt(this,"NATIVE  /  WINDOWS 11",722,30,224,26,10,muted,true);
            Panel connection=PanelAt(24,76,922,72);backend.SetBounds(16,10,605,24);backend.Font=new Font("Segoe UI",11,FontStyle.Bold);backend.ForeColor=fg;connection.Controls.Add(backend);
            endpoints.DropDownStyle=ComboBoxStyle.DropDownList;endpoints.BackColor=Color.FromArgb(32,44,64);endpoints.ForeColor=fg;endpoints.SetBounds(16,38,570,27);connection.Controls.Add(endpoints);endpoints.SelectedIndexChanged+=delegate{DeviceChanged();};
            ButtonAt(connection,locate,"Actualizar",610,20,133,33,false,delegate{RefreshDevices();});ButtonAt(connection,connect,"ACTIVAR",754,20,150,33,true,delegate{Connect();});
            Panel editor=PanelAt(24,160,922,416);LabelAt(editor,"ECUALIZADOR DE 10 BANDAS",17,9,500,27,12,accent,true);LabelAt(editor,"−12 a +12 dB",790,12,120,24,10,muted,false);
            string[] names={"Plano","Resurgence","Battle Royale","Ranked"};for(int i=0;i<4;i++){int n=i;ButtonAt(editor,new Button(),names[i],16+i*142,43,132,31,false,delegate{SetProfile(EqProfile.Preset(n),names[n]);});}
            ButtonAt(editor,new Button(),"Cargar",660,43,112,31,false,delegate{LoadProfile();});ButtonAt(editor,new Button(),"Guardar",784,43,121,31,false,delegate{SaveProfile();});
            graph.SetBounds(17,83,888,139);editor.Controls.Add(graph);
            for(int i=0;i<10;i++){
                int x=21+i*89;var label=new Label{ForeColor=accent,TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",10,FontStyle.Bold)};label.SetBounds(x,232,80,25);gains[i]=label;editor.Controls.Add(label);
                var bar=new TrackBar{Minimum=-12,Maximum=12,Value=0,Orientation=Orientation.Vertical,AutoSize=false,TickStyle=TickStyle.Both,TickFrequency=6,BackColor=surface,SmallChange=1,LargeChange=3};bar.SetBounds(x+17,260,48,115);bar.AccessibleName=EqProfile.Bands[i]+" Hz";bar.ValueChanged+=delegate{Changed();};bands[i]=bar;editor.Controls.Add(bar);
                string f=EqProfile.Bands[i]<1000?EqProfile.Bands[i]+" Hz":(EqProfile.Bands[i]/1000)+" kHz";var l=new Label{Text=f,ForeColor=fg,TextAlign=ContentAlignment.MiddleCenter};l.SetBounds(x,379,80,25);editor.Controls.Add(l);
            }
            Panel fine=PanelAt(24,586,922,122);LabelAt(fine,"FILTRO PARAMÉTRICO",16,7,280,25,10,accent,true);LabelAt(fine,"Frecuencia (Hz)",16,35,138,21,9,muted,false);LabelAt(fine,"Ganancia (dB)",170,35,132,21,9,muted,false);LabelAt(fine,"Ancho Q",310,35,105,21,9,muted,false);LabelAt(fine,"Nivel extra (dB)",426,35,155,21,9,muted,false);
            SetupNumeric(fine,customHz,16,57,140,40,16000,1700,0,50);SetupNumeric(fine,customGain,170,57,126,-12,12,0,0,1);SetupNumeric(fine,customQ,310,57,100,.3m,10,1,1,.1m);SetupNumeric(fine,attenuation,426,57,130,-24,0,0,0,1);
            preamp.SetBounds(552,9,350,24);preamp.Font=new Font("Segoe UI",10,FontStyle.Bold);preamp.ForeColor=accent;fine.Controls.Add(preamp);
            bypass.Text="Comparar sin EQ";bypass.SetBounds(723,36,180,24);bypass.ForeColor=fg;bypass.CheckedChanged+=delegate{Changed();};fine.Controls.Add(bypass);
            LabelAt(fine,"Compresión (%)",580,35,135,21,9,muted,false);SetupNumeric(fine,compression,580,57,121,0,100,45,0,5);
            ButtonAt(fine,restore,"Desactivar CLM",723,62,181,34,false,delegate{Deactivate();});restore.Enabled=false;
            LabelAt(fine,"Desactivar conserva la ruta y el audio original.",16,94,630,22,9,muted,false);
            Panel audition=PanelAt(24,718,922,57);
            LabelAt(audition,"PRUEBA A/B LOCAL",16,5,300,24,10,accent,true);
            LabelAt(audition,"Salida predeterminada de Windows · no procesa el juego",16,29,510,21,9,muted,false);
            ButtonAt(audition,new Button(),"Original",516,10,118,35,false,delegate{PlayPreview(false);});
            ButtonAt(audition,new Button(),"Con CLM",644,10,120,35,true,delegate{PlayPreview(true);});
            ButtonAt(audition,new Button(),"Detener",774,10,132,35,false,delegate{StopPreview();});
            status.SetBounds(24,785,922,32);status.ForeColor=muted;status.Font=new Font("Segoe UI",9);Controls.Add(status);
            debounce.Interval=180;debounce.Tick+=delegate{debounce.Stop();WriteLive();};
            SetProfile(EqProfile.Preset(1),"Resurgence");RefreshDevices();
            FormClosing+=delegate(object sender,FormClosingEventArgs e){ StopPreview(); if(live&&debounce.Enabled){debounce.Stop();WriteLive();} };
        }
        Panel PanelAt(int x,int y,int w,int h){var p=new Panel{BackColor=surface};p.SetBounds(x,y,w,h);Controls.Add(p);return p;}
        void LabelAt(Control p,string t,int x,int y,int w,int h,int size,Color c,bool bold){var l=new Label{Text=t,ForeColor=c,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};l.SetBounds(x,y,w,h);p.Controls.Add(l);}
        void ButtonAt(Control p,Button b,string t,int x,int y,int w,int h,bool primary,Action action){b.Text=t;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Color.FromArgb(53,70,91);b.BackColor=primary?accent:Color.FromArgb(32,44,64);b.ForeColor=primary?bg:fg;b.Font=new Font("Segoe UI",10,FontStyle.Bold);b.SetBounds(x,y,w,h);b.Cursor=Cursors.Hand;b.Click+=delegate{action();};p.Controls.Add(b);}
        void SetupNumeric(Control p,NumericUpDown n,int x,int y,int w,decimal min,decimal max,decimal value,int places,decimal step){n.Minimum=min;n.Maximum=max;n.DecimalPlaces=places;n.Increment=step;n.Value=value;n.BackColor=Color.FromArgb(32,44,64);n.ForeColor=fg;n.SetBounds(x,y,w,28);n.ValueChanged+=delegate{Changed();};p.Controls.Add(n);}
        EqProfile Snapshot(){var p=new EqProfile{CustomHz=(int)customHz.Value,CustomGain=(int)customGain.Value,CustomQ10=(int)(customQ.Value*10),Attenuation=(int)attenuation.Value,Compression=(int)compression.Value,Bypass=bypass.Checked};for(int i=0;i<10;i++)p.Gains[i]=bands[i].Value;return p;}
        void SetProfile(EqProfile p,string name){loading=true;profileName=name;for(int i=0;i<10;i++)bands[i].Value=p.Gains[i];customHz.Value=p.CustomHz;customGain.Value=p.CustomGain;customQ.Value=p.CustomQ10/10m;attenuation.Value=p.Attenuation;compression.Value=p.Compression;bypass.Checked=p.Bypass;loading=false;RefreshCurve();if(live){debounce.Stop();debounce.Start();}}
        void Changed(){if(loading)return;profileName="Personalizado";RefreshCurve();if(live){debounce.Stop();debounce.Start();}}
        void RefreshCurve(){var p=Snapshot();for(int i=0;i<10;i++)gains[i].Text=(p.Gains[i]>0?"+":"")+p.Gains[i]+" dB";preamp.Text="Preamp estimado: "+p.Preamp().ToString("0.0")+" dB";graph.Profile=p;graph.Invalidate();if(!live)status.Text="Perfil: "+profileName+"  ·  APO pendiente; prueba de sonido local disponible.";}
        Endpoint Selected(){return endpoints.SelectedItem as Endpoint;}
        void ShowBackend(){backend.Text=live?"Perfil CLM escrito · confirma el sonido":contextReady?"Contexto nativo CLM disponible":"APO todavía no instalado · el audio no se procesa";connect.Text=live?"APLICAR":contextReady?"ACTIVAR":"PENDIENTE";connect.Enabled=contextReady;restore.Enabled=contextReady&&live;endpoints.Enabled=!live;locate.Enabled=!live;}
        void RefreshDevices(){if(live)return;contextReady=false;loading=true;endpoints.Items.Clear();try{foreach(var d in NativeControl.List())endpoints.Items.Add(d);if(endpoints.Items.Count>0)endpoints.SelectedIndex=0;}catch(DllNotFoundException){status.Text="Vista previa: falta ClmControl.dll. El motor nativo requiere compilación y firma.";}catch(BadImageFormatException){status.Text="La arquitectura de ClmControl.dll no coincide con la app.";}catch(Exception e){status.Text="Windows: "+e.Message;}loading=false;DeviceChanged(); }
        void DeviceChanged(){if(loading||live)return;contextReady=false;var d=Selected();if(d==null){ShowBackend();return;}try{var p=NativeControl.Read(d.Id);contextReady=true;SetProfile(p,"Dispositivo");live=p.Enabled;activeEndpoint=live?d.Id:null;status.Text=live?"CLM ya está habilitado en este dispositivo; verifica el efecto auditivo.":"Perfil nativo encontrado. Activa CLM para procesar.";}catch(Exception e){status.Text="Este dispositivo no tiene un contexto CLM disponible: "+e.Message;}ShowBackend();}
        void Connect(){if(!contextReady||Selected()==null)return;if(live){debounce.Stop();WriteLive();return;}if(MessageBox.Show("¿Aplicar el perfil CLM al dispositivo seleccionado? Baja el volumen antes de activar.","Activar CLM",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;try{NativeControl.Write(Selected().Id,Snapshot(),true);activeEndpoint=Selected().Id;live=true;ShowBackend();status.Text="Perfil guardado en Windows; la reproducción debe verificarse en tu dispositivo.";}catch(Exception e){Error(e);}}
        void WriteLive(){if(!live||activeEndpoint==null)return;try{NativeControl.Write(activeEndpoint,Snapshot(),true);status.Text="Configuración de "+profileName+" enviada al contexto nativo de Windows.";}catch(Exception e){Error(e);}}
        void Deactivate(){if(!live||activeEndpoint==null)return;debounce.Stop();try{NativeControl.Write(activeEndpoint,Snapshot(),false);live=false;activeEndpoint=null;ShowBackend();status.Text="CLM desactivado para este dispositivo.";}catch(Exception e){Error(e);}}
        void Error(Exception e){debounce.Stop();status.Text="No se pudo aplicar: "+e.Message;MessageBox.Show(e.Message,"CLM Audio Engine",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        void StopPreview(){if(previewPlayer!=null){previewPlayer.Stop();previewPlayer.Dispose();previewPlayer=null;}if(previewStream!=null){previewStream.Dispose();previewStream=null;}}
        void PlayPreview(bool processed){
            StopPreview();
            try{
                // Keep playback entirely in this process. SoundPlayer uses the Windows default output.
                var p=Snapshot();p.Bypass=false;
                var data=NativeControl.RenderPreview(p,processed);
                previewStream=new MemoryStream(44+data.Length*2);
                using(var writer=new BinaryWriter(previewStream,System.Text.Encoding.ASCII,true)){
                    writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+data.Length*2);
                    writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);writer.Write((short)1);writer.Write((short)2);
                    writer.Write(48000);writer.Write(48000*4);writer.Write((short)4);writer.Write((short)16);
                    writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));writer.Write(data.Length*2);
                    foreach(float v in data)writer.Write((short)Math.Round(Math.Max(-.16f,Math.Min(.16f,v))*32767));
                }
                previewStream.Position=0;previewPlayer=new SoundPlayer(previewStream);previewPlayer.Load();previewPlayer.Play();
                status.Text=processed?"Prueba local: mismo DSP de CLM, perfil "+profileName+". No modifica el juego.":"Prueba local: señal original, sin EQ de CLM.";
            }catch(Exception e){StopPreview();MessageBox.Show("No se pudo reproducir la prueba: "+e.Message,"CLM",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        }
        void SaveProfile(){using(var d=new SaveFileDialog{Filter="Perfil CLM|*.clmeq",FileName=profileName+".clmeq"})if(d.ShowDialog()==DialogResult.OK)try{File.WriteAllText(d.FileName,Snapshot().Serialize());status.Text="Perfil guardado.";}catch(Exception e){MessageBox.Show(e.Message);}}
        void LoadProfile(){using(var d=new OpenFileDialog{Filter="Perfil CLM|*.clmeq"})if(d.ShowDialog()==DialogResult.OK)try{SetProfile(EqProfile.Parse(File.ReadAllText(d.FileName)),Path.GetFileNameWithoutExtension(d.FileName));}catch(Exception e){MessageBox.Show(e.Message);}}
    }
    sealed class EqGraph : Control {
        public EqProfile Profile;
        public EqGraph(){DoubleBuffered=true;BackColor=Color.FromArgb(15,23,36);}
        protected override void OnPaint(PaintEventArgs e){base.OnPaint(e);var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);int x0=47,y0=10,w=Width-62,h=Height-32;double limit=24;if(w<2||h<2)return;
            using(var pen=new Pen(Color.FromArgb(42,57,76)))using(var ink=new SolidBrush(Color.FromArgb(150,170,191)))using(var font=new Font("Segoe UI",8))using(var line=new Pen(Color.FromArgb(48,218,209),2))using(var actualLine=new Pen(Color.FromArgb(132,152,177),1)){
                for(int db=-24;db<=24;db+=12){float y=y0+(float)((limit-db)/(2*limit)*h);g.DrawLine(pen,x0,y,x0+w,y);g.DrawString(db+" dB",font,ink,1,y-7);}
                foreach(int f in new[]{20,100,1000,10000,20000}){float x=x0+(float)(Math.Log(f/20.0)/Math.Log(1000)*w);g.DrawLine(pen,x,y0,x,y0+h);string lab=f<1000?f.ToString():f/1000+"k";g.DrawString(lab,font,ink,x-9,y0+h+5);}
                if(Profile!=null){double pre=Profile.Preamp();PointF[] shape=new PointF[w+1],actual=new PointF[w+1];for(int i=0;i<=w;i++){double f=20*Math.Pow(1000,i/(double)w),db=Profile.Response(f,48000);shape[i]=new PointF(x0+i,y0+(float)((limit-Math.Max(-limit,Math.Min(limit,db)))/(2*limit)*h));actual[i]=new PointF(x0+i,y0+(float)((limit-Math.Max(-limit,Math.Min(limit,db+pre)))/(2*limit)*h));}g.DrawLines(actualLine,actual);g.DrawLines(line,shape);g.DrawString("EQ",font,ink,x0+7,2);g.DrawString("Gris = con preamp · 48 kHz estimado",font,ink,x0+w-225,2);}
            }
        }
    }
}
