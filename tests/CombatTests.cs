using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Threading;

namespace Vigia
{
    internal static class CombatTests
    {
        static int passed;

        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException("Falha em combate • " + name);
            passed++;
        }

        // Relógio exclusivamente virtual. As janelas 1, 2 e 3 começam, respectivamente,
        // em combate, com o botão liberado e com o PvP desligado.
        sealed class Games : IDesktop, IDisposable
        {
            readonly Bitmap hud = Resource("hud.png"), panel = Resource("panel.png"),
                combat = Resource("combat.png");
            readonly bool[] open = new bool[4], off = { false, false, false, true };
            public readonly int[] Clicks = new int[4], ClickTime = new int[4];
            public readonly CancellationTokenSource Stop = new CancellationTokenSource();
            public int Time, Release = 8000, SecondRelease, CancelAfter, UnsafeClicks, Sessions;
            public int BlankFrames, BlanksSeen, Openings, Closings;
            public bool Renew, Renewed, Preview, BlankPreview, ReplaceName, RenewAtClick;
            int focus;
            bool firstButtonReady;

            static Bitmap Resource(string name)
            {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                using (var img = new Bitmap(stream)) return new Bitmap(img);
            }

            public List<Client> Clients()
            {
                var list = new List<Client>();
                for (int i = 1; i <= 3; i++) list.Add(new Client { Pid = i, Hwnd = (IntPtr)i });
                return list;
            }
            public void Begin() { Sessions++; }
            public void End() { Sessions--; }
            public bool Focus(Client w) { focus = w.Pid; return true; }
            public bool MinimizeMap(Client w, Func<Bitmap,bool> stillExpanded)
            {
                throw new InvalidOperationException("Atalho de mapa inesperado durante o combate.");
            }
            public void Wait(int milliseconds)
            {
                Time += milliseconds;
                if (CancelAfter > 0 && Time >= CancelAfter) Stop.Cancel();
                if (Time > 60000) throw new TimeoutException("O teste esperou mais de 60 s virtuais.");
                Stop.Token.ThrowIfCancellationRequested();
            }

            public Bitmap Grab(Client w, bool background)
            {
                int i = w.Pid;
                if (!background && focus != i) return null;
                bool locked = (i == 1 && Time < Release) || (i == 2 && Time < SecondRelease);
                bool blank=false;
                if (i == 1 && open[i] && !locked) {
                    // O fundo já mostra o botão, mas ao voltar ao primeiro plano
                    // o cliente redesenha o texto alguns quadros depois.
                    if (!Renewed && ((Renew && Preview && BlanksSeen>=Math.Min(2,BlankFrames)) ||
                        (RenewAtClick && firstButtonReady && !background))) {
                        Renewed = true;
                        Release = Time + 1500;
                        locked = true;
                    } else if (background) { Preview=true; blank=BlankPreview; }
                    else if (BlanksSeen<BlankFrames) {
                        blank=true;
                        BlanksSeen++;
                    }
                }
                bool swapped=i==1 && !background && firstButtonReady && ReplaceName;
                if (i==1 && !background) firstButtonReady=open[i] && !locked && !blank;
                var frame = new Bitmap(800, 600);
                using (var g = Graphics.FromImage(frame)) {
                    g.Clear(Color.FromArgb(15, 19, 30));
                    g.DrawImageUnscaled(hud, 584, 301);
                    if (open[i]) {
                        // As duas capturas têm recortes diferentes. Alinhar o canto
                        // superior esquerdo dos painéis em (127, 72) nas duas imagens.
                        if (locked) g.DrawImageUnscaled(combat, 105, 57);
                        else g.DrawImageUnscaled(panel, 115, 58);
                        if (blank) g.FillRectangle(Brushes.Black,144,459,325,28);
                        if (swapped) {
                            g.FillRectangle(Brushes.Black,248,152,180,23);
                            using(var f=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
                                g.DrawString("OutroNome",f,Brushes.White,251,153);
                        }
                    }
                }
                if (off[i]) {
                    for (int x = 662; x < 698; x++)
                    for (int y = 325; y < 362; y++) {
                        Color c = frame.GetPixel(x, y);
                        if (c.R > c.B + 25) frame.SetPixel(x, y, Color.FromArgb(c.B, c.R*4/5, c.R));
                    }
                }
                return frame;
            }

            public bool Click(Client w, Bitmap image, Rectangle button,Action sent=null)
            {
                int i = w.Pid;
                Point p = Reading.Center(button);
                if (focus == i && !off[i] && !Stop.IsCancellationRequested) {
                    if (!open[i] && new Rectangle(663, 327, 34, 34).Contains(p)) {
                        if (i==1) Openings++;
                        open[i] = true;
                        return true;
                    }
                    if (open[i] && new Rectangle(450, 89, 30, 30).Contains(p)) {
                        if (i==1) Closings++;
                        open[i] = false;
                        return true;
                    }
                    if (open[i] && new Rectangle(130, 450, 330, 42).Contains(p) &&
                        (i != 1 || (Time >= Release && firstButtonReady)) && (i != 2 || Time >= SecondRelease) &&
                        !Vision.FindDisable(image, Vision.FindPanel(image)).IsEmpty) {
                        Clicks[i]++;
                        ClickTime[i] = Time;
                        if(sent!=null) sent();
                        open[i] = false;
                        off[i] = true;
                        return true;
                    }
                }
                // Falhas no desktop podem ser capturadas pela aplicação. Registrar
                // o clique indevido para que a asserção não seja engolida pelo Guard.
                UnsafeClicks++;
                return false;
            }
            public void Dispose()
            {
                hud.Dispose();
                panel.Dispose();
                combat.Dispose();
                Stop.Dispose();
            }
        }

