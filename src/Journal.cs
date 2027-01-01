using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Vigia
{
    internal sealed class Entry
    {
        public DateTime Time;
        public string Name;
        public int Pid;
        public bool Enable;
        public string Origin;
        public string Outcome;
        public string Timing;
    }

    internal sealed class Journal
    {
        internal const string Header="Data e hora\tPersonagem\tPID\tAção\tOrigem\tResultado";
        const string DateFormat="dd/MM/yyyy HH:mm:ss.fff";
        // Manter o arquivo de seis colunas legível por versões anteriores.
        const string TimingSeparator="  |  Medição • ";
        static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;
        readonly object gate=new object();
        public string FilePath { get; private set; }
        public string Error { get; private set; }

        public Journal(string folder)
        {
            Error="";
            try { FilePath=Path.GetFullPath(Path.Combine(folder,"historico-pvp.txt")); }
            catch(Exception e) { Error="Pasta do histórico inválida. "+e.Message; }
        }

        // Manter uma linha por ação e impedir fórmulas ao importar o texto em planilhas.
        static string Field(string value,int limit=400)
        {
            if(String.IsNullOrEmpty(value)) return "";
            var clean=new StringBuilder();
            foreach(char c in value) {
                if(clean.Length>=limit) break;
                clean.Append(Char.IsControl(c) || c=='\u2028' || c=='\u2029' || c=='\uFEFF' ? ' ' : c);
            }
            string text=clean.ToString().Trim();
            return text.Length>0 && "'=+-@".IndexOf(text[0])>=0 ? "'"+text : text;
        }

        static string Unquote(string text)
        {
            return text.StartsWith("'",StringComparison.Ordinal) ? text.Substring(1) : text;
        }

        public bool Append(Entry entry)
        {
            lock(gate) {
                if(FilePath==null) return false;
                try {
                    if(entry==null) throw new ArgumentNullException("entry");
                    DateTime time=entry.Time==default(DateTime) ? DateTime.Now : entry.Time;
                    if(time.Kind==DateTimeKind.Utc) time=time.ToLocalTime();
                    string result=Field(entry.Outcome),timing=Field(entry.Timing,300);
                    if(timing.Length>0) result+=TimingSeparator+timing;
                    string line=String.Join("\t",time.ToString(DateFormat,Invariant),Field(entry.Name),
                        entry.Pid.ToString(Invariant),entry.Enable?"Ativar":"Desativar",
                        Field(entry.Origin),result);
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    using(var file=new FileStream(FilePath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read)) {
                        bool empty=file.Length==0;
                        // Uma interrupção na gravação anterior não deve juntar dois registros.
                        if(!empty) file.Seek(-1,SeekOrigin.End);
                        bool separate=!empty && file.ReadByte()!='\n';
                        using(var writer=new StreamWriter(file,new UTF8Encoding(true))) {
                            if(empty) writer.WriteLine(Header);
                            if(separate) writer.WriteLine();
                            writer.WriteLine(line);
                        }
                    }
                    Error="";
                    return true;
                } catch(Exception e) {
                    Error="Falha ao salvar o histórico. "+e.Message;
                    return false;
                }
            }
        }

        public List<Entry> Recent(int limit)
        {
            lock(gate) {
                var tail=new Queue<Entry>();
                if(limit<=0 || FilePath==null) return new List<Entry>();
                Error="";
                try {
                    using(var file=new FileStream(FilePath,FileMode.Open,FileAccess.Read,
                        FileShare.ReadWrite|FileShare.Delete)) {
                        // Incluindo a medição, cada linha ocupa menos de 5 KiB em UTF-8.
                        long start=Math.Max(0,file.Length-(limit+1L)*5120);
                        file.Position=start;
                        using(var reader=new StreamReader(file,Encoding.UTF8,true)) {
                            if(start>0) reader.ReadLine();
                            string line;
                            while((line=reader.ReadLine())!=null) {
                                string[] parts=line.Split('\t');
                                DateTime time;
                                int pid;
                                if(parts.Length!=6 || !DateTime.TryParseExact(parts[0],DateFormat,Invariant,
                                    DateTimeStyles.AssumeLocal,out time) || !Int32.TryParse(parts[2],
                                    NumberStyles.Integer,Invariant,out pid) ||
                                    (parts[3]!="Ativar" && parts[3]!="Desativar")) continue;
                                if(tail.Count==limit) tail.Dequeue();
                                string result=parts[5],timing=null;
                                int split=result.IndexOf(TimingSeparator,StringComparison.Ordinal);
                                if(split>=0) {
                                    timing=Unquote(result.Substring(split+TimingSeparator.Length));
                                    result=result.Substring(0,split);
                                }
                                tail.Enqueue(new Entry { Time=time, Name=Unquote(parts[1]), Pid=pid,
                                    Enable=parts[3]=="Ativar", Origin=Unquote(parts[4]), Outcome=Unquote(result), Timing=timing });
                            }
                        }
                    }
                } catch(FileNotFoundException) { }
                  catch(DirectoryNotFoundException) { }
                  catch(Exception e) { Error="Falha ao ler o histórico. "+e.Message; }
                var recent=new List<Entry>(tail);
                recent.Reverse();
                return recent;
            }
        }
    }
}
