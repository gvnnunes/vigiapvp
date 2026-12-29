using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;

namespace Vigia
{
    internal static class BoardTests
    {
        static int count;
        static void Check(bool condition,string what)
        {
            if(!condition) throw new InvalidOperationException(what);
            count++;
        }
        static int Main()
        {
            string folder=Path.Combine(Path.GetTempPath(),"VigiaRows-"+Guid.NewGuid().ToString("N"));
            var journal=new Journal(folder);
            try {
                var b=new Board(journal);
                var a=new Client { Pid=31,Hwnd=(IntPtr)200 };
                var z=new Client { Pid=32,Hwnd=(IntPtr)205 };
                var clients=new List<Client>{a,z};
                b.Sync(clients);
                Check(b.Players().Count==2 && b.Players()[0].Mode==Ring.Unknown,"cadastro sem inventar estado");
                b.Observe(a,null,Ring.Blue);
                Check(b.Players()[0].Name=="" && b.Players()[0].Mode==Ring.Blue,"anel sem painel");
                b.Observe(a,"Rosa",Ring.Blue);
                b.Observe(z,"Azul",Ring.Red);
                Check(b.Events().Count==0,"primeira leitura sem histórico falso");
                b.Observe(a,null,Ring.Red,null,true);
                b.Observe(a,null,Ring.Blue,null,true);
                Check(b.Events().Count==0 && b.Players()[0].Mode==Ring.Blue,"ruído de um quadro");
                b.Observe(a,null,Ring.Red,null,true);
                b.Observe(a,null,Ring.Red,null,true);
                Check(b.Events().Count==1 && b.Events()[0].Origin=="Observada","mudança visual persistente");
                b.Record(z,"",false,false,Result.InCombat,false);
                Check(b.Events().Count==1,"espera não é desligamento");
                b.Record(z,"",false,false,Result.Done,false);
                Check(b.Events().Count==2 && b.Events()[0].Name=="Azul" && b.Events()[0].Origin=="Automática"
                    && b.Players()[1].Mode==Ring.Blue,"resultados automáticos");
                b.Record(z,"",false,false,Result.Inactive,false);
                Check(b.Events().Count==2,"inativo preservado sem entrada duplicada");
                b.Record(z,"Azul",true,true,Result.Done,false);
                Check(b.Events()[0].Origin=="Manual" && b.Events()[0].Enable && b.Players()[1].Mode==Ring.Red,"manual");
                b.Observe(z,null,Ring.Unknown,null,true);
                Check(b.Players()[1].Mode==Ring.Red,"um quadro perdido");
                b.Observe(z,null,Ring.Unknown,null,true);
                Check(b.Players()[1].Mode==Ring.Unknown && b.Players()[1].Name=="Azul","imagem indisponível");
                b.Record(z,"",false,true,Result.Canceled,false);
                Check(b.Events()[0].Outcome=="Interrompido","cancelamento");
                b.Sync(new List<Client>{a});
                Check(b.Players().Count==1 && b.Events().Count==4,"janela fechada não apaga histórico");
                var fresh=new Board(new Journal(folder));
                Check(fresh.Events().Count==4 && fresh.Events()[1].Name=="Azul" &&
                    fresh.Events()[3].Name=="Rosa","restauração do histórico");
                Console.WriteLine("Board: {0} testes OK.",count);
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
            finally {
                if(File.Exists(journal.FilePath)) File.Delete(journal.FilePath);
                if(Directory.Exists(folder)) Directory.Delete(folder);
            }
        }
    }
}
