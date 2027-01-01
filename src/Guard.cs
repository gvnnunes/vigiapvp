using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;

namespace Vigia
{
    internal sealed class Sample
    {
        internal string Name="";
        internal long Started;
        internal int? Count;
        internal Ring Ring;
        internal HashSet<string> Feed=new HashSet<string>();
        internal bool Known { get { return Name.Length>0; } }
    }

    internal static class Evidence
    {
        // Só correlacionar observações do mesmo personagem, janela e sessão.
        public static string Reason(Sample before,Sample after,bool zero)
        {
            if(before==null || after==null || !before.Known ||
                !String.Equals(before.Name,after.Name,StringComparison.OrdinalIgnoreCase)) return null;
            bool increase=before.Count.HasValue && after.Count.HasValue &&
                after.Count.Value==before.Count.Value+1;
            bool defeat=after.Feed.Any(n=>!before.Feed.Contains(n) &&
                n.EndsWith(">"+before.Name,StringComparison.OrdinalIgnoreCase));
            if(increase && (zero || defeat))
                return after.Name+" • mortes no painel de "+before.Count+" para "+after.Count;
            if(zero && defeat && (!before.Count.HasValue || !after.Count.HasValue))
                return after.Name+" • novo aviso de derrota";
            return null;
        }
    }

    internal enum Result { Inactive, Active, Done, InCombat, Queued, Unconfirmed, Missed, Blocked, Canceled }

    internal sealed class Guard
    {
        readonly IDesktop desk;
        readonly Reading reader;
        readonly Action<string> log;
        readonly Action<string> status;
        readonly Dictionary<string,Sample> history=new Dictionary<string,Sample>();
        readonly Dictionary<string,DeathLog> logs=new Dictionary<string,DeathLog>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string> logStates=new Dictionary<string,string>();
        readonly Dictionary<string,DateTime> nextProbe=new Dictionary<string,DateTime>();
        readonly Dictionary<string,int> failures=new Dictionary<string,int>();
        readonly Dictionary<string,DateTime> passiveNext=new Dictionary<string,DateTime>();
        readonly Dictionary<string,HashSet<string>> visible=new Dictionary<string,HashSet<string>>();
        readonly HashSet<string> waitingForHud=new HashSet<string>();
        readonly CancellationToken token;
        readonly Board board;
        readonly Func<TimeSpan> elapsed;
        readonly Func<string> minimized;
        Reactivation monitorTimer;
        bool verifyingDeath;
        // Cada retentativa mantém sua janela e, no modo individual, o nome
        // confirmado no momento da morte. Uma nova morte não troca esses alvos.
        sealed class PendingStop
        {
            internal string Name;
            internal long Started;
            internal Result Previous;
            internal Attempt Combat;
            internal DisableTiming Timing;
            internal TimeSpan Retry;
            internal int Round;
        }
        readonly Dictionary<string,PendingStop> pending=new Dictionary<string,PendingStop>();

        // Dados da janela durante um único pedido. Nenhuma posição é usada para
        // clicar sem reler o painel em primeiro plano.
        sealed class Attempt
        {
            internal Client Window;
            internal Rectangle Panel;
            internal bool OpenedHere;
            internal string Name="";
            internal string ScheduledName;
            internal string Failure;
            internal bool FocusDenied;
            internal bool WrongCharacter;
            internal bool AfterCombat;
            internal bool SawCountdown;
            internal DisableTiming Timing;
            internal ActionStamp Frame;
            internal Func<bool> Authorized;
            internal int Unreadable;
            internal readonly Stopwatch LastFocus=Stopwatch.StartNew();
        }

        internal Guard(IDesktop desktop,ScreenText ocr,Action<string> tell,Action<string> update,CancellationToken cancel,
            Board display=null,Func<TimeSpan> clock=null,Func<string> minimized=null)
        {
            desk=desktop; reader=new Reading(ocr); log=tell; status=update; token=cancel;
            board=display ?? new Board();
            var watch=Stopwatch.StartNew();
            elapsed=clock ?? (()=>watch.Elapsed);
            this.minimized=minimized;
        }
        ActionStamp Stamp()
        {
            return new ActionStamp(DateTime.Now,elapsed(),minimized==null?"indisponível":minimized());
        }
        bool Click(Client w,Bitmap b,Rectangle box,Action sent=null)
        {
            return board.Included(w) && desk.Click(w,b,box,sent);
        }
        // A conferência da morte e a desativação formam uma única interação.
        // Restaurar o aplicativo anterior só ao final, inclusive em caso de F8.
        int interactions;
        void BeginInteraction()
        {
            if(interactions==0) desk.Begin();
            interactions++;
        }
        void EndInteraction()
        {
            if(--interactions==0) desk.End();
        }
        internal static string Mode(Ring r)
        {
            return r==Ring.Red ? "anel vermelho" : r==Ring.Blue ? "anel azul" : "estado incerto";
        }
        internal void Diagnose(bool focusTest)
        {
            var clients=board.Sync(desk.Clients());
            log(clients.Count+" janela(s) encontradas. "+(focusTest?"Testando o foco sem cliques.":"Diagnóstico em segundo plano."));
            if(focusTest) desk.Begin();
            try {
                foreach(var w in clients) {
                    if(!board.Included(w)) continue;
                    if(focusTest && !desk.Focus(w)) {
                        board.Observe(w,null,Ring.Unknown,"Sem foco");
                        log(w.Label+" • o Windows não deu foco à janela."); continue;
                    }
                    using (var b=desk.Grab(w,!focusTest)) {
                        if (b==null) {
                            board.Observe(w,null,Ring.Unknown,"Sem imagem");
                            log(w.Label+" • sem imagem disponível."); continue;
                        }
                        var h=Vision.FindHud(b);
                        var p=Vision.FindPanel(b);
                        Ring ring=Reading.ColorOf(b,h);
                        PanelInfo info=null;
                        string msg=w.Label+" • "+b.Width+" × "+b.Height+" • ";
                        msg+= h.IsEmpty ? "HUD não visível" : Mode(Reading.ColorOf(b,h));
                        if (!p.IsEmpty) {
                            info=reader.Panel(b,p);
                            msg+=" • "+info.Name+"  Mortes "+(info.Deaths.HasValue?info.Deaths.ToString():"?");
                            if (!info.Disable.IsEmpty) msg+=" • botão Desativar reconhecido";
                            if (!info.Enable.IsEmpty) msg+=" • botão Ativar reconhecido";
                            if (info.InCombat) msg+=" • em combate, botão bloqueado";
                        }
                        board.Observe(w,info==null?null:info.Name,Reading.Resolve(ring,info),
                            info!=null?"Painel lido":h.IsEmpty?"Ícone não visível":"Leitura pelo ícone");
                        log(msg);
                    }
                }
            } finally { if(focusTest) desk.End(); }
            foreach(var dir in clients.Select(w=>w.Root).Distinct(StringComparer.OrdinalIgnoreCase)) {
                var logFile=new DeathLog(Path.Combine(dir,"Logs","premium_client.txt"));
                log(logFile.Status=="Monitorando o log"?"Leitura do arquivo de log disponível.":logFile.Status+".");
            }
            if(!focusTest) log("O diagnóstico manual alterna as janelas para testar o foco, sem clicar.");
        }

