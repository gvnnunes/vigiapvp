using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Concurrent;

namespace Vigia
{
    internal static class Program
    {
        internal const string RestoreSignal=@"Local\VigiaPvP-AesirTale-Abrir";
        const string Instance=@"Local\VigiaPvP-AesirTale";
        [STAThread] static void Main()
        {
            bool first;
            RestartInfo next;
            string executable=Application.ExecutablePath;
            AppUpdate updates;
            RestartInfo.WaitForPrevious(Instance);
            using(var mutex=new Mutex(false,Instance,out first)) {
                if(!first) {
                    EventWaitHandle signal;
                    if(EventWaitHandle.TryOpenExisting(RestoreSignal,out signal)) {
                        using(signal) signal.Set();
                    } else MessageBox.Show("Uma versão anterior do Vigia está aberta. Feche-a para usar a atualização.","Vigia PvP");
                    return;
                }
                try { Desktop.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
                catch(EntryPointNotFoundException) { Desktop.SetProcessDPIAware(); }
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
                string profile=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if(String.IsNullOrEmpty(profile)) {
                    MessageBox.Show("Não foi possível acessar os dados locais do Windows.","Vigia PvP");
                    return;
                }
                string folder=System.IO.Path.Combine(profile,"VigiaPvP");
                updates=new AppUpdate(executable,folder);
                var crashes=new CrashLog(folder);
                crashes.Start();
                try { next=Run(profile,folder,updates,crashes); }
                catch(Exception error) { crashes.Record(error); throw; }
                crashes.Finish();
            }
            // Reinício manual ou segunda tentativa se o lançamento antecipado falhou.
            if(next!=null && !updates.SuccessorStarted) {
                try {
                    using(var process=System.Diagnostics.Process.Start(next.StartInfo(executable))) { }
                } catch(Exception e) {
                    MessageBox.Show(updates.Rollback()?"O Vigia não reiniciou. A versão anterior foi restaurada. Abra o aplicativo novamente.":
                        "Não foi possível reiniciar o Vigia. Abra o aplicativo novamente.\n"+e.Message,
                        "Vigia PvP",MessageBoxButtons.OK,MessageBoxIcon.Error);
                    return;
                }
            }
        }

        static RestartInfo Run(string profile,string folder,AppUpdate updates,CrashLog crashes)
        {
            var previous=RestartInfo.Take();
            string error=null;
            while(true) {
                using(var license=new LicenseSession(folder)) {
                    using(var activation=new ActivationForm(LicenseSession.Endpoint.Host,license.SavedKey(),
                        license.Activate,error,()=>license.Unavailable)) {
                        if(previous!=null && updates.HasReceipt) UpdateFocus.OnOpen(activation);
                        if(activation.ShowDialog()!=DialogResult.OK || !license.Active) return null;
                    }
                    Task.Run(()=>crashes.SendPending(license));
                    using(var form=new MainForm(previous,profile,license,updates,opening:error==null)) {
                        Application.Run(form);
                        error=form.LicenseError;
                        if(error==null) return form.NextSession;
                    }
                }
                // Uma nova ativação não retoma comandos ou proteção da sessão bloqueada.
                previous=null;
            }
        }
    }

    internal sealed class MainForm:Form
    {
        enum Work { Diagnose, Identify, Protect, EnableAll, DisableAll }
        static readonly Color Bg=Color.FromArgb(13,21,32), Slate=Color.FromArgb(29,43,62);
        static readonly Color Ink=Color.FromArgb(234,241,250), Dim=Color.FromArgb(167,187,208);
        static readonly Color Mint=Color.FromArgb(95,226,195), Amber=Color.FromArgb(255,204,121);
        readonly ConcurrentQueue<string> events=new ConcurrentQueue<string>();
        readonly Icon watchingIcon=new Icon(typeof(MainForm),"ligado.ico");
        readonly Icon idleIcon=new Icon(typeof(MainForm),"desligado.ico");
        readonly Icon waitingIcon=new Icon(typeof(MainForm),"aguardando.ico");
        readonly TrayController tray;
        readonly EventWaitHandle restoreSignal=new EventWaitHandle(false,EventResetMode.AutoReset,Program.RestoreSignal);
        readonly VigiaMenu.HeaderButton excluded,historyButton;
        HistoryForm historyDialog;
        readonly VigiaMenu.UpdateButton checkUpdates=new VigiaMenu.UpdateButton();
        readonly VigiaMenu excludedMenu=new VigiaMenu(340);
        readonly ToolTip headerTips=new ToolTip {
            OwnerDraw=true,ShowAlways=true,InitialDelay=400,AutoPopDelay=12000
        };
        volatile PlayerRow pendingTarget;
        BotState botState;
        bool taskbarReady;
        readonly Label state,indicator,summary,foot;
        readonly ReactivationBar options;
        readonly DeathScopePicker deathScope;
        readonly LocalData data;
        readonly Preferences preferences;
        readonly Reactivation timer=new Reactivation();
        readonly Button toggle,diagnose,identify,enableAll,disableAll,historyTab,activityTab,file;
        readonly Panel banner;
        readonly RichTextBox activity=new RichTextBox();
        readonly DataGridView roster=Tables.Characters(),timeline=Tables.Timeline();
        readonly System.Windows.Forms.Timer pulse=new System.Windows.Forms.Timer();
        readonly Journal journal;
        readonly Board board;
        readonly LicenseSession license;
        readonly AppUpdate updates;
        readonly CancellationTokenSource updateLifetime=new CancellationTokenSource();
        ReleaseInfo available;
        Version offered;
        DateTime nextUpdate,clearUpdateStatus;
        bool checkingUpdate,manualCheck,showingUpdate,awaitingReadingChoice,justUpdated;
        Task licenseCheck;
        CancellationTokenSource cancel;
        Task worker,passive;
        DateTime nextRead,nextCountdown;
        bool showingCountdowns;
        volatile string message="";
        volatile bool running;
        bool closing,monitoring;
        int requested,boardVersion=-1,entriesVersion=-1,session;
        const int ReadCommand=2;
        const int UpdateMinutes=5;
        const AnchorStyles RightTop=AnchorStyles.Right|AnchorStyles.Top;
        const AnchorStyles Across=AnchorStyles.Left|AnchorStyles.Top|AnchorStyles.Right;

