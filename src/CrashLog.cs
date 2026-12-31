using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Vigia
{
    // Só símbolos de métodos e códigos. Não serializar Exception.Message, caminhos,
    // argumentos, conteúdo das janelas, dados de licença nem o histórico do jogo.
    internal sealed class CrashReport
    {
        public string id,utc,versao,origem,tipo,codigo;
        public string[] pilha;
        internal static string Timestamp(DateTime time)
        {
            return time.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture);
        }
        static bool ValidSymbol(string s)
        {
            return s!=null && Regex.IsMatch(s,@"\A[A-Za-z0-9._+<>\x60-]{1,160}\z") &&
                s.IndexOf("VIGIA-",StringComparison.OrdinalIgnoreCase)<0;
        }
        internal bool Valid()
        {
            DateTime time;
            return Regex.IsMatch(id??"",@"\A[a-f0-9]{32}\z") &&
                DateTime.TryParseExact(utc,"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                    DateTimeStyles.None,out time) &&
                Regex.IsMatch(versao??"",@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") &&
                (origem=="interface" || origem=="processo" || origem=="interrupcao") &&
                Regex.IsMatch(tipo??"",@"\A[A-Za-z0-9._+]{1,128}\z") &&
                Regex.IsMatch(codigo??"",@"\A0x[0-9A-F]{8}\z") &&
                pilha!=null && pilha.Length<=12 && pilha.All(ValidSymbol);
        }
        internal static CrashReport Create(string source,Exception error)
        {
            var report=new CrashReport {
                id=Guid.NewGuid().ToString("N"), utc=Timestamp(DateTime.UtcNow),
                versao=AppUpdate.Current.ToString(3), origem=source, tipo="EncerramentoInesperado",
                codigo="0x00000000", pilha=new string[0]
            };
            if(error==null) return report;
            var cause=error.GetBaseException();
            string type=cause.GetType().FullName;
            report.tipo=Regex.IsMatch(type??"",@"\A[A-Za-z0-9._+]{1,128}\z")?type:"System.Exception";
            report.codigo="0x"+cause.HResult.ToString("X8",CultureInfo.InvariantCulture);
            var names=new List<string>();
            var trace=new StackTrace(cause,false);
            for(int i=0;i<trace.FrameCount && names.Count<12;i++) {
                var frame=trace.GetFrame(i);
                var method=frame.GetMethod();
                if(method==null || method.DeclaringType==null) continue;
                string symbol=method.DeclaringType.FullName+"."+method.Name;
                if(frame.GetILOffset()>=0) symbol+="+0x"+frame.GetILOffset().ToString("X");
                if(ValidSymbol(symbol)) names.Add(symbol);
            }
            report.pilha=names.ToArray();
            return report;
        }
    }

    internal sealed class CrashHistoryItem
    {
        internal readonly CrashReport Report;
        internal readonly bool Sent;
        internal readonly DateTime Time;

        internal CrashHistoryItem(CrashReport report,bool sent)
        {
            Report=report;
            Sent=sent;
            Time=DateTime.ParseExact(report.utc,"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal).ToLocalTime();
        }
        internal string Details
        {
            get {
                var text=new StringBuilder();
                bool interrupted=Report.origem=="interrupcao";
                text.AppendLine(interrupted?"Encerramento inesperado":Report.tipo);
                text.AppendLine((interrupted?"Última atividade":"Ocorrência")+" (hora local) • "+
                    Time.ToString("dd/MM/yyyy HH:mm:ss",CultureInfo.InvariantCulture));
                text.AppendLine("Vigia "+Report.versao+" • "+(Sent?"Enviado ao painel":"Pendente de envio"));
                text.AppendLine("Identificador • "+Report.id);
                text.AppendLine();
                if(interrupted) {
                    text.Append("A sessão terminou sem registrar a causa. Isso pode acontecer se o computador "+
                        "desligar ou se o processo for encerrado à força.");
                } else {
                    text.AppendLine("Origem • "+(Report.origem=="interface"?"Interface":"Processo"));
                    text.AppendLine("Código • "+Report.codigo);
                    text.AppendLine();
                    if(Report.pilha.Length==0) text.Append("Pilha de chamadas indisponível.");
                    else {
                        text.AppendLine("Pilha de chamadas");
                        text.Append(String.Join(Environment.NewLine,Report.pilha));
                    }
                }
                return text.ToString();
            }
        }
    }

    internal sealed class CrashLog
    {
        readonly string folder,marker;
        readonly int uiThread=Thread.CurrentThread.ManagedThreadId;
        Timer pulse;
        int recorded;
        internal string HistoryError { get; private set; }
        internal CrashLog(string profile)
        {
            folder=Path.Combine(profile,"falhas");
            marker=Path.Combine(folder,"sessao.json");
            HistoryError="";
        }
        static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { MaxJsonLength=8192,RecursionLimit=5 };
        }
        static CrashReport Read(string path)
        {
            try {
                var info=new FileInfo(path);
                if(!info.Exists || info.Length>8192 || (info.Attributes&FileAttributes.ReparsePoint)!=0) return null;
                // O envio pode renomear o arquivo enquanto o histórico está aberto.
                using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)) {
                    if(file.Length>8192) return null;
                    using(var reader=new StreamReader(file)) {
                        var report=Json().Deserialize<CrashReport>(reader.ReadToEnd());
                        return report!=null && report.Valid()?report:null;
                    }
                }
            } catch(Exception) { return null; }
        }
        internal List<CrashHistoryItem> Recent(int limit)
        {
            HistoryError="";
            if(limit<=0) return new List<CrashHistoryItem>();
            // A data no JSON é UTC e tem largura fixa. A ordenação por ela evita
            // que um reenvio antigo apareça como nova falha e limita o uso de memória.
            var recent=new SortedDictionary<string,CrashHistoryItem>(StringComparer.Ordinal);
            try {
                if((File.GetAttributes(folder)&FileAttributes.ReparsePoint)!=0)
                    return new List<CrashHistoryItem>();
                foreach(var path in Directory.EnumerateFiles(folder,"*.json")) {
                    string name=Path.GetFileName(path);
                    if(!Regex.IsMatch(name,@"\A[a-f0-9]{32}\.(?:pendente|enviado)\.json\z")) continue;
                    bool sent=name.EndsWith(".enviado.json",StringComparison.Ordinal);
                    string id=name.Substring(0,32);
                    var report=Read(path);
                    if(!sent && report==null) {
                        // O servidor pode ter confirmado o envio durante a enumeração.
                        report=Read(Path.Combine(folder,id+".enviado.json"));
                        sent=true;
                    }
                    if(report==null || report.id!=id) continue;
                    string key=report.utc+id;
                    if(!sent && recent.ContainsKey(key)) continue;
                    recent[key]=new CrashHistoryItem(report,sent);
                    if(recent.Count>limit) recent.Remove(recent.First().Key);
                }
            } catch(DirectoryNotFoundException) { }
              catch(FileNotFoundException) { }
              catch(Exception) { HistoryError="Não foi possível ler o histórico de falhas deste computador."; }
            return recent.Values.Reverse().ToList();
        }
        void Save(CrashReport report)
        {
            Preferences.WriteAtomic(Path.Combine(folder,report.id+".pendente.json"),Json().Serialize(report));
        }
        internal void Start()
        {
            try {
                // Se o processo foi interrompido sem executar código de saída,
                // registrar o último sinal de atividade, sem inventar uma exceção.
                var last=Read(marker);
                if(last!=null && last.origem=="interrupcao") {
                    last.utc=CrashReport.Timestamp(File.GetLastWriteTimeUtc(marker));
                    Save(last);
                }
                Preferences.WriteAtomic(marker,Json().Serialize(CrashReport.Create("interrupcao",null)));
                pulse=new Timer(delegate {
                    try { File.SetLastWriteTimeUtc(marker,DateTime.UtcNow); } catch(Exception) { }
                },null,60000,60000);
            } catch(Exception) { } // O diagnóstico não pode impedir a abertura.
            AppDomain.CurrentDomain.UnhandledException+=Unhandled;
        }
        void Unhandled(object sender,UnhandledExceptionEventArgs args)
        {
            if(args.IsTerminating) Record(args.ExceptionObject as Exception);
        }
        internal void Record(Exception error)
        {
            if(error==null || Interlocked.Exchange(ref recorded,1)!=0) return;
            try {
                Save(CrashReport.Create(Thread.CurrentThread.ManagedThreadId==uiThread?"interface":"processo",error));
                File.Delete(marker);
            } catch(Exception) { } // O marcador ainda permite detectar a interrupção.
        }
        internal void Finish()
        {
            AppDomain.CurrentDomain.UnhandledException-=Unhandled;
            if(pulse!=null) pulse.Dispose();
            try { File.Delete(marker); } catch(Exception) { }
        }
        internal async Task SendPending(LicenseSession license)
        {
            try {
                if(!license.Active || !Directory.Exists(folder)) return;
                foreach(var path in Directory.GetFiles(folder,"*.pendente.json").OrderBy(File.GetLastWriteTimeUtc)) {
                    var report=Read(path);
                    if(report==null || Path.GetFileName(path)!=report.id+".pendente.json") continue;
                    if(!await license.SendCrash(report).ConfigureAwait(false)) break;
                    File.Move(path,Path.Combine(folder,report.id+".enviado.json"));
                }
                // Manter os 20 últimos relatórios confirmados para diagnóstico local.
                foreach(var path in Directory.GetFiles(folder,"*.enviado.json")
                    .OrderByDescending(File.GetLastWriteTimeUtc).Skip(20))
                    if(Regex.IsMatch(Path.GetFileName(path),@"\A[a-f0-9]{32}\.enviado\.json\z")) File.Delete(path);
            } catch(Exception) { } // Falha de rede ou disco mantém a fila para a próxima abertura.
        }
    }
}
