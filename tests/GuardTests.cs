using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Text;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.IO;
using System.Globalization;
namespace Vigia
{
    internal class GuardTests
    {
        static int passed;
        static string digitFont;
        static void Check(bool ok,string name)
        {
            if (!ok) throw new InvalidOperationException("FALHA: "+name);
            passed++;
        }
        static Sample Info(string name,int? count,params string[] feed)
        {
            return new Sample {Name=name,Count=count,Feed=new HashSet<string>(feed)};
        }
        static void TestEvidence()
        {
            const string n="ArrobaTodos";
            var a=Info(n,21);
            string notice=Reading.Notice("  [01:05] [PvP] Rival derrotou ArrobaTodos!  ");
            Check(notice=="RIVAL>ARROBATODOS","aviso com hora");
            Check(Reading.Notice("[G]Fulano: Rival derrotou ArrobaTodos")==null,"mensagem de chat");
            Check(Evidence.Reason(a,Info(n,21),true)==null,"PvE");
            Check(Evidence.Reason(a,Info(n,22),true)!=null,"PvP");
            Check(Evidence.Reason(a,Info(n,25),true)==null,"número inconsistente");
            Check(Evidence.Reason(a,Info(n,22),false)==null,"sem log ou aviso");
            Check(Evidence.Reason(a,Info(n,22,notice),false)!=null,"duas evidências visuais");
            Check(Evidence.Reason(a,Info(n,21,notice),true)==null,"aviso com contador inalterado");
            Check(Evidence.Reason(a,Info("Outro",22,notice),true)==null,"troca de personagem");
            Check(Evidence.Reason(a,Info(n,null,notice),true)!=null,"aviso e log");
            Check(Evidence.Reason(a,Info(n,null,"ARROBATODOS>RIVAL"),true)==null,"vítima invertida");
            Check(Evidence.Reason(a,Info(n,null,"RIVAL>ARROBATODOS2"),true)==null,"prefixo de nick");
            Check(Evidence.Reason(Info(n,21,notice),Info(n,null,notice),true)==null,"aviso antigo");
            Check(Evidence.Reason(null,Info(n,22,notice),true)==null,"sem leitura de referência");
            var q=new TextLine { Text="Deseja ativar Modo PvP ?",Bounds=new Rectangle(310,260,180,18)};
            var y=new TextLine { Text="Sim",Bounds=new Rectangle(330,310,24,16)};
            var no=new TextLine { Text="Não",Bounds=new Rectangle(435,310,24,16)};
            var lines=new List<TextLine>{q,new TextLine { Text="Sim Não",Words=new List<TextLine>{y,no} }};
            Check(Reading.Confirmation(lines,new Size(800,600)).IsEmpty,"não ativar ao pedir desativação");
            Check(Reading.Confirmation(lines,new Size(800,600),true)==y.Bounds,"sim para ativar");
            q.Text="Deseja desativar Modo PvP ?";
            Check(Reading.Confirmation(lines,new Size(800,600))==y.Bounds,"sim");
            Check(Reading.Confirmation(lines,new Size(800,600),true).IsEmpty,"não desativar ao pedir ativação");
            q.Text="Deseja confirmar a troca?";
            Check(Reading.Confirmation(lines,new Size(800,600)).IsEmpty,"outra modal");
        }

