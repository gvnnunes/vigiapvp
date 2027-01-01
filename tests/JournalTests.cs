using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Vigia
{
    internal static class JournalTests
    {
        static int checks;
        static void Check(bool ok,string label)
        {
            if(!ok) throw new Exception("Falha no histórico • "+label);
            checks++;
        }
        static int Main()
        {
            string dir=Path.Combine(Path.GetTempPath(),"vigia-journal-"+Guid.NewGuid().ToString("N"));
            var log=new Journal(dir);
            try {
                Check(log.Recent(5).Count==0 && log.Error=="" && !Directory.Exists(dir),"início sem arquivo");
                var first=new Entry { Time=new DateTime(2026,12,28,1,4,3,200,DateTimeKind.Local),
                    Name="Águia",Pid=100,Enable=true,Origin="Manual",Outcome="Ativação confirmada" };
                var second=new Entry { Time=first.Time.AddSeconds(1),Name="Outro",Pid=101,
                    Enable=false,Origin="Morte PvP",Outcome="Pedido pendente" };
                Check(log.Append(first) && log.Append(second),"gravação");
                string full=File.ReadAllText(log.FilePath,Encoding.UTF8);
                Check(full.Contains("Data e hora\tPersonagem") && full.Contains("Ativação confirmada")
                    && full.Split('\n').Length==4,"cabeçalho único e acentos");
                var entries=new Journal(dir).Recent(10);
                Check(entries.Count==2 && entries[0].Name=="Outro" && !entries[0].Enable &&
                    entries[0].Origin=="Morte PvP" && entries[1].Time==first.Time &&
                    entries[1].Enable && entries[1].Pid==100,"persistência e ordem");
                Check(log.Recent(1)[0].Pid==101 && log.Recent(0).Count==0,"limite");
                File.AppendAllText(log.FilePath,"linha incompleta");
                Check(log.Append(new Entry { Name="   =1+2",Origin="+manual",Outcome="@texto\tcom\r\nquebras" }),
                    "recuperação após truncamento");
                string last=File.ReadAllLines(log.FilePath)[4];
                Check(last.Contains("\t'=1+2\t") && last.Contains("\t'+manual\t'@texto") &&
                    last.Split('\t').Length==6 && log.Recent(5).Count==3,"campos sanitizados");
                Check(log.Recent(1)[0].Name=="=1+2","leitura do nome original");
                using(var locked=new FileStream(log.FilePath,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) {
                    Check(!log.Append(first) && log.Error.Length>0,"gravação bloqueada");
                    Check(log.Recent(10).Count==0 && log.Error.Length>0,"leitura bloqueada");
                }
                Check(log.Append(first) && log.Error=="","recuperação após desbloqueio");
                Parallel.For(0,40,i=>{
                    if(!log.Append(new Entry {Name="Jogador",Pid=i,Origin="Manual",
                        Outcome=new String('ê',300)})) throw new IOException(log.Error);
                });
                Check(log.Recent(100).Count==44 && log.Recent(2).Count==2,"gravações simultâneas e leitura parcial");
                const string timing="Fim observado 17:12:16.283 • Clique 17:12:16.537 • Demora 254 ms • Vigia minimizado sim";
                second.Timing=timing;
                Check(log.Append(second),"salvar horário do clique");
                string[] fields=File.ReadLines(log.FilePath).Last().Split('\t');
                Check(fields.Length==6 && fields[5].StartsWith(second.Outcome) && fields[5].Contains(timing),
                    "resultado e medição na sexta coluna");
                entries=new Journal(dir).Recent(100);
                Check(entries.Count==45 && entries[0].Timing==timing && entries[0].Outcome==second.Outcome &&
                    entries[43].Timing==null && entries[43].Outcome==second.Outcome,
                    "registros com e sem medição coexistem");
                second.Timing="=teste\t\r\n"+new string('á',350);
                Check(log.Append(second),"salvar detalhe com caracteres de controle");
                fields=File.ReadLines(log.FilePath).Last().Split('\t');
                Check(fields.Length==6 && fields[5].Contains("'=teste   ") && log.Recent(1)[0].Timing.Length==300,
                    "sanitização e limite da medição");
                var invalid=new Journal(log.FilePath);
                Check(!invalid.Append(first) && invalid.Error.Length>0,"pasta inválida");
                Console.WriteLine("Journal: {0} testes OK.",checks);
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
            finally {
                if(File.Exists(log.FilePath)) File.Delete(log.FilePath);
                if(Directory.Exists(dir)) Directory.Delete(dir);
            }
        }
    }
}
