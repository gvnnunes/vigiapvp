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
        readonly Button submit;
        readonly Label status;
        readonly string stored;
        readonly Func<string,Task<string>> validate;
        bool checking;

        internal ActivationForm(string serverHost,string savedKey,Func<string,Task<string>> validate,
            string initialError=null)
        {
            this.validate=validate;
            stored=String.IsNullOrWhiteSpace(savedKey)?null:savedKey;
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

            var exit=ActionButton("Sair",28,116,Surface,Ink,2);
            exit.DialogResult=DialogResult.Cancel;
            CancelButton=exit;
            submit=ActionButton("Ativar Vigia",156,352,Mint,Bg,1);
            AcceptButton=submit;
            submit.Click+=async delegate { await CheckKey(); };
            input.TextChanged+=delegate { if(!checking) UpdatePrompt(null); };
            UpdatePrompt(initialError);
            Shown+=async delegate {
                if(stored!=null && initialError==null) await CheckKey();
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

        Button ActionButton(string title,int x,int width,Color fill,Color text,int index)
        {
            var button=new Button {Text=title,BackColor=fill,ForeColor=text,FlatStyle=FlatStyle.Flat,
                Font=new Font("Segoe UI",10f,FontStyle.Bold),Cursor=Cursors.Hand,TabIndex=index};
            button.FlatAppearance.BorderSize=0;
            button.SetBounds(x,343,width,42);
            Controls.Add(button);
            return button;
        }

        void UpdatePrompt(string error)
        {
            bool useStored=stored!=null && String.IsNullOrWhiteSpace(input.Text);
            submit.Text=useStored?"Usar chave salva":"Ativar Vigia";
            string hint=useStored?"Deixe o campo em branco para validar a chave salva neste computador.":
                "VIGIA-XXXXXXXX-XXXXXXXX-XXXXXXXX-XXXXXXXX";
            input.AccessibleDescription=hint;
            status.ForeColor=error==null?Dim:Amber;
            status.Text=error??hint;
        }

        async Task CheckKey()
        {
            if(checking || IsDisposed) return;
            string key=String.IsNullOrWhiteSpace(input.Text)?stored:input.Text.Trim();
            if(key==null) {
                UpdatePrompt("Digite ou cole sua chave de ativação.");
                input.Focus();
                return;
            }
            checking=true;
            input.ReadOnly=true;
            submit.Enabled=false;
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
            submit.Enabled=true;
            UpdatePrompt(error);
            input.Focus();
            input.SelectAll();
        }
    }
}
