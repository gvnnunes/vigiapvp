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

        sealed class SituationCell : DataGridViewTextBoxCell
        {
            sealed class AccessibleSituation : DataGridViewTextBoxCellAccessibleObject
            {
                internal AccessibleSituation(DataGridViewCell cell) : base(cell) {}
                public override string Description { get { return Owner.ToolTipText.Replace('\n',' '); } }
            }
            protected override AccessibleObject CreateAccessibilityInstance()
            {
                return new AccessibleSituation(this);
            }
        }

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
                    AddColumn("PID",8,Dim,false);
                    AddColumn("Modo PvP",14,Dim,true);
                    AddColumn("Situação",22,Dim,false);
                    Columns[3].CellTemplate=new SituationCell();
                    AddColumn("Leitura",14,Dim,false);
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
                        if(hovered==null || e.RowIndex!=hovered.RowIndex ||
                            (e.ColumnIndex!=0 && e.ColumnIndex!=hovered.ColumnIndex)) return;
                        var cell=hovered;
                        HideActionTip();
                        // O estado pode mudar mesmo quando o ponteiro está parado.
                        if(cell is SituationCell) { hovered=cell; tipDelay.Start(); }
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
                bool explain=action || (e.RowIndex>=0 && e.ColumnIndex==3);
                ShowCellToolTips=!explain;
                Cursor=action?Cursors.Hand:Cursors.Default;
                if(!explain) return;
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

        static string SituationHint(string detail)
        {
            if(String.IsNullOrWhiteSpace(detail)) return "";
            if(detail.StartsWith("Nova tentativa às ",StringComparison.Ordinal))
                return "A última leitura ficou incompleta. Com o bot ligado,\no Vigia tenta ler esta janela de novo no horário indicado.";
            switch(detail) {
                case "Aguardando leitura": return "O Vigia encontrou a janela e ainda vai conferir o PvP.\nPara iniciar a leitura agora, use Ler personagens.";
                case "Identificando…": return "O Vigia está procurando o painel PvP nesta janela\npara identificar o personagem e ler o contador de mortes.";
                case "Lendo o nome…": return "O Vigia já reconheceu o estado do PvP e está\nprocurando o nome do personagem no painel.";
                case "Nome pendente": return "O ícone indica o estado do PvP, mas o nome ainda\nnão foi confirmado. Use Ler personagens.";
                case "Nome ilegível": return "O Vigia não conseguiu ler o nome no painel.\nDeixe o nome visível e use Ler personagens.";
                case "Nome ilegível. Não foi possível conferir Fora do Vigia":
                    return "Sem ler o nome, o Vigia não pôde verificar a lista\nde exclusões e bloqueou a alteração do PvP.";
                case "Personagem não confirmado": return "O Vigia não conseguiu confirmar o personagem esperado\ne bloqueou o comando. Confira a conta com Ler personagens.";
                case "Leitura pelo ícone": return "O Vigia conferiu o PvP pela cor do anel das espadas\nsem precisar abrir o painel do personagem.";
                case "Painel lido": return "O Vigia consultou o painel do personagem para\nconferir o nome, o PvP e o contador de mortes.";
                case "Painel já lido": return "Ao ligar o bot, o Vigia aproveitou uma leitura recente\ndesta janela sem precisar reabrir o painel.";
                case "Estado incerto": return "A imagem não mostrou com segurança se o PvP\nestá ativo ou inativo. Use Ler personagens.";
                case "Sem leitura recente": return "O Vigia perdeu a referência visual do PvP.\nConfira se a janela do jogo está disponível.";
                case "Leitura parcial. Tente de novo": return "Faltou confirmar o nome ou o estado do PvP.\nConfira a janela e use Ler personagens novamente.";
                case "Conferindo mudança": return "O ícone parece ter mudado de cor. O Vigia aguarda\noutra leitura antes de registrar a mudança.";
                case "Mudança detectada": return "Duas leituras seguidas confirmaram uma mudança\nno PvP. O Vigia a registrou no histórico.";
                case "Em combate": return "O jogo bloqueia a desativação do PvP até o fim\nda contagem de combate.";
                case "Aguardando fim do combate": return "Há uma desativação pendente. O Vigia aguarda\no jogo liberar o botão para desativar o PvP.";
                case "Ativando…": return "O Vigia está tentando ativar o PvP nesta janela.\nA mudança ainda precisa de confirmação.";
                case "Desativando…": return "O Vigia está tentando desativar o PvP nesta janela.\nA mudança ainda precisa de confirmação.";
                case "Ativação confirmada": return "Após o comando, o Vigia confirmou no jogo\nque o PvP está ativo.";
                case "Desativação confirmada": return "Após o comando, o Vigia confirmou no jogo\nque o PvP está inativo.";
                case "Já estava ativo": return "O PvP já estava ligado. O Vigia não precisou ativá-lo.";
                case "Já estava inativo": return "O PvP já estava desligado. O Vigia não precisou desativá-lo.";
                case "Aguardando servidor": return "O jogo registrou o pedido. Falta o servidor do jogo\nconfirmar a mudança do PvP.";
                case "Conferindo pedido": return "O Vigia está verificando se um pedido anterior\nfoi aplicado, sem repetir o comando.";
                case "Confirmado depois": return "Uma leitura posterior confirmou que o PvP\nficou no estado solicitado.";
                case "Sem confirmação": return "O Vigia enviou o pedido, mas não conseguiu confirmar\no resultado. Confira o PvP antes de repetir o comando.";
                case "Interrompido": return "O comando foi cancelado antes da confirmação.\nConfira o estado atual com Ler personagens.";
                case "Leitura interrompida": return "A leitura parou antes de terminar. Use Ler personagens\npara atualizar os dados desta janela.";
                case "Sem foco":
                case "Sem foco na janela": return "O Vigia não conseguiu trazer o jogo para a frente.\nSelecione a janela e tente novamente.";
                case "Sem imagem":
                case "Sem imagem da janela": return "O Vigia não conseguiu capturar a imagem do jogo.\nRestaure a janela e tente novamente.";
                case "Perda de foco ou imagem": return "A janela perdeu o foco ou deixou de mostrar a imagem.\nO Vigia interrompeu o comando antes do clique.";
                case "Janela indisponível": return "O Vigia não conseguiu acessar esta janela do jogo.\nConfira se ela continua aberta e responde.";
                case "Ícone não visível":
                case "Espadas não localizadas": return "O Vigia não encontrou o ícone das espadas.\nConfira se o minimapa e os botões estão visíveis.";
                case "Painel indisponível":
                case "Painel PvP não abriu": return "O Vigia não conseguiu localizar o painel PvP.\nAbra o painel no jogo e use Ler personagens.";
                case "Botão não reconhecido": return "O Vigia não conseguiu validar o botão de PvP.\nConfira se o painel está visível e o botão liberado.";
                case "Botão mudou antes do clique": return "O botão de desativar deixou de estar legível na última\nconferência. O Vigia não clicou nesse quadro.";
                case "Clique bloqueado ou imagem mudou": return "O Vigia não pôde clicar com segurança. Deixe a janela\nem primeiro plano e evite mover o mouse durante a ação.";
                default: return "Consulte Atividade do bot para ver os detalhes\nda última tentativa nesta janela.";
            }
        }

        public static void Rows(DataGridView grid,List<PlayerRow> data,Reactivation timers=null)
        {
            string header=timers==null?"Leitura":"Reativar em";
            if(grid.Columns[4].HeaderText!=header) grid.Columns[4].HeaderText=header;
            Update(grid,data.Count,delegate(int i,DataGridViewRow row) {
                var item=data[i];
                row.Tag=item.Key;
                bool named=!String.IsNullOrWhiteSpace(item.Name);
                Set(row,0,named?item.Name:"Nome pendente");
                Tint(row.Cells[0],named?Ink:Dim);
                Set(row,1,item.Pid.ToString());
                Set(row,2,item.Mode==Ring.Red?"Ativo":item.Mode==Ring.Blue?"Inativo":"Incerto");
                Set(row,3,item.Detail??"");
                string seen=item.Seen==default(DateTime)?"—":item.Seen.ToString("HH:mm:ss");
                string remaining=timers==null?"":timers.Remaining(item);
                Set(row,4,timers==null?seen:remaining.Length==0?"—":remaining);
                Tint(row.Cells[4],remaining.Length>0?Mint:Dim);
                row.Cells[4].ToolTipText=timers==null?"":(remaining.Length>0?
                    "Tempo até reativar o PvP deste personagem.":"Sem contagem ativa para este personagem.")+
                    "\nÚltima leitura • "+seen;
                string action=PlayerAction(item);
                Set(row,5,action);
                Set(row,6,named?"Retirar":"Só janela");
                string hint=SituationHint(item.Detail);
                row.Cells[3].ToolTipText=hint.Length==0?"":item.Detail+"\n"+hint;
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
                row.Cells[4].ToolTipText=String.IsNullOrWhiteSpace(item.Timing)?"":
                    result+"\n"+item.Timing.Replace(" • ","\n");
                string label=result.ToLowerInvariant();
                Tint(row.Cells[4],label.StartsWith("confirmad") || label.StartsWith("mudança detectada")?Mint:
                    label.StartsWith("já ")?Dim:Amber);
            });
        }
    }
}
