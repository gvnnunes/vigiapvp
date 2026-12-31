using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vigia
{
    // Um pedido por janela do reinício. O Windows pode apenas piscar o ícone
    // quando outro aplicativo recebeu o foco entre o encerramento e a abertura.
    internal static class UpdateFocus
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        internal static void OnOpen(Form form)
        {
            form.Shown+=delegate {
                if(form.IsDisposed || form.Disposing || !form.Visible) return;
                if(form.WindowState==FormWindowState.Minimized) form.WindowState=FormWindowState.Normal;
                form.BringToFront();
                form.Activate();
                // Aguardar a primeira pintura e a ativação do dono do modal.
                form.BeginInvoke((Action)(()=>Present(form,GetForegroundWindow())));
            };
        }

        internal static void Present(Form form,IntPtr foreground)
        {
            if(form.IsDisposed || form.Disposing || !form.Visible || form.TopMost ||
                form.WindowState==FormWindowState.Minimized || foreground==form.Handle) return;
            // Se o teclado permanecer no jogo, deixar o diálogo visível por um
            // instante para permitir o clique. Não disputar foco nem fixar a janela.
            var release=new Timer { Interval=1800 };
            EventHandler done=null;
            done=delegate {
                release.Stop();
                release.Dispose();
                form.Deactivate-=done;
                form.VisibleChanged-=done;
                form.Disposed-=done;
                if(!form.IsDisposed && !form.Disposing) form.TopMost=false;
            };
            release.Tick+=done;
            form.VisibleChanged+=done;
            form.Disposed+=done;
            form.Deactivate+=done;
            release.Start();
            form.TopMost=true;
            form.BringToFront();
            form.Activate();
        }
    }
}
