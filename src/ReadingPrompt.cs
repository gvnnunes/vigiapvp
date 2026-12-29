using System;
using System.Drawing;
using System.Windows.Forms;

namespace Vigia
{
    internal sealed class ReadingPrompt : Form
    {
        static readonly Color Bg=Color.FromArgb(13,21,32), Ink=Color.FromArgb(234,241,250);
        static readonly Color Mint=Color.FromArgb(95,226,195), Dim=Color.FromArgb(167,187,208);

        internal ReadingPrompt(bool resume)
        {
            SuspendLayout();
            Text="Vigia PvP • Leitura de personagens";
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=MinimizeBox=ShowInTaskbar=false;
            AutoScaleDimensions=new SizeF(96f,96f);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(536,252);
            BackColor=Bg;
            Font=new Font("Segoe UI",10f);

            var icon=new Icon(typeof(ReadingPrompt),"vigia.ico");
            Icon=icon;
            Bitmap image;
            using(var large=new Icon(icon,64,64)) image=large.ToBitmap();
            Controls.Add(new PictureBox { Location=new Point(24,20),Size=new Size(54,54),
                SizeMode=PictureBoxSizeMode.Zoom,Image=image,TabStop=false });
            Disposed+=delegate { image.Dispose(); icon.Dispose(); };
            Caption("VIGIA PVP",91,19,417,20,9f,Mint,true);
            Caption("Ler os personagens agora?",89,37,420,38,17f,Ink,true);
            Caption("O Vigia alterna as janelas do jogo e usa o mouse para identificar os personagens e conferir o estado do PvP.",
                26,85,484,48,10.5f,Ink);
            Caption(resume?"O bot estava ligado. Se adiar a leitura, ele ficará desligado.":
                "A leitura mantém o bot desligado e não altera o PvP.",
                26,135,484,36,10f,resume?Color.FromArgb(255,204,121):Dim,true);

            CancelButton=Choice("Agora não",28,162,DialogResult.Cancel);
            AcceptButton=Choice(resume?"Ler e retomar a proteção":"Ler personagens",202,306,DialogResult.OK);
            ResumeLayout(true);
        }
        void Caption(string text,int x,int y,int width,int height,float size,Color color,bool bold=false)
        {
            var label=new Label { Text=text,ForeColor=color,UseMnemonic=false,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular),
                TextAlign=ContentAlignment.MiddleLeft };
            label.SetBounds(x,y,width,height);
            Controls.Add(label);
        }
        Button Choice(string text,int x,int width,DialogResult result)
        {
            bool primary=result==DialogResult.OK;
            var button=new Button { Text=text,DialogResult=result,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,
                BackColor=primary?Mint:Color.FromArgb(29,43,62),ForeColor=primary?Bg:Ink,
                Font=new Font("Segoe UI",10f,FontStyle.Bold),TabIndex=primary?0:1 };
            button.FlatAppearance.BorderSize=0;
            button.FlatAppearance.MouseOverBackColor=primary?Color.FromArgb(134,240,212):Color.FromArgb(38,61,82);
            button.SetBounds(x,185,width,43);
            Controls.Add(button);
            return button;
        }
    }
}
