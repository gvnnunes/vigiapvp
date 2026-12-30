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
            internal bool WrongCharacter;
            internal Func<bool> Authorized;
            internal int Unreadable;
            internal readonly Stopwatch LastFocus=Stopwatch.StartNew();
        }

        internal Guard(IDesktop desktop,ScreenText ocr,Action<string> tell,Action<string> update,CancellationToken cancel,Board display=null)
        {
            desk=desktop; reader=new Reading(ocr); log=tell; status=update; token=cancel;
            board=display ?? new Board();
        }
        bool Click(Client w,Bitmap b,Rectangle box)
        {
            return board.Included(w) && desk.Click(w,b,box);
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
        Bitmap GrabForPvP(Client w,out Rectangle hud,Func<bool> authorized=null)
        {
            Bitmap frame=desk.Grab(w,false);
            try {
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
                    hud=ReadHud(w,frame);
                    if(!hud.IsEmpty || !Vision.FindPanel(frame).IsEmpty) break;
                }
                return frame;
            } catch {
                if(frame!=null) frame.Dispose();
                throw;
            }
        }

        Bitmap Open(Client w,Bitmap current,Rectangle hud,out Rectangle panel,out bool owned)
        {
            owned=false;
            panel=Vision.FindPanel(current);
            if(!panel.IsEmpty) return (Bitmap)current.Clone();
            if(hud.IsEmpty || !Click(w,current,hud)) return null;
            for(int i=0;i<6;i++) {
                if(i>0) desk.Wait(i<3?140:250);
                var image=desk.Grab(w,false);
                if(image==null) continue;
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
                    var sample=new Sample {Name=info.Name,Count=info.Deaths,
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

        Result ChangeMode(Attempt attempt,bool enable,bool onlyCheck,bool manual)
        {
            Client w=attempt.Window;
            if(!board.Included(w)) return Result.Canceled;
            if(!desk.Focus(w)) { attempt.Failure="Sem foco na janela"; return Result.Blocked; }
            Ring target=enable?Ring.Red:Ring.Blue;
            Result unchanged=enable?Result.Active:Result.Inactive;
            Rectangle hud;
            using (var current=GrabForPvP(w,out hud,attempt.Authorized)) {
                if (current==null) { attempt.Failure="Sem imagem da janela"; return Result.Blocked; }
                var ring=Reading.ColorOf(current,hud);
                if(ring!=Ring.Unknown) board.Observe(w,null,ring);
                if(ring==target && !board.HasRemovedNames) {
                    if(attempt.OpenedHere) CloseOwned(w,attempt.Panel);
                    return unchanged;
                }
                Rectangle p;
                bool owned;
                using(var frame=Open(w,current,hud,out p,out owned)) {
                    if (frame==null) {
                        attempt.Failure=hud.IsEmpty?"Espadas não localizadas":"Painel PvP não abriu";
                        return Result.Blocked;
                    }
                    owned|=attempt.OpenedHere;
                    var info=reader.Panel(frame,p);
                    // O título pode surgir antes do botão durante a abertura.
                    if((!enable && !info.Queued && !info.InCombat && info.Enable.IsEmpty && info.Disable.IsEmpty) ||
                        ((attempt.ScheduledName!=null || board.HasRemovedNames) && info.Name.Length==0)) {
                        desk.Wait(180);
                        using(var extra=desk.Grab(w,false)) {
                            var again=Vision.FindPanel(extra);
                            if(!again.IsEmpty && Math.Abs(again.X-p.X)<=3 && Math.Abs(again.Y-p.Y)<=3) {
                                var retry=reader.Panel(extra,again);
                                if(info.Name.Length==0 || String.Equals(info.Name,retry.Name,StringComparison.OrdinalIgnoreCase))
                                    info=retry;
                            }
                        }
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
                    board.Observe(w,info.Name,Reading.Resolve(ring,info));
                    if(!board.Included(w)) return Result.Canceled;
                    if(ring==target) {
                        if(owned) CloseOwned(w,p);
                        return unchanged;
                    }
                    attempt.LastFocus.Restart();
                    Sample old;
                    // Uma ação manual não deve apagar uma morte ainda não processada pelo monitor.
                    if(!manual && !enable && history.TryGetValue(w.Key,out old) &&
                        String.Equals(info.Name,old.Name,StringComparison.OrdinalIgnoreCase)
                        && info.Deaths.HasValue) old.Count=info.Deaths;
                    Rectangle button=enable?info.Enable:info.Disable;
                    if(!enable && !onlyCheck && info.InCombat) return Result.InCombat;
                    bool reached=enable ? (info.InCombat || !info.Disable.IsEmpty) : info.Inactive;
                    if(reached || info.Queued || onlyCheck || button.IsEmpty) {
                        if(owned) CloseOwned(w,p);
                        if(reached) return unchanged;
                        if(info.Queued) return Result.Queued;
                        return onlyCheck ? Result.Unconfirmed : Result.Missed;
                    }
                    if(!enable) {
                        // A contagem pode recomeçar enquanto o OCR está sendo executado.
                        using(var fresh=desk.Grab(w,false)) {
                            if(fresh==null) { attempt.Failure="Perda de foco ou imagem"; return Result.Blocked; }
                            var actual=Vision.FindPanel(fresh);
                            if(actual.IsEmpty || Math.Abs(actual.X-p.X)>3 || Math.Abs(actual.Y-p.Y)>3)
                                return Result.Missed;
                            if(Vision.InCombat(fresh,actual)) return Result.InCombat;
                            Rectangle ready=Vision.FindDisable(fresh,actual);
                            if(ready.IsEmpty || board.HasRemovedNames) {
                                var check=reader.Panel(fresh,actual);
                                if(board.HasRemovedNames && (check.Name.Length==0 ||
                                    !String.Equals(attempt.Name,check.Name,StringComparison.OrdinalIgnoreCase))) {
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
                            if(ready.IsEmpty) return Result.Missed;
                            if(!CanSend(attempt)) return Result.Canceled;
                            if(!Click(w,fresh,ready)) { attempt.Failure="Clique bloqueado ou imagem mudou"; return Result.Missed; }
                        }
                    } else {
                        if(!CanSend(attempt)) {
                            if(owned) CloseOwned(w,p);
                            return Result.Canceled;
                        }
                        if(!Click(w,frame,button)) return Result.Missed;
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
                }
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
            bool enable=false,bool manual=false,Dictionary<string,string> expected=null,Func<bool> authorized=null)
        {
            var results=new Dictionary<string,Result>();
            var waiting=new List<Attempt>();
            desk.Begin();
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
                    bool onlyCheck=prior==Result.Queued || prior==Result.Unconfirmed;
                    var result=AttemptMode(attempt,enable,onlyCheck,manual);
                    if(!board.Included(w)) continue;
                    results[w.Key]=result;
                    if(result==Result.InCombat) waiting.Add(attempt);
                    if(waiting.Count>0) CheckCombat(waiting,results,manual);
                }
                while(waiting.Count>0) {
                    status("Aguardando o fim do combate • "+waiting.Count+" janela(s) • F8 para parar");
                    desk.Wait(100);
                    CheckCombat(waiting,results,manual);
                }
            } catch(OperationCanceledException) {
                foreach(var work in waiting)
                    board.Record(work.Window,work.Name,enable,manual,Result.Canceled,false);
                throw;
            } finally { desk.End(); }
            return results;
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
                if(!enable && (result==Result.Blocked || result==Result.Missed) &&
                    !attempt.WrongCharacter && board.Included(w)) {
                    log(w.Label+" • "+(attempt.Failure??"Botão não reconhecido")+". Conferindo novamente.");
                    desk.Wait(230);
                    attempt.Failure=null;
                    result=ChangeMode(attempt,enable,onlyCheck,manual);
                }
            }
            catch(OperationCanceledException) {
                if(!returning) board.Record(w,attempt.Name,enable,manual,Result.Canceled,false);
                throw;
            }
            catch(Exception e) { log(w.Label+" • "+e.Message); result=Result.Blocked; }
            if(!board.Included(w)) return Result.Canceled;
            board.Record(w,attempt.Name,enable,manual,result,onlyCheck,attempt.Failure);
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
                    if(Vision.InCombat(b,attempt.Panel)) { attempt.Unreadable=0; return false; }
                    if(!Vision.FindDisable(b,attempt.Panel).IsEmpty) return true;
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
                    if(!board.Included(attempt.Window)) {
                        waiting.Remove(attempt);
                        results.Remove(attempt.Window.Key);
                        continue;
                    }
                    if(!NeedsFocus(attempt)) continue;
                    attempt.Unreadable=0;
                    result=AttemptMode(attempt,false,false,manual);
                } catch(OperationCanceledException) { throw; }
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
            string source=null,string notice=null,bool force=false)
        {
            string reason=null;
            desk.Begin();
            try {
                foreach(var w in clients.OrderBy(c=>Priority(c,source))) {
                    token.ThrowIfCancellationRequested();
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
                    if(reason!=null && board.Included(w)) break;
                    reason=null;
                }
            } finally { desk.End(); }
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
        internal bool CheckReactivation(Reactivation timer,Func<bool?> request)
        {
            if(timer==null || !timer.Enabled) return false;
            var rows=board.Players();
            int ticket;
            if(!timer.Due(rows,out ticket)) return false;
            var live=board.Included(desk.Clients());
            var names=rows.ToDictionary(p=>p.Key,p=>p.Name);
            if(live.Count!=names.Count || live.Any(w=>!names.ContainsKey(w.Key))) {
                timer.Reset();
                log("As janelas mudaram. A reativação aguarda uma nova leitura.");
                return true;
            }
            Func<bool> allowed=()=>timer.Valid(ticket) && !token.IsCancellationRequested &&
                (request==null || !request().HasValue);
            if(!allowed()) return false;
            log("Tempo de PvP inativo concluído. Reativando em "+live.Count+" janela(s).");
            var results=Dispatch(live,null,true,false,names,allowed);
            int ok=results.Values.Count(r=>r==Result.Done || r==Result.Active);
            log("Temporizador • PvP ativo confirmado em "+ok+" de "+live.Count+" janela(s).");
            return true;
        }

        internal void Run(Func<bool?> request=null,Action completed=null,Func<bool> identify=null,
            Reactivation timer=null,Func<PlayerRow> individual=null)
        {
            var windows=new List<Client>();
            DateTime refresh=DateTime.MinValue, retry=DateTime.MaxValue;
            bool starting=true;
            int round=0,index=0;
            Dictionary<string,Result> pending=null;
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
                bool zero=false;
                foreach(var entry in logs) {
                    zero|=entry.Value.Poll(DateTime.Now);
                    string last;
                    if(!logStates.TryGetValue(entry.Key,out last) || last!=entry.Value.Status) {
                        logStates[entry.Key]=entry.Value.Status;
                        log(entry.Value.Status+".");
                    }
                }
                string notice=null,source=null;
                if(!zero && windows.Count>0) {
                    var candidate=windows[index++%windows.Count];
                    try {
                        if(board.Included(candidate)) notice=VisualCheck(candidate);
                        if(notice!=null) source=candidate.Key;
                    }
                    catch(OperationCanceledException) { throw; }
                    catch(Exception e) { log("Falha ao ler imagem • "+e.Message); }
                }
                bool? manual=request==null ? null : request();
                if(zero || notice!=null) {
                    log(zero?"Vida zero no log. Conferindo os painéis.":"Novo aviso na imagem. Conferindo o contador.");
                    windows=Reconcile();
                    bool death=Probe(windows,true,zero,source,notice);
                    if(!death) {
                        desk.Wait(1300);
                        if(source!=null && history.ContainsKey(source)) history[source].Feed.Remove(notice);
                        death=Probe(windows,true,zero,source,notice);
                    }
                    if(death) {
                        if(timer!=null) timer.Reset();
                        pending=Dispatch(board.Included(desk.Clients()),null);
                        round=0;
                        retry=DateTime.Now.AddSeconds(6);
                        if(request!=null && request().HasValue) {
                            log("A morte PvP teve prioridade sobre o comando manual.");
                            if(completed!=null) completed();
                        }
                    } else log("Sem confirmação de morte PvP. Nenhum pedido enviado.");
                    refresh=DateTime.MinValue;
                } else if(manual.HasValue) {
                    // Serializa o uso do mouse e evita que uma tentativa antiga desfaça o comando.
                    if(timer!=null) timer.Reset();
                    var target=individual==null?null:individual();
                    if(manual.Value && pending!=null) {
                        if(target==null) pending=null;
                        else pending.Remove(target.Key);
                    }
                    try { Manual(manual.Value,target); }
                    finally { if(completed!=null) completed(); }
                    refresh=DateTime.MinValue;
                } else if(pending!=null && DateTime.Now>=retry && pending.Values.Any(Pending)) {
                    pending=Dispatch(board.Included(desk.Clients()),pending);
                    round++;
                    if(round>=2) {
                        if(pending.Values.Any(Pending)) log("Verifique as janelas pendentes. O programa não confirmou o desligamento em todas.");
                        pending=null;
                    } else retry=DateTime.Now.AddSeconds(28);
                    refresh=DateTime.MinValue;
                } else if(identify!=null && identify()) {
                    Identify(true);
                    refresh=DateTime.MinValue;
                } else if(windows.Any(Due)) {
                    Probe(windows,false,false);
                    refresh=DateTime.MinValue;
                } else if((pending==null || !pending.Values.Any(Pending)) && CheckReactivation(timer,request)) {
                    refresh=DateTime.MinValue;
                }
                desk.Wait(275);
            }
        }
    }
}
