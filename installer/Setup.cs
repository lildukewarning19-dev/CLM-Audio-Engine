// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ClmSetup {
    internal static class Program {
        [STAThread] static int Main(string[] args){
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            if(args.Length>1||(args.Length==1&&!String.Equals(args[0],"/uninstall",StringComparison.OrdinalIgnoreCase))){MessageBox.Show("Parámetro no reconocido.","CLM Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);return 2;}
            Application.Run(new SetupWindow(args.Length==1));return 0;
        }
    }
    internal sealed class SetupWindow:Form {
        private readonly Color bg=Color.FromArgb(12,18,29),surface=Color.FromArgb(24,34,49),fg=Color.FromArgb(232,240,249),muted=Color.FromArgb(157,176,194),accent=Color.FromArgb(48,218,209);
        private readonly Label status=new Label(),device=new Label(),summary=new Label(),title=new Label();
        private readonly Button action=new Button(),check=new Button(),close=new Button();
        private readonly ProgressBar activity=new ProgressBar();
        private bool busy=false,uninstall,compatible=false;
        private readonly WindowsDeployment deployment;
        internal SetupWindow(bool remove){
            uninstall=remove;deployment=new WindowsDeployment(Report);
            Text="CLM Audio Engine · Instalador";ClientSize=new Size(650,440);AutoScaleMode=AutoScaleMode.Dpi;FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=bg;ForeColor=fg;Font=new Font("Segoe UI",10);
            LabelAt("CLM",22,18,92,47,25,accent,true);
            LabelAt("AUDIO ENGINE",111,22,395,40,22,fg,true);
            LabelAt("Setup · Windows 11 x64",25,69,590,26,10,muted,false);
            title.SetBounds(24,110,602,38);title.Font=new Font("Segoe UI",17,FontStyle.Bold);title.Text=uninstall?"Desinstalar CLM":"Instalar CLM";Controls.Add(title);
            var p=new Panel{BackColor=surface};p.SetBounds(24,158,602,137);Controls.Add(p);
            device.SetBounds(14,12,572,45);device.ForeColor=accent;device.Text="Dispositivo: comprobación pendiente";p.Controls.Add(device);
            summary.SetBounds(14,60,572,66);summary.ForeColor=fg;p.Controls.Add(summary);
            status.SetBounds(25,309,602,54);status.ForeColor=muted;Controls.Add(status);
            activity.SetBounds(25,366,600,5);activity.Style=ProgressBarStyle.Marquee;activity.Visible=false;Controls.Add(activity);
            ButtonAt(check,"Comprobar",24,385,150,false,delegate{CheckDevice();});
            ButtonAt(close,"Cerrar",313,385,120,false,delegate{Close();});
            ButtonAt(action,uninstall?"Desinstalar":"Instalar",447,385,177,true,delegate{StartOperation();});
            if(!ReleaseConfig.Approved){
                summary.Text="Proyecto de instalador · firma y calificación pendientes. Esta compilación no contiene controladores y no instala ni modifica nada.";
                status.Text="Instalación bloqueada. La detección es de sólo lectura.";action.Enabled=false;
            }else{
                summary.Text=uninstall?"Retira únicamente los paquetes CLM registrados por esta instalación y conserva el controlador de fábrica.":"Instala el panel y el APO firmado en el dispositivo de referencia. El efecto se entrega desactivado; actívalo desde el panel después de comprobar el sonido.";
                if(ReleaseConfig.Mode=="signed_lab")summary.Text="PRUEBA DE LABORATORIO AUTORIZADA. "+summary.Text;
                status.Text=uninstall?"Cierra CLM antes de desinstalar.":"Comprueba los auriculares antes de instalar.";
                action.Enabled=uninstall&&deployment.Exists();
            }
            FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
            Shown+=delegate{if(!uninstall)CheckDevice();};
        }
        private void LabelAt(string s,int x,int y,int w,int h,int size,Color c,bool bold){var l=new Label{Text=s,ForeColor=c,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};l.SetBounds(x,y,w,h);Controls.Add(l);}
        private void ButtonAt(Button b,string s,int x,int y,int w,bool primary,Action a){b.Text=s;b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=primary?0:1;b.BackColor=primary?accent:surface;b.ForeColor=primary?bg:fg;b.SetBounds(x,y,w,35);b.Click+=delegate{a();};Controls.Add(b);}
        private void Report(string message){if(IsDisposed)return;if(InvokeRequired){BeginInvoke((Action<string>)Report,message);return;}status.Text=message;}
        private void Busy(bool b){busy=b;activity.Visible=b;check.Enabled=!b;close.Enabled=!b;action.Enabled=!b&&ReleaseConfig.Approved&&(uninstall?deployment.Exists():compatible);}
        private async void CheckDevice(){
            if(busy)return;Busy(true);compatible=false;
            try{device.Text=await Task.Run(()=>WindowsDeployment.Detect(ReleaseConfig.Approved&&!uninstall));compatible=true;status.Text=ReleaseConfig.Approved?"Comprobación de dispositivo superada. Firma y contenido se verificarán al instalar.":"Dispositivo de referencia encontrado. Esta compilación sigue bloqueada.";}
            catch(Exception e){device.Text="Compatibilidad no confirmada";status.Text=e.Message;}
            finally{Busy(false);}
        }
        private async void StartOperation(){
            if(busy||!ReleaseConfig.Approved||(!uninstall&&!compatible))return;
            if(MessageBox.Show(uninstall?"¿Retirar CLM y sus paquetes de controlador registrados?":"¿Instalar el panel y los paquetes APO firmados? El audio puede interrumpirse durante la instalación.","CLM Setup",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            Busy(true);
            try{
                string message=await Task.Run(()=>uninstall?deployment.Uninstall():deployment.Install());
                status.Text=message;MessageBox.Show(message,"CLM Setup",MessageBoxButtons.OK,MessageBoxIcon.Information);
                compatible=false;
            }catch(Exception e){compatible=false;status.Text=e.Message;MessageBox.Show(e.Message,"CLM Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            finally{Busy(false);}
        }
    }
}
