using System;
using System.Drawing;
using System.Reflection;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Vigia
{
    internal static class StatusIconTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        const int WM_GETICON=0x007F, ICON_SMALL=0, ICON_BIG=1;
        static readonly Type FormType=typeof(MainForm);
        static readonly MethodInfo Update=FormType.GetMethod("UpdateBanner",Private);
        static readonly MethodInfo Proc=FormType.GetMethod("WndProc",Private);

        static IntPtr ReadIcon(MainForm form,int size)
        {
            // A mensagem passa apenas pelo procedimento da janela oculta deste teste.
            object[] args={Message.Create(form.Handle,WM_GETICON,(IntPtr)size,IntPtr.Zero)};
            Proc.Invoke(form,args);
            IntPtr handle=((Message)args[0]).Result;
            if(handle==IntPtr.Zero) throw new Exception("WM_GETICON sem ícone para o tamanho "+size);
            return handle;
        }

        static void CheckColor(IntPtr handle,BotState state,string size)
        {
            using(var icon=Icon.FromHandle(handle))
            using(var image=icon.ToBitmap()) {
                int amber=0,turquoise=0,purple=0;
                for(int y=0;y<image.Height;y++)
                    for(int x=0;x<image.Width;x++) {
                        Color c=image.GetPixel(x,y);
                        if(c.A<128) continue;
                        if(c.R>140 && c.R>=c.G && c.G>65 && c.G-c.B>20) amber++;
                        if(c.G>120 && c.B>90 && c.G-c.R>40 && c.B-c.R>20) turquoise++;
                        if(c.B>150 && c.B-c.G>45 && c.R-c.G>30) purple++;
                    }
                int expected=state==BotState.Countdown?purple:state==BotState.Watching?turquoise:amber;
                int other=purple+amber+turquoise-expected;
                if(expected*20<image.Width*image.Height || expected<=5*other)
                    throw new Exception(String.Format("Ícone {0}, bot {1}. Pixels âmbar {2}, turquesa {3}, roxo {4}.",
                        size,state,amber,turquoise,purple));
            }
        }

        [STAThread] static int Main()
        {
            try { CheckWindow(); return 0; }
            catch(Exception e) { Console.WriteLine(e); return 1; }
        }

        static void CheckWindow()
        {
            using(var form=new MainForm(null,AppDomain.CurrentDomain.BaseDirectory)) {
                ((Timer)FormType.GetField("pulse",Private).GetValue(form)).Stop();
                form.WindowState=FormWindowState.Minimized;
                if(form.Handle==IntPtr.Zero || form.Visible) throw new Exception("Esperava uma janela oculta.");
                var timer=(Reactivation)FormType.GetField("timer",Private).GetValue(form);
                var controller=FormType.GetField("tray",Private).GetValue(form);
                var tray=(NotifyIcon)controller.GetType().GetField("tray",Private).GetValue(controller);
                timer.Configure(true,30);
                foreach(var state in new[]{BotState.Off,BotState.Watching,BotState.Countdown,BotState.Watching,BotState.Off}) {
                    bool active=state!=BotState.Off;
                    if(state==BotState.Countdown) {
                        int ticket;
                        timer.Due(new List<PlayerRow>{new PlayerRow { Key="1",Name="Ana",Seen=DateTime.Now,Mode=Ring.Blue }},out ticket);
                    } else timer.Reset();
                    FormType.GetField("monitoring",Private).SetValue(form,active);
                    FormType.GetField("running",Private).SetValue(form,active);
                    Update.Invoke(form,null);
                    IntPtr big=ReadIcon(form,ICON_BIG),small=ReadIcon(form,ICON_SMALL);
                    CheckColor(big,state,"grande");
                    CheckColor(small,state,"pequeno");
                    CheckColor(tray.Icon.Handle,state,"bandeja");
                    if(state==BotState.Countdown && !tray.Text.Contains("00:30:00")) throw new Exception("Tempo não aparece na bandeja");
                    Update.Invoke(form,null);
                    if(big!=ReadIcon(form,ICON_BIG) || small!=ReadIcon(form,ICON_SMALL))
                        throw new Exception("O ícone foi substituído sem mudança de estado.");
                }
            }
            Console.WriteLine("StatusIcon: cores e estabilidade dos dois ícones OK.");
        }
    }
}
