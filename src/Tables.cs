using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Vigia
{
    internal static class Tables
    {
        static readonly Color Surface=Color.FromArgb(20,31,46);
        static readonly Color Header=Color.FromArgb(29,43,62);
        static readonly Color Ink=Color.FromArgb(234,241,250);
        static readonly Color Dim=Color.FromArgb(167,187,208);
        static readonly Color Mint=Color.FromArgb(95,226,195);
        static readonly Color Red=Color.FromArgb(255,154,171);
        static readonly Color Blue=Color.FromArgb(144,201,255);
        static readonly Color Amber=Color.FromArgb(248,202,115);

        sealed class Grid : DataGridView
        {
            readonly Font regular=new Font("Segoe UI",9.5f);
            readonly Font strong=new Font("Segoe UI Semibold",9.5f);
            readonly string empty;
            readonly ToolTip actionTip;
            readonly Timer tipDelay;
            DataGridViewCell hovered;
            Size tipSize;
            const TextFormatFlags TipFlags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;

            internal Grid(bool players)
            {
                DoubleBuffered=true;
                ReadOnly=true;
                AllowUserToAddRows=AllowUserToDeleteRows=false;
                AllowUserToResizeRows=AllowUserToResizeColumns=false;
                MultiSelect=false;
                SelectionMode=DataGridViewSelectionMode.FullRowSelect;
                RowHeadersVisible=false;
                ScrollBars=ScrollBars.Vertical;
                AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill;
                BackgroundColor=Surface;
                BorderStyle=BorderStyle.None;
                GridColor=Color.FromArgb(35,48,66);
                CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal;
                ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None;
                ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
                ColumnHeadersHeight=Math.Max(33,regular.Height+12);
                RowTemplate.Height=Math.Max(players?37:30,regular.Height+(players?15:10));
                EnableHeadersVisualStyles=false;
                Font=regular;
                var pad=new Padding(10,0,3,0);
                ColumnHeadersDefaultCellStyle=new DataGridViewCellStyle {
                    Font=strong,ForeColor=Dim,BackColor=Header,Padding=pad,
                    SelectionForeColor=Dim,SelectionBackColor=Header,WrapMode=DataGridViewTriState.False
                };
                DefaultCellStyle=new DataGridViewCellStyle {
                    Font=regular,ForeColor=Ink,BackColor=Surface,Padding=pad,
                    SelectionForeColor=Ink,SelectionBackColor=Color.FromArgb(39,58,80),
                    WrapMode=DataGridViewTriState.False
                };
                if(players) {
                    AccessibleName="Personagens e estado do PvP";
                    empty="Nenhuma janela do jogo identificada.";
                    AddColumn("Personagem",20,Ink,true);
                    AddColumn("PID",10,Dim,false);
                    AddColumn("Modo PvP",14,Dim,true);
                    AddColumn("Situação",22,Dim,false);
                    AddColumn("Leitura",12,Dim,false);
                    AddAction("PvP",12,Blue,Color.FromArgb(30,63,99));
                    AddAction("Vigia",10,Ink,Color.FromArgb(48,62,81));
                    actionTip=new ToolTip { OwnerDraw=true, ShowAlways=true };
                    tipDelay=new Timer { Interval=400 };
                    tipDelay.Tick+=ShowActionTip;
                    actionTip.Popup+=delegate(object sender,PopupEventArgs e) { e.ToolTipSize=tipSize; };
                    actionTip.Draw+=DrawActionTip;
                    CellMouseEnter+=EnterCell;
                    CellMouseLeave+=delegate { HideActionTip(); };
                    MouseLeave+=delegate { HideActionTip(); ShowCellToolTips=true; Cursor=Cursors.Default; };
                    MouseDown+=delegate { HideActionTip(); };
                    CellContentClick+=delegate { HideActionTip(); };
                    Scroll+=delegate { HideActionTip(); };
                    VisibleChanged+=delegate { HideActionTip(); };
                    EnabledChanged+=delegate { HideActionTip(); };
                    RowsRemoved+=delegate { HideActionTip(); };
                    CellValueChanged+=delegate(object sender,DataGridViewCellEventArgs e) {
                        if(hovered!=null && e.RowIndex==hovered.RowIndex &&
                            (e.ColumnIndex==0 || e.ColumnIndex==hovered.ColumnIndex)) HideActionTip();
                    };
                    CellPainting+=PaintMode;
                } else {
                    AccessibleName="Histórico de ativações e desativações";
                    empty="As ativações e desativações de PvP aparecerão aqui.";
                    AddColumn("Data e hora",19,Dim,false);
                    AddColumn("Personagem",21,Ink,true);
                    AddColumn("Ação",17,Dim,true);
                    AddColumn("Origem",17,Dim,false);
                    AddColumn("Resultado",26,Ink,false);
                }
            }

            void EnterCell(object sender,DataGridViewCellEventArgs e)
            {
                HideActionTip();
                bool action=e.RowIndex>=0 && e.ColumnIndex>=5;
                // As colunas de texto mantêm as dicas nativas, inclusive quando há reticências.
                ShowCellToolTips=!action;
                Cursor=action?Cursors.Hand:Cursors.Default;
                if(!action) return;
                hovered=Rows[e.RowIndex].Cells[e.ColumnIndex];
                tipDelay.Start();
            }

            void HideActionTip()
            {
                if(hovered==null) return;
                hovered=null;
                tipDelay.Stop();
                if(IsHandleCreated) actionTip.Hide(this);
            }

            void ShowActionTip(object sender,EventArgs e)
            {
                tipDelay.Stop();
                if(hovered==null || !IsHandleCreated || !Visible || !Enabled || hovered.DataGridView!=this) return;
                var cursor=PointToClient(MousePosition);
                var hit=HitTest(cursor.X,cursor.Y);
                if(hit.RowIndex!=hovered.RowIndex || hit.ColumnIndex!=hovered.ColumnIndex || hit.RowIndex<0) return;
                string text=hovered.ToolTipText;
                if(String.IsNullOrEmpty(text)) return;
                tipSize=TextRenderer.MeasureText(text,regular,Size.Empty,TipFlags)+new Size(28,20);
                var cell=RectangleToScreen(GetCellDisplayRectangle(hit.ColumnIndex,hit.RowIndex,true));
                var area=Screen.FromRectangle(cell).WorkingArea;
                int x=Math.Max(area.Left,Math.Min(cell.Right,area.Right)-tipSize.Width);
                int y=cell.Bottom+5;
                if(y+tipSize.Height>area.Bottom) y=cell.Top-tipSize.Height-5;
                actionTip.Show(text,this,PointToClient(new Point(x,Math.Max(y,area.Top))),12000);
            }

            void DrawActionTip(object sender,DrawToolTipEventArgs e)
            {
                var box=e.Bounds;
                e.Graphics.Clear(Header);
                using(var pen=new Pen(hovered!=null && hovered.ColumnIndex==6?Amber:Mint,3))
                    e.Graphics.DrawLine(pen,1,0,1,box.Height);
                box.Inflate(-14,-10);
                TextRenderer.DrawText(e.Graphics,e.ToolTipText,regular,box,Ink,TipFlags);
            }

            void AddAction(string title,int weight,Color color,Color background)
            {
                var col=new DataGridViewButtonColumn { HeaderText=title, FillWeight=weight,
                    FlatStyle=FlatStyle.Flat, SortMode=DataGridViewColumnSortMode.NotSortable };
                col.DefaultCellStyle=new DataGridViewCellStyle {
                    Font=strong,Padding=new Padding(4,4,4,4),
                    Alignment=DataGridViewContentAlignment.MiddleCenter,
                    ForeColor=color,SelectionForeColor=color,
                    BackColor=background,SelectionBackColor=background };
                Columns.Add(col);
            }

            void AddColumn(string title,int weight,Color color,bool bold)
            {
                var col=new DataGridViewTextBoxColumn {
                    HeaderText=title,FillWeight=weight,
                    SortMode=DataGridViewColumnSortMode.NotSortable
                };
                col.DefaultCellStyle.ForeColor=color;
                col.DefaultCellStyle.SelectionForeColor=color;
                col.DefaultCellStyle.Font=bold?strong:regular;
                Columns.Add(col);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if(RowCount!=0 || ClientSize.Height<ColumnHeadersHeight+24) return;
                var box=new Rectangle(0,ColumnHeadersHeight,ClientSize.Width,ClientSize.Height-ColumnHeadersHeight);
                TextRenderer.DrawText(e.Graphics,empty,regular,box,Dim,
                    TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }

            void PaintMode(object sender,DataGridViewCellPaintingEventArgs e)
            {
                if(e.RowIndex<0 || e.ColumnIndex!=2 || e.Value==null) return;
                string text=e.Value.ToString();
                Color fg=text=="Ativo"?Red:text=="Inativo"?Blue:Amber;
                Color bg=text=="Ativo"?Color.FromArgb(73,39,55):
                    text=="Inativo"?Color.FromArgb(28,58,91):Color.FromArgb(74,57,32);
                e.PaintBackground(e.ClipBounds,true);
                var cell=e.CellBounds;
                int h=Math.Min(cell.Height-5,strong.Height+6), w=Math.Min(cell.Width-15,h*4);
                if(h<10 || w<h) return;
                var box=new Rectangle(cell.X+10,cell.Y+(cell.Height-h)/2,w,h);
                var g=e.Graphics;
                var saved=g.Save();
                try {
                    g.SetClip(e.ClipBounds,CombineMode.Intersect);
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    using(var shape=new GraphicsPath())
                    using(var fill=new SolidBrush(bg))
                    using(var dot=new SolidBrush(fg)) {
                        shape.AddArc(box.Left,box.Top,h,h,90,180);
                        shape.AddArc(box.Right-h,box.Top,h,h,270,180);
                        shape.CloseFigure();
                        g.FillPath(fill,shape);
                        int size=h/3;
                        g.FillEllipse(dot,box.X+h/2,box.Y+(h-size)/2,size,size);
                    }
                    box.X+=h;
                    box.Width-=h+3;
                    TextRenderer.DrawText(g,text,strong,box,fg,TextFormatFlags.SingleLine|
                        TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding|TextFormatFlags.PreserveGraphicsClipping);
                } finally { g.Restore(saved); }
                e.Handled=true;
            }

            protected override void Dispose(bool disposing)
            {
                if(disposing && actionTip!=null) {
                    HideActionTip();
                    tipDelay.Dispose();
                    actionTip.Dispose();
                }
                base.Dispose(disposing);
                if(disposing) { regular.Dispose(); strong.Dispose(); }
            }
        }

        public static DataGridView Characters() { return new Grid(true); }
        public static DataGridView Timeline() { return new Grid(false); }

        static void Set(DataGridViewRow row,int column,string value)
        {
            var cell=row.Cells[column];
            if(!Object.Equals(cell.Value,value)) cell.Value=value;
        }

        static void Tint(DataGridViewCell cell,Color color)
        {
            if(cell.Style.ForeColor==color) return;
            cell.Style.ForeColor=cell.Style.SelectionForeColor=color;
        }

        // Atualizar somente as células alteradas. O relógio não reposiciona a lista.
        static void Update(DataGridView grid,int count,Action<int,DataGridViewRow> fill)
        {
            int top=grid.IsHandleCreated?grid.FirstDisplayedScrollingRowIndex:-1;
            object anchor=top>0 && top<grid.RowCount?grid.Rows[top].Tag:null;
            int restore=-1;
            bool initial=grid.RowCount==0;
            if(grid.RowCount!=count) grid.RowCount=count;
            for(int i=0;i<count;i++) {
                var row=grid.Rows[i];
                fill(i,row);
                if(anchor!=null && Object.Equals(row.Tag,anchor)) restore=i;
            }
            if(initial && count>0) grid.CurrentCell=null;
            if(restore>=0 && restore!=top && grid.Visible && grid.ClientSize.Height>grid.ColumnHeadersHeight)
                grid.FirstDisplayedScrollingRowIndex=restore;
        }

        internal static string PlayerAction(PlayerRow item)
        {
            if(String.IsNullOrWhiteSpace(item.Name)) return "Ler nomes";
            return item.Mode==Ring.Blue?"Ativar":item.Mode==Ring.Red?"Desativar":"Conferir";
        }

        static string ActionHint(string action,string name)
        {
            switch(action) {
                case "Ativar": return "Ativa o PvP apenas para "+name+".\nOutros jogadores em PvP poderão atacar esse personagem.";
                case "Desativar": return "Desativa o PvP apenas para "+name+".\nSe houver combate, o Vigia aguarda o fim da contagem.";
                case "Conferir": return "Confere o estado do PvP de "+name+".\nA leitura não altera o PvP.";
                default: return "Lê os nomes para identificar os personagens\nsem alterar o PvP.";
            }
        }

        public static void Rows(DataGridView grid,List<PlayerRow> data)
        {
            Update(grid,data.Count,delegate(int i,DataGridViewRow row) {
                var item=data[i];
                row.Tag=item.Key;
                bool named=!String.IsNullOrWhiteSpace(item.Name);
                Set(row,0,named?item.Name:"Nome pendente");
                Tint(row.Cells[0],named?Ink:Dim);
                Set(row,1,item.Pid.ToString());
                Set(row,2,item.Mode==Ring.Red?"Ativo":item.Mode==Ring.Blue?"Inativo":"Incerto");
                Set(row,3,item.Detail??"");
                Set(row,4,item.Seen==default(DateTime)?"—":item.Seen.ToString("HH:mm:ss"));
                string action=PlayerAction(item);
                Set(row,5,action);
                Set(row,6,named?"Retirar":"Só janela");
                row.Cells[3].ToolTipText=item.Detail;
                row.Cells[5].ToolTipText=ActionHint(action,item.Name);
                row.Cells[6].ToolTipText=named?
                    "Retira "+item.Name+" do Vigia sem alterar o PvP.\nO nome fica salvo mesmo após fechar o jogo.\nPara voltar, use Fora do Vigia e escolha Reincluir.":
                    "Retira esta janela só até fechar o jogo.\nPara salvar a exclusão pelo nome, use Ler nomes primeiro.";
            });
        }

        public static void Events(DataGridView grid,List<Entry> data)
        {
            Update(grid,data.Count,delegate(int i,DataGridViewRow row) {
                var item=data[i];
                row.Tag=item.Time.Ticks+"/"+item.Pid;
                Set(row,0,item.Time.ToString("dd/MM HH:mm:ss"));
                Set(row,1,String.IsNullOrWhiteSpace(item.Name)?"PID "+item.Pid:item.Name);
                row.Cells[1].ToolTipText="PID "+item.Pid;
                Set(row,2,item.Enable?"Ativação":"Desativação");
                Tint(row.Cells[2],item.Enable?Red:Blue);
                Set(row,3,item.Origin??"");
                string result=item.Outcome??"";
                Set(row,4,result);
                string label=result.ToLowerInvariant();
                Tint(row.Cells[4],label.StartsWith("confirmad") || label.StartsWith("mudança detectada")?Mint:
                    label.StartsWith("já ")?Dim:Amber);
            });
        }
    }
}
