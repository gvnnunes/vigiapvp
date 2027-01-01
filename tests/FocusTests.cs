using System;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace Vigia
{
    internal static class FocusTests
    {
        static int passed;
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException(message);
            passed++;
        }
        // Simular os dois pedidos de foco e a resposta assíncrona do Windows.
        sealed class Window
        {
            internal bool Available=true,Focused;
            internal int Foreground,Automation,FirstWaits,SecondWaits,Settled;
            internal Action<int> OnWait;
            internal Exception AutomationError;
            internal bool Acquire()
            {
                return Desktop.AcquireFocus(()=>Available,()=>Focused,()=>Foreground++,delegate {
                    Automation++;
                    if(AutomationError!=null) throw AutomationError;
                },ms=>{
                    if(ms==45 && Foreground==1 && Automation==0) FirstWaits++;
                    else if(ms==50 && Foreground==1 && Automation==1) SecondWaits++;
                    else if(ms==160) Settled++;
                    else throw new Exception("Ordem ou duração inesperada na espera do foco.");
                    if(OnWait!=null) OnWait(ms);
                });
            }
        }
        static void Main()
        {
            var w=new Window();
            w.OnWait=ms=>{ if(w.FirstWaits==2) w.Focused=true; };
            Check(w.Acquire() && w.FirstWaits==2 && w.Automation==0 && w.Settled==1,
                "O primeiro pedido recebeu foco sem usar a automação.");
            w=new Window();
            w.OnWait=ms=>{ if(w.SecondWaits==3) w.Focused=true; };
            Check(w.Acquire() && w.FirstWaits==8 && w.Automation==1 && w.SecondWaits==3 && w.Settled==1,
                "Recuperar o foco pela automação após oito esperas de 45 ms.");
            w=new Window();
            Check(!w.Acquire() && w.FirstWaits==8 && w.SecondWaits==6 && w.Settled==1,
                "Recusa de foco após as duas tentativas.");
            w=new Window();
            w.OnWait=ms=>w.Focused=ms!=160;
            Check(!w.Acquire() && w.Settled==1 && w.Automation==0,
                "Recusar o foco perdido durante a estabilização.");
            w=new Window { Available=false };
            Check(!w.Acquire() && w.Foreground==0 && w.Automation==0,"Ignorar janela indisponível.");
            w=new Window();
            w.OnWait=ms=>w.Available=false;
            Check(!w.Acquire() && w.Foreground==1 && w.Automation==0,"Não buscar a janela removida pela automação.");
            w=new Window();
            w.OnWait=ms=>{ w.Focused=true; if(ms==160) w.Available=false; };
            Check(!w.Acquire() && w.Settled==1,"Revalidar a janela mesmo após receber o foco.");
            w=new Window { AutomationError=new ElementNotAvailableException() };
            Check(!w.Acquire() && w.Automation==1 && w.SecondWaits==0 && w.Settled==0,
                "Interromper imediatamente quando o elemento desaparece.");
            foreach(var error in new Exception[]{new InvalidOperationException(),new COMException()}) {
                w=new Window { AutomationError=error };
                w.OnWait=ms=>{ if(ms==50) w.Focused=true; };
                Check(w.Acquire() && w.SecondWaits==1 && w.Settled==1,
                    "Conferir o foco real após "+error.GetType().Name);
                w=new Window { AutomationError=error };
                Check(!w.Acquire() && w.SecondWaits==6,"Erro da automação não confirma o foco.");
            }
            foreach(int cancelAt in new[]{45,50,160}) {
                w=new Window();
                w.OnWait=ms=>{ if(ms==cancelAt) throw new OperationCanceledException(); };
                try {
                    w.Acquire();
                    throw new Exception("F8 ignorado.");
                } catch(OperationCanceledException) {
                    Check(w.Automation==(cancelAt==45?0:1),"Cancelar durante a espera de "+cancelAt+" ms.");
                }
            }
            Console.WriteLine("Foco • "+passed+" testes OK.");
        }
    }
}