        Rectangle ReadHud(Client w,Bitmap frame)
        {
            var hud=Vision.FindHud(frame);
            if(!hud.IsEmpty) waitingForHud.Remove(w.Key);
            return hud;
        }

        bool MapHidesHud(Client w,Bitmap frame,Rectangle hud)
        {
            return hud.IsEmpty && !waitingForHud.Contains(w.Key) && board.Included(w) &&
                Vision.IsMapExpanded(frame) && Vision.FindPanel(frame).IsEmpty;
        }

        // Somente em primeiro plano. M alterna o mapa, portanto revalidar a imagem
        // e não repetir o atalho nas retentativas até ver as espadas de novo.
        Bitmap GrabForPvP(Client w,out Rectangle hud,Func<bool> authorized=null,Attempt attempt=null)
        {
            Bitmap frame=desk.Grab(w,false);
            try {
                if(attempt!=null) attempt.Frame=Stamp();
                hud=ReadHud(w,frame);
                if(!MapHidesHud(w,frame,hud)) return frame;
                bool sent=desk.MinimizeMap(w,fresh=>MapHidesHud(w,fresh,ReadHud(w,fresh)) &&
                    !token.IsCancellationRequested && (authorized==null || authorized()));
                if(sent) {
                    waitingForHud.Add(w.Key);
                    log(w.Label+" • mapa expandido detectado. Aguardando o botão PvP.");
                }
                // Mesmo que o usuário já tenha fechado o mapa entre as capturas,
                // a imagem antiga não serve para decidir onde clicar.
                for(int i=0;i<(sent?5:1);i++) {
                    if(frame!=null) frame.Dispose();
                    frame=null;
                    if(sent) desk.Wait(i<2?100:200);
                    token.ThrowIfCancellationRequested();
                    if(!board.Included(w)) return null;
                    frame=desk.Grab(w,false);
                    if(attempt!=null) attempt.Frame=Stamp();
                    hud=ReadHud(w,frame);
                    if(!hud.IsEmpty || !Vision.FindPanel(frame).IsEmpty) break;
                }
                return frame;
            } catch {
                if(frame!=null) frame.Dispose();
                throw;
            }
        }

        Bitmap Open(Client w,Bitmap current,Rectangle hud,out Rectangle panel,out bool owned,Attempt attempt=null)
        {
            owned=false;
            panel=Vision.FindPanel(current);
            if(!panel.IsEmpty) return (Bitmap)current.Clone();
            if(hud.IsEmpty || !Click(w,current,hud)) return null;
            for(int i=0;i<6;i++) {
                if(i>0) desk.Wait(i<3?140:250);
                var image=desk.Grab(w,false);
                if(image==null) continue;
                if(attempt!=null) attempt.Frame=Stamp();
                panel=Vision.FindPanel(image);
                if(!panel.IsEmpty) { owned=true; return image; }
                image.Dispose();
            }
            return null;
        }

        void CloseOwned(Client w,Rectangle expected)
        {
            using(Bitmap b=desk.Grab(w,false)) {
                if(b==null) return;
                Rectangle p=Vision.FindPanel(b);
                if(p.IsEmpty || Math.Abs(p.X-expected.X)>3 || Math.Abs(p.Y-expected.Y)>3) return;
                Rectangle close=Reading.Inside(p,326,19,20,20);
                if(new Rectangle(Point.Empty,b.Size).Contains(close)) Click(w,b,close);
            }
        }

        internal Sample Inspect(Client w)
        {
            if(!board.Included(w)) return null;
            board.Detail(w,"Identificando…");
            if(!desk.Focus(w)) {
                board.Detail(w,"Sem foco");
                log(w.Label+" • sem foco, não cliquei."); return null;
            }
            // Alguns clientes ainda exibem um quadro incompleto logo após receber foco.
            desk.Wait(90);
            Rectangle hud;
            using(Bitmap b=GrabForPvP(w,out hud)) {
                if(b==null) { board.Detail(w,"Sem imagem"); log(w.Label+" • janela inacessível."); return null; }
                var ring=Reading.ColorOf(b,hud);
                if(ring!=Ring.Unknown) board.Observe(w,null,ring,"Lendo o nome…");
                Rectangle p;
                bool opened;
                // O OCR do chat é feito depois da abertura para o clique usar um quadro recente.
                using(Bitmap panel=Open(w,b,hud,out p,out opened)) {
                    if(panel==null) {
                        board.Detail(w,"Painel indisponível");
                        log(w.Label+" • não consegui ler o painel PvP."); return null;
                    }
                    var info=reader.Panel(panel,p);
                    if(info.Name.Length==0 || Reading.Resolve(ring,info)==Ring.Unknown) {
                        desk.Wait(180);
                        using(var fresh=desk.Grab(w,false)) {
                            if(fresh!=null) {
                                Rectangle again=Vision.FindPanel(fresh);
                                if(!again.IsEmpty) {
                                    var second=reader.Panel(fresh,again);
                                    if(second.Name.Length>0) info=second;
                                    Ring check=Reading.Resolve(Reading.ColorOf(fresh,Vision.FindHud(fresh)),second);
                                    if(check!=Ring.Unknown) ring=check;
                                }
                            }
                        }
                    }
                    if(opened) CloseOwned(w,p);
                    var sample=new Sample {Name=info.Name,Count=info.Deaths,Started=w.Started,
                        Ring=Reading.Resolve(ring,info)};
                    board.Observe(w,sample.Name,sample.Ring,!sample.Known?"Nome ilegível":
                        sample.Ring==Ring.Unknown?"Estado incerto":info.InCombat?"Em combate":"Painel lido");
                    if(!board.Included(w)) return null;
                    sample.Feed=reader.Notices(b,true);
                    log(w.Label+" • "+(sample.Known ? sample.Name : "nome ilegível")+
                        " • mortes "+(sample.Count.HasValue ? sample.Count.ToString() : "?")+
                        " • "+Mode(sample.Ring));
                    return sample;
                }
            }
        }

        static bool SamePanel(Rectangle initial,Rectangle next)
        {
            return !next.IsEmpty && Math.Abs(next.X-initial.X)<=3 && Math.Abs(next.Y-initial.Y)<=3 &&
                Math.Abs(next.Width-initial.Width)<=4 && Math.Abs(next.Height-initial.Height)<=5;
        }

        bool RefreshPanel(Attempt attempt,Rectangle initial,ref Bitmap frame,ref Rectangle panel,int pause)
        {
            if(pause>0) desk.Wait(pause);
            token.ThrowIfCancellationRequested();
            if(!board.Included(attempt.Window) || (attempt.Authorized!=null && !attempt.Authorized())) return false;
            if(frame!=null) frame.Dispose();
            frame=desk.Grab(attempt.Window,false);
            attempt.Frame=Stamp();
            if(frame==null) {
                attempt.Failure="Perda de foco ou imagem";
                return false;
            }
            var next=Vision.FindPanel(frame);
            if(!SamePanel(initial,next)) {
                attempt.Failure="Painel indisponível";
                return false;
            }
            panel=next;
            return true;
        }

