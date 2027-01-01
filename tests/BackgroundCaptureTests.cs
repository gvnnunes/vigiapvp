using System;
using System.Drawing;
using System.Threading;

namespace Vigia
{
    internal static class BackgroundCaptureTests
    {
        static int passed;
        static void Check(bool ok,string message)
        {
            if(!ok) throw new InvalidOperationException("Captura em segundo plano • "+message);
            passed++;
        }

        static void DelayedWindow(bool cancel)
        {
            IntPtr handle=(IntPtr)10;
            using(var stop=new CancellationTokenSource())
            using(var release=new ManualResetEventSlim())
            using(var started=new ManualResetEventSlim()) {
                int calls=0;
                Func<Bitmap> slow=delegate {
                    Interlocked.Increment(ref calls);
                    started.Set();
                    if(cancel) stop.Cancel();
                    if(!release.Wait(10000)) throw new TimeoutException();
                    return new Bitmap(2,2);
                };
                try {
                    bool canceled=false;
                    try {
                        using(var late=BackgroundCapture.TryGrab(handle,slow,stop.Token,cancel?4000:350))
                            Check(late==null,"o monitor não esperou indefinidamente pela resposta");
                    } catch(OperationCanceledException) { canceled=true; }
                    Check(canceled==cancel && started.IsSet,"cancelamento durante uma captura em andamento");
                    using(var same=BackgroundCapture.TryGrab(handle,slow,CancellationToken.None))
                        Check(same==null && calls==1,"a mesma janela não acumula capturas");
                    using(var other=BackgroundCapture.TryGrab((IntPtr)11,()=>new Bitmap(3,3),CancellationToken.None,3000))
                        Check(other!=null && other.Width==3,"outra janela continua disponível");
                } finally { release.Set(); }
                Bitmap fresh=null;
                bool resumed=SpinWait.SpinUntil(delegate {
                    fresh=BackgroundCapture.TryGrab(handle,()=>new Bitmap(4,4),CancellationToken.None,3000);
                    return fresh!=null;
                },4000);
                using(fresh) Check(resumed && fresh.Width==4 && calls==1,"a próxima captura usa uma imagem nova");
            }
        }

        public static void Main()
        {
            var desktop=new Desktop(CancellationToken.None);
            Check(desktop.Grab(new Client(),true)==null,"janela inválida");
            using(var first=BackgroundCapture.TryGrab((IntPtr)10,()=>new Bitmap(1,1),CancellationToken.None,3000))
                Check(first!=null && first.Width==1,"captura imediata");
            DelayedWindow(false);
            DelayedWindow(true);
            Console.WriteLine("OK • "+passed+" verificações da captura em segundo plano");
        }
    }
}