        internal RestartInfo NextSession { get; private set; }
        internal string LicenseError { get; private set; }
        internal MainForm(RestartInfo previous,string profile,LicenseSession license=null,AppUpdate updates=null,
            bool opening=true)
        {
            SuspendLayout();
            this.license=license;
            this.updates=updates;
            data=new LocalData(profile??Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                AppDomain.CurrentDomain.BaseDirectory,Tell);
            preferences=new Preferences(data.Folder);
            journal=new Journal(data.Folder);
            var cached=data.ReadRemoved();
            // Ao reiniciar, o processo antigo pode ter esquecido jogos já fechados.
            if(previous!=null && cached!=null)
                previous.Removed.AddRange(cached.Removed.Where(r=>r.Name.Length>0));
            board=new Board(journal,Tell,previous??cached,license==null?null:new Action<string>(license.Track));
            if(previous!=null) data.SaveRemoved(board.Removed());
            Text="Vigia PvP";
            Icon=idleIcon;
            StartPosition=FormStartPosition.CenterScreen;
            BackColor=Bg; ForeColor=Ink;
            Font=new Font("Segoe UI",10f);
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(910,790);
            MinimumSize=new Size(868,709);
            Bitmap logo;
            using(var appIcon=new Icon(typeof(MainForm),"vigia.ico"))
            using(var mark=new Icon(appIcon,64,64)) logo=mark.ToBitmap();
            Controls.Add(new PictureBox { Location=new Point(24,12),Size=new Size(40,40),
                Image=logo,SizeMode=PictureBoxSizeMode.Zoom,AccessibleName="Vigia PvP" });
            excluded=new VigiaMenu.HeaderButton(MenuAction.Removed,"Fora do Vigia",300,164);
            Controls.Add(excluded);
            excluded.Bind(excludedMenu);
            excluded.Click+=delegate { ShowRemoved(); };
            var trayButton=new VigiaMenu.HeaderButton(MenuAction.Tray,"Bandeja",472,122);
            Controls.Add(trayButton);
            historyButton=new VigiaMenu.HeaderButton(MenuAction.History,"Histórico",602,113);
            historyButton.Click+=delegate { ShowHistory(); };
            Controls.Add(historyButton);
            tray=new TrayController(this,trayButton,preferences,RestartApp);
            bool cleaned=false;
            Disposed+=delegate {
                if(cleaned) return;
                cleaned=true;
                updateLifetime.Cancel();
                updateLifetime.Dispose();
                pulse.Dispose(); restoreSignal.Dispose(); tray.Dispose(); excludedMenu.Dispose(); headerTips.Dispose();
                logo.Dispose(); idleIcon.Dispose(); watchingIcon.Dispose(); waitingIcon.Dispose();
            };
            LabelAt(this,"Vigia PvP",71,3,111,31,15.5f,Ink,true);
            var version=LabelAt(this,"v"+AppUpdate.Current.ToString(3),182,9,54,21,9f,Mint,true);
            version.TextAlign=ContentAlignment.MiddleCenter;
            version.BackColor=Color.FromArgb(22,57,58);
            version.AccessibleName="Versão instalada do Vigia "+AppUpdate.Current.ToString(3);
            Controls.Add(checkUpdates);
            checkUpdates.Click+=delegate { StartUpdateCheck(true); };
            diagnose=MakeButton("Diagnóstico sem cliques",685,550,201,32,Slate,Ink);
            diagnose.Visible=false;
            identify=new VigiaMenu.HeaderButton(MenuAction.Read,"Ler personagens",723,163);
            Controls.Add(identify);
            SetupHeaderTips();
            banner=new Panel { Location=new Point(24,64),Size=new Size(862,88),
                BackColor=Slate,Anchor=Across };
            Controls.Add(banner);
            indicator=LabelAt(banner,"",15,7,608,40,18,Mint,true);
            state=LabelAt(banner,"",17,46,615,29,10,Ink,false);
            indicator.Anchor=state.Anchor=Across;
            toggle=MakeButton("Ligar bot",645,19,197,50,Mint,Bg,banner);
            toggle.Font=new Font("Segoe UI",11,FontStyle.Bold);
            options=new ReactivationBar(preferences.Enabled,preferences.Minutes) {
                Location=new Point(24,160),Anchor=Across };
            Controls.Add(options);
            ConfigureTimer();
            options.Changed+=SaveOptions;
            options.EditingChanged+=delegate { timer.Editing=options.Editing; };
            if(preferences.Error.Length>0) Tell(preferences.Error);
            LabelAt(this,"Personagens",21,244,150,28,13,Ink,true);
            summary=LabelAt(this,"",156,247,394,24,9f,Dim,false);
            summary.TextAlign=ContentAlignment.MiddleRight;
            summary.Anchor=Across;
            deathScope=new DeathScopePicker(preferences.Individual) { Location=new Point(564,240) };
            deathScope.Changed+=SaveDeathScope;
            Controls.Add(deathScope);
            roster.SetBounds(24,282,862,198);
            roster.Anchor=Across;
            Controls.Add(roster);
            roster.CellContentClick+=RosterCommand;
            LabelAt(this,"COMANDOS MANUAIS",22,497,190,36,9,Dim,true);
            enableAll=MakeButton("Ativar PvP em todas",328,492,272,40,Color.FromArgb(88,40,56),Color.FromArgb(255,205,215));
            disableAll=MakeButton("Desativar PvP em todas",610,492,276,40,Color.FromArgb(30,63,99),Color.FromArgb(193,225,255));
            historyTab=MakeButton("Histórico de PvP",24,550,154,34,Slate,Mint);
            activityTab=MakeButton("Atividade do bot",178,550,153,34,Bg,Dim);
            historyTab.Anchor=activityTab.Anchor=AnchorStyles.Left|AnchorStyles.Top;
            file=MakeButton("Abrir arquivo de log",707,550,179,32,Slate,Ink);
            timeline.SetBounds(24,590,862,162);
            timeline.Anchor=Across|AnchorStyles.Bottom;
            Controls.Add(timeline);
            activity.Bounds=timeline.Bounds;
            activity.Font=new Font("Consolas",10f);
            activity.ForeColor=Ink; activity.BackColor=Color.FromArgb(20,31,46);
            activity.BorderStyle=BorderStyle.None;
            activity.ReadOnly=true; activity.DetectUrls=false;
            activity.Anchor=timeline.Anchor;
            activity.Visible=false;
            Controls.Add(activity);
            foot=LabelAt(this,"",22,757,864,26,9,Dim,false);
            foot.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Bottom;
            foot.Text="F8 interrompe o bot e os comandos. Ao ler os personagens, o Vigia alterna as janelas e usa o mouse.";
            toggle.Click+=delegate { if(worker==null) Launch(Work.Protect); else Stop(); };
            diagnose.Click+=delegate { Launch(Work.Diagnose); };
            identify.Click+=delegate { Request(Work.Identify); };
            enableAll.Click+=delegate { Request(Work.EnableAll); };
            disableAll.Click+=delegate { Request(Work.DisableAll); };
            historyTab.Click+=delegate { SelectPage(true); };
            activityTab.Click+=delegate { SelectPage(false); };
            file.Click+=delegate {
                try {
                    if(!System.IO.File.Exists(journal.FilePath)) {
                        MessageBox.Show(this,"O arquivo será criado no primeiro registro de PvP.","Vigia PvP");
                        return;
                    }
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        journal.FilePath) { UseShellExecute=true });
                } catch(Exception e) { MessageBox.Show(this,e.Message,"Histórico de PvP"); }
            };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) {
                if(showingUpdate && e.CloseReason==CloseReason.UserClosing) { e.Cancel=true; return; }
                if(historyDialog!=null && !historyDialog.IsDisposed) historyDialog.Close();
                options.Commit();
                if(worker!=null && !worker.IsCompleted && e.CloseReason==CloseReason.UserClosing) {
                    closing=true; e.Cancel=true; Stop();
                }
                if(!e.Cancel && NextSession!=null && updates!=null) updates.StartSuccessor(NextSession);
            };
            pulse.Interval=85;
            pulse.Tick+=delegate { TickUi(); };
            Shown+=delegate {
                // A janela principal precisa existir antes das novidades. O recibo
                // também identifica atualizações iniciadas pelas versões antigas.
                if(updates!=null && license!=null && license.Active)
                    justUpdated=updates.ShowInstalled(AppUpdate.Current,ShowNews);
                if(IsDisposed || closing) return;
                pulse.Start();
                UpdateBanner();
                if(license==null || !license.Active) return;
                awaitingReadingChoice=opening;
                var job=InitialWork(previous,opening,ConfirmReading);
                awaitingReadingChoice=false;
                if(IsDisposed || closing || !license.Active) return;
                if(!job.HasValue) {
                    message="Bot desligado. Use Ler personagens quando quiser.";
                    Tell(opening?"Leitura adiada. A proteção está desligada.":
                        "Licença revalidada. A proteção está desligada.");
                    return;
                }
                // O monitor consome a leitura na primeira rodada e reutiliza os resultados.
                if(job==Work.Protect) Interlocked.Exchange(ref requested,ReadCommand);
                Launch(job.Value);
            };
            ResumeLayout(false);
        }
        void ShowHistory()
        {
            if(historyDialog!=null || showingUpdate || awaitingReadingChoice || closing ||
                NextSession!=null || (license!=null && !license.Active)) return;
            using(var dialog=new HistoryForm(new CrashLog(data.Folder),journal,()=>activity.Text)) {
                historyDialog=dialog;
                try { dialog.ShowDialog(this); }
                finally { historyDialog=null; }
            }
        }
        void ShowNews(string previous,string current,string notes)
        {
            using(var dialog=new UpdateForm(previous,current,notes)) DisplayNews(dialog);
        }
        internal void DisplayNews(UpdateForm dialog)
        {
            showingUpdate=true;
            try {
                tray.Restore();
                dialog.ShowDialog(this);
            } finally {
                showingUpdate=false;
                if(!IsDisposed && !closing) tray.Restore();
            }
        }
        static Work? InitialWork(RestartInfo previous,bool opening,Func<bool,bool> confirm)
        {
            bool resume=previous!=null && previous.Monitor;
            if(!opening || !confirm(resume)) return null;
            return resume?Work.Protect:Work.Identify;
        }
        bool ConfirmReading(bool resume)
        {
            using(var prompt=new ReadingPrompt(resume)) {
                if(justUpdated) UpdateFocus.OnOpen(prompt);
                return prompt.ShowDialog(this)==DialogResult.OK;
            }
        }
        void SetupHeaderTips()
        {
            const string readHelp="Atualiza os nomes e o estado do PvP na lista.\n"+
                "O Vigia alterna as janelas e usa o mouse para abrir\n"+
                "os painéis do jogo sem ativar ou desativar o PvP.\n"+
                "Se o mapa cobrir o botão PvP, usa M para recolhê-lo.";
            const string historyHelp="Consulte as falhas do Vigia, os registros de PvP\n"+
                "e a atividade do bot nesta sessão.";
            string updateHelp="O Vigia verifica a cada "+UpdateMinutes+" minutos.\n"+
                "Clique para verificar agora.\n"+
                "Você escolhe quando instalar a atualização.";
            const TextFormatFlags flags=TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding;
            headerTips.Popup+=delegate(object sender,PopupEventArgs e) {
                var size=TextRenderer.MeasureText(headerTips.GetToolTip(e.AssociatedControl),Font,Size.Empty,flags);
                e.ToolTipSize=new Size(size.Width+28,size.Height+20);
            };
            headerTips.Draw+=delegate(object sender,DrawToolTipEventArgs e) {
                var box=e.Bounds;
                e.Graphics.Clear(Slate);
                using(var pen=new Pen(Mint,3)) e.Graphics.DrawLine(pen,1,0,1,box.Height);
                box.Inflate(-14,-10);
                TextRenderer.DrawText(e.Graphics,e.ToolTipText,Font,box,Ink,flags);
            };
            identify.AccessibleDescription=readHelp.Replace('\n',' ');
            historyButton.AccessibleDescription=historyHelp.Replace('\n',' ');
            checkUpdates.AccessibleDescription=updateHelp.Replace('\n',' ');
            headerTips.SetToolTip(identify,readHelp);
            headerTips.SetToolTip(historyButton,historyHelp);
            headerTips.SetToolTip(checkUpdates,updateHelp);
        }
        void UpdateStatus(string text=null,bool error=false)
        {
            checkUpdates.Text=text??VigiaMenu.UpdateButton.DefaultText;
            checkUpdates.ForeColor=error?Amber:Mint;
            checkUpdates.AccessibleName=text==null?checkUpdates.Text:text+". "+VigiaMenu.UpdateButton.DefaultText;
            clearUpdateStatus=text==null?DateTime.MinValue:DateTime.UtcNow.AddSeconds(6);
        }
        bool CanCheckUpdates()
        {
            return !IsDisposed && !Disposing && !closing && !showingUpdate && NextSession==null &&
                updates!=null && license!=null && license.Active;
        }
        async void StartUpdateCheck(bool manual)
        {
            if(!CanCheckUpdates()) return;
            using(var source=new GitHubReleases()) await CheckForUpdates(source,manual);
        }
        async Task CheckForUpdates(GitHubReleases source,bool manual)
        {
            // Um clique durante a consulta automática aproveita a requisição que já está em andamento.
            if(manual) {
                manualCheck=true;
                UpdateStatus("Verificando…");
                checkUpdates.Enabled=false;
            }
            if(checkingUpdate) return;
            checkingUpdate=true;
            try {
                var release=await source.CheckAsync(AppUpdate.Current,updateLifetime.Token);
                if(!CanCheckUpdates()) return;
                available=release!=null && (manualCheck || release.Version!=offered)?release:null;
                if(manualCheck) {
                    UpdateStatus(release==null?"Já está atualizado":"Nova versão disponível");
                    Tell(release==null?"O Vigia já está atualizado.":"Vigia "+release.Version+" disponível.");
                }
            } catch(OperationCanceledException) { }
              catch(Exception) {
                if(!CanCheckUpdates()) return;
                if(manualCheck) UpdateStatus("Falha. Tentar de novo",true);
                Tell("Não foi possível conferir atualizações. O Vigia tentará novamente mais tarde.");
            } finally {
                nextUpdate=DateTime.UtcNow.AddMinutes(UpdateMinutes);
                checkingUpdate=manualCheck=false;
                if(!IsDisposed && !Disposing) checkUpdates.Enabled=true;
            }
        }
        void OfferUpdate()
        {
            if(!CanCheckUpdates() || checkingUpdate) return;
            if(clearUpdateStatus!=DateTime.MinValue && DateTime.UtcNow>=clearUpdateStatus) UpdateStatus();
            if(DateTime.UtcNow>=nextUpdate) {
                StartUpdateCheck(false);
                return;
            }
            if(available==null || awaitingReadingChoice || historyDialog!=null ||
                !Visible || WindowState==FormWindowState.Minimized || ActiveForm!=this ||
                (worker!=null && (!monitoring || !running || Volatile.Read(ref requested)!=0))) return;
            var release=available;
            available=null;
            offered=release.Version;
            UpdateStatus();
            bool installed;
            showingUpdate=true;
            try {
                using(var source=new GitHubReleases())
                using(var dialog=new UpdateForm(AppUpdate.Current.ToString(3),release.Version.ToString(3),release.Notes,
                    (progress,token)=>updates.InstallAsync(source,release,progress,token,
                        ()=>!closing && !IsDisposed && license.Active)))
                    installed=dialog.ShowDialog(this)==DialogResult.OK;
            } finally { showingUpdate=false; }
            if(installed) RestartApp();
        }
        void RestartApp()
        {
            if(closing || showingUpdate || NextSession!=null || IsDisposed) return;
            options.Commit();
            bool resume=monitoring && worker!=null && !worker.IsCompleted && !cancel.IsCancellationRequested;
            NextSession=new RestartInfo(resume,board.Removed());
            historyButton.Enabled=false;
            roster.Enabled=false;
            Close();
        }
        void RosterCommand(object sender,DataGridViewCellEventArgs e)
        {
            if(e.RowIndex<0 || e.ColumnIndex<5 || e.RowIndex>=roster.RowCount) return;
            var row=roster.Rows[e.RowIndex];
            var selected=board.Players().FirstOrDefault(p=>p.Key==(string)row.Tag);
            if(selected==null || (selected.Name.Length>0 && selected.Name!=(string)row.Cells[0].Value)) return;
            if(e.ColumnIndex==5) {
                if(!disableAll.Enabled) { Tell("Aguarde a conclusão do comando em andamento."); return; }
                if(Tables.PlayerAction(selected)!=(string)row.Cells[5].Value) return;
                if(selected.Name.Length==0 || selected.Mode==Ring.Unknown) Request(Work.Identify);
                else Request(selected.Mode==Ring.Blue?Work.EnableAll:Work.DisableAll,selected);
            } else if(e.ColumnIndex==6 && board.Exclude(selected)) {
                timer.ResetFor(selected.Key);
                data.SaveRemoved(board.Removed());
                Tell(selected.Name.Length==0?"Janela "+selected.Pid+" retirada até fechar o jogo. Para salvar pelo nome, leia o personagem primeiro.":
                    selected.Name+" foi retirado por nome. Use Fora do Vigia para reincluir.");
            }
        }
        void ShowRemoved()
        {
            while(excludedMenu.Items.Count>0) {
                var old=excludedMenu.Items[0];
                excludedMenu.Items.RemoveAt(0);
                old.Dispose();
            }
            var removed=board.Removed();
            if(removed.Count==0)
                excludedMenu.Add(MenuAction.Empty,"Nenhum personagem retirado","Use Retirar na lista de personagens",null);
            foreach(var row in removed) {
                var item=row;
                bool named=item.Name.Length>0;
                string name=named?item.Name:"Janela "+item.Pid;
                string detail=named?"Salvo por nome"+(item.Pid>0?" • PID "+item.Pid:""):"Até fechar o jogo";
                excludedMenu.Add(MenuAction.Removed,name,detail,delegate {
                    if(!board.Restore(item)) return;
                    if(!timer.Individual) timer.Reset();
                    data.SaveRemoved(board.Removed());
                    nextRead=DateTime.MinValue;
                    Tell("De volta ao Vigia • "+name+".");
                    if(worker==null && item.Pid>0) Request(Work.Identify);
                });
            }
            excludedMenu.OpenBelow(excluded);
        }
        void ConfigureTimer()
        {
            timer.Configure(preferences.Enabled,preferences.Minutes,preferences.Individual);
            options.SetIndividual(preferences.Individual);
            boardVersion=-1;
        }
        void SaveDeathScope(object sender,EventArgs e)
        {
            if(!preferences.SaveIndividual(deathScope.Individual)) {
                deathScope.Restore(preferences.Individual);
                Tell("Não foi possível salvar a opção de morte PvP. A escolha anterior foi mantida.");
                return;
            }
            ConfigureTimer();
            Tell((preferences.Individual?"Morte PvP • desativar somente quem morreu.":
                "Morte PvP • desativar todos os personagens incluídos.")+
                (monitoring && timer.Enabled?" Contagem reiniciada.":""));
            UpdateBanner();
        }
        void SaveOptions(object sender,EventArgs e)
        {
            timer.Reset();
            bool saved=preferences.Save(options.Automatic,options.Minutes);
            ConfigureTimer();
            if(!saved) {
                options.Restore(false,preferences.Minutes);
                Tell(preferences.Error);
                return;
            }
            Tell(preferences.Enabled?"Reativação automática em "+preferences.Minutes+
                (preferences.Individual?" min por personagem com PvP inativo.":
                " min após confirmar todas as contas inativas."):"Reativação automática desligada.");
        }
        void SelectPage(bool history)
        {
            timeline.Visible=file.Visible=history;
            diagnose.Visible=!history;
            activity.Visible=!history;
            historyTab.BackColor=history?Slate:Bg;
            activityTab.BackColor=history?Bg:Slate;
            historyTab.ForeColor=history?Mint:Dim;
            activityTab.ForeColor=history?Dim:Mint;
            if(!history) { activity.SelectionStart=activity.TextLength; activity.ScrollToCaret(); }
        }
        Label LabelAt(Control host,string text,int x,int y,int w,int h,float size,Color color,bool bold)
        {
            var l=new Label { Text=text,AutoEllipsis=true,ForeColor=color,UseMnemonic=false,
                TextAlign=ContentAlignment.MiddleLeft,BackColor=Color.Transparent,
                Font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular)};
            l.SetBounds(x,y,w,h);
            host.Controls.Add(l); return l;
        }
        Button MakeButton(string text,int x,int y,int width,int height,Color back,Color fore,Control host=null)
        {
            var btn=new Button {Text=text,FlatStyle=FlatStyle.Flat,BackColor=back,ForeColor=fore,
                Font=new Font("Segoe UI",9.5f,FontStyle.Bold),Cursor=Cursors.Hand,Anchor=RightTop};
            btn.FlatAppearance.BorderSize=0;
            btn.SetBounds(x,y,width,height);
            (host??this).Controls.Add(btn); return btn;
        }
        void Tell(string s) { events.Enqueue(DateTime.Now.ToString("HH:mm:ss")+"  "+s); }
        void Stop()
        {
            if(cancel==null || cancel.IsCancellationRequested) return;
            cancel.Cancel(); timer.Reset(); message="Interrompendo…";
        }
        void Request(Work job,PlayerRow target=null)
        {
            if(license==null || !license.Active) return;
            if(worker==null) { Launch(job,target); return; }
            if(!monitoring || cancel.IsCancellationRequested || worker.IsCompleted || Volatile.Read(ref requested)!=0) return;
            pendingTarget=target;
            int command=job==Work.Identify?ReadCommand:job==Work.EnableAll?1:-1;
            if(Interlocked.CompareExchange(ref requested,command,0)!=0) return;
            Tell(target!=null?(command==1?"Ativação":"Desativação")+" individual solicitada • "+target.Name:
                command==ReadCommand?"Nova leitura solicitada.":command==1?"Ativação manual solicitada.":"Desativação manual solicitada.");
        }
        bool? ManualRequest()
        {
            int value=Volatile.Read(ref requested);
            return value==1 || value==-1 ? (bool?)(value==1) : null;
        }
        void Launch(Work job,PlayerRow target=null)
        {
            if(worker!=null || license==null || !license.Active) return;
            if(job==Work.Protect || job==Work.EnableAll || job==Work.DisableAll) CheckLicense(true);
            Interlocked.Increment(ref session);
            monitoring=job==Work.Protect;
            timer.Reset();
            message=monitoring?"Preparando o monitoramento…":
                target!=null?(job==Work.EnableAll?"Ativando":"Desativando")+" PvP de "+target.Name+"…":
                job==Work.EnableAll?"Ativando PvP em todas as janelas…":
                job==Work.DisableAll?"Desativando PvP em todas as janelas…":
                job==Work.Identify?"Identificando os personagens…":"Verificando as janelas sem cliques…";
            cancel=new CancellationTokenSource();
            var token=cancel.Token;
            IntPtr vigia=Handle;
            worker=Task.Factory.StartNew(delegate {
                try {
                    token.ThrowIfCancellationRequested();
                    if(!license.Active) return;
                    var ocr=new ScreenText();
                    Tell(ocr.Status);
                    if(!ocr.Ready) { message=ocr.Status; return; }
                    var guard=new Guard(new Desktop(token,w=>license.Active && board.Included(w)),ocr,Tell,s=>message=s,token,board,
                        minimized:()=>Desktop.MinimizedState(vigia));
                    if(job==Work.Protect) {
                        Tell("Bot ligado. Conferindo as janelas do jogo.");
                        running=true;
                        guard.Run(ManualRequest,delegate { Interlocked.Exchange(ref requested,0); },
                            delegate { return Interlocked.CompareExchange(ref requested,0,ReadCommand)==ReadCommand; },timer,()=>pendingTarget);
                    } else if(job==Work.EnableAll || job==Work.DisableAll) {
                        guard.Manual(job==Work.EnableAll,target);
                        message="Comando concluído. Confira o resultado por personagem.";
                    } else if(job==Work.Identify) {
                        guard.Identify();
                        message="Leitura concluída. A proteção automática está desligada.";
                    } else {
                        guard.Diagnose(true);
                        message="Ligue o bot para monitorar mortes ou use Ler personagens.";
                    }
                } catch(OperationCanceledException) { message="Operação interrompida. A proteção está desligada."; Tell(message); }
                  catch(Exception e) { message="Operação interrompida. Consulte a atividade do bot."; Tell("Interrompido • "+e.Message); }
                finally { running=false; timer.Reset(); }
            },CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            UpdateBanner();
        }

        // Quando o bot está desligado, apenas atualizar a lista pelo HUD, sem foco e sem cliques.
        void RefreshIdle()
        {
            if(worker!=null || !Visible || WindowState==FormWindowState.Minimized || DateTime.Now<nextRead ||
                (passive!=null && !passive.IsCompleted)) return;
            nextRead=DateTime.Now.AddSeconds(5);
            int capturedSession=Volatile.Read(ref session);
            passive=Task.Run(delegate {
                try {
                    var desktop=new Desktop(CancellationToken.None);
                    var windows=desktop.Clients();
                    if(capturedSession!=Volatile.Read(ref session)) return;
                    var clients=board.Sync(windows);
                    foreach(Client client in clients) {
                        if(capturedSession!=Volatile.Read(ref session)) return;
                        using(Bitmap frame=desktop.Grab(client,true)) {
                            var hud=Vision.FindHud(frame);
                            if(hud.IsEmpty && Vision.IsMapExpanded(frame)) continue;
                            var mode=Reading.ColorOf(frame,hud);
                            if(capturedSession!=Volatile.Read(ref session)) return;
                            board.Observe(client,null,mode,null,true);
                        }
                    }
                } catch(Exception e) { Tell("Falha na leitura em segundo plano. "+e.Message); }
            });
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(m.Msg!=0 && m.Msg==TaskbarStatus.ButtonCreated) {
                // O Explorer também envia esta mensagem ao recriar a barra de tarefas.
                taskbarReady=true;
                TaskbarStatus.Show(Handle,botState);
            }
        }
        protected override void OnHandleDestroyed(EventArgs e)
        {
            taskbarReady=false;
            base.OnHandleDestroyed(e);
        }
        void UpdateBanner()
        {
            bool busy=worker!=null, stopping=busy && cancel.IsCancellationRequested;
            bool watching=monitoring && running && !stopping;
            bool accepting=!busy || (watching && Volatile.Read(ref requested)==0);
            bool starting=busy && monitoring && !running && !stopping;
            bool countdown=watching && timer.CountingDown;
            var mode=!watching?BotState.Off:countdown?BotState.Countdown:BotState.Watching;
            string title=stopping?"PARANDO…":countdown && timer.Individual?"BOT LIGADO  •  REATIVAÇÃO INDIVIDUAL":
                countdown?"BOT LIGADO  •  PvP EM ESPERA":
                watching?"BOT LIGADO":starting?"INICIANDO…":"BOT DESLIGADO";
            if(indicator.Text!=title) {
                indicator.Text=title;
                indicator.ForeColor=countdown?Color.FromArgb(226,203,255):watching?Mint:Color.FromArgb(255,233,168);
                banner.BackColor=countdown?Color.FromArgb(56,36,83):watching?Color.FromArgb(18,62,57):Color.FromArgb(52,35,16);
                Text="Vigia PvP   •   "+title;
            }
            if(botState!=mode) {
                botState=mode;
                Icon=countdown?waitingIcon:watching?watchingIcon:idleIcon;
                if(taskbarReady && Visible) TaskbarStatus.Show(Handle,botState);
            }
            tray.Update(Icon,countdown?"Vigia PvP • Bot ligado • "+timer.Status:"Vigia PvP • "+title);
            state.Text=stopping?"Aguardando interrupção segura…":message;
            bool error=preferences.Error.Length>0;
            options.ShowStatus(error?"Erro nas preferências • veja Atividade":
                !timer.Enabled?(timer.Individual?"Cada personagem tem seu próprio prazo.":"O prazo começa com todas as contas sem PvP."):
                !watching?"Ligue o bot para iniciar a contagem.":timer.Status,error);
            toggle.Text=!busy?"Ligar bot":monitoring?"Parar bot   ·   F8":"Interromper   ·   F8";
            toggle.ForeColor=busy?Ink:Bg;
            toggle.BackColor=busy?Color.FromArgb(111,46,62):Mint;
            toggle.Enabled=!stopping;
            diagnose.Enabled=!busy;
            identify.Enabled=enableAll.Enabled=disableAll.Enabled=accepting;
        }

        // A consulta periódica e a de início usam a mesma fila. A rede nunca bloqueia o jogo.
        void CheckLicense(bool force=false)
        {
            if(licenseCheck!=null && !licenseCheck.IsCompleted) return;
            if(license.NeedsCheck || (force && !license.Unavailable))
                licenseCheck=Task.Run(()=>license.Refresh(force));
        }

        void TickUi()
        {
            if(license!=null && !closing) {
                if(!license.Active) {
                    if(showingUpdate) { Stop(); return; }
                    LicenseError=license.Problem;
                    NextSession=null;
                    Close();
                    return;
                }
                CheckLicense();
            }
            // As consultas continuam enquanto a pergunta está aberta, sem inspecionar o jogo.
            if(awaitingReadingChoice) { OfferUpdate(); return; }
            if(restoreSignal.WaitOne(0)) tray.Restore();
            if(worker!=null && Desktop.GetAsyncKeyState(0x77)<0) Stop();
            string s;
            while(events.TryDequeue(out s)) {
                if(activity.TextLength>32000) activity.Text=activity.Text.Substring(12000);
                activity.AppendText(s+Environment.NewLine);
                activity.SelectionStart=activity.TextLength;
                if(activity.Visible) activity.ScrollToCaret();
            }
            if(worker!=null && worker.IsCompleted) {
                worker=null; cancel.Dispose(); cancel=null;
                monitoring=false; Interlocked.Exchange(ref requested,0);
                nextRead=DateTime.Now.AddSeconds(5);
                if(closing) { Close(); return; }
            }
            UpdateBanner();
            bool perPlayer=monitoring && running && timer.Enabled && timer.Individual;
            if(board.Version!=boardVersion || perPlayer!=showingCountdowns ||
                (perPlayer && DateTime.UtcNow>=nextCountdown)) {
                boardVersion=board.Version;
                showingCountdowns=perPlayer;
                nextCountdown=DateTime.UtcNow.AddMilliseconds(250);
                var list=board.Players();
                Tables.Rows(roster,list,perPlayer?timer:null);
                int outside=board.Removed().Count;
                excluded.Count=outside;
                int named=list.FindAll(p=>p.Name.Length>0).Count;
                int red=list.FindAll(p=>p.Mode==Ring.Red).Count;
                int blue=list.FindAll(p=>p.Mode==Ring.Blue).Count;
                int unknown=list.Count-red-blue;
                summary.Text=named+"/"+list.Count+(list.Count==1?" identificado":" identificados")+
                    "   •   "+red+(red==1?" ativo":" ativos")+"   •   "+blue+(blue==1?" inativo":" inativos")+
                    "   •   "+unknown+(unknown==1?" incerto":" incertos");
            }
            if(board.HistoryVersion!=entriesVersion) {
                entriesVersion=board.HistoryVersion;
                Tables.Events(timeline,board.Events());
                if(!String.IsNullOrEmpty(journal.Error)) {
                    foot.ForeColor=Amber;
                    foot.Text=journal.Error;
                }
            }
            RefreshIdle();
            OfferUpdate();
        }
    }
}