        // O alerta e o texto do botão podem desaparecer juntos durante a troca.
        // Esperar alguns quadros no painel aberto antes de recorrer ao OCR completo.
        // Nem o término da espera nem uma imagem de fundo autorizam um clique.
        bool WaitForLabel(Attempt attempt,Rectangle initial,ref Bitmap frame,ref Rectangle panel)
        {
            for(int i=0;i<6;i++) {
                if(Vision.InCombat(frame,panel)) {
                    attempt.Timing.Countdown();
                    return true;
                }
                attempt.Timing.Released(attempt.Frame);
                if(!Vision.FindDisable(frame,panel).IsEmpty) return true;
                if(!RefreshPanel(attempt,initial,ref frame,ref panel,40)) return false;
            }
            return true;
        }

        PanelInfo ReadForChange(Attempt attempt,bool enable,bool onlyCheck,ref Bitmap frame,ref Rectangle panel)
        {
            if(onlyCheck) return reader.Panel(frame,panel);
            var initial=panel;
            if(attempt.AfterCombat && !WaitForLabel(attempt,initial,ref frame,ref panel)) return null;
            var info=attempt.AfterCombat?reader.AfterCombat(frame,panel):reader.Panel(frame,panel);
            string name=attempt.ScheduledName??attempt.Name;
            for(int i=0;i<3;i++) {
                if(info.Queued || info.InCombat || board.ExcludedName(info.Name)) break;
                if(info.Name.Length>0) {
                    if(name.Length>0 && !String.Equals(name,info.Name,StringComparison.OrdinalIgnoreCase)) break;
                    name=info.Name;
                }
                bool missingName=info.Name.Length==0 && (name.Length>0 || board.HasRemovedNames);
                bool missingButton=info.Enable.IsEmpty && info.Disable.IsEmpty;
                if(!missingName && !missingButton) break;
                if(i==0 && missingButton)
                    log(attempt.Window.Label+" • aguardando o botão "+(enable?"Ativar":"Desativar")+" Modo PvP no painel aberto.");
                int pause=attempt.AfterCombat?60:i==0?160:i==1?250:400;
                if(!RefreshPanel(attempt,initial,ref frame,ref panel,pause)) return null;
                info=reader.Panel(frame,panel);
                if(name.Length>0 && info.Name.Length>0 &&
                    !String.Equals(name,info.Name,StringComparison.OrdinalIgnoreCase)) {
                    attempt.WrongCharacter=true;
                    attempt.Failure="Personagem não confirmado";
                    return null;
                }
            }
            if(name.Length>0 && info.Name.Length==0 && !board.HasRemovedNames && attempt.ScheduledName==null) {
                attempt.WrongCharacter=true;
                attempt.Failure="Personagem não confirmado";
                return null;
            }
            return info;
        }

