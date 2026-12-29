using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Vigia
{
    internal enum BotState { Off, Watching, Countdown }
    // O ícone da janela já muda de cor. A sobreposição dá um segundo sinal
    // nos botões agrupados e permite distinguir os estados só pelo desenho.
    internal static class TaskbarStatus
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);
        internal static readonly int ButtonCreated=RegisterWindowMessage("TaskbarButtonCreated");

        [ComImport,Guid("56FDF344-FD6D-11D0-958A-006097C9A090")]
        class TaskbarList {}

        // Os métodos anteriores a SetOverlayIcon preservam a ordem da interface COM.
        [ComImport,Guid("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF"),
            InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbarList3
        {
            void HrInit();
            void AddTab(IntPtr w);
            void DeleteTab(IntPtr w);
            void ActivateTab(IntPtr w);
            void SetActiveAlt(IntPtr w);
            void MarkFullscreenWindow(IntPtr w,bool full);
            void SetProgressValue(IntPtr w,ulong done,ulong total);
            void SetProgressState(IntPtr w,uint state);
            void RegisterTab(IntPtr w,IntPtr owner);
            void UnregisterTab(IntPtr w);
            void SetTabOrder(IntPtr w,IntPtr before);
            void SetTabActive(IntPtr w,IntPtr owner,uint reserved);
            void ThumbBarAddButtons(IntPtr w,uint count,IntPtr buttons);
            void ThumbBarUpdateButtons(IntPtr w,uint count,IntPtr buttons);
            void ThumbBarSetImageList(IntPtr w,IntPtr list);
            void SetOverlayIcon(IntPtr w,IntPtr icon,[MarshalAs(UnmanagedType.LPWStr)]string description);
        }

        static Bitmap Badge(BotState state)
        {
            int size=SystemInformation.SmallIconSize.Width;
            var image=new Bitmap(size,size);
            using(var g=Graphics.FromImage(image))
            using(var fill=new SolidBrush(state==BotState.Watching?Color.FromArgb(74,248,190):
                state==BotState.Countdown?Color.FromArgb(209,166,255):Color.FromArgb(255,205,71)))
            using(var dark=new SolidBrush(Color.FromArgb(4,10,18))) {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(size/16f,size/16f);
                g.FillEllipse(dark,0,0,16,16);
                g.FillEllipse(fill,1,1,14,14);
                if(state==BotState.Watching) {
                    using(var pen=new Pen(dark,2)) {
                        pen.LineJoin=LineJoin.Round;
                        g.DrawLines(pen,new[]{new Point(5,8),new Point(8,11),new Point(12,6)});
                    }
                } else if(state==BotState.Countdown) {
                    using(var pen=new Pen(dark,2)) {
                        pen.LineJoin=LineJoin.Round;
                        g.DrawLines(pen,new[]{new Point(8,3),new Point(8,8),new Point(12,10)});
                    }
                } else {
                    g.SmoothingMode=SmoothingMode.None;
                    g.FillRectangle(dark,4,4,3,8);
                    g.FillRectangle(dark,9,4,3,8);
                }
            }
            return image;
        }
        internal static void Show(IntPtr window,BotState state)
        {
            ITaskbarList3 taskbar=null;
            try {
                taskbar=(ITaskbarList3)new TaskbarList();
                taskbar.HrInit();
                using(var image=Badge(state)) {
                    IntPtr handle=image.GetHicon();
                    try { taskbar.SetOverlayIcon(window,handle,state==BotState.Watching?"Bot ligado":
                        state==BotState.Countdown?"Aguardando reativação do PvP":"Bot desligado"); }
                    finally { DestroyIcon(handle); }
                }
            } catch(ExternalException) {
                // A troca de cor do ícone principal independe do Explorer.
            } catch(InvalidCastException) {
                // Shell sem suporte a ITaskbarList3.
            } finally {
                if(taskbar!=null) Marshal.ReleaseComObject(taskbar);
            }
        }
    }
}