        static Guard Make(Games games, ScreenText engine)
        {
            return new Guard(games, engine, Console.WriteLine, s => {}, games.Stop.Token);
        }

        static void CheckRelease(ScreenText engine, bool automatic)
        {
            using (var games = new Games { Renew = automatic }) {
                var guard = Make(games, engine);
                var clients = games.Clients();
                var results = automatic ? guard.Dispatch(clients, null) : guard.Manual(false);
                Check(games.UnsafeClicks == 0, "não clicar na contagem ou fora de foco");
                Check(games.Clicks[2] == 1 && games.ClickTime[2] < 8000 &&
                    results[clients[1].Key] == Result.Done, "janela livre atendida antes do fim da contagem");
                Check(games.Clicks[3] == 0 && results[clients[2].Key] == Result.Inactive,
                    "janela já inativa preservada");
                if (automatic) Check(games.Renewed, "revalidar o botão quando o combate recomeça");
                Check(games.Clicks[1] == 1 && games.ClickTime[1] >= games.Release &&
                    results[clients[0].Key] == Result.Done, "clicar uma vez somente após liberação");
                Check(games.ClickTime[1] - games.Release < 1000, "reagir em menos de um segundo virtual");
                Check(games.Sessions == 0, "restaurar o desktop ao terminar");
            }
        }

        static void CheckTransition(ScreenText engine, bool renew)
        {
            using (var games=new Games { BlankFrames=5, Renew=renew, BlankPreview=!renew }) {
                var clients=games.Clients();
                var history=new Board();
                var log=new List<string>();
                var guard=new Guard(games,engine,log.Add,s=>{},games.Stop.Token,history,
                    ()=>TimeSpan.FromMilliseconds(games.Time),()=>"sim");
                var results=guard.Dispatch(clients,null);
                Check(games.Preview && games.BlanksSeen==5, "simular o redesenho depois da captura em segundo plano");
                Check(games.Renewed==renew, "respeitar nova contagem no meio do redesenho");
                Check(games.Openings==1 && games.Closings==0, "aguardar o texto sem fechar e reabrir o painel");
                Check(games.UnsafeClicks==0 && games.Clicks[1]==1 && results[clients[0].Key]==Result.Done,
                    "clicar uma vez só após a volta do botão em primeiro plano");
                int delay=games.ClickTime[1]-games.Release;
                Check(delay>=0 && delay<=300, "reagir aos cinco quadros em até 300 ms do relógio virtual");
                string timing=history.Events().Find(e=>e.Pid==1).Timing;
                Console.WriteLine(timing);
                Check(timing.Contains("Fim da contagem observado ") && timing.Contains("Botão disponível ") &&
                    timing.Contains("Do fim ao clique "+(renew?120:200)+" ms") && timing.Contains("Vigia minimizado = sim"),
                    "medir da última transição observada até o clique, sem somar o tempo da confirmação");
                Check(log.Exists(line=>line.Contains(timing)), "atividade e histórico usam a mesma medição");
                Check(history.Events().Find(e=>e.Pid==2).Timing.Contains("Sem contagem observada") &&
                    !history.Events().Exists(e=>e.Pid==3), "medições independentes, sem contar ícones ou janelas inativas");
                Console.WriteLine("Fim do combate • 5 quadros sem texto • nova contagem {0} • {1} ms virtuais",renew,delay);
            }
        }