        internal sealed class Fake : IDesktop
        {
            internal sealed class Window
            {
                public bool Board, Modal, Off, Expanded, HideHud, Stuck, CollapseBeforeCheck;
                public int Clicks, Hits, Yes, MapChecks, MapKeys, ClosingFrames;
                public int Openings, HiddenEnableFrames, HiddenDisableFrames;
                public bool RejectClick, Combat, Denied, DelayServer;
                public string NameWhenReady;
                public Action<Bitmap> OnModeClick;
            }
            internal readonly Window[] win={null,new Window(),new Window(),new Window {Off=true},new Window()};
            public bool died, WrongQuestion, ReplaceButton, HideFirstName, ShowNotice;
            public string Root;
            public Action OnTick, OnShortTick;
            public int Sessions, Restored;
            public int ClientCount=4, Victim=1;
            public List<Client> Clients() { return Enumerable.Range(1,ClientCount).Select(i=>new Client{Pid=i,Hwnd=(IntPtr)i,Root=Root,Started=1000+i}).ToList(); }
            public bool MissFirst;
            public int[] FocusCount=new int[5];
            public bool Focus(Client w) {
                FocusCount[w.Pid]++;
                return !win[w.Pid].Denied && w.Pid!=4 && !(MissFirst && w.Pid==1 && FocusCount[1]==1);
            }
            public int Requests(int i) { return win[i].Hits; }
            public int Confirmed(int i) { return win[i].Yes; }
            public bool Active(int i) { return !win[i].Off; }
            public void Begin() { Sessions++; }
            public void End() { Sessions--; Restored++; }
            public void Wait(int ms) {
                if(ms==275 && OnTick!=null) OnTick();
                if(ms==100 && OnShortTick!=null) OnShortTick();
            }
            static Bitmap Get(string name)
            {
                using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                using(var b=new Bitmap(s)) return new Bitmap(b);
            }
            internal static void DrawMap(Graphics g,int width,int height)
            {
                int x=width-315,y=height-364;
                g.FillRectangle(Brushes.DarkSlateGray,x-29,y-24,336,48);
                g.DrawLine(Pens.LightSteelBlue,x-25,y+24,x+303,y+24);
                g.FillEllipse(Brushes.Black,x-16,y-16,32,32);
                g.DrawEllipse(Pens.LightSteelBlue,x-16,y-16,32,32);
                g.FillEllipse(Brushes.White,x-5,y-7,10,10);
                g.FillPolygon(Brushes.White,new[]{new Point(x-5,y-2),new Point(x+5,y-2),new Point(x,y+7)});
                g.FillEllipse(Brushes.Black,x-2,y-4,4,4);
                g.FillRectangle(Brushes.Black,x+273,y-11,22,22);
                var smoothing=g.SmoothingMode;
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.DrawLine(Pens.LightSteelBlue,x+281,y-3,x+286,y+2);
                g.DrawLine(Pens.LightSteelBlue,x+281,y+2,x+286,y-3);
                g.SmoothingMode=smoothing;
                using(var title=new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Pixel))
                    g.DrawString("M A P A  D E  M I D G A R D",title,Brushes.White,x+42,y-15);
            }
            public bool MinimizeMap(Client w,Func<Bitmap,bool> stillExpanded)
            {
                var v=win[w.Pid];
                v.MapChecks++;
                if(v.CollapseBeforeCheck) v.Expanded=false;
                using(var fresh=Grab(w,false))
                    if(!stillExpanded(fresh)) return false;
                v.MapKeys++;
                if(!v.Stuck) v.Expanded=!v.Expanded;
                return true;
            }
            public Bitmap Grab(Client w,bool background)
            {
                var b=new Bitmap(800,600);
                Window v=win[w.Pid];
                using(var g=Graphics.FromImage(b))
                using(var hud=Get("hud.png"))
                using(var panel=Get("panel.png"))
                using(var font=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
                {
                    g.Clear(Color.FromArgb(15,19,30));
                    g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                    if(v.Off) {
                        for(int x=78;x<114;x++) for(int y=24;y<61;y++) {
                            Color c=hud.GetPixel(x,y);
                            if(c.R>c.B+25) hud.SetPixel(x,y,Color.FromArgb(c.B,c.R*4/5,c.R));
                        }
                    }
                    if(!v.Expanded && !v.HideHud) {
                        if(v.ClosingFrames>0) v.ClosingFrames--;
                        else g.DrawImageUnscaled(hud,584,301);
                    }
                    if(v.Board) {
                        g.DrawImageUnscaled(panel,115,58);
                        if(v.Combat) {
                            using(var combat=Get("combat.png")) g.DrawImageUnscaled(combat,105,57);
                        }
                        if(!v.Off && v.HiddenDisableFrames>0) {
                            g.FillRectangle(Brushes.Black,144,459,325,28);
                            v.HiddenDisableFrames--;
                        }
                        bool hideEnable=v.Off && v.HiddenEnableFrames>0;
                        if(ReplaceButton && !v.Off) {
                            using(var fmt=new StringFormat {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
                            using(var changedFont=new Font("Segoe UI",13,FontStyle.Bold,GraphicsUnit.Pixel)) {
                                g.FillRectangle(Brushes.Black,146,456,322,33);
                                g.DrawString("Desativar Modo PvP",changedFont,Brushes.White,new PointF(307,472),fmt);
                            }
                        }
                        if(v.Off) {
                            g.FillRectangle(Brushes.Black,251,214,126,27);
                            g.DrawString("Modo PvP inativo",font,Brushes.AliceBlue,254,216);
                            g.FillRectangle(Brushes.Black,136,406,336,40);
                            g.FillRectangle(Brushes.Black,144,459,325,28);
                            if(hideEnable) v.HiddenEnableFrames--;
                            else {
                                using(var fmt=new StringFormat {Alignment=StringAlignment.Center, LineAlignment=StringAlignment.Center})
                                using(var buttonFont=new Font("Segoe UI",12,FontStyle.Bold,GraphicsUnit.Pixel))
                                    g.DrawString("Ativar Modo PvP",buttonFont,Brushes.White,
                                        new RectangleF(139,452,336,40),fmt);
                            }
                        }
                        if(w.Pid!=1) {
                            g.FillRectangle(Brushes.Black,248,152,180,23);
                            string name=w.Pid==2?"Segundo":"Terceiro";
                            if(!hideEnable && v.NameWhenReady!=null) name=v.NameWhenReady;
                            g.DrawString(name,font,Brushes.White,251,153);
                        }
                        if(HideFirstName && w.Pid==1) g.FillRectangle(Brushes.Black,248,152,180,23);
                        if(died && (w.Pid==Victim || (Victim==0 && w.Pid<=2))) {
                            using(var fonts=new PrivateFontCollection())
                            using(var fmt=StringFormat.GenericTypographic) {
                                fonts.AddFontFile(digitFont);
                                using(var family=fonts.Families[0])
                                using(var f=new Font(family,15,family.IsStyleAvailable(FontStyle.Bold)?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel)) {
                                    g.FillRectangle(Brushes.Black,366,281,60,21);
                                    g.TextRenderingHint=TextRenderingHint.AntiAlias;
                                    g.DrawString("22",f,Brushes.AliceBlue,368,281,fmt);
                                }
                            }
                        }
                    }
                    if(v.Expanded) DrawMap(g,b.Width,b.Height);
                    if(ShowNotice && !v.Board && w.Pid==1)
                        g.DrawString("Fulano derrotou ArrobaTodos",font,Brushes.White,190,80);
                    if(v.Modal) {
                        g.FillRectangle(Brushes.Black,210,218,380,164);
                        string verb=v.Off!=WrongQuestion?"ativar":"desativar";
                        g.DrawString("Deseja "+verb+" Modo PvP ?",font,Brushes.White,290,251);
                        g.DrawString("Sim",font,Brushes.White,312,312);
                        g.DrawString("Não",font,Brushes.White,450,312);
                    }
                }
                return b;
            }
            public bool Click(Client w,Bitmap image,Rectangle box,Action sent=null)
            {
                Point p=Reading.Center(box);
                var v=win[w.Pid];
                v.Clicks++;
                if (v.Modal && new Rectangle(308,300,57,40).Contains(p)) {
                    v.Modal=false; v.Board=false; v.Yes++; v.Off=!v.Off;
                } else if(v.Board && new Rectangle(450,89,30,30).Contains(p)) v.Board=false;
                else if(!v.Board && new Rectangle(663,327,34,34).Contains(p)) {
                    v.Openings++;
                    v.Board=true;
                }
                else if(v.Board && new Rectangle(130,450,330,42).Contains(p)) {
                    v.Hits++;
                    if(v.RejectClick) return false;
                    if(sent!=null) sent();
                    if(v.DelayServer) return true;
                    if(v.OnModeClick!=null) v.OnModeClick(image);
                    if(w.Pid==2 || WrongQuestion) v.Modal=true;
                    else { v.Board=false; v.Off=!v.Off; }
                } else throw new Exception("Clique inesperado em "+p);
                return true;
            }
        }

        static void TestMap(ScreenText ocr)
        {
            var input=typeof(Desktop).GetNestedType("KeyInput",BindingFlags.NonPublic);
            Check(System.Runtime.InteropServices.Marshal.SizeOf(input)==40 &&
                System.Runtime.InteropServices.Marshal.OffsetOf(input,"Key").ToInt32()==8,
                "formato de INPUT para teclado no Windows x64");
            Check(!Vision.IsMapExpanded(null),"sem captura não há mapa");
            using(var map=new Bitmap(800,600)) {
                using(var g=Graphics.FromImage(map)) Fake.DrawMap(g,800,600);
                Check(Vision.IsMapExpanded(map),"cabeçalho do mapa de Midgard");
                foreach(var missing in new [] {
                    new Rectangle(468,219,34,34), new Rectangle(755,222,28,28),
                    new Rectangle(522,220,146,14), new Rectangle(455,257,340,7)
                })
                using(var partial=new Bitmap(map)) {
                    using(var g=Graphics.FromImage(partial)) g.FillRectangle(Brushes.Black,missing);
                    Check(!Vision.IsMapExpanded(partial),"mapa incompleto "+missing);
                }
            }

            var fake=new Fake {Root=Path.GetTempPath(),ClientCount=1};
            var board=new Board();
            var first=fake.win[1];
            first.Off=true;
            first.Expanded=true;
            first.ClosingFrames=2;
            using(var stop=new CancellationTokenSource()) {
                var guard=new Guard(fake,ocr,s=>{},s=>{},stop.Token,board);
                guard.Diagnose(false);
                guard.Diagnose(true);
                Check(first.MapChecks==0 && first.Expanded,"diagnóstico não envia M");
                guard.Identify();
                Check(first.MapKeys==1 && !first.Expanded && board.Players().Single().Name=="ArrobaTodos" &&
                    first.Hits==0,"identificar após aguardar o retorno das espadas sem alterar o PvP");
                first.Expanded=true;
                int focus=fake.FocusCount[1], clicks=first.Clicks, ticks=0;
                bool read=false;
                bool? activate=null;
                fake.OnTick=delegate {
                    if(++ticks==1) {
                        Check(first.Expanded && first.MapChecks==1 && first.MapKeys==1 &&
                            fake.FocusCount[1]==focus && first.Clicks==clicks,
                            "monitoramento passivo preserva mapa, foco e mouse");
                        read=true;
                    } else if(ticks==2) {
                        Check(!read && !first.Expanded && first.MapKeys==2 && first.Hits==0 &&
                            first.Off && first.Clicks>clicks,"leitura solicitada recolhe o mapa sem alterar PvP");
                        first.Expanded=true;
                        activate=true;
                    } else stop.Cancel();
                };
                guard.Run(()=>activate,delegate { activate=null; },
                    delegate { bool requested=read; read=false; return requested; });
                Check(!activate.HasValue && first.MapKeys==3 && !first.Expanded && first.Hits==1 &&
                    fake.Active(1),"ativação solicitada recolhe o mapa reaberto");
            }

            var games=new Fake();
            var group=new Guard(games,ocr,s=>{},s=>{},CancellationToken.None);
            games.win[1].Expanded=games.win[3].Expanded=games.win[4].Expanded=true;
            var result=group.Manual(false);
            Check(games.win[1].MapKeys==1 && !games.Active(1) && games.win[2].MapChecks==0 &&
                games.Confirmed(2)==1,"desativação em grupo com mapa expandido e minimapa");
            Check(games.win[3].MapKeys==1 && games.Requests(3)==0 &&
                result[games.Clients()[2].Key]==Result.Inactive && games.win[4].MapChecks==0,
                "preservar conta inativa e não enviar tecla sem foco");

            var failed=new Fake {ClientCount=3};
            failed.win[1].Expanded=failed.win[1].Stuck=true;
            failed.win[2].HideHud=true;
            failed.win[3].Expanded=failed.win[3].Board=true;
            var safe=new Guard(failed,ocr,s=>{},s=>{},CancellationToken.None);
            result=safe.Manual(false);
            Check(failed.win[1].MapKeys==1 && failed.Requests(1)==0 && failed.FocusCount[1]==2 &&
                result[failed.Clients()[0].Key]==Result.Blocked,"mapa travado não repete M na segunda tentativa");
            Check(failed.win[2].MapChecks==0 && failed.Requests(2)==0,"ausência das espadas não basta para enviar M");
            Check(failed.win[3].MapChecks==0 && failed.win[3].Expanded,"painel PvP já visível dispensa M");

            var race=new Fake {ClientCount=1};
            race.win[1].Expanded=race.win[1].CollapseBeforeCheck=true;
            new Guard(race,ocr,s=>{},s=>{},CancellationToken.None).Manual(false);
            Check(race.win[1].MapChecks==1 && race.win[1].MapKeys==0 && !race.Active(1),
                "se o mapa fechar antes da tecla, não reabrir e prosseguir com a leitura");

            var visual=new Fake {Root=Path.GetTempPath(),ClientCount=1};
            using(var stop=new CancellationTokenSource()) {
                var guard=new Guard(visual,ocr,s=>{},s=>{},stop.Token);
                guard.Identify();
                visual.win[1].Expanded=true;
                visual.died=visual.ShowNotice=true;
                visual.OnTick=delegate { stop.Cancel(); };
                guard.Run();
                Check(visual.win[1].MapKeys==1 && visual.Requests(1)==1 && !visual.Active(1),
                    "aviso visual com mapa aberto e aumento do contador mesmo sem evento no log");
            }
        }

        static void TestManual(ScreenText ocr)
        {
            var fake=new Fake();
            var guard=new Guard(fake,ocr,Console.WriteLine,s=>{},CancellationToken.None);
            var clients=fake.Clients();
            string a=clients[0].Key,b=clients[1].Key,c=clients[2].Key,d=clients[3].Key;
            var off=guard.Manual(false);
            Check(off.Count==4 && off[a]==Result.Done && off[b]==Result.Done,"desativar em todas");
            Check(!fake.Active(1) && !fake.Active(2) && fake.Confirmed(2)==1,"desativação manual confirmada");
            Check(off[c]==Result.Inactive && fake.Requests(3)==0,"desativação preserva janela já inativa");
            Check(off[d]==Result.Blocked && fake.Requests(4)==0,"desativação sem foco");
            off=guard.Manual(false);
            Check(off[a]==Result.Inactive && off[b]==Result.Inactive && off[c]==Result.Inactive &&
                fake.Requests(1)==1 && fake.Requests(2)==1 && fake.Requests(3)==0,"desativar duas vezes");
            var on=guard.Manual(true);
            Check(on.Count==4 && on[a]==Result.Done && on[b]==Result.Done && on[c]==Result.Done,"ativar em todas");
            Check(fake.Active(1) && fake.Active(2) && fake.Active(3) && fake.Confirmed(2)==2,"ativação manual confirmada");
            Check(on[d]==Result.Blocked && fake.Requests(4)==0,"ativação sem foco");
            on=guard.Manual(true);
            Check(on[a]==Result.Active && on[b]==Result.Active && on[c]==Result.Active &&
                fake.Requests(1)==2 && fake.Requests(2)==2 && fake.Requests(3)==1,"ativar duas vezes");

            var invalid=new Fake { WrongQuestion=true };
            var other=new Guard(invalid,ocr,Console.WriteLine,s=>{},CancellationToken.None);
            on=other.Manual(true);
            Check(on[a]==Result.Active && on[b]==Result.Active && invalid.Requests(1)==0 && invalid.Requests(2)==0,
                "ativação preserva janelas já ativas em grupo misto");
            Check(on[c]==Result.Unconfirmed && invalid.Requests(3)==1 && invalid.Confirmed(3)==0 && !invalid.Active(3),
                "não confirmar diálogo de desativação durante ativação manual");
        }

        static void TestDelayedEnable(ScreenText ocr)
        {
            var late=new Fake {ClientCount=1};
            late.win[1].HiddenDisableFrames=2;
            var done=new Guard(late,ocr,s=>{},s=>{},CancellationToken.None).Manual(false);
            Check(done.Values.Single()==Result.Done && !late.Active(1) && late.Requests(1)==1 &&
                late.win[1].Openings==1,"esperar o botão Desativar aparecer sem reabrir o painel");
            var missed=new Fake {ClientCount=1,MissFirst=true};
            missed.win[1].Off=true;
            done=new Guard(missed,ocr,s=>{},s=>{},CancellationToken.None).Manual(true);
            Check(done.Values.Single()==Result.Done && missed.Active(1) && missed.Requests(1)==1 &&
                missed.FocusCount[1]==2,"recuperar o foco para ativar uma única vez");
            // O jogador aparece antes do texto de ativação. A captura usada para
            // clicar precisa ser a que já contém o botão e o nome esperado.
            foreach(bool opened in new[]{false,true}) {
                var fake=new Fake {ClientCount=3};
                var window=fake.win[2];
                window.Off=true;
                window.Board=opened;
                window.HiddenEnableFrames=2;
                bool fresh=false;
                window.OnModeClick=image=>{
                    var info=new Reading(ocr).Panel(image,Vision.FindPanel(image));
                    fresh=info.Name=="Segundo" && !info.Enable.IsEmpty;
                };
                var board=new Board();
                var target=new PlayerRow {Key=fake.Clients()[1].Key,Name="Segundo"};
                var guard=new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None,board);
                var result=guard.Manual(true,target);
                Check(result.Count==1 && result[target.Key]==Result.Done && fresh && fake.Active(2),
                    "ativar na primeira solicitação após dois quadros incompletos, painel já aberto = "+opened);
                Check(window.Openings==(opened?0:1) && window.Hits==1 && window.Yes==1 &&
                    fake.win[1].Clicks==0 && fake.win[3].Clicks==0 && board.Events().Count==1,
                    "aguardar no mesmo painel e enviar um único pedido para a janela escolhida");
            }
            foreach(bool changed in new[]{false,true}) {
                var fake=new Fake {ClientCount=3};
                var window=fake.win[2];
                window.Off=true;
                window.HiddenEnableFrames=changed?2:Int32.MaxValue;
                if(changed) window.NameWhenReady="Terceiro";
                var target=new PlayerRow {Key=fake.Clients()[1].Key,Name="Segundo"};
                var guard=new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None);
                var result=guard.Manual(true,target);
                Check(result[target.Key]!=Result.Done && !fake.Active(2) && window.Hits==0 && window.Yes==0 &&
                    fake.win[1].Clicks==0 && fake.win[3].Clicks==0,
                    changed?"não ativar se o personagem mudou durante a espera":
                        "o selo inativo sem o botão legível não autoriza a ativação");
            }
            var blocked=new Fake {ClientCount=3};
            blocked.win[3].RejectClick=true;
            var roster=new Board();
            var third=new PlayerRow {Key=blocked.Clients()[2].Key,Name="Terceiro"};
            var watcher=new Guard(blocked,ocr,s=>{},s=>{},CancellationToken.None,roster);
            var denied=watcher.Manual(true,third);
            Check(denied[third.Key]==Result.Missed && blocked.Requests(3)==1 && !blocked.Active(3) &&
                roster.Events().Single().Outcome=="Clique bloqueado ou imagem mudou",
                "clique bloqueado não é falha de OCR nem autoriza repetir o pedido");
        }

