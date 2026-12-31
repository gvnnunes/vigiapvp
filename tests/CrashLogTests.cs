using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Vigia
{
    internal static class CrashLogTests
    {
        const string Key="VIGIA-AAAAAAAA-BBBBBBBB-CCCCCCCC-DDDDDDDD";
        const string Secret="VIGIA-11111111-22222222-33333333-44444444";
        static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
        static int checks;
        static void Check(bool condition,string description)
        {
            if(!condition) throw new InvalidOperationException("Falha no diagnóstico • "+description);
            checks++;
        }

        sealed class Server : HttpMessageHandler
        {
            internal HttpStatusCode Status=HttpStatusCode.OK;
            internal string Reply, Body;
            internal int Activations, Uploads;
            internal bool CorrectRoute=true;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                CorrectRoute&=request.Method==HttpMethod.Post && request.RequestUri.Scheme=="https" &&
                    request.Content.Headers.ContentType.MediaType=="application/json";
                if(request.RequestUri==LicenseSession.Endpoint) {
                    Activations++;
                    return new HttpResponseMessage(HttpStatusCode.OK) {
                        Content=new StringContent("{\"valida\":true}",Encoding.UTF8,"application/json")
                    };
                }
                Uploads++;
                CorrectRoute&=request.RequestUri==LicenseSession.CrashEndpoint;
                Body=await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                return new HttpResponseMessage(Status) {Content=new StringContent(Reply,Encoding.UTF8,"application/json")};
            }
        }

        static void CheckSessions(string profile,string folder)
        {
            var marker=Path.Combine(folder,"sessao.json");
            var normal=new CrashLog(profile);
            Check(normal.Recent(10).Count==0 && normal.HistoryError=="" && !Directory.Exists(folder),
                "a consulta funciona sem criar uma pasta de falhas");
            string saved;
            try {
                normal.Start();
                saved=File.ReadAllText(marker);
                Check(normal.Recent(10).Count==0,"a sessão em andamento não conta como falha");
            } finally { normal.Finish(); }
            Check(!File.Exists(marker) && Directory.GetFiles(folder).Length==0,
                "fechamento normal não deixa marcador nem relatório");

            // Reproduzir o arquivo deixado por um processo interrompido, sem encerrar o teste.
            File.WriteAllText(marker,saved);
            File.SetLastWriteTimeUtc(marker,DateTime.UtcNow.AddMinutes(-10));
            string when=CrashReport.Timestamp(File.GetLastWriteTimeUtc(marker));
            var next=new CrashLog(profile);
            try {
                next.Start();
                string pending=Directory.GetFiles(folder,"*.pendente.json").Single();
                var report=Json.Deserialize<CrashReport>(File.ReadAllText(pending));
                Check(report.Valid() && report.origem=="interrupcao" && report.tipo=="EncerramentoInesperado" &&
                    report.pilha.Length==0 && report.utc==when && report.id==Json.Deserialize<CrashReport>(saved).id,
                    "nova abertura reconhece o último sinal da sessão anterior sem inventar uma exceção");
                Check(Json.Deserialize<CrashReport>(File.ReadAllText(marker)).id!=report.id,
                    "cada sessão ganha um marcador próprio");
                var entry=next.Recent(1).Single();
                Check(!entry.Sent && entry.Report.id==report.id && entry.Time.Kind==DateTimeKind.Local &&
                    entry.Details.Contains("Última atividade") && entry.Details.Contains("sem registrar a causa") &&
                    !entry.Details.Contains("0x00000000"),"interrupção exibe o último sinal e a ausência de diagnóstico");
                File.Delete(pending);
            } finally { next.Finish(); }
        }

        static void RecordFailure(string profile,string folder)
        {
            var log=new CrashLog(profile);
            try {
                log.Start();
                try { throw new IOException(@"C:\Users\JogadorPrivado\dados.ini "+Secret); }
                catch(IOException error) { log.Record(new Exception("MensagemParticular "+Key,error)); }
                log.Record(new InvalidOperationException("segunda notificação"));
                Check(!File.Exists(Path.Combine(folder,"sessao.json")),"exceção registrada substitui o marcador");
            } finally { log.Finish(); }
        }

        static async Task CheckQueue(string profile,string folder)
        {
            RecordFailure(profile,folder);
            var server=new Server();
            var reopened=new CrashLog(profile);
            using(var license=new LicenseSession(profile,server,()=>0L)) {
                try {
                    reopened.Start();
                    string pending=Directory.GetFiles(folder,"*.pendente.json").Single();
                    string raw=File.ReadAllText(pending);
                    var report=Json.Deserialize<CrashReport>(raw);
                    var sent=Path.Combine(folder,report.id+".enviado.json");
                    Check(report.Valid() && report.origem=="interface" && report.tipo==typeof(IOException).FullName &&
                        report.versao==AppUpdate.Current.ToString(3) && report.pilha.Length>0,
                        "um relatório por encerramento com versão, tipo e métodos da causa original");
                    Check(!raw.Contains("JogadorPrivado") && !raw.Contains("dados.ini") &&
                        !raw.Contains("MensagemParticular") && !raw.Contains("VIGIA-"),
                        "registro local sem mensagens, caminhos ou chaves");
                    var item=reopened.Recent(10).Single();
                    string details=item.Details;
                    Check(!item.Sent && details.Contains("Pendente") && details.Contains(report.id) &&
                        details.Contains(report.versao) && details.Contains(report.codigo) &&
                        details.Contains(report.tipo) && details.Contains(report.pilha[0]) &&
                        !details.Contains("JogadorPrivado") && !details.Contains("VIGIA-") &&
                        File.ReadAllText(pending)==raw,"detalhes técnicos legíveis sem alterar nem enviar o arquivo");

                    await reopened.SendPending(license);
                    Check(server.Uploads==0 && server.Activations==0 && File.Exists(pending),
                        "aguardar a validação sem fazer requisições");
                    Check(await license.Activate(Key)==null && license.Active,"ativar com o servidor de teste");
                    string ack=Json.Serialize(new { recebida=true,id=report.id });
                    server.Status=HttpStatusCode.ServiceUnavailable;
                    server.Reply=ack;
                    await reopened.SendPending(license);
                    Check(server.Uploads==1 && File.Exists(pending) && !File.Exists(sent) &&
                        license.Active && !license.Unavailable && !license.NeedsCheck && license.Problem==null,
                        "HTTP 503 preserva a fila e a licença mesmo com corpo de confirmação");
                    var payload=Json.Deserialize<Dictionary<string,object>>(server.Body);
                    Check(server.CorrectRoute && payload.Count==2 && (string)payload["chave"]==Key &&
                        Json.Serialize(payload["falha"])==raw && !server.Body.Contains(Secret),
                        "POST autenticado envia apenas o relatório filtrado e a chave de autenticação separada");

                    server.Status=HttpStatusCode.OK;
                    server.Reply=Json.Serialize(new { recebida=true,id=Guid.NewGuid().ToString("N") });
                    await reopened.SendPending(license);
                    Check(server.Uploads==2 && File.Exists(pending) && !File.Exists(sent) &&
                        license.Active && !license.Unavailable && !license.NeedsCheck && license.Problem==null,
                        "a confirmação de outro relatório não remove o arquivo nem afeta a licença");
                    server.Reply=ack;
                    await reopened.SendPending(license);
                    Check(server.Uploads==3 && !File.Exists(pending) && File.ReadAllText(sent)==raw,
                        "confirmação do ID certo arquiva o relatório original");
                    var archived=reopened.Recent(10).Single();
                    Check(archived.Sent && archived.Report.id==item.Report.id && archived.Details.Contains("Enviado ao painel"),
                        "o histórico reflete a confirmação do painel");
                    await reopened.SendPending(license);
                    Check(server.Uploads==3 && server.Activations==1 && license.Active,
                        "não repetir um envio confirmado nem revalidar a licença");
                } finally { reopened.Finish(); }
            }
        }

        static void CheckHistory(string profile,string folder)
        {
            var log=new CrashLog(profile);
            // O arquivo de CheckQueue foi confirmado antes destes envios simulados.
            var first=log.Recent(10).Single();
            var start=new DateTime(2090,1,2,0,0,0,DateTimeKind.Utc);
            for(int i=0;i<40;i++) {
                var report=CrashReport.Create("processo",new IOException());
                report.utc=CrashReport.Timestamp(start.AddMinutes(i));
                string path=Path.Combine(folder,report.id+".pendente.json");
                File.WriteAllText(path,Json.Serialize(report));
                File.SetLastWriteTimeUtc(path,DateTime.UtcNow.AddMinutes(-i));
                if(i==39) File.Copy(path,Path.Combine(folder,report.id+".enviado.json"));
            }
            var invalid=CrashReport.Create("processo",new IOException());
            File.WriteAllText(Path.Combine(folder,Guid.NewGuid().ToString("N")+".pendente.json"),Json.Serialize(invalid));
            invalid.pilha=new[]{ Secret };
            File.WriteAllText(Path.Combine(folder,invalid.id+".enviado.json"),Json.Serialize(invalid));
            File.WriteAllText(Path.Combine(folder,Guid.NewGuid().ToString("N")+".enviado.json"),"{");
            File.WriteAllText(Path.Combine(folder,Guid.NewGuid().ToString("N")+".pendente.json"),new string('a',9000));
            var recent=log.Recent(3);
            Check(recent.Count==3 && recent[0].Sent && !recent[1].Sent &&
                recent[0].Time==start.AddMinutes(39).ToLocalTime() && recent[2].Time==start.AddMinutes(37).ToLocalTime(),
                "ordenação pelo instante da falha, mesmo com horário de arquivo invertido e lista limitada");
            Check(recent[0].Details.Contains(start.AddMinutes(39).ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss",CultureInfo.InvariantCulture)),
                "a data dos detalhes segue o fuso local");
            var all=log.Recent(100);
            Check(all.Count==41 && all.Last().Report.id==first.Report.id && log.HistoryError=="" &&
                all.Select(i=>i.Report.id).Distinct().Count()==all.Count,
                "ignorar JSON corrompido, dados inválidos, ID divergente e duplicatas de envio");
            Check(log.Recent(0).Count==0 && log.Recent(-1).Count==0,"limite não positivo");
        }

        static int Main()
        {
            string profile=Path.Combine(Path.GetTempPath(),"VigiaCrashTests-"+Guid.NewGuid().ToString("N"));
            string folder=Path.Combine(profile,"falhas");
            Directory.CreateDirectory(profile);
            try {
                CheckSessions(profile,folder);
                CheckQueue(profile,folder).GetAwaiter().GetResult();
                CheckHistory(profile,folder);
                Console.WriteLine("CrashLog: {0} testes OK.",checks);
                return 0;
            } catch(Exception error) {
                Console.WriteLine(error);
                return 1;
            } finally {
                if(Directory.Exists(folder)) {
                    foreach(var file in Directory.GetFiles(folder,"*.json")) File.Delete(file);
                    Directory.Delete(folder);
                }
                File.Delete(Path.Combine(profile,"licenca.dat"));
                Directory.Delete(profile);
            }
        }
    }
}