        [MTAThread] static int Main()
        {
            try {
                var engine = new ScreenText();
                CheckRelease(engine, false);
                CheckRelease(engine, true);
                CheckTransition(engine, false);
                CheckTransition(engine, true);
                using(var games=new Games { BlankFrames=12 }) {
                    Make(games,engine).Manual(false);
                    Check(games.BlanksSeen==12 && games.Openings==1 && games.Closings==0 &&
                        games.Clicks[1]==1 && games.UnsafeClicks==0,
                        "reaproveitar o painel na segunda tentativa após transição prolongada");
                }
                using(var games=new Games { RenewAtClick=true }) {
                    Make(games,engine).Manual(false);
                    Check(games.Renewed && games.UnsafeClicks==0 && games.Clicks[1]==1 &&
                        games.ClickTime[1]>=games.Release,"combate recomeçou na última conferência antes do clique");
                }
                using(var games=new Games { ReplaceName=true }) {
                    var clients=games.Clients();
                    var result=Make(games,engine).Dispatch(clients,null);
                    Check(games.Preview && games.Clicks[1]==0 && games.UnsafeClicks==0 &&
                        result[clients[0].Key]==Result.Blocked,"personagem trocado no último quadro não recebe clique");
                }
                using(var games=new Games { BlankFrames=5, CancelAfter=8080 }) {
                    bool canceled=false;
                    try { Make(games,engine).Manual(false); }
                    catch(OperationCanceledException) { canceled=true; }
                    Check(canceled && games.BlanksSeen>0 && games.Clicks[1]==0 && games.Sessions==0,
                        "F8 durante o redesenho cancela o pedido");
                }
                using(var games=new Games { CancelAfter=8110 }) {
                    var board=new Board();
                    var log=new List<string>();
                    var guard=new Guard(games,engine,log.Add,s=>{},games.Stop.Token,board);
                    bool canceled=false;
                    try { guard.Manual(false); } catch(OperationCanceledException) { canceled=true; }
                    var records=board.Events().FindAll(e=>e.Pid==1);
                    Check(canceled && games.Clicks[1]==1 && records.Count==1 && records[0].Outcome=="Interrompido" &&
                        records[0].Timing.Contains("Do fim ao clique") && log.Exists(s=>s.Contains(records[0].Timing)),
                        "F8 após o clique mantém uma única medição no histórico e na atividade");
                }
                using (var games = new Games { Release=16800, SecondRelease=3400 }) {
                    Make(games, engine).Manual(false);
                    Check(games.Clicks[2]==1 && games.ClickTime[2]>=games.SecondRelease &&
                        games.ClickTime[2]-games.SecondRelease<1000, "contagens independentes na mesma rodada");
                    Check(games.Clicks[1]==1 && games.ClickTime[1]>=games.Release &&
                        games.ClickTime[1]-games.Release<1000, "continuar esperando além dos dez segundos");
                    Check(games.UnsafeClicks==0 && games.Clicks[3]==0, "nenhum clique em botão bloqueado");
                }
                using (var games = new Games { CancelAfter = 2000 }) {
                    bool interrupted = false;
                    try { Make(games, engine).Manual(false); }
                    catch (OperationCanceledException) { interrupted = true; }
                    Check(interrupted && games.Clicks[1] == 0 && games.UnsafeClicks == 0,
                        "F8 durante a espera cancela a ação ainda não enviada");
                    Check(games.Sessions == 0, "restaurar o desktop após F8");
                }
                Console.WriteLine("Combat: {0} testes OK.", passed);
                return 0;
            } catch (Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
