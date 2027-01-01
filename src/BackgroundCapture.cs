using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;

namespace Vigia
{
    // PrintWindow é síncrono. Um cliente travado não deve bloquear os demais,
    // nem acumular uma nova captura a cada passagem do monitor.
    internal static class BackgroundCapture
    {
        static readonly HashSet<IntPtr> busy=new HashSet<IntPtr>();

        internal static Bitmap TryGrab(IntPtr handle,Func<Bitmap> capture,CancellationToken token,int timeout=350)
        {
            token.ThrowIfCancellationRequested();
            lock(busy) if(busy.Count>=8 || !busy.Add(handle)) return null;
            int expired=0;
            var job=Task.Run(delegate {
                try {
                    if(Volatile.Read(ref expired)!=0 || token.IsCancellationRequested) return null;
                    return capture();
                } finally {
                    lock(busy) busy.Remove(handle);
                }
            });
            bool received=false;
            try {
                if(!job.Wait(timeout,token)) return null;
                token.ThrowIfCancellationRequested();
                received=true;
                return job.Result;
            } finally {
                if(!received) {
                    Volatile.Write(ref expired,1);
                    // O HDC só pode ser liberado pela própria captura, quando
                    // PrintWindow retornar. Descartar o quadro mesmo em caso de F8.
                    job.ContinueWith(done=>{
                        if(done.IsFaulted) done.Exception.Handle(_=>true);
                        else if(!done.IsCanceled && done.Result!=null) done.Result.Dispose();
                    },CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
                }
            }
        }
    }
}
