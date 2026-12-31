using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Vigia
{
    internal sealed class AppUpdate
    {
        internal static readonly Version Current=ThreeParts(typeof(AppUpdate).Assembly.GetName().Version);
        readonly string executable,receipt;
        string backup,installedDigest,previousDigest;
        internal bool RestartAfterInstall { get { return installedDigest!=null; } }
        internal bool HasReceipt { get { return File.Exists(receipt); } }
        internal bool SuccessorStarted { get; private set; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int processId);

        // Transferir o direito de pedir foco enquanto a janela que recebeu o
        // clique do usuário ainda existe. A nova instância aguarda o encerramento.
        internal void StartSuccessor(RestartInfo session)
        {
            if(!RestartAfterInstall || SuccessorStarted) return;
            try {
                using(var child=Process.Start(session.StartInfo(executable))) {
                    if(child==null) return;
                    SuccessorStarted=true;
                    AllowSetForegroundWindow(child.Id);
                }
            } catch(Exception) { } // Sem processo iniciado, Main tenta de novo após fechar.
        }

        internal AppUpdate(string executablePath,string dataFolder)
        {
            executable=Path.GetFullPath(executablePath);
            receipt=Path.Combine(dataFolder,"atualizacao-pendente.txt");
        }

        static Version ThreeParts(Version version)
        {
            return new Version(version.Major,version.Minor,version.Build);
        }
        static string Digest(string path)
        {
            using(var file=File.OpenRead(path))
            using(var hash=SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","");
        }
        static bool Matches(string path,string expected)
        {
            return String.Equals(Digest(path),expected,StringComparison.OrdinalIgnoreCase);
        }
        static void DeleteIfPossible(string path)
        {
            try { File.Delete(path); }
            catch(IOException) { }
            catch(UnauthorizedAccessException) { }
        }

        internal async Task<string> InstallAsync(GitHubReleases source,ReleaseInfo release,
            IProgress<int> progress,CancellationToken token,Func<bool> allowed)
        {
            if(release.Version<=Current) return "O Vigia já está atualizado.";
            // O download fica no mesmo volume do programa para que a troca seja atômica.
            string temp=executable+"."+Guid.NewGuid().ToString("N")+".download";
            bool created=false;
            try {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)) {
                    created=true;
                    await source.DownloadAsync(release,file,progress,token);
                    file.Flush(true);
                }
                token.ThrowIfCancellationRequested();
                if(!allowed()) return "A atualização foi interrompida. Abra o Vigia novamente.";
                Commit(temp,release,Current);
                return null;
            } catch(OperationCanceledException) { throw; }
              catch(UnauthorizedAccessException) { return "Sem permissão para atualizar nesta pasta. Mova o Vigia para uma pasta sua."; }
              catch(InvalidDataException) { return "O arquivo recebido não passou na verificação. A versão atual foi mantida."; }
              catch(BadImageFormatException) { return "O arquivo recebido é inválido. A versão atual foi mantida."; }
              catch(IOException) { return "Não foi possível gravar a atualização. Confira o espaço e as permissões da pasta."; }
              catch(Exception) { return "Não foi possível atualizar o Vigia. Confira a conexão e tente novamente."; }
            finally { if(created) DeleteIfPossible(temp); }
        }

        // A confirmação da versão lê apenas metadados. O download ainda não foi executado.
        internal void Commit(string file,ReleaseInfo release,Version previous)
        {
            if(release.Version<=previous || new FileInfo(file).Length!=release.Size ||
                !Matches(file,release.Sha256) ||
                ThreeParts(AssemblyName.GetAssemblyName(file).Version)!=release.Version ||
                FileVersionInfo.GetVersionInfo(file).ProductName!="Vigia PvP")
                throw new InvalidDataException();
            string id=Guid.NewGuid().ToString("N");
            string old=executable+"."+id+".bak";
            previousDigest=Digest(executable);
            string record=String.Join("\n",previous.ToString(3),release.Version.ToString(3),release.Sha256,
                id,previousDigest,release.Notes??"");
            Preferences.WriteAtomic(receipt,record);
            try {
                File.Replace(file,executable,old);
            } catch {
                DeleteIfPossible(receipt);
                throw;
            }
            installedDigest=release.Sha256;
            backup=old;
        }

        // Usado somente se o Windows não conseguir iniciar o novo processo.
        internal bool Rollback()
        {
            try {
                if(backup==null || !File.Exists(backup) || !Matches(executable,installedDigest)) return false;
                // O processo antigo ainda usa a imagem do backup. O Windows permite lê-la,
                // mas pode negar sua reutilização direta como arquivo de substituição.
                string copy=backup+".restore";
                File.Copy(backup,copy);
                try {
                    if(!Matches(copy,previousDigest)) return false;
                    File.Replace(copy,executable,null);
                } finally { DeleteIfPossible(copy); }
                DeleteIfPossible(backup);
                DeleteIfPossible(receipt);
                installedDigest=null;
                return true;
            } catch(Exception) { return false; }
        }

        internal bool ShowInstalled(Version running,Action<string,string,string> show)
        {
            try {
                if(!File.Exists(receipt) || new FileInfo(receipt).Length>512*1024) return false;
                var parts=File.ReadAllText(receipt,Encoding.UTF8).Split(new[]{'\n'},6);
                Guid id;
                Version before;
                if(parts.Length!=6 || !Version.TryParse(parts[0],out before) || before>=running ||
                    parts[1]!=running.ToString(3) || !Guid.TryParseExact(parts[3],"N",out id) ||
                    !Matches(executable,parts[2])) return false;
                show(parts[0],parts[1],parts[5]);
                DeleteIfPossible(receipt);
                string old=executable+"."+id.ToString("N")+".bak";
                if(File.Exists(old) && Matches(old,parts[4])) DeleteIfPossible(old);
                return true;
            } catch(IOException) { return false; }
              catch(UnauthorizedAccessException) { return false; }
        }
    }
}
