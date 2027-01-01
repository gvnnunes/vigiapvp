using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;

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
        static void TestPanels(string path)
        {
            Check(new DeathLog(path).Mark()==null,"log ausente não fornece referência");
            File.WriteAllText(path,"vida=1\r\n");
            var log=new DeathLog(path);
            var mark=log.Mark();
            var current=new DeathLog(path);
            Check(mark!=null && mark.Matches(current),"mesmo log em outro monitor");
            var b=new Board();
            var w=new Client { Pid=42,Hwnd=(IntPtr)101,Started=100 };
            var sample=new Sample { Name="Rosa",Ring=Ring.Blue,Count=21 };
            b.Observe(w,sample.Name,sample.Ring);
            Action save=()=>b.RememberPanel(w,sample,mark,Stopwatch.GetTimestamp());
            sample.Feed.Add("RIVAL>ROSA");
            b.RememberPanel(w,sample,mark,Stopwatch.GetTimestamp()-29L*Stopwatch.Frequency);
            sample.Feed.Clear();
            var saved=b.TakePanel(w,current);
            Check(saved!=null && saved.Count==21 && saved.Feed.Contains("RIVAL>ROSA"),
                "29 segundos e cópia independente dos avisos");
            Check(b.TakePanel(w,current)==null,"aproveitar cada leitura uma vez");
            b.RememberPanel(w,sample,mark,Stopwatch.GetTimestamp()-31L*Stopwatch.Frequency);
            Check(b.TakePanel(w,current)==null,"expiração após 30 segundos");
            sample.Count=null;
            save();
            Check(b.TakePanel(w,current)==null,"sem contador de mortes");
            sample.Count=21;
            save();
            w.Started++;
            Check(b.TakePanel(w,current)==null,"processo novo com mesmo PID e janela");
            save();
            b.Observe(w,null,Ring.Unknown,null,true);
            b.Observe(w,null,Ring.Blue,null,true);
            Check(b.TakePanel(w,current)==null,"incerteza seguida de recuperação do ícone");
            save();
            b.Record(w,sample.Name,false,true,Result.Inactive,false);
            Check(b.TakePanel(w,current)==null,"comando invalida mesmo sem troca de modo");
            save();
            b.Sync(new List<Client>());
            b.Observe(w,sample.Name,sample.Ring);
            Check(b.TakePanel(w,current)==null,"janela fechada e reaberta");
            save();
            Check(b.Exclude(b.Players().Single()) && b.Restore(b.Removed().Single()),"retirar e reincluir");
            b.Observe(w,sample.Name,sample.Ring);
            Check(b.TakePanel(w,current)==null,"reinclusão exige outra leitura");
            save();
            File.WriteAllText(path,"vida=0\r\n");
            var replaced=new DeathLog(path);
            Check(!mark.Matches(replaced) && b.TakePanel(w,replaced)==null,
                "conteúdo do log trocado sem alterar o tamanho");
            File.AppendAllText(path,"vida=1\r\n");
            log.Poll(DateTime.Now);
            Check(!mark.Matches(log),"a marca não avança com a leitura do log");
        }
        static int Main()
        {
            string folder=Path.Combine(Path.GetTempPath(),"VigiaRows-"+Guid.NewGuid().ToString("N"));
            string path=Path.Combine(folder,"premium_client.txt");
            var journal=new Journal(folder);
            try {
                Directory.CreateDirectory(folder);
                TestPanels(path);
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
                const string timing="Fim observado 17:12:16.283 • Clique 17:12:16.537 • Demora 254 ms • Vigia minimizado sim";
                b.Record(z,"",false,false,Result.Done,false,timing:timing);
                Check(b.Events().Count==2 && b.Events()[0].Name=="Azul" && b.Events()[0].Origin=="Automática"
                    && b.Players()[1].Mode==Ring.Blue,"resultados automáticos");
                Check(b.Events()[0].Timing==timing && b.Events()[0].Outcome=="Confirmado" &&
                    b.Players()[1].Detail=="Desativação confirmada","medição não altera o resultado nem a situação");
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
                Check(fresh.Events()[2].Timing==timing && fresh.Events().Count(e=>e.Timing!=null)==1,
                    "medição persiste somente no registro original");
                Console.WriteLine("Board: {0} testes OK.",count);
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
            finally {
                if(File.Exists(path)) File.Delete(path);
                if(File.Exists(journal.FilePath)) File.Delete(journal.FilePath);
                if(Directory.Exists(folder)) Directory.Delete(folder);
            }
        }
    }
}
