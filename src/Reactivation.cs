using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Vigia
{
    // Os dois modos usam o mesmo relógio monotônico. Uma janela reutilizada
    // por outro personagem ou processo nunca recebe o prazo do anterior.
    internal sealed class Reactivation
    {
        sealed class Countdown
        {
            internal string Name;
            internal long Started;
            internal TimeSpan Deadline;
            internal bool Used;

            internal bool Matches(PlayerRow row)
            {
                return row.Started==Started && String.Equals(row.Name,Name,StringComparison.OrdinalIgnoreCase);
            }
        }
        readonly Dictionary<string,Countdown> timers=new Dictionary<string,Countdown>();
        readonly object gate=new object();
        readonly Func<TimeSpan> now;
        bool enabled,used,editing,counting,individual;
        int minutes=Preferences.DefaultMinutes, generation;
        string group="",state="";
        TimeSpan? deadline;

        public Reactivation(Func<TimeSpan> clock=null)
        {
            var watch=Stopwatch.StartNew();
            now=clock ?? (()=>watch.Elapsed);
        }
        public bool Enabled { get { lock(gate) return enabled; } }
        public bool Individual { get { lock(gate) return individual; } }
        public bool CountingDown { get { lock(gate) return counting && !editing; } }
        // Não autorizar cliques com o prazo antigo enquanto o usuário digita outro valor.
        public bool Editing
        {
            set { lock(gate) {
                if(value && !editing) generation++;
                editing=value;
            } }
        }
        public string Status { get { lock(gate) return state; } }
        public void Configure(bool active,int delay,bool individual=false)
        {
            lock(gate) {
                enabled=active && delay>=1 && delay<=Preferences.MaxMinutes;
                this.individual=individual;
                minutes=delay;
                Reset();
            }
        }
        public void Reset()
        {
            lock(gate) {
                generation++;
                deadline=null; used=false; counting=false; group="";
                timers.Clear();
                state=enabled?"Aguardando leitura das contas":"Reativação desligada";
            }
        }
        public void ResetFor(string key)
        {
            lock(gate) {
                if(!individual || key==null) Reset();
                else timers.Remove(key);
            }
        }
        static bool Confirmed(PlayerRow p)
        {
            return !String.IsNullOrWhiteSpace(p.Name) && p.Mode==Ring.Blue &&
                p.Misses==0 && p.Candidate==Ring.Unknown && p.Seen!=default(DateTime);
        }
        static string Format(TimeSpan remaining)
        {
            int seconds=Math.Max(0,(int)Math.Ceiling(remaining.TotalSeconds));
            return String.Format("{0:00}:{1:00}:{2:00}",seconds/3600,seconds/60%60,seconds%60);
        }
        public string Remaining(PlayerRow row)
        {
            lock(gate) {
                Countdown timer;
                if(!individual || !enabled || editing || !Confirmed(row) ||
                    !timers.TryGetValue(row.Key,out timer) || !timer.Matches(row) || timer.Used) return "";
                return Format(timer.Deadline-now());
            }
        }
        // Atualizar os prazos já no ciclo que confirmou o desligamento, mesmo que
        // haja outra janela aguardando nova tentativa. Só Due autoriza o envio.
        internal void Track(List<PlayerRow> rows)
        {
            lock(gate) {
                if(individual && enabled) UpdateTimers(rows,null);
            }
        }
        void UpdateTimers(List<PlayerRow> rows,List<PlayerRow> due)
        {
            var time=now();
            var live=new HashSet<string>(rows.Select(p=>p.Key));
            foreach(string key in timers.Keys.Where(k=>!live.Contains(k)).ToArray()) timers.Remove(key);
            TimeSpan? next=null;
            int waiting=0;
            foreach(var row in rows) {
                Countdown timer;
                if(timers.TryGetValue(row.Key,out timer) && (!timer.Matches(row) || row.Mode==Ring.Red)) {
                    timers.Remove(row.Key);
                    timer=null;
                }
                // Uma leitura incerta preserva o prazo, mas nunca libera um clique.
                if(editing || !Confirmed(row)) continue;
                if(timer==null) {
                    timer=new Countdown {Name=row.Name, Started=row.Started,
                        Deadline=time.Add(TimeSpan.FromMinutes(minutes))};
                    timers.Add(row.Key,timer);
                }
                if(timer.Used) continue;
                if(time>=timer.Deadline && due!=null) {
                    timer.Used=true;
                    due.Add(row);
                    continue;
                }
                waiting++;
                if(!next.HasValue || timer.Deadline<next.Value) next=timer.Deadline;
            }
            counting=waiting>0;
            state=next.HasValue?"Próxima em "+Format(next.Value-time)+"  •  "+waiting+" em espera":
                due!=null && due.Count>0?"Reativando PvP individual…":
                rows.Count==0?"Aguardando o jogo":
                rows.Any(p=>p.Mode!=Ring.Red && !Confirmed(p))?"Aguardando confirmação do PvP":
                timers.Count>0?"Rodada concluída • consulte o histórico":"Aguardando um personagem sem PvP";
        }
        public bool Valid(int ticket)
        {
            lock(gate) return enabled && !editing && used && ticket==generation;
        }
        public bool Due(List<PlayerRow> rows,out int ticket)
        {
            List<PlayerRow> targets;
            return Due(rows,out ticket,out targets);
        }
        public bool Due(List<PlayerRow> rows,out int ticket,out List<PlayerRow> targets)
        {
            lock(gate) {
                ticket=0;
                targets=null;
                counting=false;
                if(!enabled) return false;
                if(individual) {
                    targets=new List<PlayerRow>();
                    UpdateTimers(rows,targets);
                    if(targets.Count==0) return false;
                    ticket=++generation;
                    used=true;
                    return true;
                }
                string id=String.Join("|",rows.OrderBy(p=>p.Key).Select(p=>p.Key+"/"+p.Name.ToUpperInvariant()));
                if(group!=id) { Reset(); group=id; }
                if(rows.Count==0) { state="Aguardando o jogo"; return false; }
                if(rows.Any(p=>p.Mode==Ring.Red)) {
                    if(deadline.HasValue || used) { Reset(); group=id; }
                    state="Aguardando todos os PvPs inativos";
                    return false;
                }
                if(used) { state="Rodada concluída • consulte o histórico"; return false; }
                if(rows.Any(p=>!Confirmed(p))) {
                    state="Aguardando confirmação das contas";
                    return false;
                }
                if(editing) return false;
                var time=now();
                if(!deadline.HasValue) deadline=time.Add(TimeSpan.FromMinutes(minutes));
                int seconds=(int)Math.Ceiling((deadline.Value-time).TotalSeconds);
                if(seconds>0) {
                    counting=true;
                    state="Reativação em "+Format(deadline.Value-time);
                    return false;
                }
                used=true;
                ticket=generation;
                state="Reativando o PvP nas contas…";
                return true;
            }
        }
    }
}
