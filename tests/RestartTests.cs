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
            var history=(Button)type.GetField("historyButton",Private).GetValue(form);
            var identify=(Button)type.GetField("identify",Private).GetValue(form);
            string help=tips.GetToolTip(history).Replace('\n',' ');
            Check(history.Text=="Histórico" && history.Right<identify.Left &&
                help.Contains("falhas") && help.Contains("PvP") && help.Contains("sessão") &&
                history.AccessibleDescription==help,"dica acessível do Histórico");
            foreach(Control control in form.Controls)
                Check(control.Text!="Reiniciar","remover o reinício da barra superior");
            string read=tips.GetToolTip(identify).Replace('\n',' ');
            Check(read.Contains("nomes") && read.Contains("mouse") && identify.AccessibleDescription==read,
                "dica acessível de Ler personagens");
        }
        static void CheckHistory()
        {
            using(var form=new MainForm(null,AppDomain.CurrentDomain.BaseDirectory) {Opacity=0, ShowInTaskbar=false})
            using(var cts=new CancellationTokenSource()) {
                var type=typeof(MainForm);
                var pulse=(System.Windows.Forms.Timer)type.GetField("pulse",Private).GetValue(form);
                form.Shown+=delegate { pulse.Stop(); };
                form.Show();
                Application.DoEvents();
                var job=new TaskCompletionSource<bool>();
                type.GetField("worker",Private).SetValue(form,job.Task);
                type.GetField("cancel",Private).SetValue(form,cts);
                type.GetField("monitoring",Private).SetValue(form,true);
                type.GetField("running",Private).SetValue(form,true);
                var current=type.GetField("historyDialog",Private);
                bool opened=false;
                form.BeginInvoke((Action)delegate {
                    var dialog=(HistoryForm)current.GetValue(form);
                    opened=dialog!=null && dialog.Owner==form && dialog.Modal && !cts.IsCancellationRequested;
                    if(dialog!=null) dialog.Close();
                });
                ((Button)type.GetField("historyButton",Private).GetValue(form)).PerformClick();
                Check(opened && current.GetValue(form)==null && form.Enabled && !cts.IsCancellationRequested &&
                    type.GetField("worker",Private).GetValue(form)==job.Task && form.NextSession==null,
                    "abrir e fechar o Histórico sem reiniciar ou interromper o bot");
                job.SetResult(true);
            }
        }
        static void CheckChoice(RestartInfo previous,bool answer,string expected,bool opening=true)
        {
            int asked=0;
            Func<bool,bool> confirm=resume=>{
                asked++;
                Check(resume==(previous!=null && previous.Monitor),"explicar se a leitura retoma a proteção");
                return answer;
            };
            var result=typeof(MainForm).GetMethod("InitialWork",BindingFlags.NonPublic|BindingFlags.Static)
                .Invoke(null,new object[]{previous,opening,confirm});
            Check(asked==(opening?1:0),"perguntar uma vez ao abrir ou reiniciar e nunca ao revalidar");
            Check((result==null?null:result.ToString())==expected,"ação inicial "+(expected??"sem leitura"));
        }
        static void CheckDialog(bool resume)
        {
            using(var prompt=new ReadingPrompt(resume)) {
                var read=(Button)prompt.AcceptButton;
                var later=(Button)prompt.CancelButton;
                Check(prompt.DialogResult==DialogResult.None,"esperar confirmação");
                Check(prompt.Text.Contains("Leitura de personagens"),"título para abertura e reinício");
                Check(read.DialogResult==DialogResult.OK &&
                    read.Text==(resume?"Ler e retomar a proteção":"Ler personagens"),"confirmação explícita");
                Check(later.DialogResult==DialogResult.Cancel && later.Text=="Agora não",
                    "adiar por botão ou Esc");
            }
        }
        static void CheckAfterInstall()
        {
            using(var form=new MainForm(null,AppDomain.CurrentDomain.BaseDirectory) {Opacity=0, ShowInTaskbar=false})
            using(var news=new UpdateForm("1.0.5","1.0.8","- Novidades") {Opacity=0}) {
                var pulse=(System.Windows.Forms.Timer)typeof(MainForm).GetField("pulse",Private).GetValue(form);
                form.Shown+=delegate { pulse.Stop(); };
                form.Show();
                Application.DoEvents();
                form.WindowState=FormWindowState.Minimized;
                form.Hide();
                bool restored=false;
                int shown=0;
                news.Shown+=delegate {
                    shown++;
                    restored=news.Owner==form && news.Modal && news.ContainsFocus && form.Visible &&
                        form.WindowState==FormWindowState.Normal && !news.TopMost;
                    news.DialogResult=DialogResult.OK;
                };
                form.DisplayNews(news);
                Check(restored && shown==1,"restaurar o Vigia antes do único modal pós-atualização");
                Check(form.Visible && form.Enabled && form.ContainsFocus && form.WindowState==FormWindowState.Normal &&
                    !form.TopMost && !news.Visible,"retornar à janela principal após as novidades");
            }
        }
        static void CheckForegroundFallback()
        {
            using(var dialog=new Form {Opacity=0, ShowInTaskbar=false}) {
                dialog.Show();
                UpdateFocus.Present(dialog,dialog.Handle);
                Check(!dialog.TopMost,"preservar diálogo com foco");
                UpdateFocus.Present(dialog,IntPtr.Zero);
                Check(dialog.TopMost && dialog.Visible,"trazer o aviso à frente se o Windows só piscou o ícone");
                var clock=Stopwatch.StartNew();
                while(dialog.TopMost && clock.ElapsedMilliseconds<3500) {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Check(dialog.Visible && !dialog.TopMost,"não fixar o aviso sobre o jogo");
                UpdateFocus.Present(dialog,IntPtr.Zero);
                dialog.Hide();
                Check(!dialog.TopMost,"soltar imediatamente ao ocultar");
                UpdateFocus.Present(dialog,IntPtr.Zero);
                Check(!dialog.Visible && !dialog.TopMost,"não reexibir aviso já fechado");
            }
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
                if(args.Length==2 && args[0]=="--child") {
                    RestartInfo.WaitForPrevious(args[1]);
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
                CheckDialog(false);
                CheckDialog(true);
                CheckHistory();
                CheckAfterInstall();
                CheckForegroundFallback();
                CheckChoice(null,true,"Identify");
                CheckChoice(null,false,null);
                CheckChoice(null,true,null,opening:false);
                var paused=Simulate(false);
                CheckChoice(paused,false,null);
                CheckChoice(paused,true,"Identify");
                var state=Simulate(true);
                CheckChoice(state,false,null);
                CheckChoice(state,true,"Protect");
                var start=state.StartInfo(Assembly.GetExecutingAssembly().Location);
                string marker=@"Local\VigiaRestartTest-"+Guid.NewGuid().ToString("N");
                start.Arguments="--child "+marker;
                start.CreateNoWindow=true;
                using(var last=new Mutex(false,marker))
                using(var process=Process.Start(start)) {
                    Check(!process.WaitForExit(400),"filho aguarda a janela anterior encerrar");
                    last.Dispose();
                    Check(process.WaitForExit(10000) && process.ExitCode==0,"nova instância de teste");
                }
                Console.WriteLine("Abertura, reinício, leitura opcional, revalidação e exclusões OK.");
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
