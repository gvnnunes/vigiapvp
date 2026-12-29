using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vigia
{
    internal static class RestartTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception("Falha no reinício • "+message);
        }
        static void CheckHeaderTips(MainForm form)
        {
            var type=typeof(MainForm);
            var tips=(ToolTip)type.GetField("headerTips",Private).GetValue(form);
            var restart=(Button)type.GetField("restart",Private).GetValue(form);
            var identify=(Button)type.GetField("identify",Private).GetValue(form);
            string help=tips.GetToolTip(restart).Replace('\n',' ');
            Check(help.Contains("configurações") && help.Contains("ligado ou desligado") &&
                help.Contains("reativar o PvP") && help.Contains("do zero") &&
                restart.AccessibleDescription==help,"dica acessível de Reiniciar");
            string read=tips.GetToolTip(identify).Replace('\n',' ');
            Check(read.Contains("nomes") && read.Contains("mouse") && identify.AccessibleDescription==read,
                "dica acessível de Ler personagens");
        }
        static RestartInfo Simulate(bool active)
        {
            using(var form=new MainForm(null,AppDomain.CurrentDomain.BaseDirectory))
            using(var cts=new CancellationTokenSource()) {
                var type=typeof(MainForm);
                var pulse=(System.Windows.Forms.Timer)type.GetField("pulse",Private).GetValue(form);
                pulse.Stop();
                CheckHeaderTips(form);
                var board=(Board)type.GetField("board",Private).GetValue(form);
                board.Observe(new Client {Pid=123,Hwnd=(IntPtr)456},"Águia",Ring.Red);
                board.Exclude(board.Players()[0]);
                var job=new TaskCompletionSource<bool>();
                if(active) {
                    type.GetField("worker",Private).SetValue(form,job.Task);
                    type.GetField("cancel",Private).SetValue(form,cts);
                    type.GetField("monitoring",Private).SetValue(form,true);
                    type.GetField("running",Private).SetValue(form,true);
                }
                Check(form.Handle!=IntPtr.Zero && !form.Visible,"janela isolada");
                type.GetMethod("RestartApp",Private).Invoke(form,null);
                if(active) {
                    Check(cts.IsCancellationRequested && !form.IsDisposed,"encerrar o trabalho antes de sair");
                    job.SetResult(true);
                    type.GetMethod("TickUi",Private).Invoke(form,null);
                }
                Check(form.IsDisposed && form.NextSession!=null,"janela fechada");
                Check(form.NextSession.Monitor==active,"manter o estado do monitor");
                return form.NextSession;
            }
        }
        [STAThread] static int Main(string[] args)
        {
            try {
                if(args.Length==1 && args[0]=="--child") {
                    var info=RestartInfo.Take();
                    Check(info!=null && info.Monitor && RestartInfo.Take()==null,"transferência de uso único");
                    var board=new Board(null,null,info);
                    var removed=board.Removed();
                    Check(removed.Count==1 && removed[0].Name=="Águia" && removed[0].Key=="123/456","identidade excluída");
                    Check(!board.Included(new Client {Pid=123,Hwnd=(IntPtr)456}),"janela continua fora do grupo");
                    return 0;
                }
                Check(RestartInfo.Parse("1\ninvalido")==null,"rejeitar dados incompletos");
                var saved=RestartInfo.Parse("0\nNome\tLince");
                Check(saved!=null && saved.Removed.Count==1 && saved.Removed[0].Name=="Lince" &&
                    saved.Removed[0].Key==null,"nome salvo com jogo fechado");
                Simulate(false);
                var state=Simulate(true);
                var start=state.StartInfo(Assembly.GetExecutingAssembly().Location);
                start.Arguments="--child";
                start.CreateNoWindow=true;
                using(var process=Process.Start(start)) {
                    Check(process.WaitForExit(10000) && process.ExitCode==0,"nova instância de teste");
                }
                Console.WriteLine("Restart: reinício isolado, cancelamento e exclusões OK.");
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
