using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vigia
{
    internal static class LicenseSessionTests
    {
        const string Key="VIGIA-01234567-89ABCDEF-FEDCBA98-76543210";
        const string Revoked="{\"valida\":false,\"erro\":\"chave_invalida\"}";
        static void Check(bool ok,string description)
        {
            if(!ok) throw new Exception("Falha na licença • "+description);
        }
        sealed class FakeServer:HttpMessageHandler
        {
            internal HttpStatusCode Status=HttpStatusCode.OK;
            internal string Body,Reply="{\"valida\":true}",MediaType="application/json";
            internal int Calls;
            internal bool Timeout;
            internal TaskCompletionSource<bool> Wait;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                Check(request.Method==HttpMethod.Post && request.RequestUri.AbsoluteUri==
                    "https://tito.com.br/apps/alertas/api.php","destino HTTPS");
                Calls++;
                Body=await request.Content.ReadAsStringAsync().ConfigureAwait(false);
                if(Wait!=null) await Wait.Task.ConfigureAwait(false);
                if(Timeout) throw new TaskCanceledException("timeout");
                if(Reply==null) throw new HttpRequestException("offline");
                return new HttpResponseMessage(Status) {Content=new StringContent(Reply,Encoding.UTF8,MediaType)};
            }
        }
        static async Task CheckForbidden(string folder,string mediaType,string reply,string expected)
        {
            var fake=new FakeServer {Status=HttpStatusCode.Forbidden,MediaType=mediaType,Reply=reply};
            using(var api=new LicenseSession(folder,fake)) {
                string error=await api.Activate(Key);
                Check(fake.Calls==1 && !String.IsNullOrWhiteSpace(error) && !api.Active,"bloquear 403 • "+reply);
                Check(!api.NeedsCheck && api.Unavailable==(reply!=Revoked) && (api.Problem!=null)==(reply==Revoked),
                    "403 genérico não equivale a rejeição da chave");
                Check(api.SavedKey()==null && !File.Exists(Path.Combine(folder,"licenca.dat")),
                    "não gravar licença com 403 • "+reply);
                if(expected!=null) Check(error.Contains(expected),"mensagem de 403 • esperado "+expected+", recebido "+error);
            }
        }
        static async Task CheckRecovery(string folder)
        {
            long ms=0;
            var fake=new FakeServer();
            using(var api=new LicenseSession(folder,fake,()=>ms)) {
                Check(await api.Activate(Key)==null && api.Active && !api.Unavailable,
                    "iniciar com validação positiva");
                ms=59999;
                Check(!api.NeedsCheck && await api.Refresh() && fake.Calls==1,"respeitar os 60 s");
                ms=60000;
                fake.Reply=null;
                Check(api.NeedsCheck && await api.Refresh() && api.Unavailable && api.Problem==null && fake.Calls==2,
                    "queda de rede preserva a sessão validada");
                api.Track("Lince");
                ms=74999;
                Check(!api.NeedsCheck && await api.Refresh(true) && await api.Refresh() && fake.Calls==2,
                    "nome pendente e comando manual não inundam o servidor");
                fake.Status=HttpStatusCode.ServiceUnavailable;
                fake.Reply="{\"valida\":false,\"erro\":\"indisponivel\"}";
                ms=75000;
                Check(api.NeedsCheck && await api.Refresh() && api.Problem==null && fake.Calls==3 &&
                    fake.Body.Contains("Lince"),"nova tentativa após 15 s e HTTP 503");
                ms=89999;
                Check(api.Active && !api.NeedsCheck,"aguardar o intervalo de nova tentativa");
                ms=90000;
                fake.Status=HttpStatusCode.Forbidden;
                fake.Reply="<html>Forbidden</html>";
                fake.MediaType="text/html";
                Check(api.Active && api.NeedsCheck && await api.Refresh() &&
                    api.Unavailable && api.Problem==null && fake.Calls==4,
                    "403 genérico não pausa o monitor aos 90 s");
                ms=104999;
                Check(await api.Refresh(true) && fake.Calls==4,"não antecipar tentativa durante a indisponibilidade");
                ms=105000;
                fake.MediaType="application/json";
                fake.Reply="{\"valida\":false,\"erro\":\"https_obrigatorio\"}";
                Check(await api.Refresh() && api.Active && api.Problem==null && fake.Calls==5,
                    "falha de configuração HTTPS não pausa a sessão");
                ms=120000;
                fake.Status=HttpStatusCode.OK;
                fake.Reply="{\"valida\":true,\"erro\":\"contraditorio\"}";
                Check(await api.Refresh() && api.Unavailable && api.Active && fake.Calls==6,
                    "resposta contraditória continua pendente de confirmação");
                ms=(long)TimeSpan.FromDays(32).TotalMilliseconds;
                fake.Reply="{\"valida\":true}";
                fake.Timeout=true;
                Check(api.Active && api.NeedsCheck && await api.Refresh() && api.Unavailable &&
                    api.Problem==null && fake.Calls==7,"timeout após dias de indisponibilidade preserva a sessão");
                using(var reopened=new LicenseSession(folder,new FakeServer {Reply=null},()=>ms)) {
                    Check(reopened.SavedKey()==Key && await reopened.Activate(Key)!=null &&
                        !reopened.Active && !await reopened.Refresh(true) && api.Active,
                        "outra instância nunca herda uma validação anterior");
                }
                ms+=15000;
                fake.Timeout=false;
                fake.Wait=new TaskCompletionSource<bool>();
                api.Track("Aurora");
                var first=api.Refresh();
                var second=api.Refresh(true);
                Check(fake.Calls==8 && !first.IsCompleted && !second.IsCompleted && api.Active,
                    "manter o monitor sem duplicar consultas enquanto aguarda a resposta");
                fake.Wait.SetResult(true);
                Check(await first && await second && fake.Calls==8 && api.Active && !api.Unavailable &&
                    !api.NeedsCheck && fake.Body.Contains(Key) && fake.Body.Contains("Lince") &&
                    fake.Body.Contains("Aurora"),"reconectar com a chave e os nomes pendentes");
                ms+=60000;
                fake.Status=HttpStatusCode.Forbidden;
                fake.Reply=Revoked;
                Check(!await api.Refresh() && !api.Active && !api.Unavailable && api.Problem!=null,
                    "recusa explícita cancela imediatamente a sessão");
                ms+=90000;
                Check(!api.NeedsCheck && !await api.Refresh(true) && fake.Calls==9,"chave revogada não se recupera sozinha");
            }
            Console.WriteLine("Sessão ativa durante indisponibilidade prolongada, novas tentativas a cada 15 s, nomes e reconexão OK.");
        }
        // Só este executável de teste pode direcionar a solicitação para o servidor local temporário.
        sealed class LocalServer:DelegatingHandler
        {
            readonly Uri address;
            public LocalServer(string url):base(new HttpClientHandler {AllowAutoRedirect=false,UseProxy=false})
            {
                address=new Uri(url);
                Check(address.Host=="127.0.0.1" && address.Scheme=="http","servidor local de testes");
            }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken token)
            {
                Check(message.RequestUri==LicenseSession.Endpoint || message.RequestUri==LicenseSession.CrashEndpoint,"endpoint");
                message.RequestUri=message.RequestUri==LicenseSession.Endpoint?address:new Uri(address,"crash.php");
                return base.SendAsync(message,token);
            }
        }
        static async Task Verify(string folder,string[] args)
        {
            if(args.Length==2 && args[0]=="--local") {
                using(var api=new LicenseSession(folder,new LocalServer(args[1]))) {
                    var error=await api.Activate(Console.ReadLine());
                    Check(error==null && api.Active,error??"ativação local");
                    api.Track("Águia");
                    api.Track("Segundo");
                    Check(await api.Refresh() && !api.NeedsCheck,"vínculos locais");
                    CrashReport report;
                    try { throw new InvalidOperationException("Mensagem privada de teste"); }
                    catch(InvalidOperationException failure) { report=CrashReport.Create("interface",failure); }
                    Check(await api.SendCrash(report) && await api.SendCrash(report),
                        "confirmar recebimento e repetição na API de falhas");
                }
                Console.WriteLine("Cliente C# e API local OK.");
                return;
            }
            await CheckForbidden(folder,"text/html","<html><body>Forbidden</body></html>","403");
            await CheckForbidden(folder,"application/json","{\"valida\":false,\"erro\":\"https_obrigatorio\"}","HTTPS");
            await CheckForbidden(folder,"application/json",Revoked,"Chave inválida");
            await CheckForbidden(folder,"application/json","{\"valida\":true}",null);
            Console.WriteLine("HTTP 403: servidor web, HTTPS obrigatório, chave inválida e resposta contraditória OK.");
            var fake=new FakeServer();
            using(var api=new LicenseSession(folder,fake)) {
                Check(!api.Active && !await api.Refresh(true),"iniciar sem autorização");
                Check(await api.Activate("abc")!=null && fake.Calls==0 && !api.Active,"formato inválido");
                foreach(string reply in new[]{null,"","{}","{\"valida\":false}","{\"valida\":\"true\"}","<html>"}) {
                    fake.Reply=reply;
                    Check(await api.Activate(Key)!=null && !api.Active && api.Unavailable && !api.NeedsCheck,
                        "sem rede ou sem resposta válida");
                }
                Check(await api.Activate("abc")!=null && !api.Unavailable,"erro de formato encerra a espera inicial");
                fake.Reply="{\"valida\":true}";
                string result=await api.Activate(Key.ToLowerInvariant());
                Check(result==null && api.Active && api.SavedKey()==Key,result??"salvar");
                Check(!File.ReadAllText(Path.Combine(folder,"licenca.dat")).Contains(Key),"cache protegido");
                var board=new Board(null,null,new RestartInfo(false,new System.Collections.Generic.List<PlayerRow>{
                    new PlayerRow { Name="Fora" }}),api.Track);
                board.Observe(new Client{Pid=101,Hwnd=(IntPtr)22},"Fora",Ring.Red);
                Check(!api.NeedsCheck,"não enviar personagem excluído");
                board.Observe(new Client{Pid=12,Hwnd=(IntPtr)29},"Aurora",Ring.Blue);
                api.Track("AURORA");api.Track("Nome pendente");
                Check(api.NeedsCheck && await api.Refresh() && !api.NeedsCheck &&
                    fake.Body.Contains("\"personagens\":[\"Aurora\"]") && !fake.Body.Contains("Fora"),"nomes sem duplicatas");
                for(int i=0;i<66;i++) api.Track("Conta"+i);
                Check(await api.Refresh() && api.NeedsCheck && await api.Refresh() && !api.NeedsCheck,"lotes limitados");
                fake.Status=HttpStatusCode.Forbidden;
                fake.Reply=Revoked;
                Check(!await api.Refresh(true) && !api.Active && api.Problem!=null,"revogação bloqueia sessão");
            }
            using(var next=new LicenseSession(folder,new FakeServer{Reply=null})) {
                Check(!next.Active && await next.Activate(next.SavedKey())!=null && !next.Active &&
                    !next.NeedsCheck && next.Unavailable && !await next.Refresh(true),"cache sozinho não autoriza");
            }
            await CheckRecovery(folder);
            Console.WriteLine("LicenseSession: validação, cache, vínculos, falha de rede e revogação OK.");
        }
        static void CheckBlockedBot(string profile)
        {
            var server=new FakeServer();
            long now=0;
            using(var api=new LicenseSession(profile,server,()=>Interlocked.Read(ref now)))
            using(var form=new MainForm(null,profile,api))
            using(var cancel=new CancellationTokenSource()) {
                const BindingFlags fields=BindingFlags.NonPublic|BindingFlags.Instance;
                var type=typeof(MainForm);
                ((System.Windows.Forms.Timer)type.GetField("pulse",fields).GetValue(form)).Stop();
                var launch=type.GetMethod("Launch",fields);
                foreach(var job in Enum.GetValues(launch.GetParameters()[0].ParameterType)) {
                    launch.Invoke(form,new object[]{job,null});
                    Check(type.GetField("worker",fields).GetValue(form)==null,"sem licença não inicia "+job);
                }
                Check(api.Activate(Key).GetAwaiter().GetResult()==null,"ativação simulada");
                var jobRunning=new TaskCompletionSource<bool>();
                type.GetField("worker",fields).SetValue(form,jobRunning.Task);
                type.GetField("cancel",fields).SetValue(form,cancel);
                type.GetField("monitoring",fields).SetValue(form,true);
                type.GetField("running",fields).SetValue(form,true);
                Check(form.Handle!=IntPtr.Zero && !form.Visible,"formulário isolado");
                var tick=type.GetMethod("TickUi",fields);
                var check=type.GetField("licenseCheck",fields);
                var activity=(System.Windows.Forms.RichTextBox)type.GetField("activity",fields).GetValue(form);
                var timer=(Reactivation)type.GetField("timer",fields).GetValue(form);
                timer.Configure(true,30);
                int ticket;
                timer.Due(new System.Collections.Generic.List<PlayerRow>{
                    new PlayerRow {Key="1/2",Name="Lince",Mode=Ring.Blue,Seen=DateTime.Now}
                },out ticket);
                tick.Invoke(form,null);
                string baseline=activity.Text;
                server.Status=HttpStatusCode.ServiceUnavailable;
                server.Reply="{\"valida\":false,\"erro\":\"indisponivel\"}";
                Interlocked.Exchange(ref now,60000);
                tick.Invoke(form,null);
                Check(((Task)check.GetValue(form)).Wait(3000) && api.Unavailable,"falha de rede em segundo plano");
                tick.Invoke(form,null);
                Check(!form.IsDisposed && !form.Visible && form.LicenseError==null &&
                    !cancel.IsCancellationRequested && timer.CountingDown && form.Text.Contains("BOT LIGADO") &&
                    activity.Text==baseline,
                    "queda não abre a ativação, não cancela o bot nem reinicia o temporizador");
                type.GetField("requested",fields).SetValue(form,-1);
                server.Status=HttpStatusCode.OK;
                server.Reply="{\"valida\":true}";
                server.Wait=new TaskCompletionSource<bool>();
                Interlocked.Exchange(ref now,(long)TimeSpan.FromDays(2).TotalMilliseconds);
                tick.Invoke(form,null);
                var pending=(Task)check.GetValue(form);
                tick.Invoke(form,null);
                Check(!pending.IsCompleted && check.GetValue(form)==pending && !cancel.IsCancellationRequested &&
                    (int)type.GetField("requested",fields).GetValue(form)==-1 && api.Active &&
                    form.LicenseError==null && timer.CountingDown,"consulta lenta não bloqueia comandos nem a interface");
                server.Wait.SetResult(true);
                Check(pending.Wait(3000) && !api.Unavailable && api.Active,"reconectar sem intervenção");
                tick.Invoke(form,null);
                Check(type.GetField("worker",fields).GetValue(form)==jobRunning.Task && timer.CountingDown &&
                    form.LicenseError==null && server.Calls==3 && activity.Text==baseline,
                    "preservar o monitor sem avisos na recuperação");
                Console.WriteLine("Reconexão silenciosa, bot ativo, temporizador e comandos preservados OK.");
                server.Status=HttpStatusCode.Forbidden;
                server.Reply=Revoked;
                Check(!api.Refresh(true).GetAwaiter().GetResult(),"recusar chave cancelada");
                tick.Invoke(form,null);
                Check(cancel.IsCancellationRequested && form.LicenseError!=null && form.NextSession==null,
                    "cancelar proteção se o servidor revogar a chave");
                jobRunning.SetResult(true);
                tick.Invoke(form,null);
                Check(form.IsDisposed,"fechar janela protegida");
            }
        }
        [STAThread] static int Main(string[] args)
        {
            string folder=Path.Combine(Path.GetTempPath(),"VigiaLic-"+Guid.NewGuid().ToString("N"));
            try {
                Verify(folder,args).GetAwaiter().GetResult();
                if(args.Length==0 || args[0]!="--local") {
                    CheckBlockedBot(folder);
                    Console.WriteLine("Bloqueio do bot sem chave e interrupção após revogação OK.");
                }
                return 0;
            }
            catch(Exception e) { Console.WriteLine(e); return 1; }
            finally {
                if(Directory.Exists(folder)) {
                    File.Delete(Path.Combine(folder,"licenca.dat"));
                    string data=Path.Combine(folder,"VigiaPvP");
                    if(Directory.Exists(data)) Directory.Delete(data);
                    Directory.Delete(folder);
                }
            }
        }
    }
}