        Result ChangeMode(Attempt attempt,bool enable,bool onlyCheck,bool manual,bool retry=false)
        {
            Client w=attempt.Window;
            if(!board.Included(w)) return Result.Canceled;
            attempt.FocusDenied=!desk.Focus(w);
            if(attempt.FocusDenied) { attempt.Failure="Sem foco na janela"; return Result.Blocked; }
            Ring target=enable?Ring.Red:Ring.Blue;
            Result unchanged=enable?Result.Active:Result.Inactive;
            Rectangle hud;
            var timed=enable || onlyCheck?null:attempt;
            using (var current=GrabForPvP(w,out hud,attempt.Authorized,timed)) {
                if (current==null) { attempt.Failure="Sem imagem da janela"; return Result.Blocked; }
                var ring=Reading.ColorOf(current,hud);
                if(ring!=Ring.Unknown) board.Observe(w,null,ring);
                if(ring==target && !board.HasRemovedNames && (enable || attempt.ScheduledName==null)) {
                    if(attempt.OpenedHere) CloseOwned(w,attempt.Panel);
                    return unchanged;
                }
                Rectangle p;
                bool owned;
                var frame=Open(w,current,hud,out p,out owned,timed);
                try {
                    if (frame==null) {
                        attempt.Failure=hud.IsEmpty?"Espadas não localizadas":"Painel PvP não abriu";
                        return Result.Blocked;
                    }
                    owned|=attempt.OpenedHere;
                    var info=ReadForChange(attempt,enable,onlyCheck,ref frame,ref p);
                    if(info==null) {
                        if(owned && attempt.WrongCharacter) CloseOwned(w,p);
                        return attempt.Failure==null?Result.Canceled:Result.Blocked;
                    }
                    if(board.ExcludedName(info.Name)) {
                        // Fechar somente o painel que abrimos, antes de bloquear a janela.
                        if(owned) CloseOwned(w,p);
                        board.Observe(w,info.Name,Reading.Resolve(ring,info));
                        return Result.Canceled;
                    }
                    if(board.HasRemovedNames && info.Name.Length==0) {
                        attempt.Failure="Nome ilegível. Não foi possível conferir Fora do Vigia";
                        if(owned) CloseOwned(w,p);
                        return Result.Blocked;
                    }
                    if(attempt.ScheduledName!=null && !String.Equals(info.Name,attempt.ScheduledName,
                        StringComparison.OrdinalIgnoreCase)) {
                        attempt.WrongCharacter=true;
                        attempt.Failure="Personagem não confirmado";
                        log(w.Label+" • não foi possível confirmar "+attempt.ScheduledName+". Nenhum pedido enviado.");
                        if(owned) CloseOwned(w,p);
                        return Result.Blocked;
                    }
                    if(attempt.Name.Length>0 && !String.Equals(info.Name,attempt.Name,StringComparison.OrdinalIgnoreCase)) {
                        attempt.WrongCharacter=true;
                        attempt.Failure="Personagem não confirmado";
                        log(w.Label+" • não foi possível confirmar o mesmo personagem.");
                        return Result.Blocked;
                    }
                    attempt.OpenedHere=owned;
                    attempt.Panel=p;
                    attempt.Name=info.Name;
                    attempt.Timing.Identify(info.Name);
                    board.Observe(w,info.Name,Reading.Resolve(ring,info));
                    if(!board.Included(w)) return Result.Canceled;
                    if(ring==target) {
                        if(owned) CloseOwned(w,p);
                        return unchanged;
                    }
                    attempt.LastFocus.Restart();
                    Sample old;
                    // Uma desativação pendente não pode consumir o aumento de
                    // mortes antes de o monitor compará-lo com a leitura anterior.
                    if(!verifyingDeath && !manual && !enable && history.TryGetValue(w.Key,out old) &&
                        String.Equals(info.Name,old.Name,StringComparison.OrdinalIgnoreCase)
                        && info.Deaths.HasValue) old.Count=info.Deaths;
                    Rectangle button=enable?info.Enable:info.Disable;
                    if(!enable && !onlyCheck && info.InCombat) return Result.InCombat;
                    bool reached=enable ? (info.InCombat || !info.Disable.IsEmpty) : info.Inactive;
                    if(reached || info.Queued || onlyCheck || button.IsEmpty) {
                        // Se o texto ainda não apareceu, aproveitar o painel na
                        // segunda tentativa, sem alternar as espadas outra vez.
                        if(owned && (reached || info.Queued || onlyCheck || !attempt.AfterCombat || retry))
                            CloseOwned(w,p);
                        if(reached) return unchanged;
                        if(info.Queued) return Result.Queued;
                        return onlyCheck ? Result.Unconfirmed : Result.Missed;
                    }
                    if(!enable) {
                        attempt.Timing.Ready(attempt.Frame,attempt.AfterCombat);
                        // A contagem pode recomeçar enquanto o OCR está sendo executado.
                        Bitmap fresh=null;
                        try {
                            Rectangle actual=p;
                            if(!RefreshPanel(attempt,p,ref fresh,ref actual,0) ||
                                (attempt.AfterCombat && !WaitForLabel(attempt,p,ref fresh,ref actual)))
                                return attempt.Failure==null?Result.Canceled:Result.Blocked;
                            if(Vision.InCombat(fresh,actual)) return Result.InCombat;
                            Rectangle ready=Vision.FindDisable(fresh,actual);
                            bool verifyName=board.HasRemovedNames || attempt.ScheduledName!=null ||
                                (attempt.AfterCombat && attempt.Name.Length>0);
                            if(ready.IsEmpty || verifyName || attempt.AfterCombat) {
                                var check=attempt.AfterCombat?reader.AfterCombat(fresh,actual):reader.Panel(fresh,actual);
                                if(verifyName && (check.Name.Length==0 ||
                                    !String.Equals(attempt.Name,check.Name,StringComparison.OrdinalIgnoreCase))) {
                                    attempt.WrongCharacter=check.Name.Length>0;
                                    if(owned) CloseOwned(w,p);
                                    if(board.ExcludedName(check.Name)) board.Observe(w,check.Name,Ring.Unknown);
                                    attempt.Failure="Personagem não confirmado";
                                    return Result.Blocked;
                                }
                                if(check.InCombat) return Result.InCombat;
                                if(check.Queued) return Result.Queued;
                                if(check.Inactive) return Result.Inactive;
                                ready=check.Disable;
                            }
                            if(ready.IsEmpty) {
                                attempt.Failure="Botão mudou antes do clique";
                                return Result.Missed;
                            }
                            if(!CanSend(attempt)) return Result.Canceled;
                            if(!Click(w,fresh,ready,()=>attempt.Timing.Sent(Stamp()))) {
                                if(attempt.Timing.SentClick) return Result.Unconfirmed;
                                attempt.Failure="Clique bloqueado ou imagem mudou";
                                return Result.Missed;
                            }
                        } finally { if(fresh!=null) fresh.Dispose(); }
                    } else {
                        if(!CanSend(attempt)) {
                            if(owned) CloseOwned(w,p);
                            return Result.Canceled;
                        }
                        if(!Click(w,frame,button)) {
                            attempt.Failure="Clique bloqueado ou imagem mudou";
                            return Result.Missed;
                        }
                    }
                    // Apenas depois do botão validado. Jamais enviar Enter a um diálogo genérico.
                    bool confirmed=false;
                    for(int i=0;i<3;i++) {
                        desk.Wait(i==0?130:380);
                        using(Bitmap post=desk.Grab(w,false)) {
                            if(post==null) return Result.Unconfirmed;
                            if(Reading.ColorOf(post,Vision.FindHud(post))==target) {
                                if(owned) CloseOwned(w,p);
                                return Result.Done;
                            }
                            if(!confirmed) {
                                Rectangle yes=reader.FindYes(post,enable);
                                if(!yes.IsEmpty) {
                                    if(!CanSend(attempt)) return Result.Canceled;
                                    if(!Click(w,post,yes)) return Result.Unconfirmed;
                                    confirmed=true;
                                    continue;
                                }
                            }
                            var box=Vision.FindPanel(post);
                            if(box.IsEmpty) continue;
                            var now=reader.Panel(post,box);
                            bool done=enable ? (now.InCombat || !now.Disable.IsEmpty) : now.Inactive;
                            if(done || now.Queued) {
                                if(owned) CloseOwned(w,p);
                                return done?Result.Done:Result.Queued;
                            }
                            if(!enable && now.InCombat) return Result.InCombat;
                        }
                    }
                    return Result.Unconfirmed;
                } finally { if(frame!=null) frame.Dispose(); }
            }
        }

        bool CanSend(Attempt attempt)
        {
            return board.Included(attempt.Window) && !board.ExcludedName(attempt.Name) &&
                (!board.HasRemovedNames || attempt.Name.Length>0) &&
                (attempt.Authorized==null || attempt.Authorized());
        }

        internal Dictionary<string,Result> Manual(bool enable,PlayerRow only=null)
        {
            token.ThrowIfCancellationRequested();
            var clients=board.Sync(desk.Clients());
            string action=enable?"Ativar PvP":"Desativar PvP";
            Dictionary<string,string> expected=null;
            if(only!=null) {
                clients=clients.FindAll(w=>w.Key==only.Key);
                if(clients.Count!=1 || String.IsNullOrWhiteSpace(only.Name)) {
                    log("Comando individual cancelado • personagem indisponível ou sem identificação.");
                    return new Dictionary<string,Result>();
                }
                expected=new Dictionary<string,string>{{only.Key,only.Name}};
                action+=" de "+only.Name;
            }
            if(clients.Count==0) {
                log(action+" • nenhum jogo aberto.");
                return new Dictionary<string,Result>();
            }
            log(action+" • comando manual para "+clients.Count+" janela(s).");
            var results=Dispatch(clients,null,enable,true,expected);
            int changed=results.Values.Count(r=>r==Result.Done);
            int failed=results.Values.Count(Pending);
            log(action+" • "+changed+" alterada(s), "+(results.Count-changed-failed)+
                " já no estado solicitado, "+failed+" sem confirmação.");
            return results;
        }

