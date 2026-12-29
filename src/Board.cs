using System;
using System.Collections.Generic;
using System.Linq;

namespace Vigia
{
    internal sealed class PlayerRow
    {
        public string Key, Name="", Detail="Aguardando leitura";
        public int Pid;
        public Ring Mode;
        public DateTime Seen;
        internal Ring Candidate;
        internal int Misses;
        internal PlayerRow Copy() { return (PlayerRow)MemberwiseClone(); }
    }

    // Uma linha por instância do cliente, mesmo antes de o painel fornecer o nome.
    // O estado que aparece na tela nunca é usado como autorização para clicar.
    internal sealed class Board
    {
        readonly Dictionary<string,PlayerRow> players=new Dictionary<string,PlayerRow>();
        // Os nomes sobrevivem ao fechamento do jogo. A associação com uma janela é temporária.
        readonly SortedSet<string> removedNames=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,PlayerRow> removed=new Dictionary<string,PlayerRow>();
        readonly List<Entry> timeline;
        readonly Journal journal;
        readonly Action<string> tell;
        readonly Action<string> identified;
        readonly object gate=new object();
        const int Capacity=300;
        int version, historyVersion;

        public Board(Journal store=null,Action<string> diagnostic=null,RestartInfo restart=null,Action<string> onName=null)
        {
            identified=onName;
            if(restart!=null) foreach(var row in restart.Removed) {
                if(row.Name.Length>0) removedNames.Add(row.Name);
                if(!String.IsNullOrEmpty(row.Key)) removed[row.Key]=row.Copy();
            }
            journal=store;
            tell=diagnostic;
            timeline=store==null?new List<Entry>():store.Recent(Capacity);
            if(store!=null && store.Error.Length>0 && tell!=null) tell(store.Error);
        }
        public int Version { get { lock(gate) return version; } }
        public int HistoryVersion { get { lock(gate) return historyVersion; } }
        public bool HasRemovedNames { get { lock(gate) return removedNames.Count>0; } }
        public bool ExcludedName(string name) { lock(gate) return !String.IsNullOrEmpty(name) && removedNames.Contains(name); }
        public bool Included(Client client) { lock(gate) return !removed.ContainsKey(client.Key); }
        public List<Client> Included(List<Client> windows)
        {
            lock(gate) return windows.FindAll(w=>!removed.ContainsKey(w.Key));
        }
        public List<PlayerRow> Removed()
        {
            lock(gate) {
                var rows=new List<PlayerRow>();
                foreach(var name in removedNames) {
                    var active=removed.Values.FirstOrDefault(r=>String.Equals(r.Name,name,StringComparison.OrdinalIgnoreCase));
                    rows.Add(new PlayerRow {Name=name, Key=active==null?null:active.Key, Pid=active==null?0:active.Pid});
                }
                rows.AddRange(removed.Values.Where(r=>r.Name.Length==0).OrderBy(r=>r.Pid).Select(r=>r.Copy()));
                return rows;
            }
        }
        void RemoveWindow(PlayerRow row)
        {
            removed[row.Key]=row;
            players.Remove(row.Key);
            version++;
        }
        bool Ignore(Client w,string name)
        {
            if(removed.ContainsKey(w.Key)) return true;
            if(String.IsNullOrEmpty(name) || !removedNames.Contains(name)) return false;
            RemoveWindow(new PlayerRow { Key=w.Key,Pid=w.Pid,Name=name });
            if(tell!=null) tell(name+" está em Fora do Vigia. Janela ignorada.");
            return true;
        }
        public bool Exclude(PlayerRow selected)
        {
            lock(gate) {
                PlayerRow row;
                if(!players.TryGetValue(selected.Key,out row) || row.Name!=selected.Name) return false;
                if(row.Name.Length==0) RemoveWindow(row);
                else {
                    removedNames.Add(row.Name);
                    foreach(var match in players.Values.Where(p=>String.Equals(p.Name,row.Name,
                        StringComparison.OrdinalIgnoreCase)).ToArray()) RemoveWindow(match);
                }
                return true;
            }
        }
        public bool Restore(PlayerRow item)
        {
            lock(gate) {
                if(item.Name.Length>0) {
                    if(!removedNames.Remove(item.Name)) return false;
                    foreach(var key in removed.Where(p=>String.Equals(p.Value.Name,item.Name,
                        StringComparison.OrdinalIgnoreCase)).Select(p=>p.Key).ToArray()) removed.Remove(key);
                } else {
                    PlayerRow found;
                    if(!removed.TryGetValue(item.Key,out found) || found.Name.Length!=0) return false;
                    removed.Remove(item.Key);
                }
                version++;
                return true;
            }
        }
        public List<PlayerRow> Players()
        {
            lock(gate) return players.Values.OrderBy(p=>p.Pid).Select(p=>p.Copy()).ToList();
        }
        public List<Entry> Events() { lock(gate) return new List<Entry>(timeline); }
        PlayerRow Row(Client client)
        {
            PlayerRow r;
            if(!players.TryGetValue(client.Key,out r)) {
                r=new PlayerRow {Key=client.Key,Pid=client.Pid};
                players.Add(client.Key,r);
                version++;
            }
            return r;
        }
        public List<Client> Sync(List<Client> clients,bool recheckNames=false)
        {
            lock(gate) {
                var live=new HashSet<string>(clients.Select(c=>c.Key));
                foreach(var key in removed.Where(p=>!live.Contains(p.Key) || (recheckNames && p.Value.Name.Length>0))
                    .Select(p=>p.Key).ToArray()) {
                    removed.Remove(key);
                    version++;
                }
                foreach(string key in players.Keys.Where(k=>!live.Contains(k)).ToArray()) {
                    players.Remove(key);
                    version++;
                }
                var included=clients.FindAll(w=>!removed.ContainsKey(w.Key));
                foreach(Client client in included) Row(client);
                return included;
            }
        }
        public void Detail(Client w,string detail)
        {
            lock(gate) {
                if(removed.ContainsKey(w.Key)) return;
                var r=Row(w);
                if(r.Detail!=detail) { r.Detail=detail; version++; }
            }
        }
        void Save(PlayerRow row,bool enable,string origin,string result)
        {
            var e=new Entry { Time=DateTime.Now,Pid=row.Pid,Name=row.Name,Enable=enable,
                Origin=origin,Outcome=result };
            timeline.Insert(0,e);
            if(timeline.Count>Capacity) timeline.RemoveAt(Capacity);
            historyVersion++;
            if(journal!=null && !journal.Append(e) && tell!=null) tell(journal.Error);
        }
        public void Observe(Client w,string name,Ring mode,string detail=null,bool passive=false)
        {
            lock(gate) {
                if(Ignore(w,name)) return;
                var r=Row(w);
                if(!String.IsNullOrEmpty(name) && !String.Equals(r.Name,name,StringComparison.OrdinalIgnoreCase)) {
                    if(r.Name.Length>0) { r.Mode=Ring.Unknown; r.Seen=default(DateTime); }
                    r.Name=name;
                    if(identified!=null) identified(name);
                    r.Candidate=Ring.Unknown;
                }
                if(mode==Ring.Unknown) {
                    r.Candidate=Ring.Unknown;
                    if(!passive || ++r.Misses>=2) {
                        r.Mode=Ring.Unknown;
                        r.Detail=detail ?? "Sem leitura recente";
                    }
                    version++;
                    return;
                }
                r.Misses=0;
                // Duas leituras consecutivas antes de registrar uma mudança externa.
                if(passive && r.Mode!=Ring.Unknown && r.Mode!=mode) {
                    if(r.Candidate!=mode) {
                        r.Candidate=mode;
                        r.Detail="Conferindo mudança";
                        version++;
                        return;
                    }
                    Save(r,mode==Ring.Red,"Observada","Mudança detectada");
                    r.Detail="Mudança detectada";
                } else if(passive && (r.Detail=="Sem leitura recente" || r.Detail=="Conferindo mudança" ||
                    r.Detail=="Aguardando leitura")) r.Detail=r.Name.Length==0?"Nome pendente":"Leitura pelo ícone";
                r.Candidate=Ring.Unknown;
                r.Mode=mode;
                r.Seen=DateTime.Now;
                if(detail!=null) r.Detail=detail;
                version++;
            }
        }
        public void Record(Client w,string name,bool enable,bool manual,Result result,bool verifying,string failure=null)
        {
            lock(gate) {
                if(Ignore(w,name)) return;
                var r=Row(w);
                if(!String.IsNullOrEmpty(name)) {
                    r.Name=name;
                    if(identified!=null) identified(name);
                }
                string outcome;
                bool record=true;
                switch(result) {
                    case Result.Active:
                    case Result.Inactive:
                        record=verifying;
                        outcome=verifying?"Confirmado depois":(enable?"Já estava ativo":"Já estava inativo");
                        break;
                    case Result.Done: outcome="Confirmado"; break;
                    case Result.InCombat: outcome="Aguardando fim do combate"; record=false; break;
                    case Result.Canceled: outcome="Interrompido"; break;
                    case Result.Queued: outcome="Aguardando servidor"; record=!verifying; break;
                    case Result.Unconfirmed: outcome="Sem confirmação"; record=!verifying; break;
                    case Result.Missed: outcome=failure??"Botão não reconhecido"; break;
                    default: outcome=failure??"Janela indisponível"; break;
                }
                if(result==Result.Done || result==Result.Active || result==Result.Inactive) {
                    r.Mode=enable?Ring.Red:Ring.Blue;
                    r.Seen=DateTime.Now;
                    r.Misses=0;
                    r.Candidate=Ring.Unknown;
                } else if(result==Result.Blocked || result==Result.Unconfirmed) {
                    r.Mode=Ring.Unknown;
                }
                r.Detail=result==Result.Done?(enable?"Ativação confirmada":"Desativação confirmada"):outcome;
                version++;
                if(record) Save(r,enable,manual?"Manual":enable?"Temporizador":"Automática",outcome);
            }
        }
    }
}
