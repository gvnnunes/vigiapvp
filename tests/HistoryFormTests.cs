using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Vigia
{
    internal static class HistoryFormTests
    {
        static int checks;
        static T Field<T>(HistoryForm form,string name)
        {
            return (T)typeof(HistoryForm).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic).GetValue(form);
        }
        static string ToCopy(HistoryForm form)
        {
            return (string)typeof(HistoryForm).GetMethod("SelectedText",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(form,null);
        }
        static void Check(bool ok,string description)
        {
            if(!ok) throw new Exception("Histórico • "+description);
            checks++;
        }
        static void Wait(HistoryForm form)
        {
            var timer=Stopwatch.StartNew();
            do {
                Application.DoEvents();
                Thread.Sleep(10);
            } while(Field<bool>(form,"loading") && timer.ElapsedMilliseconds<5000);
            Application.DoEvents();
            Check(!Field<bool>(form,"loading") && Field<Button>(form,"refresh").Enabled,"fim da leitura local");
        }
        static void Verify(string dir)
        {
            string activity="09:04:02  Bot ligado.\r\n09:04:05  Leitura concluída.";
            var crashes=new CrashLog(dir);
            var journal=new Journal(dir);
            using(var form=new HistoryForm(crashes,journal,()=>activity) {Opacity=0}) {
                form.Show();
                Wait(form);
                var copy=Field<Button>(form,"copy");
                var refresh=Field<Button>(form,"refresh");
                var tabs=Field<Button[]>(form,"tabs");
                var list=Field<ListBox>(form,"list");
                var details=Field<RichTextBox>(form,"details");
                var grid=Field<DataGridView>(form,"timeline");
                var session=Field<RichTextBox>(form,"session");
                var status=Field<Label>(form,"status");
                Check(form.CancelButton!=null && tabs.Length==3 && Field<Label>(form,"empty").Visible &&
                    list.Items.Count==0 && !copy.Enabled && !session.Visible && !grid.Visible,"tela inicial sem falhas");
                tabs[1].PerformClick();
                Check(grid.Visible && grid.RowCount==0 && !copy.Enabled,"log vazio");
                string folder=Directory.CreateDirectory(Path.Combine(dir,"falhas")).FullName;
                var error=CrashReport.Create("interface",new InvalidOperationException("Dado privado"));
                error.pilha=new[]{"Vigia.MainForm.TickUi+0x41","System.Windows.Forms.Timer.OnTick+0x12"};
                var old=CrashReport.Create("interrupcao",null);
                old.utc=CrashReport.Timestamp(DateTime.UtcNow.AddDays(-1));
                var json=new JavaScriptSerializer();
                string file=Path.Combine(folder,error.id+".pendente.json");
                string sent=Path.Combine(folder,error.id+".enviado.json");
                File.WriteAllText(file,json.Serialize(error));
                File.WriteAllText(Path.Combine(folder,old.id+".enviado.json"),json.Serialize(old));
                const string timing="Fim observado 17:12:16.283 • Clique 17:12:16.537 • Demora 254 ms • Vigia minimizado sim";
                Check(journal.Append(new Entry {Pid=1200,Name="Lince",Enable=true,Origin="Manual",Outcome="Confirmada"}) &&
                    journal.Append(new Entry {Pid=2300,Name="Falcão",Enable=false,Origin="Morte PvP",Outcome="Confirmada",Timing=timing}),
                    "adicionar eventos de teste");
                refresh.PerformClick();
                Wait(form);
                Check(grid.Visible && grid.RowCount==2 && copy.Enabled && ToCopy(form).Contains("Falcão") &&
                    ToCopy(form).Contains("Desativação") && ToCopy(form).Contains("Morte PvP"),"copiar evento mais recente");
                Check((string)grid[4,0].Value=="Confirmada" && grid[4,0].ToolTipText.Contains("Demora 254 ms") &&
                    grid[4,0].ToolTipText.Contains("Vigia minimizado sim") && ToCopy(form).Contains(timing),
                    "medição na dica e na cópia sem ocupar espaço na grade");
                grid.CurrentCell=grid[1,1];
                Check(ToCopy(form).Contains("Lince") && ToCopy(form).Contains("1200"),"copiar registro selecionado");
                Check(grid[4,1].ToolTipText=="" && !ToCopy(form).Contains(timing),"não misturar os tempos de outros registros");
                tabs[0].PerformClick();
                Check(list.Visible && list.Items.Count==2 && list.SelectedIndex==0 && !grid.Visible &&
                    status.Text.Contains("1 envio pendente"),"falhas e total pendente");
                Check(copy.Enabled && details.ReadOnly && !details.DetectUrls && details.Text.Contains(error.id) &&
                    ToCopy(form).Contains("TickUi") && !ToCopy(form).Contains("Dado privado"),"relatório sem dados privados");
                list.SelectedIndex=1;
                Check(details.Text.Contains("Última atividade") && ToCopy(form).Contains(old.id) &&
                    !ToCopy(form).Contains("TickUi"),"trocar para interrupção");
                File.Move(file,sent);
                refresh.PerformClick();
                Wait(form);
                Check(list.Items.Count==2 && ToCopy(form).Contains(old.id) && status.Text.Contains("Envio concluído"),
                    "atualizar sem perder a seleção após envio");
                tabs[2].PerformClick();
                Check(session.Visible && session.ReadOnly && !session.DetectUrls && !grid.Visible && !list.Visible &&
                    ToCopy(form).Contains("Leitura concluída."),"atividade em aba separada");
                activity+="\r\n09:05:00  Leitura atualizada.";
                refresh.PerformClick();
                Wait(form);
                Check(ToCopy(form).Contains("Leitura atualizada.") && !ToCopy(form).Contains(error.id),"atualizar sessão");
                form.Size=form.MinimumSize;
                Application.DoEvents();
                Check(copy.Left>=status.Right && copy.Bottom<=form.ClientSize.Height &&
                    session.Parent.Bottom<copy.Top,"rodapé na dimensão mínima");
                refresh.PerformClick();
                form.Close();
            }
            Application.DoEvents();
            Check(!File.Exists(Path.Combine(dir,"falhas","sessao.json")),"não iniciar outra sessão");
        }
        [STAThread] static int Main()
        {
            string dir=Path.Combine(Path.GetTempPath(),"VigiaHistorico-"+Guid.NewGuid().ToString("N"));
            try {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                // O carregamento assíncrono volta ao loop da interface, como no aplicativo.
                Control.CheckForIllegalCrossThreadCalls=true;
                Exception failure=null;
                EventHandler start=null;
                start=delegate {
                    Application.Idle-=start;
                    try { Verify(dir); }
                    catch(Exception error) { failure=error; }
                    finally { Application.ExitThread(); }
                };
                Application.Idle+=start;
                Application.Run();
                if(failure!=null) throw failure;
                Console.WriteLine("HistoryForm: "+checks+" testes OK.");
                return 0;
            } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
            finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
        }
    }
}