        internal Dictionary<string,Result> Dispatch(List<Client> clients,Dictionary<string,Result> previous,
            bool enable=false,bool manual=false,Dictionary<string,string> expected=null,Func<bool> authorized=null,
            Dictionary<string,DisableTiming> automaticStops=null)
        {
            var results=new Dictionary<string,Result>();
            var waiting=new List<Attempt>();
            BeginInteraction();
            try {
                foreach(Client w in clients) {
                    token.ThrowIfCancellationRequested();
                    if(!board.Included(w)) continue;
                    if(authorized!=null && !authorized()) break;
                    Result prior=Result.Blocked;
                    if (previous!=null) {
                        if (!previous.TryGetValue(w.Key,out prior)) continue;
                        if (!Pending(prior)) { results[w.Key]=prior; continue; }
                    }
                    var attempt=new Attempt { Window=w, Authorized=authorized };
                    if(expected!=null && !expected.TryGetValue(w.Key,out attempt.ScheduledName)) continue;
                    bool onlyCheck=Sent(prior);
                    // Entre retentativas conservar apenas os horários. Foco, personagem,
                    // posição e permissões são conferidos em uma tentativa nova.
                    attempt.Timing=automaticStops!=null && !onlyCheck?automaticStops[w.Key]:new DisableTiming();
                    var result=AttemptMode(attempt,enable,onlyCheck,manual);
                    if(!board.Included(w)) continue;
                    results[w.Key]=result;
                    if(result==Result.InCombat) waiting.Add(attempt);
                    if(waiting.Count>0) CheckCombat(waiting,results,manual);
                }
                // O monitor volta a conferir estes painéis a cada ciclo curto,
                // mesmo quando um novo combate prolonga a contagem.
                if(automaticStops!=null) {
                    foreach(var attempt in waiting) {
                        var w=attempt.Window;
                        pending[w.Key]=new PendingStop {Name=attempt.ScheduledName,Started=w.Started,
                            Combat=attempt,Timing=attempt.Timing,Previous=Result.InCombat};
                    }
                    return results;
                }
                while(waiting.Count>0) {
                    status("Aguardando o fim do combate • "+waiting.Count+" janela(s) • F8 para parar");
                    desk.Wait(100);
                    CheckCombat(waiting,results,manual);
                }
            } catch(OperationCanceledException) {
                foreach(var work in waiting) CancelAttempt(work,enable,manual);
                throw;
            } finally { EndInteraction(); }
            return results;
        }

        string ReportTiming(Attempt attempt,bool failed=false)
        {
            string details=attempt.Timing.Describe();
            if(details==null && failed) details="Sem clique • Vigia minimizado = "+Stamp().Minimized;
            if(details!=null) log(attempt.Window.Label+(attempt.Name.Length>0?" • "+attempt.Name:"")+" • "+details+".");
            return details;
        }

        void CancelAttempt(Attempt attempt,bool enable,bool manual)
        {
            board.Record(attempt.Window,attempt.Name,enable,manual,Result.Canceled,false,
                timing:enable?null:ReportTiming(attempt));
        }

        Result AttemptMode(Attempt attempt,bool enable,bool onlyCheck,bool manual)
        {
            Client w=attempt.Window;
            board.Detail(w,onlyCheck?"Conferindo pedido":enable?"Ativando…":"Desativando…");
            status((enable?"Ativando":"Desativando")+" PvP • "+w.Label);
            bool returning=!attempt.Panel.IsEmpty;
            Result result;
            try {
                attempt.Failure=null;
                result=ChangeMode(attempt,enable,onlyCheck,manual);
                if((!enable || attempt.FocusDenied) && !attempt.Timing.SentClick &&
                    (result==Result.Blocked || result==Result.Missed) &&
                    !attempt.WrongCharacter && board.Included(w)) {
                    log(w.Label+" • "+(attempt.Failure??"Botão não reconhecido")+". Conferindo novamente.");
                    desk.Wait(attempt.AfterCombat && result==Result.Missed?60:230);
                    if(attempt.Authorized!=null && !attempt.Authorized()) return Result.Canceled;
                    attempt.Failure=null;
                    result=ChangeMode(attempt,enable,onlyCheck,manual,retry:true);
                }
            }
            catch(OperationCanceledException) {
                if(!returning) CancelAttempt(attempt,enable,manual);
                throw;
            }
            catch(Exception e) { log(w.Label+" • "+e.Message); result=attempt.Timing.SentClick?Result.Unconfirmed:Result.Blocked; }
            if(!board.Included(w)) return Result.Canceled;
            string timing=null;
            bool failed=result==Result.Missed || result==Result.Blocked;
            if(!enable && !onlyCheck && (attempt.Timing.SentClick || failed)) timing=ReportTiming(attempt,failed);
            if(result==Result.InCombat) attempt.Timing.Countdown();
            board.Record(w,attempt.Name,enable,manual,result,onlyCheck,attempt.Failure,timing);
            // Não descontar do primeiro personagem o tempo de combate dos demais.
            if(!enable && result==Result.Done && IndividualMode(monitorTimer) && monitorTimer.Enabled)
                monitorTimer.Track(TimedPlayers());
            string message;
            switch(result) {
                case Result.Inactive: message="PvP já inativo"; break;
                case Result.Active: message="PvP já ativo"; break;
                case Result.Done: message=enable?"ativação confirmada":"desativação confirmada"; break;
                case Result.InCombat:
                    if(returning) return result;
                    message="em combate. Aguardando o botão Desativar Modo PvP"; break;
                case Result.Queued: message="pedido pendente no servidor"; break;
                case Result.Unconfirmed: message="clique enviado, sem confirmação visual"; break;
                case Result.Canceled: message="comando cancelado"; break;
                case Result.Missed: message=attempt.Failure??"não foi possível validar o botão"; break;
                default: message=attempt.Failure??"janela ou painel indisponível"; break;
            }
            log(w.Label+" • "+message+".");
            return result;
        }

        bool NeedsFocus(Attempt attempt)
        {
            // Alguns clientes suspendem a renderização ao perder o foco. Atualizar a
            // imagem nesse caso nunca dispensa a validação do botão antes do clique.
            if(attempt.LastFocus.ElapsedMilliseconds>=11000) return true;
            using(var b=desk.Grab(attempt.Window,true)) {
                if(b!=null) {
                    var captured=Stamp();
                    if(Vision.InCombat(b,attempt.Panel)) {
                        attempt.Timing.Countdown();
                        attempt.SawCountdown=true;
                        attempt.Unreadable=0;
                        return false;
                    }
                    if(!Vision.FindDisable(b,attempt.Panel).IsEmpty) {
                        attempt.Timing.Ready(captured,true);
                        return true;
                    }
                    // O aviso saiu, mas o jogo ainda não desenhou o novo texto.
                    // Se o painel continua ali, começar já a conferência frontal.
                    if(attempt.SawCountdown && SamePanel(attempt.Panel,Vision.FindPanel(b))) {
                        attempt.Timing.Released(captured);
                        return true;
                    }
                }
                return ++attempt.Unreadable>=3;
            }
        }

        void CheckCombat(List<Attempt> waiting,Dictionary<string,Result> results,bool manual)
        {
            foreach(var attempt in waiting.ToArray()) {
                token.ThrowIfCancellationRequested();
                Result result;
                try {
                    if(!board.Included(attempt.Window) ||
                        (attempt.Authorized!=null && !attempt.Authorized())) {
                        waiting.Remove(attempt);
                        results.Remove(attempt.Window.Key);
                        continue;
                    }
                    if(!NeedsFocus(attempt)) continue;
                    attempt.SawCountdown=false;
                    attempt.Unreadable=0;
                    attempt.AfterCombat=true;
                    result=AttemptMode(attempt,false,false,manual);
                } catch(OperationCanceledException) {
                    waiting.Remove(attempt);
                    CancelAttempt(attempt,false,manual);
                    throw;
                }
                catch(Exception e) {
                    log(attempt.Window.Label+" • leitura indisponível. "+e.Message);
                    result=Result.Blocked;
                }
                if(board.Included(attempt.Window)) results[attempt.Window.Key]=result;
                else results.Remove(attempt.Window.Key);
                if(result!=Result.InCombat) waiting.Remove(attempt);
            }
        }
        static bool Pending(Result r) { return r!=Result.Done && r!=Result.Inactive && r!=Result.Active; }
        static bool Sent(Result r) { return r==Result.Queued || r==Result.Unconfirmed; }

