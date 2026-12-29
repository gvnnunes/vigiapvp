using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vigia
{
    internal sealed class ActivationForm : Form
    {
        static readonly Color Bg=Color.FromArgb(13,21,32), Surface=Color.FromArgb(20,31,46);
        static readonly Color Mint=Color.FromArgb(95,226,195), Edge=Color.FromArgb(54,75,97);
        static readonly Color Ink=Color.FromArgb(234,241,250), Dim=Color.FromArgb(167,187,208);
        static readonly Color Amber=Color.FromArgb(255,204,121);
        readonly TextBox input;
        readonly Button submit,retry,exit;
        readonly Label status;
        readonly string stored;
        readonly Func<string,Task<string>> validate;
        string retryKey;
        bool checking;

        internal ActivationForm(string serverHost,string savedKey,Func<string,Task<string>> validate,
            string initialError=null)
        {
            this.validate=validate;
            stored=String.IsNullOrWhiteSpace(savedKey)?null:savedKey;
            retryKey=stored;
            SuspendLayout();
            Text="Vigia PvP • Ativação";
            StartPosition=FormStartPosition.CenterScreen;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=false;
            BackColor=Bg; ForeColor=Ink;
            Font=new Font("Segoe UI",10f);
            AutoScaleDimensions=new SizeF(96f,96f);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(536,407);

            var appIcon=new Icon(typeof(ActivationForm),"vigia.ico");
            Icon=appIcon;
            Bitmap image;
            using(var large=new Icon(appIcon,64,64)) image=large.ToBitmap();
            Controls.Add(new PictureBox { Location=new Point(24,20),Size=new Size(54,54),
                SizeMode=PictureBoxSizeMode.Zoom,Image=image,TabStop=false });
            Disposed+=delegate { image.Dispose(); appIcon.Dispose(); };
            Caption(this,"VIGIA PVP",91,19,417,20,9f,Mint,true);
            Caption(this,"Ativação da licença",89,37,420,38,17f,Ink,true);

            string label=stored==null?"Chave de ativação":"Nova chave (opcional)";
            Caption(this,label,27,96,478,23,10f,Ink,true);
            var field=new Panel {BackColor=Surface,TabIndex=0};
            field.SetBounds(28,126,480,46);
            Controls.Add(field);
            input=new TextBox {
                AccessibleName=label,BackColor=Surface,ForeColor=Ink,BorderStyle=BorderStyle.None,
                UseSystemPasswordChar=true,Font=new Font("Consolas",11f),MaxLength=128,TabIndex=0
            };
            input.SetBounds(13,(field.Height-input.PreferredHeight)/2,454,input.PreferredHeight);
            field.Controls.Add(input);
            field.Paint+=delegate(object sender,PaintEventArgs e) {
                ControlPaint.DrawBorder(e.Graphics,field.ClientRectangle,input.Focused?Mint:Edge,ButtonBorderStyle.Solid);
            };
            field.Click+=delegate { input.Focus(); };
            input.Enter+=delegate { field.Invalidate(); };
            input.Leave+=delegate { field.Invalidate(); };
            status=Caption(this,"",28,179,480,57,9.5f,Dim);
            status.TextAlign=ContentAlignment.TopLeft;

            var server=new Panel { BackColor=Surface };
            server.SetBounds(28,238,480,87);
            Controls.Add(server);
            Caption(server,serverHost,13,8,454,24,10f,Mint,true);
            Caption(server,"O Vigia envia a chave e os nomes dos personagens incluídos "+
                "no monitoramento a este servidor de licenças.",13,34,454,45,9.5f,Dim);

            exit=ActionButton("Sair",28,80,Surface,Ink,3);
            exit.DialogResult=DialogResult.Cancel;
            CancelButton=exit;
            submit=ActionButton("Ativar Vigia",120,172,Mint,Bg,1);
            retry=ActionButton("Tentar a mesma chave",304,204,Surface,Ink,2);
            retry.AccessibleDescription=stored!=null?"Verifica a chave salva neste computador.":
                "Verifica a chave da última tentativa.";
            submit.Click+=async delegate { await CheckKey(input.Text); };
            retry.Click+=async delegate { await CheckKey(retryKey); };
            input.TextChanged+=delegate { if(!checking) UpdatePrompt(null); };
            UpdatePrompt(initialError);
            Shown+=async delegate {
                if(stored!=null && initialError==null) await CheckKey(stored);
                else input.Focus();
            };
            ResumeLayout(true);
        }

        Label Caption(Control parent,string text,int x,int y,int width,int height,float size,Color color,bool bold=false)
        {
            var label=new Label { Text=text,UseMnemonic=false,AutoEllipsis=true,ForeColor=color,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),
                TextAlign=ContentAlignment.MiddleLeft };
            label.SetBounds(x,y,width,height);
            parent.Controls.Add(label);
            return label;
        }

        sealed class ActivationButton : Button
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                if(Enabled) { base.OnPaint(e); return; }
                e.Graphics.Clear(Surface);
                TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Dim,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }
        Button ActionButton(string title,int x,int width,Color fill,Color text,int index)
        {
            var button=new ActivationButton {Text=title,BackColor=fill,ForeColor=text,FlatStyle=FlatStyle.Flat,
                Font=new Font("Segoe UI",10f,FontStyle.Bold),Cursor=Cursors.Hand,TabIndex=index};
            button.FlatAppearance.BorderSize=0;
            button.SetBounds(x,343,width,42);
            Controls.Add(button);
            return button;
        }

        void UpdatePrompt(string error)
        {
            bool canRetry=retryKey!=null;
            bool useRetry=canRetry && (String.IsNullOrWhiteSpace(input.Text) ||
                String.Equals(input.Text.Trim(),retryKey,StringComparison.OrdinalIgnoreCase));
            retry.Visible=retry.Enabled=canRetry;
            int gap=submit.Left-exit.Right;
            submit.Width=(canRetry?retry.Left-gap:retry.Right)-submit.Left;
            submit.Text=canRetry?"Ativar nova chave":"Ativar Vigia";
            submit.Enabled=!useRetry;
            Highlight(submit,!useRetry);
            Highlight(retry,useRetry);
            AcceptButton=useRetry?retry:submit;
            string hint=useRetry?(stored!=null?"Você pode tentar a chave salva ou informar uma nova.":
                "Você pode repetir a última tentativa ou informar outra chave."):
                "VIGIA-XXXXXXXX-XXXXXXXX-XXXXXXXX-XXXXXXXX";
            input.AccessibleDescription=hint;
            status.ForeColor=error==null?Dim:Amber;
            status.Text=error??hint;
        }

        static void Highlight(Button button,bool primary)
        {
            button.BackColor=primary?Mint:Surface;
            button.ForeColor=primary?Bg:Ink;
            button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(134,240,212):Color.FromArgb(38,61,82);
        }

        async Task CheckKey(string key)
        {
            if(checking || IsDisposed) return;
            if(String.IsNullOrWhiteSpace(key)) {
                UpdatePrompt("Digite ou cole sua chave de ativação.");
                input.Focus();
                return;
            }
            key=key.Trim();
            checking=true;
            input.ReadOnly=true;
            submit.Enabled=retry.Enabled=false;
            status.ForeColor=Mint;
            status.Text="Validando a chave com o servidor…";
            string error;
            try { error=await validate(key); }
            catch(Exception) { error="Não foi possível validar a chave. Tente novamente."; }
            if(Disposing || IsDisposed || DialogResult==DialogResult.Cancel) return;
            if(error==null) {
                DialogResult=DialogResult.OK;
                Close();
                return;
            }
            checking=false;
            input.ReadOnly=false;
            // Uma tentativa com outra chave não substitui a licença já salva.
            retryKey=stored??key;
            UpdatePrompt(error);
            input.Focus();
            input.SelectAll();
        }
    }
}
