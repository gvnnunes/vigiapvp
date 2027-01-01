using System;

namespace Vigia
{
    internal static class DisableTimingTests
    {
        static int passed;
        static void Check(bool test,string description)
        {
            if(!test) throw new InvalidOperationException(description);
            passed++;
        }

        static ActionStamp At(int ms,string state)
        {
            return new ActionStamp(new DateTime(2026,12,28,23,59,59,900).AddMilliseconds(ms),
                TimeSpan.FromMilliseconds(ms),state);
        }

        static void Main()
        {
            var times=new DisableTiming();
            times.Identify("Teste");
            Check(times.Describe()==null && !times.SentClick,"Nenhuma leitura inicial");
            times.Released(At(0,"sim (bandeja)"));
            Check(times.Describe().Contains("Botão não reconhecido • Sem clique"),"Fim sem botão");
            times.Released(At(20,"sim"));
            times.Ready(At(40,"sim"),true);
            times.Ready(At(60,"sim"),true);
            Check(!times.SentClick && times.Describe().Contains("Sem clique"),"Clique bloqueado");
            times.Sent(At(200,"não"));
            var text=times.Describe();
            Check(times.SentClick && text.Contains("Fim da contagem observado 23:59:59.900") &&
                text.Contains("Botão disponível 23:59:59.940") && text.Contains("Clique 00:00:00.100") &&
                text.Contains("Do fim ao clique 200 ms"),"Primeira imagem e virada da meia-noite");
            Check(text.Contains("Vigia minimizado na leitura = sim (bandeja) • No clique = não"),
                "Mudança da bandeja para janela aberta");
            times.Countdown();
            Check(!times.SentClick && times.Describe()==null,"Nova contagem após clique");
            times.Ready(At(300,"não"),false);
            times.Sent(new ActionStamp(new DateTime(2026,12,28,23,0,0),TimeSpan.FromMilliseconds(452),"não"));
            Check(times.Describe().Contains("Sem contagem observada") &&
                times.Describe().Contains("Do botão ao clique 152 ms • Vigia minimizado = não"),
                "Botão já visível e relógio local reajustado");
            times.Identify("Outro");
            Check(times.Describe()==null,"Mudança de personagem entre tentativas descarta os horários");
            Console.WriteLine("DisableTiming: {0} testes OK.",passed);
        }
    }
}
