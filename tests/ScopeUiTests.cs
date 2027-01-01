using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using System.Threading.Tasks;
namespace Vigia
{
    internal static class ScopeUiTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        static T Field<T>(object form,string name)
        {
            return (T)form.GetType().GetField(name,Private).GetValue(form);
        }
        static void Check(bool ok,string description)
        {
            if(!ok) throw new Exception("Modo de morte PvP • "+description);
        }
        static void Update(MainForm form)
        {
            typeof(MainForm).GetField("nextCountdown",Private).SetValue(form,DateTime.MinValue);
            typeof(MainForm).GetMethod("TickUi",Private).Invoke(form,null);
        }
        static void Verify(string profile)
        {
            string folder=Path.Combine(profile,"VigiaPvP");
            var preferences=new Preferences(folder);
            Check(preferences.Minutes==15 && preferences.Save(true,preferences.Minutes),"preparar o perfil");
            using(var stop=new CancellationTokenSource())
            using(var form=new MainForm(null,profile) {Opacity=0,ShowInTaskbar=false}) {
                form.Shown+=delegate { Field<System.Windows.Forms.Timer>(form,"pulse").Stop(); };
                form.Show();
                Application.DoEvents();
                var board=Field<Board>(form,"board");
                var grid=Field<DataGridView>(form,"roster");
                var picker=Field<DeathScopePicker>(form,"deathScope");
                var menu=Field<VigiaMenu>(picker,"menu");
                var work=new TaskCompletionSource<bool>();
                var a=new Client {Pid=1201,Hwnd=(IntPtr)1};
                var b=new Client {Pid=1202,Hwnd=(IntPtr)2};
                var c=new Client {Pid=1203,Hwnd=(IntPtr)3};
                board.Observe(a,"Lince",Ring.Blue,"Desativação confirmada");
                board.Observe(b,"Falcão",Ring.Red,"Painel lido");
                board.Observe(c,"Puma",Ring.Red,"Painel lido");
                var timer=Field<Reactivation>(form,"timer");
                var type=typeof(MainForm);
                type.GetField("worker",Private).SetValue(form,work.Task);
                type.GetField("cancel",Private).SetValue(form,stop);
                type.GetField("monitoring",Private).SetValue(form,true);
                type.GetField("running",Private).SetValue(form,true);
                Update(form);
                Check(!picker.Individual && grid.Columns[4].HeaderText=="Leitura","padrão coletivo");
                menu.Items[1].PerformClick();
                Check(timer.Enabled && timer.Individual && new Preferences(folder).Individual,
                    "seleção válida com o monitor ligado");
                timer.Track(board.Players());
                Update(form);
                Check(grid.Columns[4].HeaderText=="Reativar em" && grid[4,0].Value.ToString().StartsWith("00:") &&
                    grid[4,1].Value.ToString()=="—" && grid[4,0].ToolTipText.Contains("Última leitura"),
                    "prazo por personagem e hora de leitura na dica");
                board.Observe(b,"Falcão",Ring.Blue,"Desativação confirmada");
                timer.Track(board.Players());
                Update(form);
                Check(grid[4,1].Value.ToString().StartsWith("00:") && grid[4,2].Value.ToString()=="—",
                    "mostrar dois contadores na lista");
                menu.Items[0].PerformClick();
                Update(form);
                Check(!timer.Individual && !timer.CountingDown && grid.Columns[4].HeaderText=="Leitura" &&
                    !stop.IsCancellationRequested && board.Events().Count==0,"voltar ao grupo sem parar nem clicar");
                menu.Items[1].PerformClick();
                work.SetResult(true);
            }
            using(var reopened=new MainForm(null,profile)) {
                var timer=Field<Reactivation>(reopened,"timer");
                Check(Field<DeathScopePicker>(reopened,"deathScope").Individual && timer.Individual && timer.Enabled &&
                    !timer.CountingDown,"restaurar a escolha ao abrir novamente");
            }
        }
        [STAThread] static void Main()
        {
            Application.EnableVisualStyles();
            string profile=Path.Combine(Path.GetTempPath(),"VigiaEscopo-"+Guid.NewGuid().ToString("N"));
            try {
                Verify(profile);
                Console.WriteLine("Modo de morte PvP, reativação por personagem e lista de contadores OK.");
            } finally { if(Directory.Exists(profile)) Directory.Delete(profile,true); }
        }
    }
}