        int Priority(Client w,string source)
        {
            if(w.Key==source) return 0;
            Sample s;
            if(!history.TryGetValue(w.Key,out s)) return 2;
            return s.Ring==Ring.Red?1:s.Ring==Ring.Blue?3:2;
        }

        bool Due(Client w)
        {
            DateTime when;
            return nextProbe.TryGetValue(w.Key,out when) ? DateTime.Now>=when : !history.ContainsKey(w.Key);
        }
        void Schedule(Client w,Sample sample)
        {
            if(sample!=null && sample.Known && sample.Ring!=Ring.Unknown) {
                failures.Remove(w.Key); nextProbe.Remove(w.Key); return;
            }
            int count;
            failures.TryGetValue(w.Key,out count);
            int delay=count==0?2:count==1?5:count==2?12:30;
            failures[w.Key]=count+1;
            nextProbe[w.Key]=DateTime.Now.AddSeconds(delay);
            string msg="Nova tentativa às "+nextProbe[w.Key].ToString("HH:mm:ss");
            board.Detail(w,msg);
            log(w.Label+" • "+msg+".");
        }
        internal void Identify(bool monitoring=false)
        {
            // Uma troca de personagem pode ter ocorrido na mesma janela desde a última leitura.
            var clients=Reconcile(true);
            Probe(clients,false,false,force:true);
            if(!monitoring) {
                var missed=clients.Where(w=>failures.ContainsKey(w.Key)).ToList();
                if(missed.Count>0) {
                    desk.Wait(500);
                    Probe(missed,false,false,force:true);
                    foreach(var w in missed)
                        if(failures.ContainsKey(w.Key)) board.Detail(w,"Leitura parcial. Tente de novo");
                }
            }
            var included=board.Included(clients);
            log("Leitura concluída. "+included.Count(w=>history.ContainsKey(w.Key))+" de "+included.Count+" nomes identificados.");
        }

        internal bool Probe(List<Client> clients,bool triggered,bool zero,
            string source=null,string notice=null,bool force=false,Dictionary<string,string> victims=null)
        {
            string reason=null;
            BeginInteraction();
            try {
                foreach(var w in clients.OrderBy(c=>Priority(c,source))) {
                    token.ThrowIfCancellationRequested();
                    if(pending.Count>0) CheckPendingCombat();
                    if(!board.Included(w)) continue;
                    if(triggered && !zero && source!=null && w.Key!=source) continue;
                    Sample old;
                    history.TryGetValue(w.Key,out old);
                    if(!triggered && !force && !Due(w)) continue;
                    status((triggered?"Conferindo a morte":"Lendo o painel")+" • "+w.Label);
                    DeathLog file;
                    var mark=!triggered && w.Root!=null && logs.TryGetValue(w.Root,out file) ? file.Mark() : null;
                    long captured=Stopwatch.GetTimestamp();
                    Sample sample=null;
                    try { sample=Inspect(w); }
                    catch(OperationCanceledException) { board.Detail(w,"Leitura interrompida"); throw; }
                    catch(Exception e) { log(w.Label+" • "+e.Message); }
                    if(!board.Included(w)) { Forget(w.Key); continue; }
                    Schedule(w,sample);
                    board.RememberPanel(w,sample,mark,captured);
                    if(sample==null || !sample.Known) continue;
                    // O aviso pode sumir durante a troca de foco. A evidência permanece
                    // restrita ao cliente que a exibiu e a esta rodada de conferência.
                    if(w.Key==source && notice!=null) sample.Feed.Add(notice);
                    if(triggered) reason=Evidence.Reason(old,sample,zero);
                    history[w.Key]=sample;
                    visible[w.Key]=new HashSet<string>(sample.Feed);
                    if(reason!=null && board.Included(w)) {
                        if(victims==null) break;
                        victims[w.Key]=sample.Name;
                        log("Morte PvP confirmada • "+reason+". Desativação individual.");
                        // Mais de um cliente pode ter morrido no mesmo intervalo do log.
                    }
                    reason=null;
                }
            } finally { EndInteraction(); }
            if(victims!=null) return victims.Count>0;
            if(reason==null) return false;
            log("Morte PvP confirmada • "+reason+". Verificando todas as janelas.");
            return true;
        }

        // A lista da interface não contém o contador de mortes. Só uma leitura
        // completa, recente e ainda compatível pode iniciar a proteção sem cliques.
        void ResumePanels(List<Client> windows)
        {
            int reused=0;
            foreach(var w in windows) {
                token.ThrowIfCancellationRequested();
                if(history.ContainsKey(w.Key) || !board.Included(w)) continue;
                var sample=board.TakePanel(w,logs[w.Root]);
                if(sample==null) continue;
                try {
                    using(var b=desk.Grab(w,true)) {
                        if(b==null) continue;
                        var hud=Vision.FindHud(b);
                        bool map=hud.IsEmpty && Vision.IsMapExpanded(b);
                        if(!map && Reading.ColorOf(b,hud)!=sample.Ring) continue;
                        var panel=Vision.FindPanel(b);
                        if(!panel.IsEmpty) {
                            var info=reader.Panel(b,panel);
                            if(!String.Equals(info.Name,sample.Name,StringComparison.OrdinalIgnoreCase) ||
                                info.Deaths!=sample.Count || Reading.Resolve(sample.Ring,info)!=sample.Ring) continue;
                        }
                        var feed=reader.Notices(b,false);
                        if(feed.Any(n=>!sample.Feed.Contains(n) &&
                            n.EndsWith(">"+sample.Name,StringComparison.OrdinalIgnoreCase))) continue;
                        if(!board.Included(w)) continue;
                        sample.Started=w.Started;
                        history[w.Key]=sample;
                        visible[w.Key]=feed;
                        passiveNext[w.Key]=DateTime.Now.AddSeconds(3);
                        if(!map) board.Observe(w,null,sample.Ring,"Painel já lido");
                        reused++;
                    }
                } catch(OperationCanceledException) { throw; }
                  catch(Exception) { log(w.Label+" • conferência indisponível. Vou reler o painel."); }
            }
            if(reused>0) log("Leitura recente aproveitada em "+reused+" de "+windows.Count+" janela(s).");
        }

