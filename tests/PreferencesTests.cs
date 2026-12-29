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
            return !p.Enabled && p.Minutes==30 && p.Error.Length>0;
        }
        static int Main()
        {
            string dir=Path.Combine(Path.GetTempPath(),"VigiaPrefs-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(dir,"preferencias.ini");
            string tray=Path.Combine(dir,"bandeja.ini");
            try {
                var p=new Preferences(dir);
                Check(!p.Enabled && p.Minutes==30 && p.Error=="" && !Directory.Exists(dir),"padrão");
                Check(p.Save(true,1) && p.Enabled && p.Minutes==1,"mínimo");
                p=new Preferences(dir);
                Check(p.Enabled && p.Minutes==1 && p.Error=="","reabertura");
                Check(!p.MinimizeToTray && p.SaveTray(true) && new Preferences(dir).MinimizeToTray,"bandeja opcional");
                using(var locked=new FileStream(tray,FileMode.Open,FileAccess.Read,FileShare.None))
                    Check(!p.SaveTray(false) && p.MinimizeToTray && p.Enabled && p.Minutes==1 && p.Error=="",
                        "falha na bandeja não altera a reativação");
                Check(p.Save(false,1440),"limite superior");
                p=new Preferences(dir);
                Check(p.MinimizeToTray && p.SaveTray(false) && !new Preferences(dir).MinimizeToTray,"preferências independentes");
                File.Delete(tray);
                Check(!p.Enabled && p.Minutes==1440,"intervalo preservado com opção desligada");
                string previous=File.ReadAllText(path);
                foreach(int n in new[]{-1,0,1441,Int32.MaxValue})
                    Check(!p.Save(true,n) && Safe(p) && File.ReadAllText(path)==previous,"minutos inválidos");
                using(var locked=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.None)) {
                    Check(Safe(new Preferences(dir)),"leitura bloqueada");
                    Check(!p.Save(true,75) && Safe(p),"gravação bloqueada");
                }
                Check(File.ReadAllText(path)==previous && Directory.GetFiles(dir).Length==1,
                    "mantém arquivo anterior e limpa temporário");
                Check(p.Save(true,75) && p.Error=="" && new Preferences(dir).Enabled,"recuperação");
                string valid=File.ReadAllText(path,Encoding.UTF8);
                foreach(string bad in new[]{"",valid.Replace("75","0"),valid.Replace("75","1441"),
                    valid.Replace("75","a"),valid.Replace("Ativada=1","Ativada="),
                    valid+"Ativada=1\r\n",valid.Replace("[Reativacao]","[Outro]")}) {
                    File.WriteAllText(path,bad,Encoding.UTF8);
                    Check(Safe(new Preferences(dir)),"arquivo inválido");
                }
                Check(Safe(new Preferences("relativo")) && !new Preferences(null).Save(true,5),"pasta inválida");
                Console.WriteLine("Preferences: {0} testes OK.",checks);
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
            finally {
                if(File.Exists(tray)) File.Delete(tray);
                if(File.Exists(path)) File.Delete(path);
                if(Directory.Exists(dir)) Directory.Delete(dir);
            }
        }
    }
}
