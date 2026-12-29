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
        static TextBox Input(ActivationForm form)
        {
            return form.Controls.OfType<Panel>().SelectMany(p=>p.Controls.OfType<TextBox>()).Single();
        }
        static Button Retry(ActivationForm form)
        {
            return form.Controls.OfType<Button>().Single(b=>b.Text=="Tentar a mesma chave");
        }
        static void Click(Button button)
        {
            Check(button.Enabled,"ação disponível");
            // PerformClick requer uma janela visível. Exercitar o evento sem mostrar a tela.
            typeof(Button).GetMethod("OnClick",Private).Invoke(button,new object[] { EventArgs.Empty });
        }
        static void Submit(ActivationForm form)
        {
            Click((Button)form.AcceptButton);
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
                Check(!Retry(form).Enabled,"sem tentativa anterior");
            }
            using(var form=new ActivationForm("example.test",Saved,key=>{
                calls++;
                return Task.FromResult(key==Saved?"Servidor indisponível":null);
            })) {
                Start(form);
                var input=Input(form);
                Check(calls==1 && input.Text=="" && input.UseSystemPasswordChar,"validar sem revelar a chave salva");
                Check(form.Controls.OfType<Label>().Any(l=>l.Text=="Servidor indisponível"),"mostrar falha");
                Check(!input.ReadOnly && form.AcceptButton==Retry(form),"Enter repete a chave salva");
                input.Text=NewKey;
                Check(form.AcceptButton!=Retry(form),"Enter ativa a nova chave");
                Click(Retry(form));
                Check(calls==2 && input.Text==NewKey && form.DialogResult==DialogResult.None,
                    "repetir a chave salva mesmo com outra preenchida, sem perder a edição");
                Submit(form);
                Check(calls==3 && form.DialogResult==DialogResult.OK,"substituir a chave salva");
            }
            calls=0;
            using(var form=new ActivationForm("example.test",Saved,key=>{
                calls++;
                throw new InvalidOperationException(key);
            },"Chave revogada")) {
                Start(form);
                Check(calls==0 && form.Controls.OfType<Label>().Any(l=>l.Text=="Chave revogada"),
                    "aguardar ação do usuário após erro inicial");
                Click(Retry(form));
                Check(calls==1 && form.DialogResult==DialogResult.None &&
                    !form.Controls.OfType<Label>().Any(l=>l.Text.Contains(Saved)),"falha sem expor chave");
            }
            calls=0;
            string tried=null;
            using(var form=new ActivationForm("example.test",null,key=>{
                tried=key;
                return Task.FromResult(++calls==1?"Falha temporária":null);
            })) {
                Start(form);
                Input(form).Text=NewKey;
                Submit(form);
                Check(calls==1 && tried==NewKey && form.AcceptButton==Retry(form),"repetir a primeira ativação");
                Input(form).Text=Saved;
                Click(Retry(form));
                Check(calls==2 && tried==NewKey && form.DialogResult==DialogResult.OK,
                    "sem chave salva, tentar a última enviada");
            }
            calls=0;
            bool blocked=false;
            ActivationForm pending=null;
            using(pending=new ActivationForm("example.test",Saved,key=>{
                calls++;
                blocked=Input(pending).ReadOnly && pending.Controls.OfType<Button>()
                    .Where(b=>b!=pending.CancelButton).All(b=>!b.Enabled);
                if(calls==1) typeof(ActivationForm).GetMethod("CheckKey",Private).Invoke(pending,new object[] { NewKey });
                return Task.FromResult(key==Saved?null:"Chave diferente");
            },"Servidor indisponível")) {
                Start(pending);
                Input(pending).Text=NewKey;
                Click(Retry(pending));
                Check(blocked && calls==1 && pending.DialogResult==DialogResult.OK,
                    "recuperar a sessão com a chave salva e bloquear envios duplicados");
            }
            Console.WriteLine("ActivationForm: chave salva, validação e nova tentativa OK.");
        }
    }
}
