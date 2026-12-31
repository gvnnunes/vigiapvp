using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Vigia
{
    internal enum MenuAction { Removed, Tray, Restart, History, Read, Hide, AutoHide, Restore, Exit, Empty }

    // Os itens continuam sendo ToolStripMenuItem para manter navegação por teclado e acessibilidade.
    internal sealed class VigiaMenu : ContextMenuStrip
    {
        static readonly Color Base=Color.FromArgb(13,21,32),Surface=Color.FromArgb(23,36,53);
        static readonly Color Edge=Color.FromArgb(51,73,97),Hover=Color.FromArgb(34,56,77);
        static readonly Color Mint=Color.FromArgb(95,226,195),Amber=Color.FromArgb(255,204,121);
        static readonly Color Ink=Color.FromArgb(234,241,250),Dim=Color.FromArgb(163,184,207);
        static readonly Color Red=Color.FromArgb(255,156,175);
        readonly Font main=new Font("Segoe UI",10f,FontStyle.Bold);
        readonly Font small=new Font("Segoe UI",9f);
        readonly int width;

        public VigiaMenu(int width=320)
        {
            this.width=width;
            ShowImageMargin=ShowCheckMargin=false;
            BackColor=Surface;
            ForeColor=Ink;
            DropShadowEnabled=true;
            ShowItemToolTips=false;
            Padding=new Padding(ScalePixels(6));
            Renderer=new Frame();
        }
        int ScalePixels(int size) { return (int)Math.Round(size*main.Height/18.0); }
        public override Size GetPreferredSize(Size constraint)
        {
            var result=base.GetPreferredSize(constraint);
            // O cálculo nativo só considera o título e corta o controle à direita.
            if(main!=null && width>0) result.Width=ScalePixels(width);
            return result;
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if(disposing) { main.Dispose(); small.Dispose(); }
        }
        sealed class Frame : ToolStripRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                e.Graphics.Clear(Surface);
            }
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                using(var pen=new Pen(Edge)) e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
            }
        }
        public ToolStripMenuItem Add(MenuAction action,string title,string detail,EventHandler click)
        {
            var item=new Row(this,action,title,detail);
            if(click!=null) item.Click+=click;
            else if(action==MenuAction.Empty) item.Enabled=false;
            Items.Add(item);
            return item;
        }
        public void OpenBelow(Button sender)
        {
            if(Visible) { Close(); return; }
            var size=GetPreferredSize(Size.Empty);
            Show(sender,sender.Width-size.Width,sender.Height+ScalePixels(6));
        }

        static void Box(Graphics g,RectangleF r,float radius,Color fill,Color border)
        {
            float d=2*radius;
            using(var path=new GraphicsPath()) {
                path.AddArc(r.Left,r.Top,d,d,180,90);
                path.AddArc(r.Right-d,r.Top,d,d,270,90);
                path.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);
                path.AddArc(r.Left,r.Bottom-d,d,d,90,90);
                path.CloseFigure();
                using(var b=new SolidBrush(fill)) g.FillPath(b,path);
                if(!border.IsEmpty) using(var p=new Pen(border)) g.DrawPath(p,path);
            }
        }
        static void Glyph(Graphics g,MenuAction action,float x,float y,float scale,Color color)
        {
            var saved=g.Save();
            g.TranslateTransform(x,y);
            g.ScaleTransform(scale,scale);
            using(var p=new Pen(color,1.8f)) {
                p.StartCap=p.EndCap=LineCap.Round;
                p.LineJoin=LineJoin.Round;
                switch(action) {
                    case MenuAction.Restart:
                        g.DrawArc(p,3,3,14,14,205,294);
                        g.DrawLines(p,new[]{new Point(3,2),new Point(3,7),new Point(8,7)});
                        break;
                    case MenuAction.History:
                        g.DrawArc(p,2,2,16,16,200,318);
                        g.DrawLines(p,new[]{new Point(2,3),new Point(2,8),new Point(6,8)});
                        g.DrawLines(p,new[]{new Point(10,6),new Point(10,10),new Point(13,12)});
                        break;
                    case MenuAction.Read:
                        g.DrawEllipse(p,2,2,12,12);
                        g.DrawLine(p,12.5f,12.5f,18,18);
                        break;
                    case MenuAction.Tray:
                    case MenuAction.Hide:
                        g.DrawLine(p,10,2,10,12);
                        g.DrawLines(p,new[]{new Point(6,8),new Point(10,12),new Point(14,8)});
                        g.DrawLines(p,new[]{new Point(2,12),new Point(2,17),new Point(18,17),new Point(18,12)});
                        break;
                    case MenuAction.AutoHide:
                    case MenuAction.Restore:
                        g.DrawRectangle(p,2,3,16,14);
                        g.DrawLine(p,3,7,17,7);
                        if(action==MenuAction.AutoHide) g.DrawLine(p,7,13,13,13);
                        break;
                    case MenuAction.Exit:
                        g.DrawLine(p,10,2,10,9);
                        g.DrawArc(p,3,3,14,14,-55,290);
                        break;
                    default:
                        g.DrawEllipse(p,7,2,6,6);
                        g.DrawArc(p,4,11,12,12,180,180);
                        break;
                }
            }
            g.Restore(saved);
        }
        static void LabelText(Graphics g,string text,Font font,Rectangle rect,Color color,bool center=false)
        {
            TextRenderer.DrawText(g,text,font,rect,color,TextFormatFlags.NoPadding|TextFormatFlags.NoPrefix|
                TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|
                (center?TextFormatFlags.HorizontalCenter:TextFormatFlags.Left));
        }
        sealed class Row : ToolStripMenuItem
        {
            readonly VigiaMenu menu;
            readonly MenuAction action;
            readonly string detail;
            public Row(VigiaMenu owner,MenuAction kind,string title,string subtitle)
            {
                menu=owner; action=kind; detail=subtitle; Text=title;
                AccessibleName=kind==MenuAction.Removed?"Reincluir "+title+", "+subtitle:title;
                AccessibleDescription=subtitle;
                Padding=Margin=Padding.Empty;
            }
            public override Size GetPreferredSize(Size size)
            {
                if(menu==null) return base.GetPreferredSize(size);
                return new Size(menu.ScalePixels(menu.width),menu.ScalePixels(detail.Length==0?42:58));
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                int w=Width,h=Height;
                float k=menu.main.Height/18f;
                bool hot=Selected && Enabled;
                var accent=action==MenuAction.Exit?Red:action==MenuAction.Removed?Amber:Mint;
                var bg=hot?Hover:Surface;
                using(var b=new SolidBrush(Surface)) g.FillRectangle(b,1,0,w-2,h);
                if(hot) Box(g,new RectangleF(5*k,2*k,w-10*k,h-4*k),7*k,bg,Color.Empty);
                int left=menu.ScalePixels(49);
                int right=menu.ScalePixels(action==MenuAction.Removed?106:action==MenuAction.AutoHide?67:16);
                int mid=h/2;
                Box(g,new RectangleF(9*k,mid-15*k,30*k,30*k),8*k,
                    action==MenuAction.Removed?Color.FromArgb(61,50,38):Color.FromArgb(15,29,43),Color.Empty);
                Glyph(g,action,14*k,mid-10*k,k,accent);
                int line=menu.ScalePixels(20);
                int start=detail.Length>0?mid-line:mid-line/2;
                LabelText(g,Text,menu.main,new Rectangle(left,start,w-left-right,line),action==MenuAction.Exit?Red:Ink);
                if(detail.Length>0)
                    LabelText(g,detail,menu.small,new Rectangle(left,mid,w-left-right,line),Dim);
                if(action==MenuAction.AutoHide) {
                    float x=w-53*k;
                    Box(g,new RectangleF(x,mid-11*k,40*k,22*k),11*k,Checked?Mint:Edge,Checked?Color.Empty:Dim);
                    using(var b=new SolidBrush(Checked?Base:Ink)) g.FillEllipse(b,x+(Checked?21:3)*k,mid-8*k,16*k,16*k);
                } else if(action==MenuAction.Removed) {
                    int x=w-menu.ScalePixels(98);
                    Box(g,new RectangleF(x,mid-14*k,86*k,28*k),7*k,hot?Mint:Color.FromArgb(22,64,62),Color.Empty);
                    LabelText(g,"Reincluir",menu.main,new Rectangle(x,0,menu.ScalePixels(86),h),hot?Base:Mint,true);
                }
            }
        }

        internal sealed class UpdateButton : Button
        {
            internal const string DefaultText="Verificar atualizações";
            bool over;

            internal UpdateButton()
            {
                Text=AccessibleName=DefaultText;
                Cursor=Cursors.Hand;
                Font=new Font("Segoe UI",9f,FontStyle.Bold);
                FlatStyle=FlatStyle.Flat;
                FlatAppearance.BorderSize=0;
                DoubleBuffered=true;
                ForeColor=Mint;
                SetBounds(70,33,163,25);
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over=false; Invalidate(); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Base);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                float k=Height/25f;
                bool hot=Enabled && (over || (Focused && ShowFocusCues));
                if(hot) Box(g,new RectangleF(1,1,Width-2,Height-2),5*k,Hover,Color.Empty);
                Color color=Enabled?ForeColor:Dim;
                var saved=g.Save();
                g.TranslateTransform(5*k,Height/2f-6*k);
                g.ScaleTransform(k,k);
                using(var p=new Pen(color,1.5f)) {
                    p.StartCap=p.EndCap=LineCap.Round;
                    p.LineJoin=LineJoin.Round;
                    g.DrawArc(p,1,1,10,10,35,280);
                    g.DrawLines(p,new[]{new Point(7,3),new Point(11,3),new Point(11,0)});
                }
                g.Restore(saved);
                int left=(int)(23*k);
                LabelText(g,Text,Font,new Rectangle(left,0,Width-left,Height),color);
            }
        }

        internal sealed class HeaderButton : Button
        {
            readonly MenuAction action;
            bool over,expanded;
            int count;
            public int Count {
                set {
                    if(value==count) return;
                    count=value;
                    AccessibleName=Text+" ("+count+")";
                    Invalidate();
                }
            }
            public HeaderButton(MenuAction kind,string title,int x,int width)
            {
                action=kind; Text=title;
                Cursor=Cursors.Hand; FlatStyle=FlatStyle.Flat; DoubleBuffered=true;
                Font=new Font("Segoe UI",9.5f,FontStyle.Bold);
                FlatAppearance.BorderSize=0;
                Anchor=AnchorStyles.Top|AnchorStyles.Right;
                BackColor=Base;
                SetBounds(x,14,width,37);
            }
            public void Bind(VigiaMenu menu)
            {
                menu.Opened+=delegate { expanded=true; Invalidate(); };
                menu.Closed+=delegate { expanded=false; Invalidate(); };
            }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over=true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over=false; Invalidate(); }
            protected override bool ProcessCmdKey(ref Message msg,Keys key)
            {
                if((action==MenuAction.Removed || action==MenuAction.Tray) && (key==Keys.Down || key==(Keys.Alt|Keys.Down))) {
                    PerformClick(); return true;
                }
                return base.ProcessCmdKey(ref msg,key);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                g.Clear(Base);
                g.SmoothingMode=SmoothingMode.AntiAlias;
                float k=Height/37f;
                bool removed=action==MenuAction.Removed, dropdown=removed || action==MenuAction.Tray;
                var accent=removed && count>0?Amber:Mint;
                bool hot=expanded || over || (Focused && ShowFocusCues);
                Box(g,new RectangleF(1,1,Width-2,Height-2),8*k,hot?Hover:Surface,hot?accent:Edge);
                if(!removed) Glyph(g,action,10*k,Height/2f-9*k,.9f*k,action==MenuAction.Read?Mint:Dim);
                int x=(int)((removed?12:35)*k);
                int end=(int)((removed?62:dropdown?30:6)*k);
                LabelText(g,Text,Font,new Rectangle(x,0,Width-x-end,Height),Enabled?Ink:Dim);
                if(removed) {
                    int badgeX=Width-(int)(59*k);
                    Box(g,new RectangleF(badgeX,8*k,27*k,21*k),8*k,count>0?Color.FromArgb(68,51,32):Edge,Color.Empty);
                    LabelText(g,count.ToString(),Font,new Rectangle(badgeX,0,(int)(27*k),Height),count>0?Amber:Ink,true);
                }
                if(dropdown) {
                    float cx=Width-17*k,cy=Height/2f,dy=(expanded?-2:2)*k;
                    using(var p=new Pen(hot?accent:Dim,1.7f*k)) {
                        p.LineJoin=LineJoin.Round;
                        g.DrawLines(p,new[]{new PointF(cx-4*k,cy-dy),new PointF(cx,cy+dy),new PointF(cx+4*k,cy-dy)});
                    }
                }
            }
        }
    }
}
