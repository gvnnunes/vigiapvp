using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Vigia
{
    // Um ciclo para o grupo inteiro. O relógio não depende de mudanças na hora do Windows.
    internal sealed class Reactivation
    {
        readonly object gate=new object();
        readonly Func<TimeSpan> now;
        bool enabled,used,editing,counting;
        int minutes=Preferences.DefaultMinutes, generation;
        string group="",state="";
        TimeSpan? deadline;

        public Reactivation(Func<TimeSpan> clock=null)
        {
            var watch=Stopwatch.StartNew();
            now=clock ?? (()=>watch.Elapsed);
        }
        public bool Enabled { get { lock(gate) return enabled; } }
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
        public void Configure(bool active,int delay)
        {
            lock(gate) {
                enabled=active && delay>=1 && delay<=Preferences.MaxMinutes;
                minutes=delay;
                Reset();
            }
        }
        public void Reset()
        {
            lock(gate) {
                generation++;
                deadline=null; used=false; counting=false; group="";
                state=enabled?"Aguardando leitura das contas":"Reativação desligada";
            }
        }
        public bool Valid(int ticket)
        {
            lock(gate) return enabled && !editing && used && ticket==generation;
        }
        public bool Due(List<PlayerRow> rows,out int ticket)
        {
            lock(gate) {
                ticket=0;
                counting=false;
                if(!enabled) return false;
                string id=String.Join("|",rows.OrderBy(p=>p.Key).Select(p=>p.Key+"/"+p.Name.ToUpperInvariant()));
                if(group!=id) { Reset(); group=id; }
                if(rows.Count==0) { state="Aguardando o jogo"; return false; }
                if(rows.Any(p=>p.Mode==Ring.Red)) {
                    if(deadline.HasValue || used) { Reset(); group=id; }
                    state="Aguardando todos os PvPs inativos";
                    return false;
                }
                if(used) { state="Rodada concluída • consulte o histórico"; return false; }
                if(rows.Any(p=>String.IsNullOrWhiteSpace(p.Name) || p.Mode!=Ring.Blue ||
                    p.Misses>0 || p.Candidate!=Ring.Unknown || p.Seen==default(DateTime))) {
                    state="Aguardando confirmação das contas";
                    return false;
                }
                if(editing) return false;
                var time=now();
                if(!deadline.HasValue) deadline=time.Add(TimeSpan.FromMinutes(minutes));
                int seconds=(int)Math.Ceiling((deadline.Value-time).TotalSeconds);
                if(seconds>0) {
                    counting=true;
                    state=String.Format("Reativação em {0:00}:{1:00}:{2:00}",seconds/3600,seconds/60%60,seconds%60);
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
