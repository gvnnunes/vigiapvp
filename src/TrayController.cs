using System;
using System.Drawing;
using System.Windows.Forms;

namespace Vigia
{
    internal sealed class TrayController : IDisposable
    {
        readonly Form form;
        readonly Preferences preferences;
        readonly NotifyIcon tray=new NotifyIcon();
        readonly VigiaMenu options=new VigiaMenu(),commands=new VigiaMenu(224);
        FormWindowState previous=FormWindowState.Normal;
        bool restoring;

        public TrayController(Form owner,Button button,Preferences settings,Action restart=null)
        {
            form=owner;
            preferences=settings;
            tray.Icon=owner.Icon;
            tray.Text="Vigia PvP";
            tray.ContextMenuStrip=commands;
            tray.MouseClick+=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left) Restore();
            };
            commands.Add(MenuAction.Restore,"Abrir Vigia","",delegate { Restore(); });
            if(restart!=null) commands.Add(MenuAction.Restart,"Reiniciar Vigia","",delegate { restart(); });
            commands.Add(MenuAction.Exit,"Sair do Vigia","",delegate { form.Close(); });
            options.Add(MenuAction.Hide,"Ocultar agora","Manter o Vigia em execução",delegate { Hide(); });
            var choice=options.Add(MenuAction.AutoHide,"Ocultar ao minimizar","Usar a bandeja automaticamente",null);
            choice.Checked=settings.MinimizeToTray;
            choice.CheckOnClick=true;
            choice.Click+=delegate {
                if(settings.SaveTray(choice.Checked)) return;
                choice.Checked=settings.MinimizeToTray;
                MessageBox.Show(owner,"Não foi possível salvar a opção da bandeja.","Vigia PvP");
            };
            options.Items.Add(choice);
            var header=button as VigiaMenu.HeaderButton;
            if(header!=null) header.Bind(options);
            button.Click+=delegate { options.OpenBelow(button); };
            owner.Resize+=OnResize;
        }
        void OnResize(object sender,EventArgs e)
        {
            if(restoring || !form.Visible) return;
            if(form.WindowState!=FormWindowState.Minimized) previous=form.WindowState;
            else if(preferences.MinimizeToTray) Hide();
        }
        void Hide()
        {
            if(!form.Visible) return;
            if(form.WindowState!=FormWindowState.Minimized) previous=form.WindowState;
            tray.Visible=true;
            form.Hide();
        }
        public void Update(Icon icon,string description)
        {
            if(description.Length>63) description=description.Substring(0,62)+"…";
            if(tray.Icon!=icon) tray.Icon=icon;
            if(tray.Text!=description) tray.Text=description;
        }
        public void Restore()
        {
            if(form.IsDisposed || restoring) return;
            restoring=true;
            try {
                // O Windows pode conservar o estado minimizado do handle quando
                // a janela está oculta. Exibi-la antes de restaurar o tamanho.
                bool hidden=!form.Visible;
                if(hidden) form.Show();
                if(hidden || form.WindowState==FormWindowState.Minimized) form.WindowState=previous;
                form.BringToFront();
                form.Activate();
                tray.Visible=false;
            } finally { restoring=false; }
        }
        public void Dispose()
        {
            form.Resize-=OnResize;
            tray.Visible=false;
            tray.Dispose();
            options.Dispose();
            commands.Dispose();
        }
    }
}