        // Aviso novo sem registro no log só inicia uma conferência. Exige aumento no painel.
        string VisualCheck(Client w)
        {
            DateTime next;
            if(passiveNext.TryGetValue(w.Key,out next) && next>DateTime.Now) return null;
            passiveNext[w.Key]=DateTime.Now.AddSeconds(3);
            using(var b=desk.Grab(w,true)) {
                return ReadVisual(w,b,ReadHud(w,b));
            }
        }
        string ReadVisual(Client w,Bitmap b,Rectangle hud)
        {
            if(b==null) { board.Observe(w,null,Ring.Unknown,null,true); return null; }
            Ring ring=Reading.ColorOf(b,hud);
            bool map=false;
            if(ring==Ring.Unknown) {
                var p=Vision.FindPanel(b);
                if(!p.IsEmpty) ring=Reading.Resolve(ring,reader.Panel(b,p));
                else map=hud.IsEmpty && Vision.IsMapExpanded(b);
            }
            // O mapa cobre o ícone. Preservar a última confirmação e o temporizador,
            // sem renovar o horário da leitura, mudar o foco ou interromper o OCR.
            if(!map) board.Observe(w,null,ring,null,true);
            Sample old;
            if(!history.TryGetValue(w.Key,out old) || !old.Known) return null;
            if(ring!=Ring.Unknown) {
                old.Ring=ring;
                if(!failures.ContainsKey(w.Key)) nextProbe.Remove(w.Key);
            }
            if(hud.IsEmpty && !map) return null;
            var feed=reader.Notices(b,false);
            string fresh=feed.FirstOrDefault(n=>n.EndsWith(">"+old.Name,StringComparison.OrdinalIgnoreCase)
                && !visible[w.Key].Contains(n));
            visible[w.Key]=feed;
            if(fresh!=null) old.Feed.Remove(fresh);
            return fresh;
        }
        void Forget(string key)
        {
            history.Remove(key); visible.Remove(key); passiveNext.Remove(key);
            nextProbe.Remove(key); failures.Remove(key); waitingForHud.Remove(key);
        }
        List<Client> Reconcile(bool recheckNames=false)
        {
            var clients=board.Sync(desk.Clients(),recheckNames);
            foreach(var w in clients) {
                Sample previous;
                if(history.TryGetValue(w.Key,out previous) && previous.Started!=w.Started) Forget(w.Key);
            }
            var current=new HashSet<string>(clients.Select(w=>w.Key));
            foreach(string key in nextProbe.Keys.Concat(history.Keys).Concat(passiveNext.Keys).Concat(waitingForHud)
                .Distinct().Where(k=>!current.Contains(k)).ToArray()) Forget(key);
            var roots=new HashSet<string>(clients.Select(w=>w.Root),StringComparer.OrdinalIgnoreCase);
            foreach(string dir in logs.Keys.Where(k=>!roots.Contains(k)).ToArray()) {
                logs.Remove(dir); logStates.Remove(dir);
            }
            foreach(string dir in roots)
                if(!logs.ContainsKey(dir)) logs.Add(dir,new DeathLog(Path.Combine(dir,"Logs","premium_client.txt")));
            return clients;
        }
        static bool IndividualMode(Reactivation timer)
        {
            return timer!=null && timer.Individual;
        }
        void StopAfterDeath(List<Client> checkedWindows,Dictionary<string,string> victims,Reactivation timer)
        {
            bool single=victims!=null;
            if(single) {
                foreach(string key in victims.Keys) timer.ResetFor(key);
            } else if(timer!=null) timer.Reset();
            var live=board.Included(desk.Clients());
            if(single) live.RemoveAll(w=>!victims.ContainsKey(w.Key) ||
                !checkedWindows.Any(c=>c.Key==w.Key && c.Started==w.Started));
            // Outra morte não reinicia a espera de um botão já acompanhado
            // nem autoriza repetir um comando que já chegou ao servidor.
            live.RemoveAll(w=>{
                PendingStop job;
                if(!pending.TryGetValue(w.Key,out job)) return false;
                if(job.Started==w.Started && String.Equals(job.Name,single?victims[w.Key]:null,
                    StringComparison.OrdinalIgnoreCase) && (job.Combat!=null || Sent(job.Previous))) return true;
                pending.Remove(w.Key);
                return false;
            });
            if(live.Count==0) return;
            var timings=live.ToDictionary(w=>w.Key,w=>new DisableTiming());
            var results=Dispatch(live,null,expected:victims,authorized:()=>single==IndividualMode(timer),automaticStops:timings);
            foreach(var w in live) {
                Result result;
                if(results.TryGetValue(w.Key,out result))
                    ScheduleStop(w.Key,new PendingStop {Name=single?victims[w.Key]:null,Started=w.Started,
                        Timing=timings[w.Key]},result);
            }
        }
        void ScheduleStop(string key,PendingStop job,Result result)
        {
            if(result==Result.InCombat) return; // Dispatch preservou a sessão do painel.
            pending.Remove(key);
            if(!Pending(result) || result==Result.Canceled) return;
            job.Combat=null;
            // Uma falha de foco durante a confirmação não desfaz o envio anterior.
            if(!Sent(job.Previous)) {
                if(Sent(result)) job.Round=0;
                job.Previous=result;
            }
            bool blocked=!Sent(job.Previous) && (result==Result.Blocked || result==Result.Missed);
            if(job.Round>=(blocked?6:2)) {
                log("Desativação sem confirmação • "+(job.Name??"janela "+key)+". Confira o PvP.");
                return;
            }
            int seconds=blocked?Math.Min(12,1<<job.Round):job.Round==0?6:28;
            job.Retry=elapsed().Add(TimeSpan.FromSeconds(seconds));
            job.Round++;
            pending[key]=job;
        }
        void PruneStops(List<Client> windows,Reactivation timer)
        {
            bool single=IndividualMode(timer);
            foreach(var pair in pending.ToArray())
                if((pair.Value.Name!=null)!=single || !windows.Any(w=>w.Key==pair.Key &&
                    w.Started==pair.Value.Started && board.Included(w))) pending.Remove(pair.Key);
        }
        bool CheckPendingCombat()
        {
            if(pending.Count==0) return false;
            var battles=pending.Values.Where(j=>j.Combat!=null).ToList();
            if(battles.Count==0) return false;
            status("Aguardando o fim do combate • "+battles.Count+" janela(s) • F8 para parar");
            var attempts=battles.Select(j=>j.Combat).ToList();
            var results=new Dictionary<string,Result>();
            BeginInteraction();
            try { CheckCombat(attempts,results,false); }
            finally { EndInteraction(); }
            foreach(var job in battles) {
                if(attempts.Contains(job.Combat)) continue;
                var key=job.Combat.Window.Key;
                Result result;
                ScheduleStop(key,job,results.TryGetValue(key,out result)?result:Result.Canceled);
            }
            return true;
        }
        bool RetryStops(Reactivation timer)
        {
            if(pending.Count==0) return false;
            bool single=IndividualMode(timer);
            var now=elapsed();
            var ready=pending.Where(p=>p.Value.Combat==null && now>=p.Value.Retry &&
                (p.Value.Name!=null)==single).ToDictionary(p=>p.Key,p=>p.Value);
            if(ready.Count==0) return false;
            var live=board.Included(desk.Clients()).FindAll(w=>ready.ContainsKey(w.Key) &&
                w.Started==ready[w.Key].Started);
            var previous=ready.ToDictionary(p=>p.Key,p=>p.Value.Previous);
            var expected=single?ready.ToDictionary(p=>p.Key,p=>p.Value.Name):null;
            var timings=ready.ToDictionary(p=>p.Key,p=>p.Value.Timing);
            var results=Dispatch(live,previous,expected:expected,authorized:()=>single==IndividualMode(timer),automaticStops:timings);
            foreach(var pair in ready) {
                Result result;
                ScheduleStop(pair.Key,pair.Value,results.TryGetValue(pair.Key,out result)?result:Result.Canceled);
            }
            return true;
        }
        List<PlayerRow> TimedPlayers()
        {
            var rows=board.Players();
            if(pending.Count>0) rows.RemoveAll(row=>pending.ContainsKey(row.Key));
            return rows;
        }
        internal bool CheckReactivation(Reactivation timer,Func<bool?> request)
        {
            if(timer==null || !timer.Enabled) return false;
            if(pending.Count>0 && !timer.Individual) return false;
            var rows=TimedPlayers();
            int ticket;
            List<PlayerRow> targets;
            if(!timer.Due(rows,out ticket,out targets)) return false;
            var live=board.Included(desk.Clients());
            var names=(targets??rows).ToDictionary(p=>p.Key,p=>p.Name);
            if(targets!=null) {
                live.RemoveAll(w=>!targets.Any(row=>w.Key==row.Key && w.Started==row.Started));
                if(live.Count==0) return true;
            } else if(live.Count!=names.Count || live.Any(w=>!names.ContainsKey(w.Key))) {
                timer.Reset();
                log("As janelas mudaram. A reativação aguarda uma nova leitura.");
                return true;
            }
            Func<bool> allowed=()=>timer.Valid(ticket) && !token.IsCancellationRequested &&
                (request==null || !request().HasValue);
            if(!allowed()) return false;
            log(targets==null?"Tempo de PvP inativo concluído. Reativando em "+live.Count+" janela(s).":
                "Prazo individual concluído • "+String.Join(", ",live.Select(w=>names[w.Key]))+".");
            var results=Dispatch(live,null,true,false,names,allowed);
            int ok=results.Values.Count(r=>r==Result.Done || r==Result.Active);
            log("Temporizador • PvP ativo confirmado em "+ok+" de "+live.Count+" janela(s).");
            return true;
        }

