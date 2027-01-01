using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace Vigia
{
    internal static class DeathScopePickerTests
    {
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
        static int count;
        static void Check(bool ok,string name)
        {
            if(!ok) throw new Exception("Falha no seletor de morte PvP • "+name);
            count++;
        }

        [STAThread] static void Main()
        {
            using(var picker=new DeathScopePicker(false)) {
                var type=typeof(DeathScopePicker);
                var menu=(VigiaMenu)type.GetField("menu",Private).GetValue(picker);
                var all=(ToolStripMenuItem)menu.Items[0];
                var only=(ToolStripMenuItem)menu.Items[1];
                int changes=0,opens=0;
                picker.Changed+=delegate { changes++; };
                Check(menu.Items.Count==2 && !picker.Individual && all.Checked && !only.Checked &&
                    picker.Text.Contains("todos"),"modo coletivo por padrão");
                Check(picker.AccessibleRole==AccessibleRole.ButtonDropDown &&
                    picker.AccessibleName.Contains("Morte PvP") && picker.AccessibleDescription.Contains("grupo"),
                    "descrição acessível do contador coletivo");
                // Cancelar a abertura evita exibir um menu sobre a área de trabalho durante os testes.
                menu.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { opens++; e.Cancel=true; };
                picker.PerformClick();
                Check(opens==1 && changes==0,"abrir pelo botão sem trocar a escolha");
                foreach(var key in new[]{Keys.Down,Keys.Alt|Keys.Down,Keys.F4}) {
                    var handled=(bool)type.GetMethod("ProcessCmdKey",Private)
                        .Invoke(picker,new object[]{new Message(),key});
                    Check(handled && changes==0,"abrir pelo teclado com "+key);
                }
                Check(opens==4,"todos os atalhos acionam o menu");
                only.PerformClick();
                Check(changes==1 && picker.Individual && !all.Checked && only.Checked &&
                    picker.Text.Contains("só quem morreu") && picker.AccessibleDescription.Contains("por personagem"),
                    "selecionar apenas o personagem que morreu");
                only.PerformClick();
                Check(changes==1,"repetir a escolha não reinicia as contagens");
                all.PerformClick();
                Check(changes==2 && !picker.Individual && all.Checked && !only.Checked,"voltar ao grupo");
                picker.Restore(true);
                Check(changes==2 && picker.Individual && only.Checked && !all.Checked,"restauração silenciosa");
                picker.Enabled=false;
                all.PerformClick();
                Check(changes==2 && picker.Individual,"ignorar opções quando desabilitado");
                picker.Enabled=true;
                foreach(int scale in new[]{100,125,150,200}) {
                    picker.Size=new Size(322*scale/100,36*scale/100);
                    using(var image=new Bitmap(picker.Width,picker.Height)) {
                        picker.DrawToBitmap(image,picker.ClientRectangle);
                        Check(image.GetPixel(picker.Width/2,3).ToArgb()!=picker.BackColor.ToArgb(),
                            "desenho da caixa a "+scale+"%");
                    }
                }
            }
            using(var saved=new DeathScopePicker(true))
                Check(saved.Individual && saved.Text.Contains("só quem morreu"),"iniciar na escolha salva");
            Console.WriteLine("DeathScopePicker: {0} testes OK.",count);
        }
    }
}
