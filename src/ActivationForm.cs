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
        readonly Label status,heading,connection;
        readonly Control[] prompt;
        readonly Timer reconnect=new Timer { Interval=LicenseSession.RetrySeconds*1000 };
        readonly string stored;
        readonly Func<string,Task<string>> validate;
        readonly Func<bool> unavailable;
        string retryKey,pendingKey;
        bool checking,waiting;

        internal ActivationForm(string serverHost,string savedKey,Func<string,Task<string>> validate,
            string initialError=null,Func<bool> unavailable=null)
        {
            this.validate=validate;
            this.unavailable=unavailable;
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
            Disposed+=delegate { reconnect.Dispose(); image.Dispose(); appIcon.Dispose(); };
            Caption(this,"VIGIA PVP",91,19,417,20,9f,Mint,true);
            heading=Caption(this,"Ativação da licença",89,37,420,38,17f,Ink,true);
            connection=Caption(this,"Verificando a licença…",26,84,386,42,10f,Dim);
            connection.Visible=false;

            string label=stored==null?"Chave de ativação":"Nova chave (opcional)";
            var inputLabel=Caption(this,label,27,96,478,23,10f,Ink,true);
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
            prompt=new Control[]{inputLabel,field,status,server,submit,retry};
            input.TextChanged+=delegate { if(!checking && !waiting) UpdatePrompt(null); };
            UpdatePrompt(initialError);
            if(stored!=null && initialError==null) ShowConnection(true);
            reconnect.Tick+=async delegate {
                if(!reconnect.Enabled) return;
                reconnect.Stop();
                await CheckKey(pendingKey);
            };
            FormClosing+=delegate { reconnect.Stop(); pendingKey=null; };
            Shown+=async delegate {
                if(stored!=null && initialError==null) await CheckKey(stored);
                else input.Focus();
            };
            ResumeLayout(true);
        }

        void ShowConnection(bool active)
        {
            if(active==waiting) return;
            waiting=active;
            SuspendLayout();
            foreach(var control in prompt) control.Visible=!active;
            connection.Visible=active;
            Text=active?"Vigia PvP":"Vigia PvP • Ativação";
            heading.Text=active?"Conectando ao servidor…":"Ativação da licença";
            if(active) AcceptButton=null;
            exit.Location=active?new Point(retry.Right-exit.Width,connection.Top):
                new Point(status.Left,submit.Top);
            int oldHeight=Height;
            ClientSize=new Size(ClientSize.Width,exit.Bottom+exit.Height/2);
            if(Visible && WindowState==FormWindowState.Normal) {
                var area=Screen.FromControl(this).WorkingArea;
                Top=Math.Max(area.Top,Math.Min(area.Bottom-Height,Top+(oldHeight-Height)/2));
            }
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
            if(checking || reconnect.Enabled || Disposing || IsDisposed || DialogResult!=DialogResult.None) return;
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
            if(waiting) connection.Text="Verificando a licença…";
            string error;
            try { error=await validate(key); }
            catch(Exception) { error="Não foi possível validar a chave. Tente novamente."; }
            if(Disposing || IsDisposed || DialogResult==DialogResult.Cancel) return;
            pendingKey=null;
            if(error==null) {
                DialogResult=DialogResult.OK;
                Close();
                return;
            }
            checking=false;
            if(unavailable!=null && unavailable()) {
                // A chave da tentativa pode ser diferente da salva. Manter só em memória
                // até o servidor responder, sem pedir ao usuário que a digite novamente.
                pendingKey=key;
                ShowConnection(true);
                heading.Text="Aguardando o servidor";
                connection.Text="O Vigia tentará novamente em "+LicenseSession.RetrySeconds+" segundos.";
                reconnect.Start();
                return;
            }
            ShowConnection(false);
            input.ReadOnly=false;
            // Uma tentativa com outra chave não substitui a licença já salva.
            retryKey=stored??key;
            UpdatePrompt(error);
            input.Focus();
            input.SelectAll();
        }
    }
}
