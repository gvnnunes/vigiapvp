using System;
using System.Text;
using System.IO;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vigia
{
    internal sealed class Client
    {
        public int Pid;
        public IntPtr Hwnd;
        public string Root;
        public long Started;
        public string Key { get { return Pid + "/" + Hwnd; } }
        public string Label { get { return "Jogo " + Pid; } }
    }

    // Somente janelas de jogo enumeradas. Nenhum endereço do processo é lido.
    internal interface IDesktop
    {
        List<Client> Clients();
        bool Focus(Client w);
        Bitmap Grab(Client w, bool background);
        bool Click(Client w, Bitmap source, Rectangle rect,Action sent=null);
        bool MinimizeMap(Client w, Func<Bitmap,bool> stillExpanded);
        void Wait(int milliseconds);
        void Begin();
        void End();
    }

    internal sealed class Desktop : IDesktop
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct Mouse {
            public int X,Y; public uint Data,Flags,Time; public IntPtr Extra;
        }
        [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public Mouse Mouse; }
        // INPUT reserva o tamanho da união inteira, inclusive em eventos de teclado.
        [StructLayout(LayoutKind.Explicit)] struct KeyPayload {
            [FieldOffset(0)] public Mouse Mouse;
            [FieldOffset(2)] public ushort Scan;
            [FieldOffset(4)] public uint Flags;
        }
        [StructLayout(LayoutKind.Sequential)] struct KeyInput { public uint Type; public KeyPayload Key; }
        delegate bool Callback(IntPtr h, IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumWindows(Callback callback, IntPtr value);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder dst, int max);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect rect);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
        [DllImport("user32.dll",EntryPoint="SendInput")] static extern uint SendKeyInputs(uint count, KeyInput[] inputs, int size);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        readonly CancellationToken token;
        readonly Func<Client,bool> included;
        readonly List<Client> minimized = new List<Client>();
        IntPtr previous, last;
        Point oldCursor, lastCursor;
        bool moved;

        public Desktop(CancellationToken t,Func<Client,bool> isIncluded=null) { token=t; included=isIncluded; }
        // Consultar o HWND capturado na thread da interface sem restaurar ou
        // ativar o Vigia. Ocultar na bandeja também pode ocorrer sem minimizar.
        internal static string MinimizedState(IntPtr vigia)
        {
            if(!IsWindow(vigia)) return "indisponível";
            return (IsIconic(vigia)?"sim":"não")+(IsWindowVisible(vigia)?"":" (bandeja)");
        }
        public List<Client> Clients()
        {
            var found = new List<Client>();
            var targets = new Dictionary<int,Client>();
            foreach (var p in Process.GetProcessesByName("Game_x64"))
            using (p)
            {
                try {
                    string path = p.MainModule.FileName;
                    if (String.Equals(Path.GetFileName(path),"Game_x64.exe",StringComparison.OrdinalIgnoreCase)) {
                        var client=new Client { Pid=p.Id, Root=Path.GetDirectoryName(path) };
                        targets[p.Id]=client;
                        // Sem horário de início ainda podemos ler o painel normalmente.
                        client.Started=p.StartTime.ToUniversalTime().Ticks;
                    }
                } catch (System.ComponentModel.Win32Exception) { }
                  catch (InvalidOperationException) { }
            }
            EnumWindows(delegate(IntPtr h, IntPtr _) {
                int pid;
                GetWindowThreadProcessId(h,out pid);
                Client client;
                if (!targets.TryGetValue(pid,out client) || !IsWindowVisible(h)) return true;
                var title = new StringBuilder(256);
                GetWindowText(h,title,256);
                string name = title.ToString().Replace("Æ","Ae");
                if (!name.StartsWith("Aesir",StringComparison.OrdinalIgnoreCase)) return true;
                Rect r;
                if (!IsIconic(h) && (!GetClientRect(h,out r) || r.Right<550 || r.Bottom<400)) return true;
                client.Hwnd=h;
                found.Add(client);
                targets.Remove(pid);
                return true;
            },IntPtr.Zero);
            return found;
        }

        static bool Valid(Client w)
        {
            int pid;
            return IsWindow(w.Hwnd) && GetWindowThreadProcessId(w.Hwnd,out pid)!=0 &&
                pid==w.Pid && IsWindowVisible(w.Hwnd) && !IsHungAppWindow(w.Hwnd);
        }
        public void Wait(int ms)
        {
            if (token.WaitHandle.WaitOne(ms)) token.ThrowIfCancellationRequested();
        }
        public void Begin()
        {
            previous = GetForegroundWindow();
            GetCursorPos(out oldCursor);
            moved=false; last=IntPtr.Zero; minimized.Clear();
        }
        public void End()
        {
            bool ownFocus=last!=IntPtr.Zero && GetForegroundWindow()==last;
            Point p;
            if (ownFocus && moved && GetCursorPos(out p) && p==lastCursor)
                SetCursorPos(oldCursor.X,oldCursor.Y);
            foreach (Client w in minimized) if (Valid(w) && !IsIconic(w.Hwnd) &&
                (ownFocus || w.Hwnd!=GetForegroundWindow())) ShowWindowAsync(w.Hwnd,7);
            if (ownFocus && IsWindow(previous) && !IsIconic(previous)) SetForegroundWindow(previous);
        }
        bool Selectable(Client w)
        {
            return Valid(w) && (included==null || included(w));
        }
        internal static bool AcquireFocus(Func<bool> available,Func<bool> focused,
            Action requestForeground,Action requestAutomation,Action<int> wait)
        {
            // Sequência da 1.0.9. A janela pode levar alguns quadros para
            // assumir o primeiro plano após cada pedido de foco.
            if(!available()) return false;
            requestForeground();
            for(int i=0;i<8 && !focused();i++) wait(45);
            if(!focused()) {
                if(!available()) return false;
                try { requestAutomation(); }
                catch(System.Windows.Automation.ElementNotAvailableException) { return false; }
                catch(InvalidOperationException) { }
                catch(COMException) { }
                for(int i=0;i<6 && !focused();i++) wait(50);
            }
            wait(160);
            return available() && focused();
        }
        public bool Focus(Client w)
        {
            token.ThrowIfCancellationRequested();
            if (!Selectable(w)) return false;
            if (IsIconic(w.Hwnd)) {
                if(!minimized.Exists(item=>item.Key==w.Key)) minimized.Add(w);
                ShowWindowAsync(w.Hwnd,9);
                for(int i=0;i<16 && IsIconic(w.Hwnd);i++) Wait(60);
                Wait(260);
            }
            if (GetForegroundWindow()!=w.Hwnd) {
                if(!AcquireFocus(()=>Selectable(w) && !IsIconic(w.Hwnd),
                    ()=>GetForegroundWindow()==w.Hwnd,
                    ()=>SetForegroundWindow(w.Hwnd),
                    delegate {
                        token.ThrowIfCancellationRequested();
                        var element=System.Windows.Automation.AutomationElement.FromHandle(w.Hwnd);
                        if(element!=null && element.Current.ProcessId==w.Pid && Selectable(w) && !IsIconic(w.Hwnd)) {
                            token.ThrowIfCancellationRequested();
                            element.SetFocus();
                        }
                    },Wait)) return false;
            }
            if (!Selectable(w) || GetForegroundWindow()!=w.Hwnd || IsIconic(w.Hwnd)) return false;
            last=w.Hwnd;
            return true;
        }
        static bool Geometry(Client w, out Rectangle area)
        {
            area=Rectangle.Empty;
            Rect r;
            Point p=Point.Empty;
            if (!Valid(w) || IsIconic(w.Hwnd) || !GetClientRect(w.Hwnd,out r) ||
                r.Right<550 || r.Bottom<400 || r.Right>8192 || r.Bottom>8192 ||
                !ClientToScreen(w.Hwnd,ref p)) return false;
            area = new Rectangle(p.X,p.Y,r.Right,r.Bottom);
            return true;
        }
        public Bitmap Grab(Client w, bool background)
        {
            token.ThrowIfCancellationRequested();
            Rectangle r;
            if (!Geometry(w,out r)) return null;
            bool front=GetForegroundWindow()==w.Hwnd;
            if (!front && !background) return null;
            if (front) return Capture(w,r,true);
            return BackgroundCapture.TryGrab(w.Hwnd,delegate {
                Rectangle current;
                if(!Geometry(w,out current) || current!=r) return null;
                return Capture(w,r,false);
            },token);
        }
        static Bitmap Capture(Client w,Rectangle r,bool front)
        {
            var b=new Bitmap(r.Width,r.Height,PixelFormat.Format32bppRgb);
            bool ok=false;
            try {
                using (var g=Graphics.FromImage(b)) {
                    if(front) {
                        g.CopyFromScreen(r.Location,Point.Empty,r.Size);
                        ok=GetForegroundWindow()==w.Hwnd;
                    } else {
                        IntPtr hdc=g.GetHdc();
                        try { ok=PrintWindow(w.Hwnd,hdc,3); }
                        finally { g.ReleaseHdc(hdc); }
                    }
                }
                Rectangle after;
                if(!ok || (!front && (!Geometry(w,out after) || after!=r))) return null;
                var result=b;
                b=null;
                return result;
            } catch (System.ComponentModel.Win32Exception) { return null; }
              finally { if(b!=null) b.Dispose(); }
        }
        static bool ButtonsFree()
        {
            foreach (int k in new int[]{1,2,4,16,17,18,0x77})
                if (GetAsyncKeyState(k)<0) return false;
            return true;
        }

        bool MapKeyReady(Client w,out Rectangle area)
        {
            token.ThrowIfCancellationRequested();
            if(!Geometry(w,out area) || (included!=null && !included(w)) || !ButtonsFree()) return false;
            // Botões laterais, Win esquerdo/direito e a própria tecla M.
            foreach(int key in new int[]{5,6,0x5B,0x5C,0x4D})
                if(GetAsyncKeyState(key)<0) return false;
            return GetForegroundWindow()==w.Hwnd;
        }

        public bool MinimizeMap(Client w,Func<Bitmap,bool> stillExpanded)
        {
            Rectangle before,after;
            if(stillExpanded==null || !MapKeyReady(w,out before)) return false;
            using(var fresh=Grab(w,false)) {
                if(fresh==null || fresh.Size!=before.Size || !stillExpanded(fresh)) return false;
            }

            const uint keyboard=1,scanCode=0x0008,keyUp=0x0002;
            const ushort scanM=0x32;
            var down=new KeyInput {Type=keyboard,Key=new KeyPayload {Scan=scanM,Flags=scanCode}};
            var up=down;
            up.Key.Flags|=keyUp;
            int size=Marshal.SizeOf(typeof(KeyInput));
            if(!MapKeyReady(w,out after) || after!=before) return false;
            token.ThrowIfCancellationRequested();
            // Manter a tecla por alguns quadros para clientes que consultam o
            // teclado a cada quadro. Soltar mesmo com F8 ou mudança de foco.
            if(SendKeyInputs(1,new[]{down},size)!=1) return false;
            try { Wait(65); }
            finally {
                if(SendKeyInputs(1,new[]{up},size)!=1)
                    SendKeyInputs(1,new[]{up},size);
            }
            return true;
        }

        // Revalida foco, tamanho, posição, janela sob o cursor e conteúdo antes de clicar.
        public bool Click(Client w, Bitmap source, Rectangle rect,Action sent=null)
        {
            token.ThrowIfCancellationRequested();
            if(included!=null && !included(w)) return false;
            Rectangle bounds;
            if (rect.IsEmpty || GetForegroundWindow()!=w.Hwnd || !Geometry(w,out bounds)
                || bounds.Size!=source.Size || !ButtonsFree()) return false;
            Point local=Reading.Center(rect);
            if (!new Rectangle(Point.Empty,source.Size).Contains(local)) return false;
            Point pt=new Point(bounds.X+local.X,bounds.Y+local.Y);
            if (WindowFromPoint(pt)!=w.Hwnd) return false;
            Rectangle sample = Rectangle.Intersect(new Rectangle(Point.Empty,source.Size),
                new Rectangle(local.X-Math.Min(60,rect.Width/2),local.Y-9,Math.Min(120,rect.Width),18));
            using (var fresh=new Bitmap(sample.Width,sample.Height)) {
                using (var g=Graphics.FromImage(fresh))
                    g.CopyFromScreen(bounds.X+sample.X,bounds.Y+sample.Y,0,0,sample.Size);
                if (!Reading.SameContent(source,sample,fresh)) return false;
            }
            if ((included!=null && !included(w)) || !SetCursorPos(pt.X,pt.Y)) return false;
            lastCursor=pt; moved=true;
            Wait(65);
            Point actual;
            Rectangle check;
            if (!GetCursorPos(out actual) || actual!=pt || !Geometry(w,out check) || check!=bounds
                || WindowFromPoint(pt)!=w.Hwnd || GetForegroundWindow()!=w.Hwnd || !ButtonsFree())
                return false;
            token.ThrowIfCancellationRequested();
            if(included!=null && !included(w)) return false;
            Input down=new Input(), up=new Input();
            down.Mouse.Flags=2; up.Mouse.Flags=4;
            if (SendInput(1,new Input[]{down},Marshal.SizeOf(typeof(Input)))!=1) return false;
            bool released=false;
            try {
                // Marcar o pressionamento efetivo antes da soltura e da espera
                // pela resposta do jogo. Não escrever em disco neste trecho.
                if(sent!=null) sent();
                Thread.Sleep(56);
            }
            finally { released=SendInput(1,new Input[]{up},Marshal.SizeOf(typeof(Input)))==1; }
            Wait(250);
            return released;
        }
    }
}