        internal void Run(Func<bool?> request=null,Action completed=null,Func<bool> identify=null,
            Reactivation timer=null,Func<PlayerRow> individual=null)
        {
            var windows=new List<Client>();
            monitorTimer=timer;
            DateTime refresh=DateTime.MinValue;
            bool starting=true;
            int index=0;
            pending.Clear();
            while(!token.IsCancellationRequested) {
                if(DateTime.Now>=refresh) {
                    windows=Reconcile();
                    if(starting) {
                        starting=false;
                        ResumePanels(windows);
                    }
                    refresh=DateTime.Now.AddSeconds(3);
                    status(windows.Count==0?"Aguardando uma janela incluída no Vigia":"Monitorando mortes PvP nas janelas incluídas");
                }
                var zeroRoots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var entry in logs) {
                    if(entry.Value.Poll(DateTime.Now)) zeroRoots.Add(entry.Key);
                    string last;
                    if(!logStates.TryGetValue(entry.Key,out last) || last!=entry.Value.Status) {
                        logStates[entry.Key]=entry.Value.Status;
                        log(entry.Value.Status+".");
                    }
                }
                bool zero=zeroRoots.Count!=0;
                verifyingDeath=zero;
                bool? manual=request==null ? null : request();
                // O log já foi lido. Atender o botão liberado ou a retentativa vencida
                // antes de outra varredura, sem descartar o aviso deste ciclo.
                if(pending.Count>0) PruneStops(windows,timer);
                bool retried=false;
                if(zero || !manual.HasValue) {
                    CheckPendingCombat();
                    retried=RetryStops(timer);
                }
                string notice=null,source=null;
                if(!zero && !manual.HasValue && !retried && windows.Count>0) {
                    var candidate=windows[index++%windows.Count];
                    try {
                        PendingStop job;
                        if(board.Included(candidate) && (!pending.TryGetValue(candidate.Key,out job) || job.Combat==null))
                            notice=VisualCheck(candidate);
                        if(notice!=null) source=candidate.Key;
                    }
                    catch(OperationCanceledException) { throw; }
                    catch(Exception e) { log("Falha ao ler imagem • "+e.Message); }
                }
                if(zero || notice!=null) {
                    verifyingDeath=true;
                    log(zero?"Vida zero no log. Conferindo os painéis.":"Novo aviso na imagem. Conferindo o contador.");
                    windows=Reconcile();
                    var victims=IndividualMode(timer)?new Dictionary<string,string>():null;
                    var scan=zero && victims!=null?windows.FindAll(w=>zeroRoots.Contains(w.Root)):windows;
                    bool death;
                    BeginInteraction();
                    try {
                        death=Probe(scan,true,zero,source,notice,victims:victims);
                        if(!death) {
                            for(int left=1300;left>0;) {
                                int pause=CheckPendingCombat()?100:left;
                                desk.Wait(pause);
                                left-=pause;
                            }
                            if(source!=null && history.ContainsKey(source)) history[source].Feed.Remove(notice);
                            death=Probe(scan,true,zero,source,notice,victims:victims);
                        }
                        verifyingDeath=false;
                        if(death) StopAfterDeath(scan,victims,timer);
                    } finally { verifyingDeath=false; EndInteraction(); }
                    if(death) {
                        if(request!=null && request().HasValue) {
                            log("A morte PvP teve prioridade sobre o comando manual.");
                            if(completed!=null) completed();
                        }
                    } else log("Sem confirmação de morte PvP. Nenhum pedido enviado.");
                    refresh=DateTime.MinValue;
                } else if(manual.HasValue) {
                    // Serializa o uso do mouse e evita que uma tentativa antiga desfaça o comando.
                    var target=individual==null?null:individual();
                    if(timer!=null && (!timer.Individual || manual.Value))
                        timer.ResetFor(target==null?null:target.Key);
                    if(manual.Value) {
                        if(target==null) pending.Clear();
                        else pending.Remove(target.Key);
                    }
                    try { Manual(manual.Value,target); }
                    finally { if(completed!=null) completed(); }
                    refresh=DateTime.MinValue;
                } else if(retried) {
                    refresh=DateTime.MinValue;
                } else if(identify!=null && identify()) {
                    Identify(true);
                    refresh=DateTime.MinValue;
                } else if(windows.Any(w=>!pending.ContainsKey(w.Key) && Due(w))) {
                    Probe(windows.FindAll(w=>!pending.ContainsKey(w.Key)),false,false);
                    refresh=DateTime.MinValue;
                } else if(CheckReactivation(timer,request)) {
                    refresh=DateTime.MinValue;
                }
                if(IndividualMode(timer) && timer.Enabled) timer.Track(TimedPlayers());
                desk.Wait(pending.Values.Any(job=>job.Combat!=null)?100:275);
            }
        }
    }
}
