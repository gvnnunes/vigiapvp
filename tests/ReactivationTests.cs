using System;
using System.Collections.Generic;

namespace Vigia
{
    internal static class ReactivationTests
    {
        static int tests;
        static void Check(bool condition,string text)
        {
            if(!condition) throw new Exception("Falha em reativação • "+text);
            tests++;
        }
        static void TestIndividual()
        {
            TimeSpan clock=TimeSpan.Zero;
            var t=new Reactivation(()=>clock);
            var a=new PlayerRow {Key="1",Name="Ana",Seen=DateTime.Now,Mode=Ring.Blue,Started=101};
            var b=new PlayerRow {Key="2",Name="Bia",Seen=DateTime.Now,Mode=Ring.Red,Started=102};
            var c=new PlayerRow {Key="3",Name="Caio",Seen=DateTime.Now,Mode=Ring.Blue,Started=103};
            var rows=new List<PlayerRow>{a,b};
            List<PlayerRow> due;
            int ticket;
            t.Configure(false,30,true);
            Check(t.Individual && !t.Due(rows,out ticket,out due) && t.Remaining(a)=="",
                "morte individual independente da reativação");
            t.Configure(true,30,true);
            t.Track(rows);
            Check(t.CountingDown && t.Remaining(a)=="00:30:00" && t.Remaining(b)=="","só a inativa conta");
            clock+=TimeSpan.FromMinutes(10);
            b.Mode=Ring.Blue;
            rows.Reverse();
            t.Track(rows);
            Check(t.Remaining(a)=="00:20:00" && t.Remaining(b)=="00:30:00" && t.Status.Contains("00:20:00"),
                "prazos diferentes e próxima reativação visível");
            rows.Add(c);
            t.Track(rows);
            clock+=TimeSpan.FromMinutes(3);
            t.ResetFor(c.Key);
            rows.Remove(c);
            t.Track(rows);
            Check(t.Remaining(a)=="00:17:00" && t.Remaining(b)=="00:27:00" && t.Remaining(c)=="",
                "retirar terceiro não altera os dois prazos");
            clock+=TimeSpan.FromMinutes(17);
            a.Misses=1;
            Check(!t.Due(rows,out ticket,out due) && t.Remaining(a)=="" && t.Remaining(b)=="00:10:00",
                "incerteza de uma conta não interrompe a outra");
            a.Misses=0;
            t.Editing=true;
            Check(!t.Due(rows,out ticket,out due),"não reativar ao editar");
            t.Editing=false;
            Check(t.Due(rows,out ticket,out due) && due.Count==1 && due[0]==a && t.Valid(ticket) &&
                t.CountingDown && t.Remaining(b)=="00:10:00","liberar somente a conta vencida");
            Check(!t.Due(rows,out ticket,out due),"não duplicar envio da conta vencida");
            a.Mode=Ring.Red;
            t.Track(rows);
            a.Mode=Ring.Blue;
            clock+=TimeSpan.FromMinutes(2);
            t.Track(rows);
            Check(t.Remaining(a)=="00:30:00" && t.Remaining(b)=="00:08:00","segundo ciclo de uma única conta");
            b.Name="BiA";
            clock+=TimeSpan.FromMinutes(8);
            Check(t.Due(rows,out ticket,out due) && due.Count==1 && due[0]==b && t.Remaining(a)=="00:22:00",
                "variação de maiúsculas não reinicia a contagem");
            int issued=ticket;
            t.Configure(true,30,false);
            Check(!t.Valid(issued) && t.Remaining(a)=="" && !t.Due(rows,out ticket,out due) &&
                due==null && t.Status.EndsWith("00:30:00"),"troca para coletivo invalida autorizações e prazos");
            t.Configure(true,1,true);
            t.Track(rows);
            clock+=TimeSpan.FromMinutes(1);
            b.Name="Outro";
            Check(t.Due(rows,out ticket,out due) && due.Count==1 && due[0]==a && t.Remaining(b)=="00:01:00",
                "não reaproveitar o prazo na troca de personagem");
            clock+=TimeSpan.FromMinutes(1);
            b.Started++;
            Check(!t.Due(rows,out ticket,out due) && t.Remaining(b)=="00:01:00","processo novo na mesma janela");
            rows.Add(c);
            t.Track(rows);
            clock+=TimeSpan.FromMinutes(1);
            Check(t.Due(rows,out ticket,out due) && due.Count==2 && due.Contains(b) && due.Contains(c),
                "dois prazos simultâneos sem tocar na primeira conta");
            t.Reset();
            Check(!t.Valid(ticket) && !t.CountingDown && t.Remaining(c)=="" && t.Individual,
                "parar apaga prazos sem trocar o modo");
        }
        static int Main()
        {
            try {
                TestIndividual();
                TimeSpan clock=TimeSpan.Zero;
                var t=new Reactivation(()=>clock);
                var a=new PlayerRow {Key="1",Name="Ana",Seen=DateTime.Now,Mode=Ring.Blue};
                var b=new PlayerRow {Key="2",Name="Bia",Seen=DateTime.Now,Mode=Ring.Red};
                var rows=new List<PlayerRow>{a,b};
                int ticket;
                Check(!t.Enabled && !t.Due(rows,out ticket),"desligado por padrão");
                t.Configure(true,Preferences.DefaultMinutes);
                Check(!t.Due(new List<PlayerRow>(),out ticket),"sem clientes");
                Check(!t.Due(rows,out ticket),"grupo misto");
                Check(!t.CountingDown,"espera pelo grupo ainda sem prazo");
                clock=TimeSpan.FromHours(2);
                b.Mode=Ring.Blue;
                Check(!t.Due(rows,out ticket) && t.Status.EndsWith("00:15:00"),"quinze minutos após o último desligamento");
                Check(t.CountingDown,"cor de espera com prazo válido");
                t.Editing=true;
                Check(!t.CountingDown,"edição suspende o indicador");
                t.Editing=false;
                rows.Reverse();
                clock+=TimeSpan.FromSeconds(899);
                Check(!t.Due(rows,out ticket) && t.Status.EndsWith("00:00:01"),"não antecipar, ignorar ordem");
                b.Mode=Ring.Unknown;
                clock+=TimeSpan.FromSeconds(1);
                Check(!t.Due(rows,out ticket),"estado duvidoso no vencimento");
                Check(!t.CountingDown,"sem indicação de contagem quando falta leitura");
                b.Mode=Ring.Blue;
                Check(t.Due(rows,out ticket) && t.Valid(ticket),"grupo confirmado e prazo atingido");
                Check(!t.CountingDown,"fim da cor de espera antes de clicar");
                int old=ticket;
                Check(!t.Due(rows,out ticket),"apenas uma rodada");
                t.Reset();
                Check(!t.Valid(old),"interrupção invalida autorização");
                t.Configure(true,1);
                Check(!t.Due(rows,out ticket),"nova rodada");
                clock+=TimeSpan.FromSeconds(40);
                a.Mode=Ring.Red;
                Check(!t.Due(rows,out ticket),"conta ativa cancela contagem");
                a.Mode=Ring.Blue;
                Check(!t.Due(rows,out ticket) && t.Status.EndsWith("00:01:00"),"nova desativação");
                clock+=TimeSpan.FromMinutes(1);
                a.Name="Outra";
                Check(!t.Due(rows,out ticket),"troca de personagem");
                clock+=TimeSpan.FromMinutes(1);
                rows.Remove(b);
                Check(!t.Due(rows,out ticket),"mudança de janelas reinicia prazo");
                clock+=TimeSpan.FromMinutes(1);
                a.Candidate=Ring.Red;
                Check(!t.Due(rows,out ticket),"leitura em confirmação");
                a.Candidate=Ring.Unknown;
                Check(t.Due(rows,out ticket),"prazo de um minuto");
                t.Configure(false,1);
                Check(!t.Valid(ticket) && !t.Due(rows,out ticket),"desmarcar invalida rodada");
                t.Configure(true,20);
                t.Due(rows,out ticket);
                clock+=TimeSpan.FromMinutes(19);
                t.Configure(true,3);
                Check(!t.Due(rows,out ticket) && t.Status.EndsWith("00:03:00"),"edição reinicia o intervalo");
                clock+=TimeSpan.FromMinutes(3);
                t.Editing=true;
                Check(!t.Due(rows,out ticket),"aguardar edição do prazo mesmo no vencimento");
                t.Editing=false;
                Check(t.Due(rows,out ticket),"novo intervalo");
                t.Editing=true;
                t.Editing=false;
                Check(!t.Valid(ticket),"edição interrompe clique já autorizado");
                t.Configure(true,0);
                Check(!t.Enabled && !t.Valid(ticket),"zero inválido");
                Console.WriteLine("Reactivation: {0} testes OK.",tests);
                return 0;
            } catch(Exception e) { Console.WriteLine(e); return 1; }
        }
    }
}
