using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vigia
{
    internal static class ManualUpdateTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        static readonly Type FormType=typeof(MainForm);
        sealed class Server : HttpMessageHandler
        {
            internal int Checks;
            internal TaskCompletionSource<HttpResponseMessage> Pending;
            internal string Reply;
            internal static HttpResponseMessage Json(string body)
            {
                return new HttpResponseMessage(HttpStatusCode.OK) {
                    Content=new StringContent(body,Encoding.UTF8,"application/json")
                };
            }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                if(request.RequestUri==LicenseSession.Endpoint)
                    return Task.FromResult(Json("{\"valida\":true}"));
                Checks++;
                if(Pending!=null) return Pending.Task;
                if(Reply==null) throw new HttpRequestException("Erro em https://example.test/");
                return Task.FromResult(Json(Reply));
            }
        }
        static void Check(bool pass,string label)
        {
            if(!pass) throw new Exception("Consulta de atualização • "+label);
        }
        static T Field<T>(MainForm form,string name)
        {
            return (T)FormType.GetField(name,Private).GetValue(form);
        }
        static Task Query(MainForm form,GitHubReleases source,bool manual)
        {
            return (Task)FormType.GetMethod("CheckForUpdates",Private).Invoke(form,new object[]{source,manual});
        }
        static void Finish(Task task)
        {
            var limit=DateTime.UtcNow.AddSeconds(5);
            while(!task.IsCompleted && DateTime.UtcNow<limit) { Application.DoEvents(); Thread.Sleep(1); }
            Check(task.IsCompleted,"consulta encerrada");
            task.GetAwaiter().GetResult();
        }
        static void CheckSchedule(MainForm form)
        {
            var remaining=Field<DateTime>(form,"nextUpdate")-DateTime.UtcNow;
            Check(remaining>TimeSpan.FromSeconds(295) && remaining<=TimeSpan.FromMinutes(5),
                "próxima consulta em cinco minutos");
        }
        static void Test(string folder)
        {
            var server=new Server();
            using(var license=new LicenseSession(folder,new Server()))
            using(var source=new GitHubReleases(server))
            using(var form=new MainForm(null,folder,license,new AppUpdate(Application.ExecutablePath,folder))) {
                Field<System.Windows.Forms.Timer>(form,"pulse").Stop();
                Check(license.Activate("VIGIA-AAAAAAAA-BBBBBBBB-CCCCCCCC-DDDDDDDD").GetAwaiter().GetResult()==null,
                    "licença de teste");
                var button=Field<Button>(form,"checkUpdates");
                var current=AppUpdate.Current.ToString(3);
                Check(form.Controls.OfType<Label>().Any(l=>l.Text=="v"+current) &&
                    button.Text=="Verificar atualizações","versão instalada e botão");
                Check(Field<DateTime>(form,"nextUpdate")<=DateTime.UtcNow,"consulta inicial imediata");
                server.Reply="{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v"+current+"\"}";
                Finish(Query(form,source,true));
                CheckSchedule(form);
                Check(button.Text=="Já está atualizado" && button.Enabled && Field<ReleaseInfo>(form,"available")==null,
                    "versão atual");
                server.Reply=null;
                Finish(Query(form,source,true));
                CheckSchedule(form);
                Check(button.Text.StartsWith("Falha") && !button.Text.Contains("https") && button.Enabled && license.Active,
                    "erro permite nova tentativa sem expor o endereço nem invalidar a licença");

                var next=new Version(AppUpdate.Current.Major+1,0,0);
                server.Reply="{\"draft\":false,\"prerelease\":false,\"tag_name\":\"v"+next+"\","+
                    "\"assets\":[{\"name\":\"VigiaPvP.exe\",\"state\":\"uploaded\",\"size\":123,"+
                    "\"digest\":\"sha256:"+new string('a',64)+"\",\"browser_download_url\":"+
                    "\"https://github.com/gvnnunes/vigiapvp/releases/download/v"+next+"/VigiaPvP.exe\"}]}";
                FormType.GetField("offered",Private).SetValue(form,next);
                Finish(Query(form,source,false));
                CheckSchedule(form);
                Check(Field<ReleaseInfo>(form,"available")==null,"respeitar Agora não na consulta automática");
                server.Pending=new TaskCompletionSource<HttpResponseMessage>();
                var background=Query(form,source,false);
                int calls=server.Checks;
                typeof(Button).GetMethod("OnClick",Private).Invoke(button,new object[]{EventArgs.Empty});
                Check(!button.Enabled && button.Text=="Verificando…" && server.Checks==calls,
                    "clique aproveita consulta automática em andamento");
                server.Pending.SetResult(Server.Json(server.Reply));
                Finish(background);
                Check(button.Enabled && Field<ReleaseInfo>(form,"available").Version==next,
                    "oferecer versão adiada a pedido do usuário");
                CheckSchedule(form);
            }
        }
        [STAThread] static void Main()
        {
            string folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"VigiaCheck-"+Guid.NewGuid().ToString("N"))).FullName;
            try {
                Test(folder);
                Console.WriteLine("Consultas em 5 minutos, versão, erro, adiamento e consulta simultânea OK.");
            } finally {
                File.Delete(Path.Combine(folder,"licenca.dat"));
                Directory.Delete(Path.Combine(folder,"VigiaPvP"));
                Directory.Delete(folder);
            }
        }
    }
}
