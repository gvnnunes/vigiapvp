using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Vigia
{
    internal sealed class ReleaseInfo
    {
        internal Version Version;
        internal string Notes, Sha256;
        internal long Size;
    }

    internal sealed class GitHubReleases : IDisposable
    {
        const string Repo="gvnnunes/vigiapvp";
        const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
        const string FileName="VigiaPvP.exe";
        const int MaxJson=512*1024, MaxFile=64*1024*1024;
        const string BadRelease="A publicação do Vigia no GitHub está incompleta ou inválida.";
        const string BadSize="O tamanho do arquivo difere do informado pelo GitHub.";
        readonly HttpClient http;

        // Somente mensagens locais chegam à interface. URLs temporárias podem conter assinaturas.
        sealed class Failure : Exception
        {
            internal Failure(string message) : base(message) {}
        }

        internal GitHubReleases(HttpMessageHandler transport=null)
        {
            http=new HttpClient(transport??new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false }) {
                Timeout=Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize=MaxJson
            };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("VigiaPvP-Updater/1.0");
        }
        public void Dispose() { http.Dispose(); }

        static string AssetUrl(Version version)
        {
            return "https://github.com/"+Repo+"/releases/download/v"+version.ToString(3)+"/"+FileName;
        }
        static object Field(Dictionary<string,object> data,string key)
        {
            object value;
            return data!=null && data.TryGetValue(key,out value)?value:null;
        }
        static bool ValidHash(string value)
        {
            return value!=null && Regex.IsMatch(value,@"\A[0-9a-fA-F]{64}\z");
        }

        static ReleaseInfo Parse(byte[] bytes,Version current)
        {
            var json=new JavaScriptSerializer {MaxJsonLength=MaxJson,RecursionLimit=16};
            var root=json.DeserializeObject(new UTF8Encoding(false,true).GetString(bytes)) as Dictionary<string,object>;
            object draft=Field(root,"draft"), preview=Field(root,"prerelease");
            if(!(draft is bool) || !(preview is bool)) throw new Failure(BadRelease);
            if((bool)draft || (bool)preview) return null;
            string tag=Field(root,"tag_name") as string;
            Version next;
            if(tag==null || !Regex.IsMatch(tag,@"\Av[0-9]{1,10}(?:\.[0-9]{1,10}){2}\z") ||
                !Version.TryParse(tag.Substring(1),out next) || tag!="v"+next.ToString(3)) throw new Failure(BadRelease);
            if(next.CompareTo(new Version(current.Major,current.Minor,Math.Max(0,current.Build)))<=0) return null;

            var assets=Field(root,"assets") as object[];
            var notes=Field(root,"body");
            if(assets==null || (notes!=null && !(notes is string))) throw new Failure(BadRelease);
            ReleaseInfo result=null;
            foreach(object item in assets) {
                var asset=item as Dictionary<string,object>;
                if((Field(asset,"name") as string)!=FileName) continue;
                string digest=Field(asset,"digest") as string;
                object length=Field(asset,"size");
                if(result!=null || (Field(asset,"state") as string)!="uploaded" ||
                    (Field(asset,"browser_download_url") as string)!=AssetUrl(next) ||
                    !(length is int) || (int)length<=0 || (int)length>MaxFile ||
                    digest==null || !digest.StartsWith("sha256:",StringComparison.Ordinal) ||
                    !ValidHash(digest.Substring(7))) throw new Failure(BadRelease);
                result=new ReleaseInfo { Version=next, Notes=(string)notes??"",
                    Size=(int)length, Sha256=digest.Substring(7) };
            }
            if(result==null) throw new Failure("A publicação não contém o arquivo VigiaPvP.exe.");
            return result;
        }

        internal async Task<ReleaseInfo> CheckAsync(Version current,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token))
            using(var request=new HttpRequestMessage(HttpMethod.Get,Api)) {
                limit.CancelAfter(TimeSpan.FromSeconds(10));
                request.Headers.Accept.ParseAdd("application/vnd.github+json");
                request.Headers.Add("X-GitHub-Api-Version","2026-03-10");
                try {
                    using(var response=await http.SendAsync(request,limit.Token).ConfigureAwait(false)) {
                        if(response.StatusCode==HttpStatusCode.NotFound) return null;
                        if(response.StatusCode!=HttpStatusCode.OK)
                            throw new Failure("Não foi possível consultar o GitHub (HTTP "+(int)response.StatusCode+").");
                        var bytes=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        limit.Token.ThrowIfCancellationRequested();
                        try { return Parse(bytes,current); }
                        catch(Failure) { throw; }
                        catch(Exception) { throw new Failure(BadRelease); }
                    }
                } catch(Failure) { throw; }
                  catch(Exception) {
                    token.ThrowIfCancellationRequested();
                    throw new Failure("Não foi possível consultar as atualizações. Confira a conexão e tente novamente.");
                }
            }
        }

        static bool SafeLocation(Uri uri)
        {
            return uri!=null && uri.IsAbsoluteUri && uri.Scheme==Uri.UriSchemeHttps &&
                uri.IsDefaultPort && uri.UserInfo.Length==0 && uri.Fragment.Length==0 &&
                (uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com");
        }

        internal async Task DownloadAsync(ReleaseInfo release,Stream destination,IProgress<int> progress,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if(release==null || release.Version==null || release.Version.Build<0 || release.Size<=0 ||
                release.Size>MaxFile || !ValidHash(release.Sha256)) throw new InvalidDataException(BadRelease);
            var url=new Uri(AssetUrl(release.Version));
            using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)) {
                limit.CancelAfter(TimeSpan.FromMinutes(2));
                try {
                    for(int redirects=0; ; redirects++) {
                        using(var response=await http.GetAsync(url,HttpCompletionOption.ResponseHeadersRead,limit.Token)
                            .ConfigureAwait(false)) {
                            int code=(int)response.StatusCode;
                            if(code==301 || code==302 || code==303 || code==307 || code==308) {
                                url=response.Headers.Location;
                                if(redirects>=3 || !SafeLocation(url))
                                    throw new Failure("O GitHub indicou um endereço de download não permitido.");
                                continue;
                            }
                            if(code!=200) throw new HttpRequestException();
                            // O tempo limite também vale para o corpo da resposta no .NET Framework.
                            using(limit.Token.Register(response.Dispose))
                                await CopyVerified(response.Content,destination,release.Size,release.Sha256,progress,limit.Token)
                                    .ConfigureAwait(false);
                            return;
                        }
                    }
                } catch(Failure e) {
                    token.ThrowIfCancellationRequested();
                    throw new InvalidDataException(e.Message);
                }
                  catch(Exception) {
                    token.ThrowIfCancellationRequested();
                    throw new Failure("Não foi possível baixar a atualização. Confira a conexão e o espaço em disco.");
                }
            }
        }

        static async Task CopyVerified(HttpContent content,Stream destination,long size,string expected,
            IProgress<int> progress,CancellationToken token)
        {
            var length=content.Headers.ContentLength;
            if(length.HasValue && length.Value!=size) throw new Failure(BadSize);
            var buffer=new byte[65536];
            long total=0;
            int last=-1;
            using(var hash=SHA256.Create())
            using(var source=await content.ReadAsStreamAsync().ConfigureAwait(false)) {
                while(true) {
                    int count=await source.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if(count==0) break;
                    total+=count;
                    if(total>size) throw new Failure(BadSize);
                    hash.TransformBlock(buffer,0,count,buffer,0);
                    await destination.WriteAsync(buffer,0,count,token).ConfigureAwait(false);
                    int value=(int)(total*99/size);
                    if(progress!=null && value!=last) { progress.Report(value); last=value; }
                }
                if(total!=size) throw new Failure(BadSize);
                hash.TransformFinalBlock(buffer,0,0);
                string actual=BitConverter.ToString(hash.Hash).Replace("-","");
                if(!String.Equals(actual,expected,StringComparison.OrdinalIgnoreCase))
                    throw new Failure("A verificação SHA-256 falhou. O arquivo recebido não corresponde à publicação.");
            }
            token.ThrowIfCancellationRequested();
            if(progress!=null) progress.Report(100);
        }
    }
}
