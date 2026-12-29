using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vigia
{
    internal static class GitHubReleasesTests
    {
        const string Latest="https://api.github.com/repos/gvnnunes/vigiapvp/releases/latest";
        const string Download="https://github.com/gvnnunes/vigiapvp/releases/download/v1.10.2/VigiaPvP.exe";
        const string Digest="ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"; // SHA-256 de abc
        const string Metadata="{\"draft\":false,\"prerelease\":false,\"body\":\"Correção <b>x</b>\",\"tag_name\":\"v1.10.2\","+
            "\"assets\":[{\"name\":\"VigiaPvP.exe\",\"state\":\"uploaded\",\"size\":3,\"digest\":\"sha256:"+Digest+
            "\",\"browser_download_url\":\""+Download+"\"}]}";
        static int checks;
        static void Check(bool ok,string label)
        {
            if(!ok) throw new Exception("Falha no cliente GitHub • "+label);
            checks++;
        }
        sealed class Transport : HttpMessageHandler
        {
            internal readonly List<string> Calls=new List<string>();
            internal readonly Queue<HttpResponseMessage> Responses=new Queue<HttpResponseMessage>();
            internal bool HeadersOk=true;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                Calls.Add(request.RequestUri.AbsoluteUri);
                HeadersOk&=request.Method==HttpMethod.Get && request.Headers.UserAgent.Count>0 &&
                    request.Headers.Authorization==null && !request.Headers.Contains("Cookie");
                if(Responses.Count==0) throw new HttpRequestException("falha privada sig=secreto");
                return Task.FromResult(Responses.Dequeue());
            }
            internal void Json(string value)
            {
                Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK){
                    Content=new StringContent(value,Encoding.UTF8,"application/json")});
            }
            internal void Binary(string data)
            {
                Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.OK){
                    Content=new ByteArrayContent(Encoding.ASCII.GetBytes(data))});
            }
            internal void Redirect(string url)
            {
                var response=new HttpResponseMessage(HttpStatusCode.Found);
                response.Headers.Location=new Uri(url,UriKind.RelativeOrAbsolute);
                Responses.Enqueue(response);
            }
        }
        sealed class Meter : IProgress<int>
        {
            internal int Last;
            public void Report(int value) { Last=value; }
        }
        static async Task Reject(Task task,string label)
        {
            try { await task; }
            catch(OperationCanceledException) { throw; }
            catch(Exception error) {
                Check(!String.IsNullOrWhiteSpace(error.Message) && !error.ToString().Contains("secreto"),label);
                return;
            }
            throw new Exception("Deveria recusar • "+label);
        }
        static async Task Verify()
        {
            var fake=new Transport();
            var current=new Version(1,9,9,1);
            var token=CancellationToken.None;
            using(var client=new GitHubReleases(fake)) {
                fake.Responses.Enqueue(new HttpResponseMessage(HttpStatusCode.NotFound));
                Check(await client.CheckAsync(current,token)==null,"repositório sem versões");
                fake.Json(Metadata);
                Check(await client.CheckAsync(new Version(1,10,2,1),token)==null,"mesma versão");
                fake.Json(Metadata);
                Check(await client.CheckAsync(new Version(2,0,0),token)==null,"versão anterior");
                foreach(var flag in new[]{"draft","prerelease"}) {
                    fake.Json(Metadata.Replace(flag+"\":false",flag+"\":true"));
                    Check(await client.CheckAsync(current,token)==null,flag);
                }
                fake.Redirect("https://github.com/qualquer");
                int sent=fake.Calls.Count;
                await Reject(client.CheckAsync(current,token),"redirecionamento da API");
                Check(fake.Calls.Count==sent+1,"não seguir redirecionamento da API");
                await Reject(client.CheckAsync(current,token),"erro de rede sem dados privados");
                foreach(var invalid in new[]{"<html>secreto</html>","{}",new string('a',600000),
                    Metadata.Replace("v1.10.2","v1.10.2-rc.1"),Metadata.Replace("VigiaPvP.exe","Outro.exe"),
                    Metadata.Replace("uploaded","starter"),Metadata.Replace("sha256:","sha1:"),
                    Metadata.Replace(Digest,"zz"),Metadata.Replace("\"size\":3","\"size\":99000000"),
                    Metadata.Replace(Download,Download+"?sig=secreto"),Metadata.Replace(Download,"https://outro.com/arquivo")}) {
                    fake.Json(invalid);
                    await Reject(client.CheckAsync(current,token),"metadados inválidos");
                }
                fake.Json(Metadata);
                var release=await client.CheckAsync(current,token);
                Check(release.Version.Equals(new Version(1,10,2)) && release.Sha256==Digest && release.Size==3 &&
                    release.Notes=="Correção <b>x</b>","comparação numérica e notas em texto");
                Check(fake.Calls.TrueForAll(x=>x==Latest),"consultar somente o repositório configurado");

                foreach(string bad in new[]{"http://release-assets.githubusercontent.com/file",
                    "https://release-assets.githubusercontent.com.example.com/file",
                    "https://x@objects.githubusercontent.com/file","https://objects.githubusercontent.com:444/file",
                    "https://github.com/qualquer","/file"}) {
                    sent=fake.Calls.Count;
                    fake.Redirect(bad);
                    await Reject(client.DownloadAsync(release,Stream.Null,null,token),"redirecionamento inválido");
                    Check(fake.Calls.Count==sent+1 && fake.Calls[sent]==Download,"não conectar ao destino inválido");
                }
                var meter=new Meter();
                foreach(string invalid in new[]{"xyz","abcde","a"}) {
                    fake.Binary(invalid);
                    await Reject(client.DownloadAsync(release,Stream.Null,meter,token),"hash ou tamanho incorreto");
                    Check(meter.Last<100,"falha não marca conclusão");
                }
                using(var cancel=new CancellationTokenSource()) {
                    sent=fake.Calls.Count;
                    cancel.Cancel();
                    try {
                        await client.DownloadAsync(release,Stream.Null,meter,cancel.Token);
                        throw new Exception("Cancelamento ignorado.");
                    } catch(OperationCanceledException) { Check(sent==fake.Calls.Count,"cancelar antes da requisição"); }
                }
                fake.Redirect("https://release-assets.githubusercontent.com/abc?sig=secreto");
                fake.Redirect("https://objects.githubusercontent.com/download");
                fake.Binary("abc");
                using(var body=new MemoryStream()) {
                    await client.DownloadAsync(release,body,meter,token);
                    Check(body.CanWrite && Encoding.ASCII.GetString(body.ToArray())=="abc" && meter.Last==100,
                        "download validado com redirecionamento permitido");
                }
                Check(fake.HeadersOk,"identificação sem credenciais");
            }
        }
        static void Main()
        {
            Verify().GetAwaiter().GetResult();
            Console.WriteLine("GitHub Releases • {0} testes OK.",checks);
        }
    }
}
