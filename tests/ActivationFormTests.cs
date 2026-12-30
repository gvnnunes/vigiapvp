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
        static Timer Reconnect(ActivationForm form)
        {
            return (Timer)typeof(ActivationForm).GetField("reconnect",Private).GetValue(form);
        }
        static void Tick(Timer timer)
        {
            typeof(Timer).GetMethod("OnTick",Private).Invoke(timer,new object[] { EventArgs.Empty });
        }
        static void CheckOutages()
        {
            int calls=0;
            bool sameKey=true;
            using(var form=new ActivationForm("example.test",Saved,key=>{
                sameKey&=key==Saved;
                return Task.FromResult(++calls<3?"HTTP 503":null);
            },unavailable:()=>true)) {
                Check(form.AcceptButton==null && form.ClientSize.Height<Retry(form).Top,
                    "iniciar com chave salva sem exibir a caixa de ativação");
                var title=form.Text;
                var heading=(Label)typeof(ActivationForm).GetField("heading",Private).GetValue(form);
                var connection=(Label)typeof(ActivationForm).GetField("connection",Private).GetValue(form);
                string original=heading.Text+connection.Text;
                Start(form);
                var timer=Reconnect(form);
                Check(timer.Enabled && timer.Interval==15000 && form.DialogResult==DialogResult.None &&
                    form.CancelButton.DialogResult==DialogResult.Cancel && !Retry(form).Enabled &&
                    form.Text==title && heading.Text+connection.Text==original,
                    "repetir a consulta sem alerta, sem solicitar a chave e sem liberar acesso");
                Tick(timer);
                Check(timer.Enabled && calls==2 && Input(form).ReadOnly && form.AcceptButton==null &&
                    form.Text==title && heading.Text+connection.Text==original,
                    "reagendar silenciosamente em caso de indisponibilidade prolongada");
                Tick(timer);
                Check(sameKey && calls==3 && !timer.Enabled && form.DialogResult==DialogResult.OK,
                    "usar automaticamente a mesma chave quando o servidor voltar");
            }
            calls=0;
            string sent=null;
            using(var form=new ActivationForm("example.test",null,key=>{
                sent=key;
                return Task.FromResult(++calls==1?"Sem conexão":"Chave revogada");
            },unavailable:()=>calls==1)) {
                Start(form);
                Input(form).Text=NewKey;
                Submit(form);
                var timer=Reconnect(form);
                Check(timer.Enabled && form.AcceptButton==null && calls==1,"esperar na primeira ativação");
                Tick(timer);
                Check(calls==2 && sent==NewKey && !timer.Enabled && form.DialogResult==DialogResult.None &&
                    !Input(form).ReadOnly && form.AcceptButton==Retry(form) && form.ClientSize.Height>Retry(form).Bottom,
                    "uma rejeição explícita encerra as tentativas e permite nova chave");
            }
            calls=0;
            using(var form=new ActivationForm("example.test",Saved,key=>{
                calls++;
                return Task.FromResult("Falha");
            },unavailable:()=>true)) {
                Start(form);
                var timer=Reconnect(form);
                typeof(Form).GetMethod("OnFormClosing",Private).Invoke(form,
                    new object[]{new FormClosingEventArgs(CloseReason.UserClosing,false)});
                Tick(timer);
                Check(!timer.Enabled && calls==1,"cancelar a espera sem novas consultas após sair");
            }
        }
        [STAThread] static void Main()
        {
            CheckOutages();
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
            Console.WriteLine("ActivationForm: espera, recuperação automática, recusa e cancelamento OK.");
        }
    }
}