        static Board WithNameExclusion()
        {
            return new Board(null,null,new RestartInfo(false,new List<PlayerRow>{
                new PlayerRow {Name="aRRoBatodos"}
            }));
        }

        static void TestSavedExclusion(ScreenText ocr)
        {
            // O primeiro comando chega antes da leitura inicial, sem PID ou janela salvos.
            var fake=new Fake {ClientCount=2};
            var board=WithNameExclusion();
            var guard=new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None,board);
            var windows=fake.Clients();
            var results=guard.Manual(false);
            Check(fake.Active(1) && fake.Requests(1)==0 && fake.Confirmed(1)==0 &&
                !results.ContainsKey(windows[0].Key),"exclusão por nome no primeiro comando coletivo");
            Check(results.Count==1 && results[windows[1].Key]==Result.Done &&
                fake.Requests(2)==1 && fake.Confirmed(2)==1 && !fake.Active(2),
                "comando coletivo altera somente o personagem incluído");
            Check(board.Events().Count==1 && board.Events()[0].Pid==2 &&
                board.Players().Count==1 && board.Players()[0].Pid==2,
                "personagem excluído fica fora da lista e do histórico");

            var scan=new Fake {ClientCount=2,Root=Path.GetTempPath()};
            var roster=WithNameExclusion();
            var monitor=new Guard(scan,ocr,s=>{},s=>{},CancellationToken.None,roster);
            monitor.Identify();
            Check(roster.Players().Count==1 && roster.Players()[0].Pid==2 &&
                !roster.Included(scan.Clients()[0]),"leitura inicial reconhece exclusão sem chave");
            scan.died=true;
            Check(!monitor.Probe(scan.Clients(),true,true) && roster.Events().Count==0 &&
                scan.Active(1) && scan.Requests(1)==0 && scan.Requests(2)==0,
                "morte do personagem excluído não dispara desativação");

