using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vigia
{
    internal static class ActivationFormTests
    {
        const string Saved="VIGIA-11111111-22222222-33333333-44444444";
        const string NewKey="VIGIA-AAAAAAAA-BBBBBBBB-CCCCCCCC-DDDDDDDD";
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;

        static void Check(bool ok,string label)
        {
            if(!ok) throw new Exception("Falha na ativação • "+label);
        }
        static void Start(ActivationForm form)
        {
            typeof(Form).GetMethod("OnShown",Private).Invoke(form,new object[] { EventArgs.Empty });
        }
        static void Submit(ActivationForm form)
        {
            var task=(Task)typeof(ActivationForm).GetMethod("CheckKey",Private).Invoke(form,null);
            task.GetAwaiter().GetResult();
        }
        [STAThread] static void Main()
        {
            int calls=0;
            using(var form=new ActivationForm("example.test",null,key=>{
                calls++;
                return Task.FromResult<string>(null);
            })) {
                Start(form);
                Submit(form);
                Check(calls==0 && form.DialogResult==DialogResult.None,"não enviar chave vazia");
                Check(form.AcceptButton!=null && form.CancelButton.DialogResult==DialogResult.Cancel,"Enter e Esc");
            }
            using(var form=new ActivationForm("example.test",Saved,key=>{
                calls++;
                return Task.FromResult(key==Saved?"Servidor indisponível":null);
            })) {
                Start(form);
                var input=form.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<TextBox>()).Single();
                Check(calls==1 && input.Text=="" && input.UseSystemPasswordChar,"validar sem revelar a chave salva");
                Check(form.Controls.OfType<Label>().Any(l=>l.Text=="Servidor indisponível"),"mostrar falha");
                Check(!input.ReadOnly && ((Button)form.AcceptButton).Enabled,"permitir nova tentativa");
                input.Text=NewKey;
                Submit(form);
                Check(calls==2 && form.DialogResult==DialogResult.OK,"substituir a chave salva");
            }
            using(var form=new ActivationForm("example.test",Saved,key=>{
                calls++;
                throw new InvalidOperationException(key);
            },"Chave revogada")) {
                Start(form);
                Check(calls==2 && form.Controls.OfType<Label>().Any(l=>l.Text=="Chave revogada"),
                    "aguardar ação do usuário após erro inicial");
                Submit(form);
                Check(calls==3 && form.DialogResult==DialogResult.None &&
                    !form.Controls.OfType<Label>().Any(l=>l.Text.Contains(Saved)),"falha sem expor chave");
            }
            ActivationForm pending=null;
            using(pending=new ActivationForm("example.test",Saved,key=>{
                calls++;
                if(calls==4) Submit(pending);
                return Task.FromResult<string>(null);
            })) {
                Start(pending);
                Check(calls==4 && pending.DialogResult==DialogResult.OK,"ignorar envio duplicado durante validação");
            }
            Console.WriteLine("ActivationForm: chave salva, validação e nova tentativa OK.");
        }
    }
}
