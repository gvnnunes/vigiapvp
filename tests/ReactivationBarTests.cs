using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Vigia
{
    internal static class ReactivationBarTests
    {
        static int count;
        static void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("Falha na faixa de reativação • "+name);
            count++;
        }
        [STAThread] static void Main()
        {
            using(var bar=new ReactivationBar(false,Preferences.DefaultMinutes)) {
                var input=bar.Controls.OfType<TextBox>().Single();
                var toggle=bar.Controls.OfType<CheckBox>().Single();
                var steps=bar.Controls.OfType<Button>().OrderBy(b=>b.Left).ToArray();
                int changes=0;
                bar.Changed+=delegate { changes++; };
                Check(bar.Minutes==15 && !bar.Automatic && input.Text=="15","valor inicial");
                toggle.Checked=true;
                Check(bar.Automatic && changes==1,"ligar pela chave");
                input.Text="14";
                input.Text="1440";
                Check(changes==1 && bar.Editing,"sem gravar dígitos parciais");
                bar.Commit();
                bar.Commit();
                Check(!bar.Editing && changes==2 && bar.Minutes==1440 && !steps[1].Enabled,"limite superior");
                foreach(var s in new[]{"","0","1441","14400","abc","-1","999999999999"}) {
                    input.Text=s;
                    bar.Commit();
                    Check(!bar.Editing && changes==2 && input.Text=="1440","rejeitar "+s);
                }
                input.Text="1";
                bar.Commit();
                Check(!steps[0].Enabled && bar.Minutes==1 && changes==3,"limite inferior");
                steps[1].PerformClick();
                Check(bar.Minutes==2 && steps[0].Enabled,"mais um minuto");
                steps[0].PerformClick();
                Check(bar.Minutes==1 && changes==5,"menos um minuto");
                bar.Restore(false,30);
                Check(!bar.Automatic && bar.Minutes==30 && changes==5,"restaurar sem regravar");
                foreach(int width in new[]{862,780,1130}) {
                    bar.Width=width;
                    Check(steps[0].Right<=input.Left && input.Right<steps[1].Left &&
                        steps[1].Right<toggle.Left && toggle.Right<=width,"largura "+width);
                    bar.ShowStatus("O prazo começa com todas as contas sem PvP.",false);
                    using(var image=new Bitmap(width,bar.Height)) bar.DrawToBitmap(image,bar.ClientRectangle);
                }
                Console.WriteLine("ReactivationBar: {0} testes OK.",count);
            }
        }
    }
}
