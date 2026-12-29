using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace Vigia
{
    internal static class LocalDataTests
    {
        static void Check(bool ok,string message)
        {
            if(!ok) throw new Exception("Falha no cache local • "+message);
        }

        static void TestSettings(string root,string portable)
        {
            string old=Directory.CreateDirectory(Path.Combine(root,"anterior")).FullName;
            string profile=Path.Combine(root,"perfil");
            var errors=new List<string>();
            var original=new Preferences(old);
            Check(original.Save(true,42) && original.SaveTray(true),"gravar versão anterior");
            var entry=new Entry {Pid=123,Name="Águia",Origin="Manual",Outcome="Confirmado"};
            Check(new Journal(old).Append(entry),"criar histórico");

            long start=15000;
            Func<int,long> timestamp=pid=>pid==123?start:0;
            var first=new LocalData(profile,old,errors.Add,timestamp);
            var prefs=new Preferences(first.Folder);
            Check(prefs.Enabled && prefs.Minutes==42 && prefs.MinimizeToTray,"importar configurações");
            var journal=new Journal(first.Folder);
            Check(journal.Recent(2)[0].Name==entry.Name,"importar histórico");
            using(var form=new MainForm(null,profile)) {
                var field=typeof(MainForm).GetField("options",BindingFlags.Instance|BindingFlags.NonPublic);
                var options=(ReactivationBar)field.GetValue(form);
                Check(options.Automatic && options.Minutes==42,"carregar a configuração na interface");
            }
            Check(prefs.Save(false,57) && prefs.SaveTray(false) && journal.Append(entry),"alterar configurações");
            string file=Path.Combine(first.Folder,"janelas.ini");
            File.WriteAllText(file,"[ForaDoVigia]\r\n15000\t123/456\tÁguia\r\n15500\t321/123\tÁGUIA\r\n");
            start=0;

            var again=new LocalData(profile,old,errors.Add,timestamp);
            var moved=new LocalData(profile,portable,errors.Add,timestamp);
            prefs=new Preferences(moved.Folder);
            Check(again.Folder==moved.Folder && !prefs.Enabled && prefs.Minutes==57 && !prefs.MinimizeToTray,
                "preservar alterações ao reabrir e mover o executável");
            Check(new Journal(moved.Folder).Recent(10).Count==2,"histórico após a mudança");
            Check(new Preferences(old).Minutes==42 && new Journal(old).Recent(10).Count==1,"preservar originais");

            var session=moved.ReadRemoved();
            Check(!session.Monitor && session.Removed.Count==1 && session.Removed[0].Name==entry.Name &&
                session.Removed[0].Key==null,"importar nomes antigos mesmo com o jogo fechado, sem duplicar");
            Check(File.ReadAllText(file)=="[ForaDoVigia]\r\nNome\tÁguia\r\n","migrar para nomes sem PID");
            var board=new Board(null,null,moved.ReadRemoved());
            var oldWindow=new Client {Pid=123,Hwnd=(IntPtr)456};
            var newWindow=new Client {Pid=987,Hwnd=(IntPtr)654};
            board.Observe(oldWindow,"Águia2",Ring.Red);
            board.Observe(newWindow,"áGUIA",Ring.Blue);
            Check(board.Included(oldWindow) && !board.Included(newWindow) && board.Players().Count==1,
                "identificar em outra janela sem bloquear outro nome no PID antigo");
            board.Sync(new List<Client>());
            Check(board.Removed().Count==1 && board.Removed()[0].Pid==0,"lembrar nome sem a janela");
            Check(board.Restore(board.Removed()[0]),"reincluir mesmo com o jogo fechado");
            moved.SaveRemoved(board.Removed());
            Check(moved.ReadRemoved().Removed.Count==0,"preservar reinclusão");
            board.Observe(newWindow,"Águia",Ring.Red);
            Check(board.Exclude(board.Players()[0]),"retirar pelo nome");
            moved.SaveRemoved(board.Removed());
            var reopened=new Board(null,null,new LocalData(profile,portable,errors.Add,timestamp).ReadRemoved());
            reopened.Observe(oldWindow,"Águia",Ring.Blue);
            Check(!reopened.Included(oldWindow) && reopened.Removed().Count==1,"nova retirada após reabrir o Vigia");
            reopened.Sync(new List<Client>{oldWindow},true);
            reopened.Observe(oldWindow,"Outro",Ring.Blue);
            Check(reopened.Included(oldWindow) && reopened.Removed().Count==1,"troca de personagem durante nova leitura");
            start=15000;
            moved.SaveRemoved(new List<PlayerRow>{new PlayerRow{Pid=123,Key="123/456"}});
            Check(moved.ReadRemoved().Removed.Count==1,"sem nome, retirar apenas a janela");
            start++;
            Check(moved.ReadRemoved().Removed.Count==0,"sem nome, ignorar PID reutilizado");
            var fresh=new LocalData(Path.Combine(root,"outro perfil"),portable,errors.Add,timestamp);
            prefs=new Preferences(fresh.Folder);
            Check(!prefs.Enabled && prefs.Minutes==30 && !prefs.MinimizeToTray && fresh.ReadRemoved()==null &&
                new Journal(fresh.Folder).Recent(10).Count==0,"isolar usuários");
            Check(errors.Count==0,String.Join(" • ",errors));
        }

        [STAThread] static int Main(string[] args)
        {
            string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"dados-"+Guid.NewGuid().ToString("N"));
            string portable=Directory.CreateDirectory(Path.Combine(root,"pasta avulsa")).FullName;
            string exe=Path.Combine(portable,"Vigia PvP.exe");
            string before=Environment.CurrentDirectory;
            try {
                File.Copy(args[1],exe);
                using(var image=new Bitmap(args[0])) {
                    Environment.CurrentDirectory=portable;
                    var app=Assembly.LoadFile(exe);
                    foreach(string name in new[]{"Vigia.vigia.ico","Vigia.digits.ttf","Vigia.OFL-PlusJakartaSans.txt"})
                        Check(app.GetManifestResourceInfo(name)!=null,"recurso "+name);
                    var find=app.GetType("Vigia.Vision").GetMethod("FindPanel");
                    var read=app.GetType("Vigia.Counter").GetMethod("Read");
                    var panel=(Rectangle)find.Invoke(null,new object[]{image});
                    Check(panel.Contains(192,414),"reconhecer painel com o executável isolado");
                    Check(Object.Equals(read.Invoke(null,new object[]{image,panel}),21),"ler mortes sem fonte externa");
                }
                TestSettings(root,portable);
                Check(Directory.GetFileSystemEntries(portable).Length==1,"manter somente o .exe na pasta");
                Console.WriteLine("Cache local, migração, exclusões e leitura de 21 mortes com o .exe isolado OK.");
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
              finally { Environment.CurrentDirectory=before; }
        }
    }
}
