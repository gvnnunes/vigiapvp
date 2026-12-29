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
        static void Check(bool ok,string description)
        {
            if(!ok) throw new Exception("Falha na licença • "+description);
        }
        sealed class FakeServer:HttpMessageHandler
        {
            internal HttpStatusCode Status=HttpStatusCode.OK;
            internal string Body,Reply="{\"valida\":true}",MediaType="application/json";
            internal int Calls;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                Check(request.Method==HttpMethod.Post && request.RequestUri.AbsoluteUri==
                    "https://tito.com.br/apps/alertas/api.php","destino HTTPS");
                Calls++;
                Body=await request.Content.ReadAsStringAsync().ConfigureAwait(false);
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
                Check(api.SavedKey()==null && !File.Exists(Path.Combine(folder,"licenca.dat")),
                    "não gravar licença com 403 • "+reply);
                if(expected!=null) Check(error.Contains(expected),"mensagem de 403 • esperado "+expected+", recebido "+error);
            }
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
                Check(message.RequestUri==LicenseSession.Endpoint,"endpoint");
                message.RequestUri=address;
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
                }
                Console.WriteLine("Cliente C# e API local OK.");
                return;
            }
            await CheckForbidden(folder,"text/html","<html><body>Forbidden</body></html>","403");
            await CheckForbidden(folder,"application/json","{\"valida\":false,\"erro\":\"https_obrigatorio\"}","HTTPS");
            await CheckForbidden(folder,"application/json","{\"valida\":false,\"erro\":\"chave_invalida\"}","Chave inválida");
            await CheckForbidden(folder,"application/json","{\"valida\":true}",null);
            Console.WriteLine("HTTP 403: servidor web, HTTPS obrigatório, chave inválida e resposta contraditória OK.");
            var fake=new FakeServer();
            using(var api=new LicenseSession(folder,fake)) {
                Check(!api.Active && !await api.Refresh(true),"iniciar sem autorização");
                Check(await api.Activate("abc")!=null && fake.Calls==0 && !api.Active,"formato inválido");
                foreach(string reply in new[]{null,"","{}","{\"valida\":false}","{\"valida\":\"true\"}","<html>"}) {
                    fake.Reply=reply;
                    Check(await api.Activate(Key)!=null && !api.Active,"sem rede ou sem resposta válida");
                }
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
                Check(!await api.Refresh(true) && !api.Active && api.Problem!=null,"revogação bloqueia sessão");
            }
            using(var next=new LicenseSession(folder,new FakeServer{Reply=null})) {
                Check(!next.Active && await next.Activate(next.SavedKey())!=null && !next.Active,"cache sozinho não autoriza");
            }
            Console.WriteLine("LicenseSession: validação, cache, vínculos, falha de rede e revogação OK.");
        }
        static void CheckBlockedBot(string profile)
        {
            var server=new FakeServer();
            using(var api=new LicenseSession(profile,server))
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
                server.Status=HttpStatusCode.Forbidden;
                Check(!api.Refresh(true).GetAwaiter().GetResult(),"recusar chave cancelada");
                var tick=type.GetMethod("TickUi",fields);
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
