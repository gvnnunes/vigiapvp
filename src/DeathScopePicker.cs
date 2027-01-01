using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Vigia
{
    internal sealed class DeathScopePicker : Button
    {
        static readonly Color Bg=Color.FromArgb(13,21,32), Surface=Color.FromArgb(23,36,53);
        static readonly Color Edge=Color.FromArgb(51,73,97), Hover=Color.FromArgb(34,56,77);
        static readonly Color Mint=Color.FromArgb(95,226,195), Ink=Color.FromArgb(234,241,250);
        static readonly Color Dim=Color.FromArgb(163,184,207);
        const TextFormatFlags Flags=TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
            TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis;
        readonly Font label=new Font("Segoe UI",9f);
        readonly Font value=new Font("Segoe UI",9.5f,FontStyle.Bold);
        readonly VigiaMenu menu=new VigiaMenu(322);
        readonly Option all,only;
        bool over;
        public bool Individual { get; private set; }
        public event EventHandler Changed;

        public DeathScopePicker(bool individual)
        {
            Size=new Size(322,36);
            Anchor=AnchorStyles.Top|AnchorStyles.Right;
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;
            BackColor=Bg;
            DoubleBuffered=ResizeRedraw=true;
            AccessibleRole=AccessibleRole.ButtonDropDown;
            all=new Option(this,false,"Desativar todos os personagens","Reativação com um contador para o grupo.");
            only=new Option(this,true,"Desativar só quem morreu","Reativação com um contador por personagem.");
            menu.Items.AddRange(new ToolStripItem[]{all,only});
            menu.Opened+=delegate { (Individual?only:all).Select(); Invalidate(); };
            menu.Closed+=delegate { Invalidate(); };
            EnabledChanged+=delegate { if(!Enabled) menu.Close(); };
            Restore(individual);
        }

        public void Restore(bool individual)
        {
            Individual=individual;
            all.Checked=!individual;
            only.Checked=individual;
            Text=individual?only.Text:"Desativar todos";
            var chosen=individual?only:all;
            AccessibleName="Morte PvP • "+chosen.Text;
            AccessibleDescription=chosen.AccessibleDescription;
            Invalidate();
        }

        void Choose(bool individual)
        {
            if(!Enabled || Individual==individual) return;
            Restore(individual);
            if(Changed!=null) Changed(this,EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if(!IsDisposed && Enabled) menu.OpenBelow(this);
        }

        protected override bool ProcessCmdKey(ref Message msg,Keys key)
        {
            if(key==Keys.Down || key==(Keys.Alt|Keys.Down) || key==Keys.F4) {
                PerformClick();
                return true;
            }
            return base.ProcessCmdKey(ref msg,key);
        }

        protected override void Dispose(bool disposing)
        {
            if(disposing) { menu.Dispose(); label.Dispose(); value.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over=true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over=false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            g.Clear(Bg);
            if(Width<2 || Height<2) return;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            float k=Height/36f, d=16*k;
            bool hot=Enabled && (over || menu.Visible || (Focused && ShowFocusCues));
            using(var shape=new GraphicsPath())
            using(var fill=new SolidBrush(hot?Hover:Surface))
            using(var border=new Pen(hot?Mint:Edge,k)) {
                shape.AddArc(1,1,d,d,180,90);
                shape.AddArc(Width-d-1,1,d,d,270,90);
                shape.AddArc(Width-d-1,Height-d-1,d,d,0,90);
                shape.AddArc(1,Height-d-1,d,d,90,90);
                shape.CloseFigure();
                g.FillPath(fill,shape);
                g.DrawPath(border,shape);
            }
            using(var line=new Pen(Edge,k)) g.DrawLine(line,88*k,8*k,88*k,28*k);
            TextRenderer.DrawText(g,"Morte PvP",label,new Rectangle(0,0,(int)(88*k),Height),Dim,
                Flags|TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g,Text,value,new Rectangle((int)(101*k),0,Width-(int)(133*k),Height),
                Enabled?Ink:Dim,Flags);
            float x=Width-17*k, y=Height/2f, dy=(menu.Visible?-2:2)*k;
            using(var arrow=new Pen(hot?Mint:Dim,1.7f*k)) {
                arrow.LineJoin=LineJoin.Round;
                g.DrawLines(arrow,new[]{new PointF(x-4*k,y-dy),new PointF(x,y+dy),new PointF(x+4*k,y-dy)});
            }
        }

        // ToolStrip preserva a navegação por setas, Enter e Esc, além do estado marcado.
        sealed class Option : ToolStripMenuItem
        {
            readonly DeathScopePicker owner;
            public Option(DeathScopePicker picker,bool individual,string title,string detail)
            {
                owner=picker;
                Text=AccessibleName=title;
                AccessibleDescription=detail;
                Padding=Margin=Padding.Empty;
                Click+=delegate { owner.Choose(individual); };
            }
            public override Size GetPreferredSize(Size size)
            {
                if(owner==null) return base.GetPreferredSize(size);
                return new Size(owner.Width,owner.Height*3/2);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                float k=Height/54f, mid=Height/2f;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var fill=new SolidBrush(Selected?Hover:Surface))
                using(var line=new Pen(Checked?Mint:Dim,1.5f*k)) {
                    g.FillRectangle(fill,1,1,Width-2,Height-2);
                    g.DrawEllipse(line,13*k,mid-7*k,14*k,14*k);
                    if(Checked) {
                        fill.Color=Mint;
                        g.FillEllipse(fill,16*k,mid-4*k,8*k,8*k);
                    }
                }
                int left=(int)(41*k),width=Width-(int)(55*k),h=(int)(20*k);
                TextRenderer.DrawText(g,Text,owner.value,new Rectangle(left,(int)mid-h,width,h),Checked?Mint:Ink,Flags);
                TextRenderer.DrawText(g,AccessibleDescription,owner.label,new Rectangle(left,(int)mid,width,h),Dim,Flags);
            }
        }
    }
}
