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
        static int Main()
        {
            try {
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
                Check(!t.Due(rows,out ticket) && t.Status.EndsWith("00:30:00"),"meia hora após o último desligamento");
                Check(t.CountingDown,"cor de espera com prazo válido");
                t.Editing=true;
                Check(!t.CountingDown,"edição suspende o indicador");
                t.Editing=false;
                rows.Reverse();
                clock+=TimeSpan.FromSeconds(1799);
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
