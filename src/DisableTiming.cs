using System;
using System.Globalization;

namespace Vigia
{
    // Hora local para correlacionar as imagens e o clique com o log do jogo.
    // Intervalos usam o relógio monotônico do monitor, inclusive à meia-noite.
    internal struct ActionStamp
    {
        internal readonly DateTime Local;
        internal readonly TimeSpan Elapsed;
        internal readonly string Minimized;

        internal ActionStamp(DateTime local,TimeSpan elapsed,string minimized)
        {
            Local=local;
            Elapsed=elapsed;
            Minimized=minimized;
        }

        internal string Time { get { return Local.ToString("HH:mm:ss.fff",CultureInfo.InvariantCulture); } }
    }

    // Uma instância por janela e por pedido. As marcas nunca autorizam cliques.
    internal sealed class DisableTiming
    {
        ActionStamp? end,button,click;
        string character;

        internal void Identify(string name)
        {
            if(character!=null && !String.Equals(character,name,StringComparison.OrdinalIgnoreCase)) Countdown();
            character=name;
        }

        internal void Countdown()
        {
            end=button=click=null;
        }

        internal void Released(ActionStamp frame)
        {
            if(!end.HasValue) end=frame;
        }

        internal void Ready(ActionStamp frame,bool afterCombat)
        {
            if(afterCombat) Released(frame);
            if(!button.HasValue) button=frame;
        }

        internal void Sent(ActionStamp stamp) { click=stamp; }
        internal bool SentClick { get { return click.HasValue; } }

        internal string Describe()
        {
            if(!end.HasValue && !button.HasValue) return null;
            var start=end??button.Value;
            string text=(end.HasValue?"Fim da contagem observado "+start.Time:"Sem contagem observada")+
                (button.HasValue?" • Botão disponível "+button.Value.Time:" • Botão não reconhecido");
            if(!click.HasValue) return text+" • Sem clique • Vigia minimizado na leitura = "+start.Minimized;
            var sent=click.Value;
            var ms=(sent.Elapsed-start.Elapsed).TotalMilliseconds;
            text+=" • Clique "+sent.Time+" • "+(end.HasValue?"Do fim ao clique":"Do botão ao clique")+
                " "+ms.ToString("0",CultureInfo.InvariantCulture)+" ms";
            if(start.Minimized==sent.Minimized) return text+" • Vigia minimizado = "+sent.Minimized;
            return text+" • Vigia minimizado na leitura = "+start.Minimized+" • No clique = "+sent.Minimized;
        }
    }
}
