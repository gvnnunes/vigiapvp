using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;

namespace Vigia
{
    internal static class AppUpdateTests
    {
        static void Check(bool ok,string description)
        {
            if(!ok) throw new Exception("Falha na instalação • "+description);
        }
        static string Hash(string path)
        {
            using(var data=File.OpenRead(path))
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");
        }
        static void Reject(Action op)
        {
            try { op(); }
            catch(InvalidDataException) { return; }
            throw new Exception("Falha ao recusar pacote incorreto");
        }
        static void TestRunning(string source)
        {
            string running=Assembly.GetExecutingAssembly().Location;
            string oldHash=Hash(running);
            string here=Path.GetDirectoryName(running);
            string candidate=Path.Combine(here,"arquivo.download");
            var version=AppUpdate.Current;
            var previous=new Version(0,9,0);
            var release=new ReleaseInfo{
                Version=version, Size=new FileInfo(source).Length, Sha256=Hash(source),
                Notes="- Melhorias na leitura.\n- Preserva a configuração."
            };
            var update=new AppUpdate(running,here);
            File.Copy(source,candidate);
            Reject(()=>update.Commit(candidate,release,version));
            release.Version=new Version(version.Major+1,0,0);
            Reject(()=>update.Commit(candidate,release,previous));
            release.Version=version;
            string original=release.Sha256;
            release.Sha256=new string('0',64);
            Reject(()=>update.Commit(candidate,release,previous));
            Check(Hash(running)==oldHash,"manter o executável original em caso de falha");
            release.Sha256=original;
            update.Commit(candidate,release,previous);
            Check(Hash(running)==original && update.RestartAfterInstall && update.Rollback() &&
                !update.RestartAfterInstall && Hash(running)==oldHash,
                "restaurar o aplicativo após falha ao reiniciar");
            File.Copy(source,candidate);
            update.Commit(candidate,release,previous);
            var newProcess=new AppUpdate(running,here);
            int shown=0;
            Action<string,string,string> show=(from,to,notes)=>{
                Check(from==previous.ToString() && to==version.ToString() && notes==release.Notes,"notas e versões");
                shown++;
            };
            Check(!newProcess.ShowInstalled(previous,show),"não exibir antes da instalação");
            Check(newProcess.ShowInstalled(version,show) && !newProcess.ShowInstalled(version,show) && shown==1,
                "notas exibidas uma única vez");
        }
        static int Main(string[] args)
        {
            try {
                if(args[0]=="--em-execucao") {
                    TestRunning(args[1]);
                    return 0;
                }
                // O filho troca sua própria imagem de teste enquanto executa. O Vigia real não é iniciado.
                string folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Teste de atualização");
                Directory.CreateDirectory(folder);
                var child=Path.Combine(folder,"Vigia de teste.exe");
                File.Copy(Assembly.GetExecutingAssembly().Location,child);
                var start=new ProcessStartInfo(child,"--em-execucao \""+args[1]+"\"") {
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=folder,RedirectStandardOutput=true
                };
                using(var p=Process.Start(start)) {
                    Check(p.WaitForExit(20000),"tempo excedido");
                    Check(p.ExitCode==0,"substituir o aplicativo em execução • "+p.StandardOutput.ReadToEnd());
                }
                Check(Hash(child)==Hash(args[1]),"executável correto após troca");
                Console.WriteLine("AppUpdate: troca em execução, rollback, versão, integridade e notas únicas OK.");
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
