using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vigia
{
    internal static class UpdateFormTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        static int checks;
        static void Check(bool condition,string message)
        {
            if(!condition) throw new Exception("Falha no modal de atualização • "+message);
            checks++;
        }
        static void Install(UpdateForm form)
        {
            var task=(Task)typeof(UpdateForm).GetMethod("InstallAsync",Private).Invoke(form,null);
            task.GetAwaiter().GetResult();
        }
        static Panel Page(UpdateForm form,string name)
        {
            return (Panel)typeof(UpdateForm).GetField(name,Private).GetValue(form);
        }
        static bool HasText(UpdateForm form,string text)
        {
            return Page(form,"offer").Controls.OfType<Label>().Any(l=>l.Text.Contains(text));
        }
        static RichTextBox Details(UpdateForm form)
        {
            return Page(form,"offer").Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<RichTextBox>()).Single();
        }
        static void History()
        {
            var samples=ReleaseNotes.Between("1.0.8","1.0.11","- Final",
                "## 1.0.8\n- Anterior\n## 1.0.9\r\n- Nove\r\n## 1.0.10\n- Dez\n"+
                "## 1.0.10\n- Repetida\n## 1.0.11\n- Local\n## 1.0.12\n- Futura");
            Check(samples.Select(v=>v.Value).SequenceEqual(new[]{"- Final","- Dez","- Nove"}),
                "intervalo de versões, ordem numérica e sem duplicatas");
            var history=ReleaseNotes.Installed("1.0.0","1.0.8","");
            Check(history.Count==8 && history.All(v=>!String.IsNullOrWhiteSpace(v.Value)) &&
                history[0].Key==new Version(1,0,8) && history[7].Key==new Version(1,0,1),
                "histórico incorporado, sem depender da conexão");
            using(var form=new UpdateForm("1.0.5","1.0.8","- Um reinício\nhttps://example.test/privado")) {
                var notes=Details(form);
                string text=notes.Text.Replace("\r","");
                Check(text.StartsWith("Versão 1.0.8\n•  Um reinício") &&
                    text.IndexOf("Versão 1.0.7")>0 && text.IndexOf("Versão 1.0.6")>text.IndexOf("Versão 1.0.7") &&
                    !text.Contains("Versão 1.0.5") && !text.Contains("https") && text.Contains("30 segundos") &&
                    text.Contains("mapa expandido") && HasText(form,"3 versões"),"um resumo do salto com todas as notas");
                Check(notes.SelectionStart==0 && notes.ReadOnly && !notes.DetectUrls &&
                    notes.ScrollBars==RichTextBoxScrollBars.Vertical && !form.ShowInTaskbar &&
                    form.StartPosition==FormStartPosition.CenterParent,"resumo rolável no topo, na janela do Vigia");
                notes.Select(text.IndexOf("Versão 1.0.7"),1);
                Check(notes.SelectionFont.Bold && notes.SelectionColor!=notes.ForeColor,"títulos destacados");
                notes.Select(text.IndexOf("30 segundos"),1);
                Check(!notes.SelectionFont.Bold,"corpo das notas com peso normal");
            }
            using(var form=new UpdateForm("1.0.7","1.0.8","- Um reinício"))
                Check(Details(form).Text=="•  Um reinício","atualização simples sem repetir título");
            using(var form=new UpdateForm("1.0.5","1.0.8","- Última",(p,t)=>Task.FromResult<string>(null)))
                Check(Details(form).Text=="•  Última","oferta antes da instalação usa só a versão publicada");
        }

        [STAThread] static void Main()
        {
            History();
            using(var form=new UpdateForm("1.0","1.1","- Uma mudança\r\n\r\n• Outra mudança\nTexto & <b>\nhttps://example.test/teste\nGitHub")) {
                var offer=Page(form,"offer");
                var notes=Details(form);
                Check(notes.ReadOnly && !notes.DetectUrls && notes.ScrollBars==RichTextBoxScrollBars.Vertical,
                    "notas somente para leitura, roláveis e sem links automáticos");
                Check(notes.Text.Replace("\r","")=="•  Uma mudança\n\n•  Outra mudança\n•  Texto & <b>",
                    "texto simples, marcadores e linhas em branco sem endereços ou plataformas");
                Check(offer.Controls.OfType<Button>().Single().Text=="Entendi" && HasText(form,"1.1"),
                    "versão instalada com um único botão");
                Install(form);
                Check(!form.Visible && form.DialogResult==DialogResult.None,"não executar instalação nas notas");
            }

            int calls=0;
            using(var form=new UpdateForm("1.0","1.1","Correções",(progress,token)=>{
                calls++;
                return Task.FromResult(calls==1?"Servidor indisponível":calls==2?"Falha em https://example.test/arquivo":null);
            })) {
                var primary=(Button)form.AcceptButton;
                var later=(Button)form.CancelButton;
                var initialSize=form.ClientSize;
                Check(primary.Text=="Atualizar e reiniciar" && later.Text=="Agora não" &&
                    HasText(form,"1.0") && HasText(form,"1.1") && HasText(form,"reabre"),"oferta da nova versão");
                Check(!form.Visible && calls==0,"esperar confirmação");
                Install(form);
                Check(form.DialogResult==DialogResult.None && form.ClientSize==initialSize && primary.Enabled &&
                    primary.Text=="Tentar novamente" && HasText(form,"Servidor indisponível"),"restaurar o aviso após erro");
                Install(form);
                Check(HasText(form,"Não foi possível atualizar") && !HasText(form,"https://"),
                    "substituir erro técnico por uma mensagem amigável");
                Install(form);
                Check(calls==3 && form.DialogResult==DialogResult.OK,"concluir após nova tentativa");
            }

            UpdateForm busy=null;
            bool cancelRequested=false,stayedOpen=false,duplicateBlocked=false,compact=false,progressBar=false;
            int downloads=0;
            using(busy=new UpdateForm("1.0","1.1","",(progress,token)=>{
                if(++downloads==1) {
                    Install(busy);
                    duplicateBlocked=downloads==1 && !((Button)busy.AcceptButton).Enabled;
                    typeof(UpdateForm).GetMethod("SetProgress",Private).Invoke(busy,new object[]{69});
                    var transfer=Page(busy,"transfer");
                    var bar=transfer.Controls.OfType<Panel>().Single();
                    compact=busy.ClientSize==transfer.Size && transfer.Height<Page(busy,"offer").Height/2 &&
                        transfer.Controls.Count==2 && transfer.Controls.OfType<Label>().Single().Text=="Atualizando…" &&
                        bar.Controls.Count==0 && !Page(busy,"offer").Enabled && busy.Text=="";
                    progressBar=bar.AccessibleRole==AccessibleRole.ProgressBar && bar.AccessibleDescription=="69%";
                    var args=new FormClosingEventArgs(CloseReason.UserClosing,false);
                    typeof(UpdateForm).GetMethod("OnFormClosing",Private).Invoke(busy,new object[]{args});
                    cancelRequested=args.Cancel && token.IsCancellationRequested;
                    stayedOpen=!busy.IsDisposed && busy.DialogResult==DialogResult.None;
                }
                return Task.FromResult("Cancelado");
            })) {
                Install(busy);
                Check(compact,"apenas Atualizando e uma barra no modal compacto");
                Check(duplicateBlocked && progressBar,"um download por vez com progresso percentual");
                Check(cancelRequested && stayedOpen,"pedir cancelamento e esperar o instalador");
                Check(busy.DialogResult==DialogResult.Cancel,"fechar só após o cancelamento");
            }
            bool escape=false;
            using(busy=new UpdateForm("1.0","1.1","",(progress,token)=>{
                var handled=typeof(UpdateForm).GetMethod("ProcessDialogKey",Private).Invoke(busy,new object[]{Keys.Escape});
                escape=(bool)handled && token.IsCancellationRequested && !busy.IsDisposed;
                token.ThrowIfCancellationRequested();
                return Task.FromResult<string>(null);
            })) {
                Install(busy);
                Check(escape && busy.DialogResult==DialogResult.Cancel,"Esc cancela e aguarda o instalador");
            }
            Console.WriteLine("UpdateForm: {0} testes OK.",checks);
        }
    }
}