            var unreadable=new Fake {ClientCount=1,HideFirstName=true};
            var safe=new Guard(unreadable,ocr,s=>{},s=>{},CancellationToken.None,WithNameExclusion());
            safe.Manual(false);
            Check(unreadable.FocusCount[1]>0 && unreadable.Active(1) &&
                unreadable.Requests(1)==0 && unreadable.Confirmed(1)==0,
                "com exclusões por nome, leitura ilegível impede o clique de PvP");

            var off=new Fake {ClientCount=3};
            var excluded=new Board(null,null,new RestartInfo(false,new List<PlayerRow>{
                new PlayerRow {Name="TERCEIRO"}
            }));
            var enable=new Guard(off,ocr,s=>{},s=>{},CancellationToken.None,excluded);
            var activation=enable.Manual(true);
            Check(activation.Count==2 && !activation.ContainsKey(off.Clients()[2].Key) && !off.Active(3) &&
                off.Requests(3)==0 && excluded.Events().Count==0,"ativação direta ignora nome salvo antes da leitura");
            Check(excluded.Restore(excluded.Removed()[0]),"reincluir pelo nome reconhecido");
            activation=enable.Manual(true);
            Check(activation.Count==3 && off.Active(3) && off.Requests(3)==1,
                "após reincluir, a ativação coletiva volta a incluir o personagem");
        }

