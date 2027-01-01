using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace Vigia
{
    // Mantém os comandos nativos de teclado e acessibilidade, com desenho próprio.
    internal sealed class ReactivationBar : Panel
    {
        static readonly Color Surface=Color.FromArgb(20,31,46), Field=Color.FromArgb(13,23,36);
        static readonly Color Ink=Color.FromArgb(234,241,250), Dim=Color.FromArgb(167,187,208);
        static readonly Color Mint=Color.FromArgb(95,226,195), Edge=Color.FromArgb(54,75,97);
        static readonly Color Hover=Color.FromArgb(38,61,82), Amber=Color.FromArgb(255,204,121);
        const AnchorStyles RightTop=AnchorStyles.Right|AnchorStyles.Top;
        readonly Switch automatic=new Switch();
        readonly StepButton less=new StepButton(-1),more=new StepButton(1);
        readonly TextBox input=new TextBox();
        readonly Label status,unit;
        int minutes;
        bool restoring;
        public event EventHandler Changed;
        public event EventHandler EditingChanged;
        public bool Automatic { get { return automatic.Checked; } }
        public int Minutes { get { return minutes; } }
        public bool Editing { get; private set; }

        public ReactivationBar(bool enabled,int value)
        {
            DoubleBuffered=true;
            ResizeRedraw=true;
            Size=new Size(862,72);
            BackColor=Surface;
            ForeColor=Ink;
            var title=Caption("Reativação automática do PvP",75,10,376,27,11f,true);
            status=Caption("",76,36,375,24,9.5f,false);
            title.Anchor=status.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            var after=Caption("Após",458,15,50,42,10f,false);
            after.TextAlign=ContentAlignment.MiddleCenter;
            after.Anchor=RightTop;
            unit=Caption("min",606,16,34,40,9.5f,false);
            unit.BackColor=Field;
            unit.Anchor=RightTop;
            unit.Click+=delegate { input.Focus(); input.SelectAll(); };
            unit.Cursor=Cursors.IBeam;
            automatic.SetBounds(704,12,143,48);
            automatic.Anchor=RightTop;
            automatic.AccessibleName="Reativar o PvP automaticamente em todas as contas";
            Controls.Add(automatic);
            less.SetBounds(521,19,34,34);
            more.SetBounds(641,19,34,34);
            Controls.Add(less);
            input.AccessibleName="Minutos com PvP desativado";
            input.Font=new Font("Segoe UI",11f,FontStyle.Bold);
            input.BorderStyle=BorderStyle.None;
            input.TextAlign=HorizontalAlignment.Right;
            input.ForeColor=Ink;
            input.BackColor=Field;
            input.Anchor=RightTop;
            input.SetBounds(557,(Height-input.PreferredHeight)/2,44,input.PreferredHeight);
            Controls.Add(input);
            Controls.Add(more);
            input.TextChanged+=delegate { UpdateEditor(); };
            Restore(enabled,value);
            automatic.CheckedChanged+=delegate { Invalidate(); NotifyChange(); };
            less.Click+=delegate { Step(-1); };
            more.Click+=delegate { Step(1); };
            input.Enter+=delegate { input.SelectAll(); Invalidate(); };
            input.Leave+=delegate { Commit(); Invalidate(); };
            input.KeyDown+=EditKey;
        }
        Label Caption(string text,int x,int y,int width,int height,float size,bool bold)
        {
            var label=new Label { Text=text,AutoEllipsis=true,UseMnemonic=false,
                TextAlign=ContentAlignment.MiddleLeft,ForeColor=bold?Ink:Dim,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular) };
            label.SetBounds(x,y,width,height);
            Controls.Add(label);
            return label;
        }
        public void Restore(bool enabled,int value)
        {
            restoring=true;
            automatic.Checked=enabled;
            SetMinutes(value);
            restoring=false;
        }
        public void SetIndividual(bool individual)
        {
            automatic.AccessibleName=individual?"Reativar o PvP automaticamente por personagem":
                "Reativar o PvP automaticamente em todas as contas";
        }
        public void ShowStatus(string text,bool error)
        {
            if(Editing && !error) {
                int value;
                error=!Parse(out value);
                text=error?"Digite um valor entre 1 e 1440 minutos.":"Enter para confirmar ou Esc para cancelar.";
            }
            status.Text=text;
            status.ForeColor=error?Amber:Automatic?Mint:Dim;
        }
        void UpdateEditor()
        {
            // Centraliza o valor e a unidade também quando o número tem 1, 3 ou 4 dígitos.
            float scale=Height/72f;
            int digits=Math.Max(1,Math.Min(input.TextLength,4));
            unit.Left=more.Left-(int)Math.Round(scale*(35+(4-digits)*4.5));
            input.Width=unit.Left-input.Left-(int)Math.Round(scale*5);
            int value;
            bool pending=!Parse(out value) || value!=minutes;
            if(Editing!=pending) {
                Editing=pending;
                if(EditingChanged!=null) EditingChanged(this,EventArgs.Empty);
            }
            Invalidate();
        }
        void NotifyChange()
        {
            if(!restoring && Changed!=null) Changed(this,EventArgs.Empty);
        }
        void SetMinutes(int value)
        {
            value=Math.Max(1,Math.Min(value,Preferences.MaxMinutes));
            bool changed=value!=minutes;
            minutes=value;
            less.Enabled=value>1;
            more.Enabled=value<Preferences.MaxMinutes;
            // Uma alteração confirmada invalida o prazo antigo antes de liberar a edição.
            if(changed) NotifyChange();
            string text=minutes.ToString(CultureInfo.InvariantCulture);
            if(input.Text!=text) input.Text=text;
            else UpdateEditor();
        }
        bool Parse(out int value)
        {
            return Int32.TryParse(input.Text,NumberStyles.None,CultureInfo.InvariantCulture,out value)
                && value>=1 && value<=Preferences.MaxMinutes;
        }
        public void Commit()
        {
            int value;
            SetMinutes(Parse(out value)?value:minutes);
        }
        void Step(int delta)
        {
            int value;
            SetMinutes((Parse(out value)?value:minutes)+delta);
        }
        void EditKey(object sender,KeyEventArgs e)
        {
            switch(e.KeyCode) {
                case Keys.Enter: Commit(); break;
                case Keys.Escape: SetMinutes(minutes); break;
                case Keys.Up: Step(1); break;
                case Keys.Down: Step(-1); break;
                default: return;
            }
            input.SelectAll();
            e.SuppressKeyPress=true;
        }
        static void Rounded(Graphics g,RectangleF r,float radius,Color fill,Color outline)
        {
            float d=radius*2;
            using(var p=new GraphicsPath()) {
                p.AddArc(r.Left,r.Top,d,d,180,90);
                p.AddArc(r.Right-d,r.Top,d,d,270,90);
                p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
                p.AddArc(r.Left,r.Bottom-d,d,d,90,90);
                p.CloseFigure();
                using(var b=new SolidBrush(fill)) g.FillPath(b,p);
                if(!outline.IsEmpty) using(var pen=new Pen(outline,1)) g.DrawPath(pen,p);
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float scale=Height/72f;
            g.ScaleTransform(scale,scale);
            Rounded(g,new RectangleF(17,15,42,42),12,Automatic?Color.FromArgb(25,65,65):Color.FromArgb(30,47,67),Color.Empty);
            using(var pen=new Pen(Automatic?Mint:Color.FromArgb(154,201,244),2)) {
                pen.StartCap=pen.EndCap=LineCap.Round;
                pen.LineJoin=LineJoin.Round;
                g.DrawEllipse(pen,28,26,20,20);
                g.DrawLines(pen,new[]{new Point(38,30),new Point(38,36),new Point(42,38)});
            }
            float offset=Width/scale-862;
            int value;
            Color border=!Parse(out value)?Amber:input.Focused?Mint:Edge;
            Rounded(g,new RectangleF(516+offset,14,164,44),11,Field,border);
            using(var pen=new Pen(Edge)) g.DrawLine(pen,699+offset,19,699+offset,53);
        }

        sealed class Switch : CheckBox
        {
            bool hover;
            public Switch()
            {
                AutoSize=false;
                DoubleBuffered=true;
                FlatStyle=FlatStyle.Flat;
                Font=new Font("Segoe UI",10f,FontStyle.Bold);
                Cursor=Cursors.Hand;
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Surface);
                TextRenderer.DrawText(g,Checked?"Ligada":"Desligada",Font,
                    new Rectangle(0,0,Width*85/143,Height),Checked?Mint:hover?Ink:Dim,
                    TextFormatFlags.Right|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(Width/143f,Height/48f);
                Rounded(g,new RectangleF(94,11,46,26),13,Checked?Mint:hover?Hover:Edge,
                    Checked?Color.Empty:hover?Dim:Color.FromArgb(81,106,131));
                using(var b=new SolidBrush(Checked?Field:Ink)) g.FillEllipse(b,Checked?117:97,14,20,20);
                if(Checked) using(var pen=new Pen(Mint,2)) {
                    pen.LineJoin=LineJoin.Round;
                    g.DrawLines(pen,new[]{new Point(122,24),new Point(126,28),new Point(132,20)});
                }
                if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(1,1,141,46),Ink,Surface);
            }
        }
        sealed class StepButton : Button
        {
            readonly int step;
            bool hover;
            public StepButton(int delta)
            {
                step=delta;
                DoubleBuffered=true;
                Anchor=RightTop;
                BackColor=Field;
                Cursor=Cursors.Hand;
                AccessibleName=delta>0?"Aumentar um minuto":"Diminuir um minuto";
                FlatStyle=FlatStyle.Flat;
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover=false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Field);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.ScaleTransform(Width/34f,Height/34f);
                bool hot=Enabled && (hover || (Focused && ShowFocusCues));
                Rounded(g,new RectangleF(1,1,32,32),7,hot?Hover:Surface,hot?Mint:Color.Empty);
                using(var pen=new Pen(!Enabled?Edge:hot?Mint:Ink,2)) {
                    pen.StartCap=pen.EndCap=LineCap.Round;
                    g.DrawLine(pen,11,17,23,17);
                    if(step>0) g.DrawLine(pen,17,11,17,23);
                }
            }
        }
    }
}
