using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Vigia
{
    // Dados do usuário independem da pasta atual, do nome e da versão do executável.
    internal sealed class LocalData
    {
        internal readonly string Folder;
        readonly Action<string> report;
        readonly Func<int,long> started;

        internal LocalData(string profile,string legacy,Action<string> report,Func<int,long> processStart=null)
        {
            this.report=report;
            started=processStart??GameStart;
            try {
                if(String.IsNullOrWhiteSpace(profile) || !Path.IsPathRooted(profile))
                    throw new IOException("O Windows não informou a pasta de dados locais.");
                Folder=Path.Combine(profile,"VigiaPvP");
                Directory.CreateDirectory(Folder);
            } catch(Exception e) {
                report("Não foi possível preparar o cache do Vigia. "+e.Message);
                return;
            }
            Import(legacy,"preferencias.ini","[Reativacao]");
            Import(legacy,"bandeja.ini","[Janela]");
            Import(legacy,"historico-pvp.txt",Journal.Header);
        }

        void Import(string legacy,string name,string header)
        {
            // Uma cópia antiga do programa nunca deve substituir a configuração local.
            string target=Path.Combine(Folder,name);
            if(File.Exists(target) || String.IsNullOrEmpty(legacy)) return;
            string source=Path.Combine(legacy,name);
            if(!File.Exists(source)) return;
            string tmp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
            try {
                using(var reader=new StreamReader(source,Encoding.UTF8,true))
                    if(reader.ReadLine()!=header) return;
                File.Copy(source,tmp);
                File.SetAttributes(tmp,FileAttributes.Normal);
                File.Move(tmp,target);
            } catch(Exception e) {
                report("Não foi possível importar "+name+". "+e.Message);
            } finally {
                if(File.Exists(tmp)) try { File.Delete(tmp); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            }
        }

        static long GameStart(int pid)
        {
            try {
                using(var game=Process.GetProcessById(pid)) {
                    if(String.Equals(game.ProcessName,"Game_x64",StringComparison.OrdinalIgnoreCase))
                        return game.StartTime.ToUniversalTime().Ticks;
                }
            } catch(ArgumentException) { }
              catch(InvalidOperationException) { }
              catch(System.ComponentModel.Win32Exception) { }
            return 0;
        }

        public void SaveRemoved(List<PlayerRow> rows)
        {
            if(Folder==null) return;
            try {
                var text=new StringBuilder("[ForaDoVigia]\r\n");
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var row in rows) {
                    if(row.Name.Length>0) {
                        if(Reading.ValidName(row.Name) && names.Add(row.Name)) text.Append("Nome\t").AppendLine(row.Name);
                        continue;
                    }
                    // Só as janelas sem nome identificado dependem da duração do processo.
                    long start=started(row.Pid);
                    if(start>0) text.Append(start).Append('\t').Append(row.Key).AppendLine("\t");
                }
                Preferences.WriteAtomic(Path.Combine(Folder,"janelas.ini"),text.ToString());
            } catch(Exception e) { report("Não foi possível salvar Fora do Vigia. "+e.Message); }
        }

        public RestartInfo ReadRemoved()
        {
            if(Folder==null) return null;
            try {
                var path=Path.Combine(Folder,"janelas.ini");
                if(!File.Exists(path)) return null;
                var rows=new List<PlayerRow>();
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                bool migrate=false;
                using(var reader=new StreamReader(path,Encoding.UTF8,true)) {
                    if(reader.ReadLine()!="[ForaDoVigia]") return null;
                    string line;
                    while((line=reader.ReadLine())!=null) {
                        if(line.StartsWith("Nome\t",StringComparison.Ordinal)) {
                            var saved=RestartInfo.ParseRow(line);
                            if(saved!=null && names.Add(saved.Name)) rows.Add(saved);
                            continue;
                        }
                        int split=line.IndexOf('\t');
                        long start;
                        if(split<1 || !Int64.TryParse(line.Substring(0,split),out start) || start<=0) continue;
                        var row=RestartInfo.ParseRow(line.Substring(split+1));
                        if(row==null || row.Key==null) continue;
                        if(row.Name.Length>0) {
                            // Importar também personagens que já fecharam o jogo na versão anterior.
                            if(names.Add(row.Name)) rows.Add(new PlayerRow {Name=row.Name});
                            migrate=true;
                        } else if(started(row.Pid)==start) rows.Add(row);
                    }
                }
                if(migrate) SaveRemoved(rows);
                return new RestartInfo(false,rows);
            } catch(Exception e) { report("Não foi possível ler Fora do Vigia. "+e.Message); return null; }
        }
    }
}
