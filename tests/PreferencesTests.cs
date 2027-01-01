using System;
using System.IO;
using System.Text;

namespace Vigia
{
    internal static class PreferencesTests
    {
        static int checks;
        static void Check(bool ok,string label)
        {
            if(!ok) throw new Exception("Falha nas preferências • "+label);
            checks++;
        }
        static bool Safe(Preferences p)
        {
            return !p.Enabled && p.Minutes==15 && p.Error.Length>0;
        }
        static int Main()
        {
            string dir=Path.Combine(Path.GetTempPath(),"VigiaPrefs-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(dir,"preferencias.ini");
            string tray=Path.Combine(dir,"bandeja.ini");
            string scope=Path.Combine(dir,"morte-pvp.ini");
            try {
                var p=new Preferences(dir);
                Check(!p.Enabled && !p.Individual && p.Minutes==15 && p.Error=="" && !Directory.Exists(dir),"padrão");
                Check(p.SaveIndividual(true) && new Preferences(dir).Individual && !p.Enabled && p.Minutes==15 &&
                    !File.Exists(path),"primeira escolha individual sem criar preferências de reativação");
                File.Delete(scope);
                const string legacy="[Reativacao]\r\nMinutos=45\r\nAtivada=1\r\n";
                File.WriteAllText(path,legacy,Encoding.UTF8);
                p=new Preferences(dir);
                Check(!p.Individual && p.Enabled && p.Minutes==45 && p.Error=="" && File.ReadAllText(path)==legacy,
                    "arquivo antigo usa o grupo inteiro sem modificar o arquivo na abertura");
                Check(p.SaveIndividual(true) && p.Individual && File.ReadAllText(path)==legacy,
                    "selecionar quem morreu mantém o arquivo da versão 1.0.9");
                p=new Preferences(dir);
                Check(p.Individual && p.Enabled && p.Minutes==45,"preservar o prazo na migração para individual");
                using(var locked=new FileStream(scope,FileMode.Open,FileAccess.Read,FileShare.None))
                    Check(!p.SaveIndividual(false) && p.Individual && p.Enabled && p.Minutes==45 && p.Error=="",
                        "falha ao trocar a seleção mantém a escolha e o prazo anteriores");
                Check(new Preferences(dir).Individual && Directory.GetFiles(dir).Length==2,
                    "troca bloqueada preserva o arquivo e remove o temporário");
                Check(p.Save(true,1) && p.Enabled && p.Minutes==1,"mínimo");
                Check(File.ReadAllText(path)=="[Reativacao]\r\nMinutos=1\r\nAtivada=1\r\n",
                    "a versão 1.0.9 pode ler as três linhas após alterar o prazo");
                File.WriteAllText(path,legacy,Encoding.UTF8);
                p=new Preferences(dir);
                Check(p.Enabled && p.Minutes==45 && p.Individual && p.Error=="",
                    "a escolha individual sobrevive à edição do prazo pela versão anterior");
                Check(p.Save(true,1),"salvar de novo após voltar da 1.0.9");
                p=new Preferences(dir);
                Check(p.Enabled && p.Individual && p.Minutes==1 && p.Error=="","reabertura após mudar o prazo");
                Check(!p.MinimizeToTray && p.SaveTray(true) && new Preferences(dir).MinimizeToTray,"bandeja opcional");
                using(var locked=new FileStream(tray,FileMode.Open,FileAccess.Read,FileShare.None))
                    Check(!p.SaveTray(false) && p.MinimizeToTray && p.Enabled && p.Minutes==1 && p.Error=="",
                        "falha na bandeja não altera a reativação");
                Check(p.Save(false,1440),"limite superior");
                p=new Preferences(dir);
                Check(p.MinimizeToTray && p.SaveTray(false) && !new Preferences(dir).MinimizeToTray,"preferências independentes");
                File.Delete(tray);
                Check(!p.Enabled && p.Individual && p.Minutes==1440,"prazo e modo preservados com reativação desligada");
                string previous=File.ReadAllText(path);
                Check(previous=="[Reativacao]\r\nMinutos=1440\r\nAtivada=0\r\n",
                    "prazo desligado também é compatível com a versão 1.0.9");
                foreach(int n in new[]{-1,0,1441,Int32.MaxValue})
                    Check(!p.Save(true,n) && Safe(p) && p.Individual && File.ReadAllText(path)==previous,"minutos inválidos");
                using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)) {
                    var blocked=new Preferences(dir);
                    Check(Safe(blocked) && blocked.Individual,"ler seleção apesar do prazo bloqueado");
                    Check(blocked.SaveIndividual(false) && Safe(blocked) && blocked.SaveIndividual(true),
                        "alterar seleção sem sobrescrever o prazo bloqueado ou esconder o erro");
                    Check(!p.Save(true,75) && Safe(p),"gravação bloqueada");
                }
                Check(File.ReadAllText(path)==previous && Directory.GetFiles(dir).Length==2,
                    "mantém arquivo anterior e limpa temporário");
                Check(p.Save(true,75) && p.Error=="" && new Preferences(dir).Enabled,"recuperação");
                Check(p.SaveIndividual(false),"voltar ao grupo inteiro");
                p=new Preferences(dir);
                Check(!p.Individual && p.Enabled && p.Minutes==75 && p.Error=="","grupo persistido sem alterar o prazo");
                foreach(string bad in new[]{"","[MortePvP]\r\nIndividual=2\r\n","[Outro]\r\nIndividual=1\r\n",
                    "[MortePvP]\r\nIndividual=1\r\nIndividual=1\r\n"}) {
                    File.WriteAllText(scope,bad,Encoding.UTF8);
                    p=new Preferences(dir);
                    Check(!p.Individual && p.Enabled && p.Minutes==75 && p.Error=="",
                        "modo inválido volta ao grupo sem desativar o prazo");
                }
                string valid=File.ReadAllText(path,Encoding.UTF8);
                foreach(string bad in new[]{"",valid.Replace("75","0"),valid.Replace("75","1441"),
                    valid.Replace("75","a"),valid.Replace("Ativada=1","Ativada="),
                    valid+"Ativada=1\r\n",valid.Replace("[Reativacao]","[Outro]")}) {
                    File.WriteAllText(path,bad,Encoding.UTF8);
                    Check(Safe(new Preferences(dir)),"arquivo inválido");
                }
                Check(Safe(new Preferences("relativo")) && !new Preferences(null).Save(true,5) &&
                    !new Preferences(null).SaveIndividual(true),"pasta inválida");
                Console.WriteLine("Preferences: {0} testes OK.",checks);
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
            finally {
                if(File.Exists(scope)) File.Delete(scope);
                if(File.Exists(tray)) File.Delete(tray);
                if(File.Exists(path)) File.Delete(path);
                if(Directory.Exists(dir)) Directory.Delete(dir);
            }
        }
    }
}
