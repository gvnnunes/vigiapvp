using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Vigia
{
    internal static class TrayTests
    {
        // A janela de teste não inicia o monitor, não recebe foco e não fica na barra de tarefas.
        sealed class Owner : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }
        static void Check(bool ok,string what)
        {
            if(!ok) throw new Exception("Falha na bandeja • "+what);
        }
        [STAThread] static int Main()
        {
            var folder=Path.Combine(Path.GetTempPath(),"VigiaTray-"+Guid.NewGuid().ToString("N"));
            try {
                var prefs=new Preferences(folder);
                int restarts=0;
                using(var form=new Owner { Text="Vigia • teste",Opacity=0,ShowInTaskbar=false })
                using(var button=new VigiaMenu.HeaderButton(MenuAction.Tray,"Bandeja",0,122))
                using(var controller=new TrayController(form,button,prefs,delegate { restarts++; })) {
                    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
                    var options=(ContextMenuStrip)typeof(TrayController).GetField("options",flags).GetValue(controller);
                    var tray=(NotifyIcon)typeof(TrayController).GetField("tray",flags).GetValue(controller);
                    options.PerformLayout();
                    Check(options.GetPreferredSize(System.Drawing.Size.Empty).Width>=options.Items[0].Width,
                        "largura da chave de minimizar");
                    tray.ContextMenuStrip.Items[1].PerformClick();
                    Check(restarts==1,"atalho de reinício pela bandeja");
                    form.Show();
                    form.WindowState=FormWindowState.Minimized;
                    Check(form.Visible && !tray.Visible,"minimizar normalmente");
                    form.WindowState=FormWindowState.Normal;
                    options.Items[0].PerformClick();
                    Check(!form.Visible && tray.Visible,"ocultar agora");
                    tray.ContextMenuStrip.Items[0].PerformClick();
                    Check(form.Visible && !tray.Visible && form.WindowState==FormWindowState.Normal,"abrir");
                    options.Items[1].PerformClick();
                    Check(new Preferences(folder).MinimizeToTray,"lembrar escolha");
                    form.WindowState=FormWindowState.Minimized;
                    Check(!form.Visible && tray.Visible,"ocultar ao minimizar");
                    controller.Restore();
                    Check(form.Visible && !tray.Visible && form.WindowState==FormWindowState.Normal,"restaurar");
                }
                Console.WriteLine("Tray: 8 testes OK.");
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
            finally {
                if(Directory.Exists(folder)) {
                    File.Delete(Path.Combine(folder,"bandeja.ini"));
                    Directory.Delete(folder);
                }
            }
        }
    }
}
