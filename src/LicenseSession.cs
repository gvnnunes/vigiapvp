using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    internal sealed class LicenseSession : IDisposable
    {
        internal static readonly Uri Endpoint=new Uri("https://tito.com.br/apps/alertas/api.php");
        internal static readonly Uri CrashEndpoint=new Uri(Endpoint,"crash.php");
        const string Invalid="Chave inválida ou desativada. Confira a chave ou fale com o administrador.";
        const string Forbidden="O servidor bloqueou o acesso à API (HTTP 403). A chave não pôde ser verificada.";
        const string HttpsRequired="A API não reconheceu a conexão HTTPS. Peça ao administrador para conferir a configuração do servidor.";
        const string Offline="Não foi possível validar a licença no servidor. Confira a conexão e tente novamente.";
        internal const int RetrySeconds=15;
        const long RefreshMs=60000, RetryMs=RetrySeconds*1000L;

        // O relógio, a próxima tentativa e a recusa são publicados juntos para a interface e o monitor.
        sealed class Validation
        {
            internal readonly long Verified,RetryAt;
            internal readonly string Problem;
            internal Validation(long verified=-1,long retryAt=-1,string problem=null)
            {
                Verified=verified; RetryAt=retryAt; Problem=problem;
            }
        }

        readonly HttpClient http;
        readonly string path;
        readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
        readonly ConcurrentDictionary<string,bool> names=new ConcurrentDictionary<string,bool>(StringComparer.OrdinalIgnoreCase);
        readonly Func<long> now;
        volatile Validation state=new Validation();
        string key;
        internal string Problem { get { return state.Problem; } }
        internal bool Unavailable { get { return state.RetryAt>=0; } }
        // A confirmação vale só neste processo. A chave salva requer uma nova validação ao abrir.
        internal bool Active { get { return state.Verified>=0; } }
        internal bool NeedsCheck {
            get {
                var current=state;
                if(current.Verified<0) return false;
                if(current.RetryAt>=0) return now()>=current.RetryAt;
                return now()-current.Verified>=RefreshMs || names.Any(p=>!p.Value);
            }
        }

        internal LicenseSession(string folder,HttpMessageHandler transport=null,Func<long> clock=null)
        {
            var elapsed=Stopwatch.StartNew();
            now=clock??(()=>elapsed.ElapsedMilliseconds);
            path=Path.Combine(folder,"licenca.dat");
            http=new HttpClient(transport??new HttpClientHandler { AllowAutoRedirect=false, UseCookies=false }) {
                Timeout=TimeSpan.FromSeconds(10), MaxResponseContentBufferSize=8192
            };
        }
        static byte[] Purpose { get { return Encoding.UTF8.GetBytes(Endpoint.AbsoluteUri); } }
        internal string SavedKey()
        {
            try {
                var secret=Convert.FromBase64String(File.ReadAllText(path));
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(secret,Purpose,DataProtectionScope.CurrentUser));
            } catch(Exception) { return null; }
        }
        async Task<string> Submit(string value,string[] batch)
        {
            string failure=Offline;
            try {
                var json=new JavaScriptSerializer {MaxJsonLength=32768,RecursionLimit=5};
                var payload=json.Serialize(new { chave=value,personagens=batch });
                using(var body=new StringContent(payload,Encoding.UTF8,"application/json"))
                using(var response=await http.PostAsync(Endpoint,body).ConfigureAwait(false)) {
                    // O Apache também pode devolver 403, sem executar o PHP de licenças.
                    if(response.StatusCode==HttpStatusCode.Forbidden) failure=Forbidden;
                    else if(response.StatusCode==HttpStatusCode.NotFound)
                        return "API de licenças não encontrada (HTTP 404). Confira a instalação do servidor.";
                    else if(response.StatusCode!=HttpStatusCode.OK)
                        return "Falha ao consultar a API (HTTP "+(int)response.StatusCode+"). A chave não pôde ser verificada.";
                    if(response.Content.Headers.ContentType==null ||
                        !String.Equals(response.Content.Headers.ContentType.MediaType,"application/json",
                            StringComparison.OrdinalIgnoreCase)) return failure;
                    var text=await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var result=json.DeserializeObject(text) as Dictionary<string,object>;
                    object ok,code;
                    if(result==null || !result.TryGetValue("valida",out ok) || !(ok is bool)) return failure;
                    if((bool)ok) return response.StatusCode==HttpStatusCode.OK && !result.ContainsKey("erro") ? null : failure;
                    if(result.TryGetValue("erro",out code)) {
                        if((code as string)=="chave_invalida") return Invalid;
                        if((code as string)=="https_obrigatorio") return HttpsRequired;
                    }
                    return failure;
                }
            } catch(Exception) { return failure; }
        }
        void RecordFailure(string error,long verified)
        {
            // Só o código chave_invalida gera Invalid. O texto recebido do servidor nunca é usado.
            state=error==Invalid ? new Validation(problem:Invalid) : new Validation(verified,now()+RetryMs);
        }
        internal async Task<string> Activate(string value)
        {
            await gate.WaitAsync().ConfigureAwait(false);
            try {
                state=new Validation();
                value=(value??"").Trim().ToUpperInvariant();
                if(!Regex.IsMatch(value,@"\AVIGIA-(?:[0-9A-F]{8}-){3}[0-9A-F]{8}\z"))
                    return "Confira o formato da chave. Cole a chave inteira, incluindo VIGIA e os hífens.";
                string error=await Submit(value,new string[0]).ConfigureAwait(false);
                if(error!=null) { RecordFailure(error,-1); return error; }
                if(SavedKey()!=value) {
                    try {
                        byte[] secret=ProtectedData.Protect(Encoding.UTF8.GetBytes(value),Purpose,DataProtectionScope.CurrentUser);
                        Preferences.WriteAtomic(path,Convert.ToBase64String(secret));
                    } catch(Exception) { return "Não foi possível salvar a licença no perfil do Windows."; }
                }
                key=value;
                state=new Validation(now());
                return null;
            } finally { gate.Release(); }
        }

        // A coleta é independente da validação. Só uma confirmação do mesmo ID
        // permite tirar o relatório da fila. Erros aqui não alteram a licença.
        internal async Task<bool> SendCrash(CrashReport report)
        {
            if(!Active || String.IsNullOrEmpty(key) || report==null || !report.Valid()) return false;
            try {
                var json=new JavaScriptSerializer {MaxJsonLength=16384,RecursionLimit=6};
                using(var body=new StringContent(json.Serialize(new {chave=key,falha=report}),Encoding.UTF8,"application/json"))
                using(var response=await http.PostAsync(CrashEndpoint,body).ConfigureAwait(false)) {
                    if(response.StatusCode!=HttpStatusCode.OK || response.Content.Headers.ContentType==null ||
                        !String.Equals(response.Content.Headers.ContentType.MediaType,"application/json",
                            StringComparison.OrdinalIgnoreCase)) return false;
                    var result=json.DeserializeObject(await response.Content.ReadAsStringAsync().ConfigureAwait(false))
                        as Dictionary<string,object>;
                    object ok,id;
                    return result!=null && result.TryGetValue("recebida",out ok) && ok is bool && (bool)ok &&
                        result.TryGetValue("id",out id) && (id as string)==report.id;
                }
            } catch(Exception) { return false; }
        }

        // O OCR só enfileira os nomes incluídos. A rede nunca ocupa a thread que opera o jogo.
        internal void Track(string name)
        {
            if(Reading.ValidName(name)) names.TryAdd(name,false);
        }
        internal async Task<bool> Refresh(bool force=false)
        {
            var before=state;
            await gate.WaitAsync().ConfigureAwait(false);
            try {
                if(!Active) return false;
                // Até uma solicitação manual respeita a espera e reaproveita a consulta em andamento.
                if(!NeedsCheck && (!force || Unavailable || before!=state)) return Active;
                string[] batch=names.Where(p=>!p.Value).Take(64).Select(p=>p.Key).ToArray();
                string error=await Submit(key,batch).ConfigureAwait(false);
                if(error!=null) {
                    RecordFailure(error,state.Verified);
                    return Active;
                }
                foreach(string name in batch) names[name]=true;
                state=new Validation(now());
                return true;
            } finally { gate.Release(); }
        }
        public void Dispose() { http.Dispose(); }
    }
}
