using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Vigia
{
    internal sealed class HistoryForm : Form
    {
        static readonly Color Bg=Color.FromArgb(13,21,32), Surface=Color.FromArgb(20,31,46);
        static readonly Color Slate=Color.FromArgb(29,43,62), Selected=Color.FromArgb(28,57,68);
        static readonly Color Ink=Color.FromArgb(234,241,250), Dim=Color.FromArgb(167,187,208);
        static readonly Color Mint=Color.FromArgb(95,226,195), Amber=Color.FromArgb(255,204,121);
        const AnchorStyles Stretch=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top|AnchorStyles.Bottom;
        const AnchorStyles BottomRight=AnchorStyles.Bottom|AnchorStyles.Right;
        const int ReportLimit=200, EventLimit=500;

        readonly CrashLog crashes;
        readonly Journal journal;
        readonly Func<string> activity;
        readonly Button[] tabs=new Button[3];
        readonly Button refresh,copy;
        readonly Label status,empty,emptyHint;
        readonly Panel reports;
        readonly ListBox list;
        readonly RichTextBox details,session;
        readonly DataGridView timeline=Tables.Timeline();
        readonly Font strong=new Font("Segoe UI",10f,FontStyle.Bold);
        readonly Font small=new Font("Segoe UI",9f);
        readonly Font mono=new Font("Consolas",10f);
        readonly Font title=new Font("Segoe UI",17f,FontStyle.Bold);
        List<Entry> events=new List<Entry>();
        string reportSummary="",logSummary="",reportError="",logError="";
        bool loading;
        int page;

        internal HistoryForm(CrashLog crashes,Journal journal,Func<string> activity)
        {
            this.crashes=crashes;
            this.journal=journal;
            this.activity=activity;
            SuspendLayout();
            Text="Vigia PvP • Histórico";
            var icon=new Icon(typeof(HistoryForm),"vigia.ico");
            Icon=icon;
            StartPosition=FormStartPosition.CenterParent;
            ShowInTaskbar=MinimizeBox=false;
            BackColor=Bg;
            ForeColor=Ink;
            Font=new Font("Segoe UI",10f);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(832,542);
            MinimumSize=new Size(800,482);
            Caption(this,"Histórico do Vigia",21,13,536,36,title,Ink);
            Caption(this,"Registros deste computador   •   Horário local",24,50,570,23,small,Dim);
            refresh=Action("Atualizar",684,23,124,36,AnchorStyles.Top|AnchorStyles.Right);
            refresh.Click+=delegate { Reload(); };

            tabs[0]=Action("Falhas",24,88,115,38,AnchorStyles.Left|AnchorStyles.Top);
            tabs[1]=Action("Log de PvP",143,88,141,38,AnchorStyles.Left|AnchorStyles.Top);
            tabs[2]=Action("Atividade do bot",288,88,172,38,AnchorStyles.Left|AnchorStyles.Top);
            for(int i=0;i<tabs.Length;i++) {
                int index=i;
                tabs[i].Click+=delegate { SelectPage(index); };
            }

            var area=new Rectangle(24,136,784,324);
            reports=new Panel {Bounds=area,Anchor=Stretch,BackColor=Surface};
            Controls.Add(reports);
            list=new ListBox {
                AccessibleName="Falhas por ordem de ocorrência",DrawMode=DrawMode.OwnerDrawFixed,
                BackColor=Surface,ForeColor=Ink,BorderStyle=BorderStyle.None,IntegralHeight=false,
                ItemHeight=Math.Max(70,strong.Height+small.Height+30),
                Bounds=new Rectangle(0,0,275,324),
                Anchor=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Bottom
            };
            reports.Controls.Add(list);
            list.Format+=delegate(object sender,ListControlConvertEventArgs e) {
                var item=e.ListItem as CrashHistoryItem;
                if(item!=null) e.Value=Summary(item)+" • "+item.Time.ToString("dd/MM/yyyy HH:mm:ss")+
                    (item.Sent?" • Enviado":" • Pendente");
            };
            list.FormattingEnabled=true;
            list.DrawItem+=DrawReport;
            list.SelectedIndexChanged+=delegate { if(!loading) ShowDetails(); };
            reports.Controls.Add(new Panel {
                BackColor=Bg,Bounds=new Rectangle(275,0,8,324),
                Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left
            });
            Caption(reports,"Detalhes técnicos",302,10,330,28,strong,Mint);
            details=Reader(reports,"Relatório da falha selecionada",new Rectangle(302,47,466,263));
            var emptyPage=new Panel {Bounds=area,Anchor=Stretch,BackColor=Surface};
            Controls.Add(emptyPage);
            empty=Caption(emptyPage,"",20,128,744,30,strong,Mint);
            emptyHint=Caption(emptyPage,"",20,162,744,32,Font,Dim);
            empty.Anchor=emptyHint.Anchor=AnchorStyles.Left|AnchorStyles.Right;
            empty.TextAlign=emptyHint.TextAlign=ContentAlignment.MiddleCenter;

            timeline.Bounds=area;
            timeline.Anchor=Stretch;
            timeline.SelectionChanged+=delegate { if(page==1) UpdateFooter(); };
            Controls.Add(timeline);
            var botPage=new Panel {Bounds=area,Anchor=Stretch,BackColor=Surface};
            Controls.Add(botPage);
            session=Reader(botPage,"Atividade do bot nesta sessão",new Rectangle(15,14,754,296));

            status=Caption(this,"",23,478,470,40,small,Dim);
            status.Anchor=AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;
            copy=Action("Copiar relatório",507,478,166,40,BottomRight);
            copy.Click+=delegate { CopyText(); };
            var close=Action("Fechar",685,478,123,40,BottomRight);
            close.BackColor=Mint;
            close.ForeColor=Bg;
            close.FlatAppearance.MouseOverBackColor=Color.FromArgb(134,240,212);
            close.FlatAppearance.MouseDownBackColor=Color.FromArgb(70,205,176);
            close.DialogResult=DialogResult.Cancel;
            CancelButton=close;
            ActiveControl=tabs[0];
            SelectPage(0);
            Shown+=delegate { Reload(); };
            Disposed+=delegate {
                icon.Dispose(); strong.Dispose(); small.Dispose(); title.Dispose(); mono.Dispose();
            };
            ResumeLayout(true);
        }

        static Label Caption(Control parent,string caption,int x,int y,int width,int height,Font font,Color ink)
        {
            var label=new Label {
                Text=caption,Font=font,ForeColor=ink,UseMnemonic=false,AutoEllipsis=true,
                Bounds=new Rectangle(x,y,width,height),TextAlign=ContentAlignment.MiddleLeft
            };
            parent.Controls.Add(label);
            return label;
        }

        Button Action(string caption,int x,int y,int width,int height,AnchorStyles anchor)
        {
            var button=new Button {
                Text=caption,Font=strong,BackColor=Slate,ForeColor=Ink,FlatStyle=FlatStyle.Flat,
                Cursor=Cursors.Hand,Bounds=new Rectangle(x,y,width,height),Anchor=anchor
            };
            button.FlatAppearance.BorderSize=0;
            button.FlatAppearance.MouseOverBackColor=Color.FromArgb(38,61,82);
            button.FlatAppearance.MouseDownBackColor=Selected;
            Controls.Add(button);
            return button;
        }

        RichTextBox Reader(Control parent,string name,Rectangle bounds)
        {
            var box=new RichTextBox {
                AccessibleName=name,Font=mono,ReadOnly=true,Multiline=true,WordWrap=true,
                DetectUrls=false,BorderStyle=BorderStyle.None,ScrollBars=RichTextBoxScrollBars.Vertical,
                BackColor=Surface,ForeColor=Ink,Bounds=bounds,Anchor=Stretch
            };
            parent.Controls.Add(box);
            return box;
        }

        static string Summary(CrashHistoryItem item)
        {
            switch(item.Report.origem) {
                case "interface": return "Falha na interface";
                case "processo": return "Falha no processo";
                default: return "Interrupção";
            }
        }

        void DrawReport(object sender,DrawItemEventArgs e)
        {
            if(e.Index<0 || e.Index>=list.Items.Count) return;
            var item=(CrashHistoryItem)list.Items[e.Index];
            bool selected=(e.State&DrawItemState.Selected)!=0;
            var r=e.Bounds;
            int pad=strong.Height*3/4;
            var g=e.Graphics;
            using(var fill=new SolidBrush(selected?Selected:Surface)) {
                g.FillRectangle(fill,r);
                fill.Color=Slate;
                g.FillRectangle(fill,r.X,r.Bottom-1,r.Width,1);
                if(selected) {
                    fill.Color=Mint;
                    g.FillRectangle(fill,r.X,r.Y,Math.Max(3,pad/4),r.Height);
                }
            }
            var line=Rectangle.Inflate(r,-pad,0);
            line.Y+=r.Height/2-strong.Height-2;
            line.Height=strong.Height;
            const TextFormatFlags flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|
                TextFormatFlags.NoPadding|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix;
            string state=item.Sent?"Enviado":"Pendente";
            int badge=TextRenderer.MeasureText(g,state,small,Size.Empty,flags).Width;
            TextRenderer.DrawText(g,state,small,line,item.Sent?Mint:Amber,flags|TextFormatFlags.Right);
            TextRenderer.DrawText(g,Summary(item),strong,new Rectangle(line.X,line.Y,line.Width-badge-6,line.Height),Ink,flags);
            line.Y+=line.Height+5;
            TextRenderer.DrawText(g,item.Time.ToString("dd/MM/yyyy HH:mm:ss")+"   •   v"+item.Report.versao,
                small,line,Dim,flags);
            if((e.State&DrawItemState.Focus)!=0) e.DrawFocusRectangle();
        }

        // O envio de relatórios e o monitoramento continuam enquanto o histórico está aberto.
        // Não alterar a seleção de quem está consultando uma ocorrência anterior.
        async void Reload()
        {
            if(loading || IsDisposed || Disposing) return;
            loading=true;
            refresh.Enabled=false;
            var selected=list.SelectedItem as CrashHistoryItem;
            UpdateFooter();
            try {
                var data=await Task.Run(()=>new {
                    Reports=crashes.Recent(ReportLimit+1),ReportError=crashes.HistoryError,
                    Events=journal.Recent(EventLimit+1),LogError=journal.Error
                });
                if(IsDisposed || Disposing || !Visible) return;
                reportError=data.ReportError;
                logError=data.LogError;
                list.BeginUpdate();
                try {
                    list.Items.Clear();
                    int index=0;
                    foreach(var item in data.Reports.Take(ReportLimit)) {
                        if(selected!=null && item.Report.id==selected.Report.id) index=list.Items.Count;
                        list.Items.Add(item);
                    }
                    if(list.Items.Count>0) list.SelectedIndex=index;
                } finally { list.EndUpdate(); }
                int pending=data.Reports.Take(ReportLimit).Count(r=>!r.Sent);
                reportSummary=data.Reports.Count>ReportLimit?"Últimas "+ReportLimit+" falhas":
                    list.Items.Count==1?"1 falha registrada":list.Items.Count+" falhas registradas";
                if(pending>0) reportSummary+=pending==1?"   •   1 envio pendente":"   •   "+pending+" envios pendentes";
                else if(list.Items.Count>0) reportSummary+="   •   Envio concluído";
                ShowDetails();
                events=data.Events;
                logSummary=events.Count>EventLimit?"Últimos "+EventLimit+" registros de PvP":
                    events.Count==1?"1 registro de PvP":events.Count+" registros de PvP";
                if(events.Count>EventLimit) events.RemoveAt(EventLimit);
                Tables.Events(timeline,events);
                if(events.Count>0 && timeline.CurrentCell==null) timeline.CurrentCell=timeline[0,0];
                if(page==2) ReadSession();
            } catch(Exception) {
                reportError=logError="Não foi possível atualizar o histórico. Tente novamente.";
            } finally {
                loading=false;
                if(!IsDisposed && !Disposing) {
                    refresh.Enabled=true;
                    UpdateFooter();
                }
            }
        }

        void ShowDetails()
        {
            var item=list.SelectedItem as CrashHistoryItem;
            details.Text=item==null?"":item.Details;
            if(item!=null) {
                details.SelectAll();
                details.SelectionColor=Ink;
                details.Select(0,details.Lines[0].Length);
                details.SelectionColor=Color.FromArgb(144,201,255);
                details.Select(0,0);
                details.ScrollToCaret();
            }
            UpdateFooter();
        }

        void SelectPage(int index)
        {
            page=index;
            for(int i=0;i<tabs.Length;i++) {
                tabs[i].BackColor=i==page?Selected:Bg;
                tabs[i].ForeColor=i==page?Mint:Dim;
                tabs[i].AccessibleDescription=i==page?"Aba selecionada":"Abrir "+tabs[i].Text;
            }
            timeline.Visible=page==1;
            session.Parent.Visible=page==2;
            if(page==2) ReadSession();
            UpdateFooter();
        }

        void ReadSession()
        {
            session.Text=activity()??"";
            session.Select(session.TextLength,0);
            session.ScrollToCaret();
        }

        string SelectedText()
        {
            if(page==0) {
                var item=list.SelectedItem as CrashHistoryItem;
                return item==null?"":item.Details;
            }
            if(page==2) return session.Text;
            if(timeline.CurrentCell==null || timeline.CurrentCell.RowIndex>=events.Count) return "";
            var action=events[timeline.CurrentCell.RowIndex];
            return action.Time.ToString("dd/MM/yyyy HH:mm:ss.fff")+"   •   "+action.Name+" (PID "+action.Pid+")"+
                Environment.NewLine+(action.Enable?"Ativação":"Desativação")+"   •   "+action.Origin+"   •   "+action.Outcome+
                (String.IsNullOrWhiteSpace(action.Timing)?"":Environment.NewLine+action.Timing);
        }

        void CopyText()
        {
            string text=SelectedText();
            if(String.IsNullOrWhiteSpace(text)) return;
            try {
                Clipboard.SetText(text);
                copy.Text="Copiado";
            } catch(ExternalException) {
                status.Text="Área de transferência ocupada. Tente novamente.";
                status.ForeColor=Amber;
            }
        }

        void UpdateFooter()
        {
            string error=page==0?reportError:page==1?logError:"";
            status.ForeColor=String.IsNullOrEmpty(error)?Dim:Amber;
            status.Text=loading?"Atualizando registros…":!String.IsNullOrEmpty(error)?error:
                page==0?reportSummary:page==1?logSummary:session.TextLength==0?
                "Nenhuma atividade nesta sessão.":"Mensagens recentes desta sessão";
            copy.Text=page==0?"Copiar relatório":page==1?"Copiar registro":"Copiar atividade";
            copy.Enabled=!loading && (page==0?list.SelectedIndex>=0:page==1?timeline.CurrentCell!=null:session.TextLength>0);
            copy.Visible=copy.Enabled;
            reports.Visible=page==0 && list.Items.Count>0;
            empty.Parent.Visible=page==0 && list.Items.Count==0;
            empty.Text=loading?"Lendo relatórios…":!String.IsNullOrEmpty(reportError)?reportError:
                "Nenhuma falha registrada";
            emptyHint.Text=loading || !String.IsNullOrEmpty(reportError)?"":
                "Se o Vigia fechar inesperadamente, o relatório aparecerá aqui ao reabrir.";
        }
    }
}
