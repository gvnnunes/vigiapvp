using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vigia
{
    internal sealed class UpdateForm : Form
    {
        static readonly Color Bg=Color.FromArgb(13,21,32),Surface=Color.FromArgb(20,31,46);
        static readonly Color Mint=Color.FromArgb(95,226,195),Edge=Color.FromArgb(54,75,97);
        static readonly Color Ink=Color.FromArgb(234,241,250),Dim=Color.FromArgb(167,187,208);
        static readonly Color Amber=Color.FromArgb(255,204,121);
        readonly Func<IProgress<int>,CancellationToken,Task<string>> install;
        readonly Button primary,later;
        readonly Label status;
        readonly Panel offer,transfer,meter;
        const string Failure="Não foi possível atualizar o Vigia. Tente novamente.";
        CancellationTokenSource pending;
        int percent;

        internal UpdateForm(string currentVersion,string newVersion,string notes,
            Func<IProgress<int>,CancellationToken,Task<string>> install=null)
        {
            this.install=install;
            bool installed=install==null;
            if(Technical(currentVersion)) currentVersion="—";
            if(Technical(newVersion)) newVersion="—";
            var versions=installed?ReleaseNotes.Installed(currentVersion,newVersion,notes):null;
            bool grouped=installed && versions.Count>1;
            SuspendLayout();
            Text=installed?"Vigia PvP • Novidades":"Vigia PvP • Atualização";
            FormBorderStyle=FormBorderStyle.FixedDialog;
            StartPosition=installed?FormStartPosition.CenterParent:FormStartPosition.CenterScreen;
            if(installed) {
                ShowInTaskbar=false;
                Shown+=delegate { BringToFront(); Activate(); };
            }
            MaximizeBox=MinimizeBox=false;
            BackColor=Bg; ForeColor=Ink;
            Font=new Font("Segoe UI",10f);
            AutoScaleDimensions=new SizeF(96f,96f);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(592,508);
            offer=new Panel {Size=ClientSize};
            Controls.Add(offer);

            var icon=new Icon(typeof(UpdateForm),"vigia.ico");
            Icon=icon;
            Bitmap image;
            using(var large=new Icon(icon,64,64)) image=large.ToBitmap();
            offer.Controls.Add(new PictureBox { Location=new Point(24,20),Size=new Size(54,54),
                SizeMode=PictureBoxSizeMode.Zoom,Image=image,TabStop=false });
            Disposed+=delegate { image.Dispose(); icon.Dispose(); };
            Caption(offer,"VIGIA PVP",91,19,473,20,9f,Mint,true);
            Caption(offer,installed?"Atualização concluída":"Atualização disponível",89,37,475,38,17f,Ink,true);
            Caption(offer,grouped?"Da versão "+currentVersion+" para a "+newVersion+"   •   "+versions.Count+" versões incluídas":
                installed?"Você já está usando a versão "+newVersion+".":
                "Versão atual   "+currentVersion+"      →      Nova versão   "+newVersion,
                28,82,536,25,10f,Dim);

            var card=new Panel { BackColor=Surface,TabIndex=2 };
            card.SetBounds(28,122,536,installed?296:229);
            offer.Controls.Add(card);
            Caption(card,"O que mudou",16,11,502,26,11f,Mint,true);
            var details=new RichTextBox {
                AccessibleName=grouped?"Novidades de cada versão instalada":"Novidades da versão "+newVersion,
                ReadOnly=true,Multiline=true,WordWrap=true,DetectUrls=false,
                BorderStyle=BorderStyle.None,ScrollBars=RichTextBoxScrollBars.Vertical,
                BackColor=Surface,ForeColor=Ink,Font=new Font("Segoe UI",10.5f)
            };
            details.SetBounds(16,47,505,card.Height-61);
            card.Controls.Add(details);
            if(grouped) ShowVersions(details,versions);
            else details.Text=FormatNotes(installed && versions.Count==1?versions[0].Value:notes);
            primary=ActionButton(installed?"Entendi":"Atualizar e reiniciar",installed?368:212,
                installed?196:352,Mint,Bg,0);
            AcceptButton=primary;
            if(installed) {
                primary.DialogResult=DialogResult.OK;
                CancelButton=primary;
            } else {
                status=Caption(offer,"O Vigia reabre automaticamente depois da atualização.",
                    28,358,536,54,9.5f,Dim);
                transfer=new Panel { Size=new Size(396,114),Visible=false };
                Controls.Add(transfer);
                Caption(transfer,"Atualizando…",28,18,340,40,15f,Ink,true).TextAlign=ContentAlignment.MiddleCenter;
                meter=new Panel { BackColor=Edge,AccessibleRole=AccessibleRole.ProgressBar,
                    AccessibleName="Progresso da atualização" };
                meter.SetBounds(28,72,340,10);
                meter.Paint+=delegate(object sender,PaintEventArgs e) {
                    using(var brush=new SolidBrush(Mint))
                        e.Graphics.FillRectangle(brush,0,0,meter.Width*percent/100,meter.Height);
                };
                transfer.Controls.Add(meter);
                later=ActionButton("Agora não",28,172,Surface,Ink,1);
                CancelButton=later;
                // O Esc e o botão secundário devem aguardar o instalador antes de fechar o modal.
                later.DialogResult=DialogResult.None;
                later.Click+=delegate {
                    if(pending!=null) CancelDownload();
                    else { DialogResult=DialogResult.Cancel; Close(); }
                };
                primary.Click+=async delegate { await InstallAsync(); };
            }
            ActiveControl=primary;
            ResumeLayout(true);
        }

        static void ShowVersions(RichTextBox details,List<KeyValuePair<Version,string>> versions)
        {
            using(var title=new Font(details.Font,FontStyle.Bold)) {
                foreach(var version in versions) {
                    if(details.TextLength>0) details.AppendText("\n\n");
                    int start=details.TextLength;
                    string heading="Versão "+version.Key.ToString(3);
                    details.AppendText(heading+"\n"+FormatNotes(version.Value));
                    details.Select(start,heading.Length);
                    details.SelectionFont=title;
                    details.SelectionColor=Mint;
                    details.Select(details.TextLength,0);
                }
            }
            details.Select(0,0);
            details.ScrollToCaret();
        }

        // As notas vêm do servidor. Manter somente o texto destinado ao jogador.
        static bool Technical(string text)
        {
            return !String.IsNullOrEmpty(text) && Regex.IsMatch(text,
                @"github|://|www\.|\b[\w-]+\.(?!(?:exe|dll|ini|txt|zip)\b)[a-z]{2,}\b|\b(?:\d{1,3}\.){3}\d{1,3}[:/]",
                RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        }

        static string FormatNotes(string notes)
        {
            var result=new StringBuilder();
            foreach(string raw in (notes??"").Replace("\r\n","\n").Replace('\r','\n').Split('\n')) {
                string line=raw.Trim();
                if(Technical(line)) continue;
                if(line.StartsWith("- ") || line.StartsWith("* ") || line.StartsWith("• "))
                    line=line.Substring(2).TrimStart();
                if(line.Length>0) result.Append("•  ").Append(line);
                result.Append('\n');
            }
            string text=result.ToString().Trim();
            return text.Length==0?"Esta versão não tem notas de atualização.":text;
        }

        static Label Caption(Control parent,string text,int x,int y,int width,int height,float size,Color color,bool bold=false)
        {
            var label=new Label { Text=text,UseMnemonic=false,AutoEllipsis=true,ForeColor=color,
                TextAlign=ContentAlignment.MiddleLeft,Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular) };
            label.SetBounds(x,y,width,height);
            parent.Controls.Add(label);
            return label;
        }

        Button ActionButton(string title,int x,int width,Color fill,Color text,int index)
        {
            var button=new Button {Text=title,BackColor=fill,ForeColor=text,FlatStyle=FlatStyle.Flat,
                Font=new Font("Segoe UI",10f,FontStyle.Bold),Cursor=Cursors.Hand,TabIndex=index};
            button.FlatAppearance.BorderSize=0;
            button.FlatAppearance.MouseOverBackColor=fill==Mint?Color.FromArgb(134,240,212):Color.FromArgb(38,61,82);
            button.SetBounds(x,438,width,42);
            offer.Controls.Add(button);
            return button;
        }

        void ShowTransfer(bool active)
        {
            SuspendLayout();
            var page=active?transfer:offer;
            var area=Screen.FromRectangle(Bounds).WorkingArea;
            offer.Visible=offer.Enabled=!active;
            transfer.Visible=active;
            Text=active?"":"Vigia PvP • Atualização";
            ShowIcon=!active;
            // Ambos os painéis são dimensionados pelo WinForms no DPI do monitor.
            ClientSize=page.Size;
            Location=new Point(area.Left+Math.Max(0,(area.Width-Width)/2),
                area.Top+Math.Max(0,(area.Height-Height)/2));
            ResumeLayout(true);
        }

        void SetProgress(int value)
        {
            percent=Math.Max(0,Math.Min(100,value));
            meter.AccessibleDescription=percent+"%";
            meter.Invalidate();
        }

        void CancelDownload()
        {
            if(pending==null || pending.IsCancellationRequested) return;
            pending.Cancel();
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if(keyData==Keys.Escape && pending!=null) {
                CancelDownload();
                return true;
            }
            return base.ProcessDialogKey(keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(pending!=null) {
                e.Cancel=true;
                DialogResult=DialogResult.None;
                CancelDownload();
            }
            base.OnFormClosing(e);
        }

        async Task InstallAsync()
        {
            if(install==null || pending!=null || IsDisposed) return;
            using(var request=new CancellationTokenSource()) {
                pending=request;
                SetProgress(0);
                ShowTransfer(true);
                var progress=new Progress<int>(value=>{
                    if(!IsDisposed && pending==request && !request.IsCancellationRequested) SetProgress(value);
                });
                string error;
                try { error=await install(progress,request.Token); }
                catch(OperationCanceledException) { error="O download foi interrompido. Tente novamente."; }
                catch(Exception) { error=Failure; }
                // Cancel() pode concluir a tarefa dentro do próprio evento de fechamento.
                if(Modal && request.IsCancellationRequested) await Task.Yield();
                pending=null;
                if(IsDisposed || Disposing) return;
                // Se a instalação já foi confirmada, concluir o reinício mesmo com um cancelamento tardio.
                if(error==null || request.IsCancellationRequested) {
                    DialogResult=error==null?DialogResult.OK:DialogResult.Cancel;
                    Close();
                    return;
                }
                status.Text=String.IsNullOrWhiteSpace(error) || Technical(error)?Failure:error;
                status.ForeColor=Amber;
                primary.Text="Tentar novamente";
                ShowTransfer(false);
                primary.Focus();
            }
        }
    }
}