        static void TestRestartReading(ScreenText ocr)
        {
            var fake=new Fake {ClientCount=2,Root=Path.GetTempPath()};
            var windows=fake.Clients();
            var board=new Board(null,null,new RestartInfo(true,new List<PlayerRow> {
                new PlayerRow {Name="Outro",Key=windows[0].Key,Pid=1},
                new PlayerRow {Key=windows[1].Key,Pid=2}
            }));
            using(var stop=new CancellationTokenSource()) {
                var monitor=new Guard(fake,ocr,s=>{},s=>{},stop.Token,board);
                int rounds=0;
                bool read=true;
                fake.OnTick=delegate { if(++rounds>=2) stop.Cancel(); };
                monitor.Run(identify:delegate { bool pending=read; read=false; return pending; });
                Check(!read && fake.FocusCount[1]==1 && fake.FocusCount[2]==0,
                    "reiniciar com uma leitura sem focar janela excluída sem nome");
                Check(board.Players().Single().Name=="ArrobaTodos" && board.ExcludedName("Outro") &&
                    fake.Requests(1)==0 && fake.Requests(2)==0,
                    "reconhecer a troca de personagem sem alterar o PvP nem perder exclusões");
            }
        }

        static void TestSelection(ScreenText ocr)
        {
            var fake=new Fake { ClientCount=3 };
            var board=new Board();
            var guard=new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None,board);
            var windows=fake.Clients();
            string[] names={"ArrobaTodos","Segundo","Terceiro"};
            foreach(var w in windows) board.Observe(w,names[w.Pid-1],fake.Active(w.Pid)?Ring.Red:Ring.Blue);
            var selected=board.Players()[1];
            var result=guard.Manual(false,selected);
            Check(result.Count==1 && result[selected.Key]==Result.Done && fake.Confirmed(2)==1 &&
                fake.FocusCount[1]==0 && fake.FocusCount[3]==0,"somente o segundo personagem");
            var altered=board.Players()[1];
            altered.Name="OutraConta";
            Check(guard.Manual(true,altered)[selected.Key]==Result.Blocked && !fake.Active(2) &&
                fake.Requests(2)==1,"não ativar ao trocar de personagem");
            result=guard.Manual(true,selected);
            Check(result.Count==1 && result[selected.Key]==Result.Done && fake.Confirmed(2)==2 &&
                fake.Active(2) && fake.FocusCount[1]==0 && fake.FocusCount[3]==0,
                "ativação individual apenas na conta inativa selecionada");
            var wrong=board.Players()[0];
            wrong.Name="OutraConta";
            Check(guard.Manual(false,wrong)[wrong.Key]==Result.Blocked && fake.Requests(1)==0,"nome divergente");
            Check(guard.Manual(false,new PlayerRow {Key="9/9",Name="Ausente"}).Count==0 &&
                fake.Requests(1)==0,"alvo fechado não vira comando geral");
            var first=board.Players()[0];
            Check(board.Exclude(first),"retirar da lista");
            int focus=fake.FocusCount[1];
            board.Sync(windows);
            board.Observe(windows[0],first.Name,Ring.Red);
            board.Record(windows[0],first.Name,false,false,Result.Done,false);
            Check(board.Players().Count==2 && board.Removed().Count==1,"retirada sobrevive à sincronização");
            Check(guard.Manual(false,first).Count==0,"seleção retirada ignorada");
            guard.Dispatch(windows,null);
            Check(fake.FocusCount[1]==focus && fake.Requests(1)==0,"desligamento automático ignora retirado");
            TimeSpan time=TimeSpan.Zero;
            var timer=new Reactivation(()=>time);
            timer.Configure(true,1);
            Check(!guard.CheckReactivation(timer,null) && timer.CountingDown,"retirado não bloqueia a contagem");
            time=TimeSpan.FromMinutes(1);
            Check(guard.CheckReactivation(timer,null) && fake.Active(2) && fake.Active(3) &&
                fake.FocusCount[1]==focus,"reativar somente incluídos");
            guard.Manual(false);
            Check(fake.Active(1) && fake.FocusCount[1]==focus,"comando geral respeita retirada");
            Check(board.Restore(first) && !board.Restore(first),"reincluir uma vez");
            var retry=new Fake { ClientCount=1,MissFirst=true,ReplaceButton=true };
            var again=new Guard(retry,ocr,s=>{},s=>{},CancellationToken.None);
            Check(again.Manual(false,first)[first.Key]==Result.Done && retry.Requests(1)==1 &&
                retry.FocusCount[1]==2,"recuperar foco e reler botão pelo OCR antes do clique");
            using(var stop=new CancellationTokenSource()) {
                var watch=new Fake {ClientCount=3,Root=Path.GetTempPath()};
                var active=new Guard(watch,ocr,s=>{},s=>{},stop.Token);
                bool? command=false;
                watch.OnTick=delegate { stop.Cancel(); };
                active.Run(()=>command,delegate {command=null;},null,null,()=>selected);
                Check(!command.HasValue && watch.Requests(2)==1 && watch.Requests(1)==0 && watch.Requests(3)==0,
                    "fila do monitor preserva o alvo individual");
            }
        }

        static void TestResume(ScreenText ocr,string root,string file)
        {
            // A leitura e o botão Ligar usam instâncias diferentes do monitor.
            var fake=new Fake { Root=root,ClientCount=2 };
            var board=new Board();
            new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None,board).Identify();
            int clicks=fake.win[1].Clicks+fake.win[2].Clicks;
            fake.win[1].Expanded=true;
            using(var stop=new CancellationTokenSource()) {
                int tick=0;
                fake.OnTick=delegate {
                    if(++tick==1) {
                        Check(fake.FocusCount[1]==1 && fake.FocusCount[2]==1 &&
                            fake.win[1].Expanded && fake.win[1].MapKeys==0 &&
                            fake.win[1].Clicks+fake.win[2].Clicks==clicks,
                            "ligar após a leitura não repete cliques, foco ou atalho");
                        fake.died=true;
                        File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                            +"[Game][INFO] [sempre:passive_chamada] effect=39 vida=0 tick=800\r\n");
                    } else stop.Cancel();
                };
                new Guard(fake,ocr,s=>{},s=>{},stop.Token,board).Run();
                Check(fake.win[1].MapKeys==1 && !fake.Active(1) && !fake.Active(2) &&
                    fake.Requests(1)==1 && fake.Confirmed(2)==1,
                    "primeira morte com leitura reaproveitada desativa o grupo");
            }
            fake=new Fake {Root=root,ClientCount=2};
            board=new Board();
            new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None,board).Identify();
            fake.win[2].Off=true;
            fake.ClientCount=3;
            using(var stop=new CancellationTokenSource()) {
                fake.OnTick=delegate { stop.Cancel(); };
                new Guard(fake,ocr,s=>{},s=>{},stop.Token,board).Run();
                Check(fake.FocusCount[1]==1 && fake.FocusCount[2]==2 && fake.FocusCount[3]==1 &&
                    board.Players().Count==3 && board.Players()[1].Mode==Ring.Blue,
                    "reler apenas a conta com estado alterado e a janela nova");
            }
            fake=new Fake {Root=root,ClientCount=1};
            board=new Board();
            new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None,board).Identify();
            fake.died=true;
            File.AppendAllText(file,DateTime.Now.AddSeconds(-20).ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                +"[Game][INFO] [sempre:passive_chamada] effect=39 vida=0 tick=801\r\n");
            using(var stop=new CancellationTokenSource()) {
                int tick=0;
                fake.OnTick=delegate {
                    if(++tick==1) {
                        Check(fake.FocusCount[1]==2,"morte durante a pausa exige nova referência");
                        File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                            +"[Game][INFO] [sempre:passive_chamada] effect=39 vida=0 tick=802\r\n");
                    } else stop.Cancel();
                };
                new Guard(fake,ocr,s=>{},s=>{},stop.Token,board).Run();
                Check(fake.Active(1) && fake.Requests(1)==0,
                    "evento anterior à proteção não transforma morte PvE em PvP");
            }
        }

        static void TestIndividual(ScreenText ocr,string root,string file)
        {
            // O log é compartilhado e não identifica o cliente. Só o segundo painel mudou.
            var fake=new Fake {Root=root,ClientCount=2,Victim=2};
            var board=new Board();
            var time=TimeSpan.Zero;
            var timer=new Reactivation(()=>time);
            timer.Configure(false,30,true);
            using(var stop=new CancellationTokenSource()) {
                int tick=0;
                fake.OnTick=delegate {
                    if(++tick==1) {
                        fake.died=true;
                        File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                            +"[Game][INFO] [sempre:passive_chamada] effect=39 vida=0 tick=810\r\n");
                    } else stop.Cancel();
                };
                new Guard(fake,ocr,s=>{},s=>{},stop.Token,board).Run(timer:timer);
                Check(fake.Active(1) && fake.Requests(1)==0 && !fake.Active(2) && fake.Confirmed(2)==1 &&
                    fake.Requests(2)==1 && !timer.CountingDown,"morte na segunda janela com reativação desligada");
                var events=board.Events();
                Check(events.Count==1 && events[0].Pid==2 && events[0].Origin=="Automática" && !events[0].Enable,
                    "registrar a desativação somente para a vítima do log compartilhado");
            }

            // Duas mortes entre leituras do mesmo log e uma terceira conta sem alteração.
            fake=new Fake {Root=root,ClientCount=3,Victim=0};
            fake.win[3].Off=false;
            board=new Board();
            using(var stop=new CancellationTokenSource()) {
                int tick=0;
                fake.OnTick=delegate {
                    if(++tick==1) {
                        fake.died=true;
                        foreach(int id in new[]{812,813})
                            File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                                +"[Game][INFO] [sempre:passive_chamada] effect=39 vida=0 tick="+id+"\r\n");
                    } else stop.Cancel();
                };
                new Guard(fake,ocr,s=>{},s=>{},stop.Token,board).Run(timer:timer);
                Check(!fake.Active(1) && !fake.Active(2) && fake.Active(3) && fake.Requests(3)==0 &&
                    board.Events().Count==2,"duas mortes no mesmo lote não atingem a terceira conta");
            }

            // O terceiro já está inativo. O primeiro morre dez minutos depois.
            // O segundo permanece ativo durante ambos os prazos.
            fake=new Fake {Root=root,ClientCount=3};
            board=new Board();
            timer.Configure(true,Preferences.DefaultMinutes,true);
            using(var stop=new CancellationTokenSource()) {
                int tick=0;
                fake.OnTick=delegate {
                    switch(++tick) {
                        case 2:
                            Check(timer.CountingDown && !fake.Active(3),"contar mesmo com outras contas ativas");
                            time=TimeSpan.FromMinutes(10);
                            fake.died=true;
                            File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                                +"[Game][INFO] [sempre:passive_chamada] effect=39 vida=0 tick=811\r\n");
                            break;
                        case 3:
                            Check(!fake.Active(1) && fake.Active(2) && !fake.Active(3) && fake.Requests(1)==1,
                                "nova morte desativa só a vítima sem alterar a conta em espera");
                            break;
                        case 4: time=TimeSpan.FromSeconds(899); break;
                        case 5:
                            Check(!fake.Active(1) && !fake.Active(3),"nenhum prazo antecipado");
                            time=TimeSpan.FromMinutes(15);
                            break;
                        case 6:
                            Check(fake.Active(3) && !fake.Active(1),"morte alheia preserva o prazo anterior");
                            time=TimeSpan.FromSeconds(1499);
                            break;
                        case 7:
                            Check(!fake.Active(1),"vítima aguarda seu próprio último segundo");
                            time=TimeSpan.FromMinutes(25);
                            break;
                        case 9: stop.Cancel(); break;
                    }
                };
                new Guard(fake,ocr,s=>{},s=>{},stop.Token,board).Run(timer:timer);
                Check(fake.Active(1) && fake.Active(2) && fake.Active(3) && fake.Requests(1)==2 &&
                    fake.Requests(2)==0 && fake.Requests(3)==1,"reativar uma vez por personagem no próprio prazo");
                Check(board.Events().Where(e=>e.Enable && e.Origin=="Temporizador").Select(e=>e.Pid)
                    .SequenceEqual(new[]{1,3}),"histórico individual em ordem decrescente de reativação");
            }

            foreach(bool closed in new[]{true,false}) {
                fake=new Fake {Root=root,ClientCount=3};
                board=new Board();
                var clients=fake.Clients();
                board.Observe(clients[0],"ArrobaTodos",Ring.Red);
                board.Observe(clients[1],"Segundo",Ring.Red);
                board.Observe(clients[2],closed?"Terceiro":"ContaAnterior",Ring.Blue);
                var guard=new Guard(fake,ocr,s=>{},s=>{},CancellationToken.None,board);
                timer.Configure(true,1,true);
                Check(!guard.CheckReactivation(timer,null) && timer.CountingDown,"prazo antes de perder a identidade");
                time+=TimeSpan.FromMinutes(1);
                if(closed) fake.ClientCount=2;
                guard.CheckReactivation(timer,null);
                Check(fake.FocusCount[1]==0 && fake.FocusCount[2]==0 && fake.Requests(3)==0 && !fake.Active(3),
                    closed?"prazo de janela fechada não vira comando geral":"conferir o nome antes de reativar");
            }
        }

        static void TestRecovery(ScreenText ocr,string root,string file)
        {
            using(var stop=new CancellationTokenSource()) {
                var fake=new Fake {Root=root,ClientCount=2};
                var board=new Board();
                var now=TimeSpan.Zero;
                int notices=0,shortTicks=0,restored=0,deaths=0;
                bool recoveredBeforeScan=false;
                Action<int> signal=tick=>File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",
                    CultureInfo.InvariantCulture)+"[Game][INFO] [sempre:passive_chamada] vida=0 tick="+tick+"\r\n");
                var guard=new Guard(fake,ocr,msg=>{
                    if(msg.StartsWith("Vida zero") && ++notices==2) recoveredBeforeScan=!fake.Active(2);
                    if(msg.StartsWith("Morte PvP confirmada")) deaths++;
                },s=>{},stop.Token,board,()=>now);
                fake.OnTick=delegate {
                    if(fake.win[1].Denied) {
                        fake.win[1].Denied=false;
                        now+=TimeSpan.FromSeconds(2);
                        return;
                    }
                    if(fake.died) { stop.Cancel(); return; }
                    restored=fake.Restored;
                    fake.died=true;
                    fake.win[1].Combat=true;
                    fake.win[2].Denied=true;
                    signal(991);
                };
                fake.OnShortTick=delegate {
                    if(++shortTicks==1) {
                        Check(fake.Sessions==0 && fake.Restored==restored+1,
                            "manter a sessão de foco entre o painel da morte e o comando");
                        Check(fake.Requests(1)==0 && fake.Requests(2)==0 && fake.win[1].Board,
                            "combate e recusa de foco não permitem clique");
                        fake.win[2].Denied=false;
                        fake.Victim=0;
                        now=TimeSpan.FromSeconds(2);
                        signal(992);
                    } else if(shortTicks==2) {
                        fake.win[1].Combat=false;
                        fake.win[1].Denied=true;
                    }
                    else if(shortTicks>20) throw new Exception("Combate não terminou.");
                };
                guard.Run();
                Check(notices==2 && recoveredBeforeScan,"atender a janela recuperada antes de outra varredura sem perder o log");
                Check(deaths==2,"a recuperação de foco não consome uma nova morte da segunda janela");
                Check(fake.Requests(1)==1 && fake.Requests(2)==1 && fake.Sessions==0 &&
                    !fake.Active(1) && !fake.Active(2),"desativar ambos uma única vez após a recuperação");
                Check(board.Events().First(e=>e.Pid==1).Timing.Contains("Do fim ao clique 2000 ms") &&
                    board.Events().Any(e=>e.Pid==1 && e.Outcome=="Sem foco na janela" &&
                        e.Timing.Contains("Sem clique")), "incluir a espera pelo foco na medição após o combate");
            }
            using(var stop=new CancellationTokenSource()) {
                var fake=new Fake {Root=root,ClientCount=1};
                var board=new Board();
                var now=TimeSpan.Zero;
                int ticks=0;
                var guard=new Guard(fake,ocr,msg=>{
                    if(msg.StartsWith("Morte PvP confirmada")) fake.win[1].Denied=true;
                },s=>{},stop.Token,board,()=>now);
                fake.OnTick=delegate {
                    switch(++ticks) {
                        case 1:
                            fake.died=true;
                            File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                                +"[Game][INFO] [sempre:passive_chamada] vida=0 tick=993\r\n");
                            break;
                        case 2: case 3: now+=TimeSpan.FromSeconds(4); break;
                        case 4:
                            Check(fake.Requests(1)==0,"três ciclos sem foco não enviam o pedido");
                            fake.win[1].Denied=false;
                            fake.win[1].DelayServer=true;
                            now+=TimeSpan.FromSeconds(5);
                            break;
                        case 5:
                            Check(fake.Requests(1)==1,"enviar após recuperar o foco");
                            fake.win[1].Denied=true;
                            now+=TimeSpan.FromSeconds(7);
                            break;
                        case 6:
                            fake.win[1].Denied=false;
                            fake.win[1].Off=true;
                            now+=TimeSpan.FromSeconds(30);
                            break;
                        default: stop.Cancel(); break;
                    }
                };
                guard.Run();
                Check(fake.Requests(1)==1 && board.Events().First().Outcome=="Confirmado depois",
                    "não esgotar as conferências antes do envio nem duplicar cliques após perder o foco");
                Check(board.Events().First().Timing==null &&
                    board.Events().Count(e=>e.Timing!=null && e.Timing.Contains("Do botão ao clique"))==1,
                    "não repetir o horário de clique durante a confirmação do servidor");
            }
        }
        static void TestLoop(ScreenText ocr)
        {
            string root=Path.Combine(Path.GetTempPath(),"vigia-test-"+Guid.NewGuid().ToString("N"));
            string dir=Path.Combine(root,"Logs"), file=Path.Combine(dir,"premium_client.txt");
            Directory.CreateDirectory(dir);
            File.WriteAllText(file,"");
            try {
                TestResume(ocr,root,file);
                TestIndividual(ocr,root,file);
                TestRecovery(ocr,root,file);
                using(var stop=new CancellationTokenSource()) {
                    var fake=new Fake { Root=root };
                    var loop=new Guard(fake,ocr,s=>{},s=>{},stop.Token);
                    int ticks=0;
                    fake.OnTick=delegate {
                        if(++ticks==1) {
                            Check(fake.Requests(1)==0 && fake.Requests(2)==0,"nenhum pedido ao iniciar");
                            fake.win[1].Expanded=fake.win[2].Expanded=true;
                            fake.died=true;
                            File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                                +"[Game][INFO] [sempre:passive_chamada] effect=39 geracao=88 estado=288 vida=0 tick=900\r\n");
                        } else stop.Cancel();
                    };
                    loop.Run();
                    Check(fake.Requests(1)==1 && fake.Confirmed(2)==1 && fake.Requests(3)==0 &&
                        fake.Requests(4)==0,"ciclo automático com log compartilhado, quatro processos e cancelamento");
                    Check(fake.win[1].MapKeys==1 && fake.win[2].MapKeys==1 &&
                        fake.win[3].MapKeys==0 && fake.win[4].MapKeys==0,
                        "recolher mapa da vítima e da segunda conta ao confirmar a morte");
                }
                using(var stop=new CancellationTokenSource()) {
                    var fake=new Fake { Root=root };
                    var loop=new Guard(fake,ocr,s=>{},s=>{},stop.Token);
                    int ticks=0, finished=0;
                    bool? requested=null;
                    fake.OnTick=delegate {
                        if(++ticks==1) requested=true;
                        else if(ticks==2) {
                            Check(finished==1 && fake.Active(3),"ativar durante a proteção");
                            requested=false;
                        } else if(ticks==3) {
                            Check(finished==2 && !fake.Active(1) && !fake.Active(2) && !fake.Active(3),
                                "desativar durante a proteção");
                            requested=true;
                            fake.died=true;
                            File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                                +"[Game][INFO] [sempre:passive_chamada] effect=39 geracao=89 estado=288 vida=0 tick=901\r\n");
                        } else stop.Cancel();
                    };
                    loop.Run(()=>requested,delegate { requested=null; finished++; });
                    Check(finished==3 && !requested.HasValue && !fake.Active(1) && !fake.Active(2) &&
                        !fake.Active(3),"a morte confirmada cancela uma ativação ainda em espera");
                }
                using(var stop=new CancellationTokenSource()) {
                    var fake=new Fake { Root=root,ClientCount=3 };
                    var board=new Board();
                    var loop=new Guard(fake,ocr,s=>{},s=>{},stop.Token,board);
                    var time=TimeSpan.Zero;
                    var timer=new Reactivation(()=>time);
                    timer.Configure(true,30);
                    bool? requested=null;
                    int ticks=0;
                    fake.OnTick=delegate {
                        switch(++ticks) {
                            case 1: requested=false; break;
                            case 2: Check(!fake.Active(1) && !fake.Active(2) && !fake.Active(3),
                                "inativos antes do timer"); fake.win[3].Expanded=true; break;
                            case 3: time=TimeSpan.FromSeconds(1799); break;
                            case 4: Check(fake.Requests(3)==0 && timer.Status.EndsWith("00:00:01") &&
                                fake.win[3].Expanded && fake.win[3].MapKeys==0,
                                "manter mapa e contagem até o último segundo"); time=TimeSpan.FromMinutes(30); break;
                            case 5: Check(fake.Active(1) && fake.Active(2) && fake.Active(3),
                                "reativar três personagens"); Check(fake.win[3].MapKeys==1,
                                "recolher o mapa apenas ao reativar"); break;
                            default: stop.Cancel(); break;
                        }
                    };
                    loop.Run(()=>requested,delegate { requested=null; },null,timer);
                    Check(board.Events().Count(e=>e.Origin=="Temporizador" && e.Enable && e.Outcome=="Confirmado")==3,
                        "registrar uma ativação temporizada por conta");
                    Check(fake.Requests(1)==2 && fake.Requests(2)==2 && fake.Requests(3)==1,
                        "não repetir reativação");
                }
            } finally {
                File.Delete(file);
                Directory.Delete(dir);
                Directory.Delete(root);
            }
        }

        [MTAThread] static int Main(string[] args)
        {
            try {
                string sample=args.Length>0 ? args[0] : @"assets\panel.png";
                digitFont=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sample)),
                    "fonts","PlusJakartaSans-ExtraBold.ttf");
                TestEvidence();
                var ocr=new ScreenText();
                var fake=new Fake();
                var guard=new Guard(fake,ocr,Console.WriteLine,s=>{},CancellationToken.None);
                var windows=fake.Clients();
                using(var b=fake.Grab(windows[0],false))
                    Check(Reading.ColorOf(b,Vision.FindHud(b))==Ring.Red,"anel ativo");
                using(var b=fake.Grab(windows[2],false))
                    Check(Reading.ColorOf(b,Vision.FindHud(b))==Ring.Blue,"anel inativo");
                Check(!guard.Probe(windows,false,false),"cadastro");
                Check(!guard.Probe(windows,true,true),"vida zero, sem PvP");
                fake.died=true;
                var file=Path.Combine(Path.GetTempPath(),"vigia-log-"+Guid.NewGuid().ToString("N")+".txt");
                try {
                    File.WriteAllText(file,"");
                    var watcher=new DeathLog(file);
                    File.AppendAllText(file,DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss]",CultureInfo.InvariantCulture)
                        +"[Game][INFO] [sempre:passive_chamada] effect=39 geracao=30 estado=288 vida=0 tick=101\r\n");
                    Check(watcher.Poll(DateTime.Now) && guard.Probe(windows,true,true),"log novo e morte no primeiro cliente");
                    Check(!watcher.Poll(DateTime.Now),"log já usado");
                } finally { File.Delete(file); }
                var results=guard.Dispatch(windows,null);
                Check(results.Count==4 && results[windows[0].Key]==Result.Done,"desativação direta");
                Check(results[windows[1].Key]==Result.Done && fake.Confirmed(2)==1,"pedido seguido de diálogo");
                Check(results[windows[2].Key]==Result.Inactive && fake.Requests(3)==0,"inativo preservado");
                Check(results[windows[3].Key]==Result.Blocked && fake.Requests(4)==0,"perda de foco");
                guard.Dispatch(windows,results);
                Check(fake.Requests(1)==1 && fake.Requests(2)==1,"sem repetir pedidos");
                var second=new Fake();
                var visual=new Guard(second,ocr,Console.WriteLine,s=>{},CancellationToken.None);
                var firstOnly=windows.Take(1).ToList();
                Check(!visual.Probe(firstOnly,false,false),"início sem eventos");
                second.died=true;
                Check(visual.Probe(firstOnly,true,false,firstOnly[0].Key,"RIVAL>ARROBATODOS"),
                    "aviso visto antes de mudar o foco e contador novo");
                Check(!visual.Probe(firstOnly,true,true),"o mesmo contador não gera dois pedidos");
                using(var stopped=new CancellationTokenSource()) {
                    stopped.Cancel();
                    var paused=new Guard(second,ocr,Console.WriteLine,s=>{},stopped.Token);
                    bool canceled=false;
                    try { paused.Dispatch(windows,null); }
                    catch(OperationCanceledException) { canceled=true; }
                    Check(canceled && second.Requests(1)==0,"interromper antes do clique");
                }
                TestMap(ocr);
                TestManual(ocr);
                TestDelayedEnable(ocr);
                TestSavedExclusion(ocr);
                TestRestartReading(ocr);
                TestSelection(ocr);
                TestLoop(ocr);
                var delayed=new Fake { Root=Path.GetTempPath(), MissFirst=true };
                var panelState=new Board();
                var scan=new Guard(delayed,ocr,s=>{},s=>{},CancellationToken.None,panelState);
                scan.Identify();
                Check(delayed.FocusCount[1]==2 && delayed.FocusCount[2]==1 && delayed.FocusCount[3]==1,
                    "repetir somente janelas incompletas");
                Check(panelState.Players().Count==4 && panelState.Players()[0].Name=="ArrobaTodos" &&
                    panelState.Players()[0].Mode==Ring.Red && panelState.Players()[2].Mode==Ring.Blue &&
                    panelState.Players()[3].Mode==Ring.Unknown,"identificação após falha inicial e janela sem foco");
                Check(panelState.Events().Count==0 && delayed.Requests(1)==0 && delayed.Requests(3)==0,
                    "ler personagens não solicita alterações");
                Console.WriteLine("{0} testes de integração OK.",passed); return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
