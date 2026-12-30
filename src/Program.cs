using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Screen Tool Win")]
[assembly: AssemblyProduct("Screen Tool Win")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace ScreenshotTool
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (Mutex mutex = new Mutex(true, @"Local\ScreenshotTool.Running", out first))
            using (EventWaitHandle capture = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ScreenshotTool.Capture"))
            {
                // Opening the exe while it already runs takes a screenshot.
                if (!first) { capture.Set(); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (TrayApp app = new TrayApp(capture)) Application.Run(app);
                GC.KeepAlive(mutex);
            }
        }
    }

    /// <summary>Lives in the notification area and opens the overlay when PRT SC is pressed.</summary>
    class TrayApp : ApplicationContext
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "ScreenshotTool";

        readonly Settings settings = Settings.Load();
        readonly NotifyIcon tray;
        readonly PrintScreenKey key;
        readonly RegisteredWaitHandle wait;
        readonly Control ui = new Control();
        Overlay open;
        RecordingBar bar;
        Guide guide;

        public TrayApp(EventWaitHandle capture)
        {
            ui.CreateControl();
            IntPtr force = ui.Handle; // the handle must exist before other threads call BeginInvoke
            MethodInvoker shoot = delegate { ui.BeginInvoke(new MethodInvoker(Capture)); };

            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripItem take = menu.Items.Add("Take a screenshot or record (PRT SC or Ctrl+Shift+X)", null, delegate { AfterMenuCloses(); });
            take.Font = new Font(take.Font, FontStyle.Bold);
            ToolStripItem stop = menu.Items.Add("Stop recording (Ctrl+Shift+R)", null, delegate { if (bar != null) bar.StopNow(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Open recent screenshots", null, delegate { OpenFolder(Recent.Folder); });
            menu.Items.Add("Open recordings", null, delegate { OpenFolder(Recorder.Folder); });
            menu.Items.Add("How to use", null, delegate { ShowGuide(); });
            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem keep = new ToolStripMenuItem("Keep recent screenshots");
            keep.Click += delegate { settings.KeepRecent = !settings.KeepRecent; settings.Save(); };
            menu.Items.Add(keep);
            ToolStripMenuItem startup = new ToolStripMenuItem("Start with Windows");
            startup.Click += delegate { SetStartup(!StartsWithWindows()); };
            menu.Items.Add(startup);
            menu.Opening += delegate { startup.Checked = StartsWithWindows(); keep.Checked = settings.KeepRecent; stop.Visible = Recording; };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { if (bar != null) bar.StopAndWait(); ExitThread(); });

            tray = new NotifyIcon();
            tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.Text = "Screen Tool Win (PRT SC or Ctrl+Shift+X)";
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Capture(); };
            tray.Visible = true;

            key = new PrintScreenKey(shoot);
            wait = ThreadPool.RegisterWaitForSingleObject(capture, delegate { shoot(); }, null, Timeout.Infinite, false);

            ThreadPool.QueueUserWorkItem(delegate { Recover(); });
            Log.Write("started, " + key.Status);
            if (!key.Working)
                tray.ShowBalloonTip(5000, "Screen Tool Win", "Could not take over the PRT SC key. Click this icon to take a screenshot.", ToolTipIcon.Warning);
            else if (!key.SecondWorking)
                tray.ShowBalloonTip(5000, "Screen Tool Win", "Another program is using Ctrl+Shift+X. PRT SC still takes screenshots.", ToolTipIcon.Warning);
            else if (!settings.Existed)
            {
                settings.Save();
                tray.ShowBalloonTip(5000, "Screen Tool Win is running", "Press PRT SC to take a screenshot or record. Right-click this icon and choose How to use for a short guide.", ToolTipIcon.Info);
            }
        }

        bool Recording { get { return bar != null && bar.Now < RecordingBar.Step.Saved; } }

        void ShowGuide()
        {
            if (guide == null)
            {
                guide = new Guide(0);
                guide.FormClosed += delegate { guide = null; };
                guide.Show();
            }
            guide.Activate();
        }

        void StartRecording(Rectangle area)
        {
            if (bar != null) bar.Close(); // the last one, still showing where its file is
            RecordingBar mine = bar = new RecordingBar(area, delegate
            {
                string path = Path.Combine(Recorder.Folder, "Recording " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss") + ".mp4");
                return new Recorder(area, path, Quality.VideoBits(settings.Quality, area.Size), settings.PcSound, settings.Microphone, Recorder.OneHour);
            });
            mine.FormClosed += delegate { if (bar == mine) bar = null; };
            mine.Show();
        }

        void Recover()
        {
            int found = Recorder.Recover(Recorder.Folder);
            if (found == 0) return;
            Log.Write("recovered recordings: " + found);
            ui.BeginInvoke(new MethodInvoker(delegate
            {
                tray.ShowBalloonTip(5000, "A recording was recovered", "It was cut off last time. You can find it in the Recordings folder.", ToolTipIcon.Info);
            }));
        }

        void OpenFolder(string folder)
        {
            try { Recent.Open(folder); }
            catch (Exception ex)
            {
                tray.ShowBalloonTip(5000, "Could not open the folder", ex.Message, ToolTipIcon.Warning);
            }
        }

        void AfterMenuCloses()
        {
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 250; // let the menu fade out so it is not in the picture
            t.Tick += delegate { t.Dispose(); Capture(); };
            t.Start();
        }

        void Capture()
        {
            if (open != null)
            {
                // Already open but out of sight, for example on another virtual desktop: bring it back.
                if (!Native.InFront()) { Log.Write("already open, bringing it to the front"); Native.BringToFront(open); }
                return;
            }
            Rectangle? record = null;
            try
            {
                Rectangle all = SystemInformation.VirtualScreen;
                Bitmap shot = new Bitmap(all.Width, all.Height, PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(shot))
                    g.CopyFromScreen(all.Location, Point.Empty, all.Size);
                using (Overlay overlay = new Overlay(shot, all, settings, Recording))
                {
                    open = overlay;
                    if (Recording) Native.HideFromCapture(overlay); // the video goes on without it
                    overlay.Shown += delegate
                    {
                        Native.BringToFront(overlay);
                        Log.Write("opened, in front: " + Native.InFront());
                    };
                    overlay.ShowDialog();
                    Log.Write("closed");
                    record = overlay.RecordArea;
                }
                settings.Save();
            }
            catch (Exception ex) // for example while the screen is locked
            {
                Log.Write("failed: " + ex);
                tray.ShowBalloonTip(5000, "Could not take a screenshot", ex.Message, ToolTipIcon.Warning);
            }
            finally
            {
                open = null;
                GC.Collect(); // full-screen bitmaps are large, give the memory back while idle
            }
            if (record != null) StartRecording(record.Value);
        }

        static string StartupCommand { get { return "\"" + Application.ExecutablePath + "\""; } }

        static bool StartsWithWindows()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && StartupCommand.Equals(k.GetValue(RunName) as string, StringComparison.OrdinalIgnoreCase);
        }

        static void SetStartup(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) k.SetValue(RunName, StartupCommand);
                else k.DeleteValue(RunName, false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                wait.Unregister(null);
                key.Dispose();
                tray.Visible = false;
                tray.Dispose();
                ui.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Takes over PRT SC on its own. Alt, Ctrl, Shift or Win with PRT SC keep their Windows meaning.
    /// A keyboard hook sees the key before Windows gives it to the Snipping Tool, so no Windows setting has to
    /// change. The hook is blind while a program running as administrator is in front, so the key is also
    /// registered as a hotkey where Windows allows it.</summary>
    class PrintScreenKey : IDisposable
    {
        readonly MethodInvoker pressed;
        readonly Native.HookProc proc; // kept in a field so it is not garbage collected while hooked
        readonly Thread thread;
        readonly ManualResetEvent ready = new ManualResetEvent(false);
        IntPtr hook;
        bool hotkey, second, down;
        int lastDown;
        uint threadId;

        public string Status { get { return "hook: " + (hook != IntPtr.Zero) + ", hotkey: " + hotkey + ", Ctrl+Shift+X: " + second; } }

        /// <summary>False when another program already owns Ctrl+Shift+X.</summary>
        public bool SecondWorking { get { return second; } }

        public bool Working { get { return hook != IntPtr.Zero || hotkey; } }

        public PrintScreenKey(MethodInvoker pressed)
        {
            this.pressed = pressed;
            proc = OnKey;
            // Own thread: Windows drops a hook that answers slowly, and the main thread is busy while capturing.
            thread = new Thread(Loop);
            thread.IsBackground = true;
            thread.Start();
            ready.WaitOne();
        }

        void Loop()
        {
            threadId = Native.GetCurrentThreadId();
            hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, proc, Native.GetModuleHandle(null), 0);
            hotkey = Native.RegisterHotKey(IntPtr.Zero, 1, Native.MOD_NOREPEAT, Native.VK_SNAPSHOT);
            second = Native.RegisterHotKey(IntPtr.Zero, 2, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, Native.VK_X);
            Native.MSG msg;
            Native.PeekMessage(out msg, IntPtr.Zero, 0, 0, 0); // creates the queue, so Dispose can post to it
            ready.Set();
            while (Native.GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
                if (msg.message == Native.WM_HOTKEY) { Log.Write((int)msg.wParam == 2 ? "Ctrl+Shift+X" : "PRT SC (hotkey)"); pressed(); }
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            if (hotkey) Native.UnregisterHotKey(IntPtr.Zero, 1);
            if (second) Native.UnregisterHotKey(IntPtr.Zero, 2);
        }

        IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && Marshal.ReadInt32(lParam) == Native.VK_SNAPSHOT)
            {
                int m = wParam.ToInt32();
                bool isDown = m == Native.WM_KEYDOWN || m == Native.WM_SYSKEYDOWN;
                // A held key repeats many times a second. After a longer gap it is a new press whose release
                // was never seen, for example because an administrator program came to the front.
                bool repeat = down && Environment.TickCount - lastDown < 1500;
                if (isDown) lastDown = Environment.TickCount;
                if (isDown && repeat) return (IntPtr)1;
                if (isDown && !ModifierHeld())
                {
                    down = true;
                    pressed();
                    ThreadPool.QueueUserWorkItem(delegate { Log.Write("PRT SC"); });
                    return (IntPtr)1;
                }
                if (isDown) ThreadPool.QueueUserWorkItem(delegate { Log.Write("PRT SC left to Windows, Shift/Ctrl/Alt/Win was held"); });
                if (!isDown && down) { down = false; return (IntPtr)1; }
            }
            return Native.CallNextHookEx(hook, code, wParam, lParam);
        }

        static bool ModifierHeld()
        {
            foreach (int vk in new int[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }) // Shift, Ctrl, Alt, Win, Win
                if ((Native.GetAsyncKeyState(vk) & 0x8000) != 0) return true;
            return false;
        }

        public void Dispose()
        {
            Native.PostThreadMessage(threadId, Native.WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            thread.Join(1000);
            ready.Dispose();
        }
    }

    /// <summary>A short history in ScreenToolWin.log next to the exe, to find out why a press did nothing.
    /// It only notes PRT SC and what the tool did, never other keys or picture contents.</summary>
    static class Log
    {
        static readonly object gate = new object();

        public static void Write(string text)
        {
            try
            {
                lock (gate)
                {
                    string path = Path.ChangeExtension(Application.ExecutablePath, ".log");
                    if (File.Exists(path) && new FileInfo(path).Length > 100000) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + text + Environment.NewLine);
                }
            }
            catch (Exception) { } // the log must never get in the way
        }
    }

    /// <summary>Remembered choices, kept in ScreenToolWin.ini next to the exe.</summary>
    class Settings
    {
        public Color Color = Color.FromArgb(232, 17, 35);
        public int Size = 4;
        public string SaveFolder = "";
        public bool KeepRecent = true;
        public int Quality = 1;
        public bool PcSound = true, Microphone;
        public bool Existed;

        static string FilePath { get { return Path.ChangeExtension(Application.ExecutablePath, ".ini"); } }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                s.Existed = true;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    int eq = line.IndexOf('=');
                    if (eq < 0) continue;
                    string name = line.Substring(0, eq).Trim(), value = line.Substring(eq + 1).Trim();
                    int n;
                    if (name == "color") s.Color = ColorTranslator.FromHtml(value);
                    else if (name == "size" && int.TryParse(value, out n)) s.Size = Math.Max(1, Math.Min(n, 30));
                    else if (name == "saveFolder") s.SaveFolder = value;
                    else if (name == "keepRecent") s.KeepRecent = value != "0";
                    else if (name == "quality" && int.TryParse(value, out n)) s.Quality = Math.Max(0, Math.Min(n, 2));
                    else if (name == "pcSound") s.PcSound = value != "0";
                    else if (name == "microphone") s.Microphone = value == "1";
                }
            }
            catch (Exception) { } // a damaged file only costs the remembered choices
            return s;
        }

        public void Save()
        {
            try
            {
                File.WriteAllLines(FilePath, new string[] {
                    "color=#" + Color.R.ToString("X2") + Color.G.ToString("X2") + Color.B.ToString("X2"),
                    "size=" + Size, "saveFolder=" + SaveFolder,
                    "keepRecent=" + (KeepRecent ? "1" : "0"),
                    "quality=" + Quality, "pcSound=" + (PcSound ? "1" : "0"), "microphone=" + (Microphone ? "1" : "0") });
            }
            catch (Exception) { } // read-only folder: keep working without remembering
        }
    }

    static class Native
    {
        public const int WH_KEYBOARD_LL = 13, WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104, WM_HOTKEY = 0x312,
            WM_QUIT = 0x12, VK_SNAPSHOT = 0x2C, MOD_NOREPEAT = 0x4000,
            MOD_CONTROL = 2, MOD_SHIFT = 4, VK_X = 0x58, VK_R = 0x52;

        public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG { public IntPtr hwnd; public int message; public IntPtr wParam, lParam; public int time; public Point pt; }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, int modifiers, int vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] public static extern int GetMessage(out MSG msg, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG msg, IntPtr hwnd, uint min, uint max, uint remove);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint thread, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point p, int flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

        // ---- recording
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool GdiFlush();
        [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int how);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, int[] info, int usage, out IntPtr pixels, IntPtr section, int offset);
        [DllImport("winmm.dll")] public static extern int timeBeginPeriod(int milliseconds);
        [DllImport("winmm.dll")] public static extern int timeEndPeriod(int milliseconds);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd, int key, byte opacity, int flags);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, int affinity);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [StructLayout(LayoutKind.Sequential)] struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public Point At; }
        [StructLayout(LayoutKind.Sequential)] struct IconInfo { public int IsIcon, HotX, HotY; public IntPtr Mask, Color; }
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorInfo info);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon, out IconInfo info);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);

        /// <summary>Keeps this program's own windows out of recordings and screenshots.</summary>
        public static void HideFromCapture(Form form) { SetWindowDisplayAffinity(form.Handle, 0x11); }

        /// <summary>Windows does not show a layered (click-through) window at all until its opacity is set.</summary>
        public static void MakeVisible(Form form) { SetLayeredWindowAttributes(form.Handle, 0, 255, 2); }

        public static void RoundCorners(Form form) { int round = 2; DwmSetWindowAttribute(form.Handle, 33, ref round, 4); }

        public static void DarkTitle(Form form) { int on = 1; DwmSetWindowAttribute(form.Handle, 20, ref on, 4); }

        /// <summary>Windows leaves the mouse pointer out of a copied screen, so it is drawn on top.</summary>
        public static void DrawPointer(IntPtr dc, Point origin)
        {
            CursorInfo c = new CursorInfo();
            c.Size = Marshal.SizeOf(typeof(CursorInfo));
            IconInfo i;
            if (!GetCursorInfo(ref c) || c.Flags != 1 || !GetIconInfo(c.Cursor, out i)) return;
            DrawIconEx(dc, c.At.X - origin.X - i.HotX, c.At.Y - origin.Y - i.HotY, c.Cursor, 0, 0, 0, IntPtr.Zero, 3);
            DeleteObject(i.Mask);
            if (i.Color != IntPtr.Zero) DeleteObject(i.Color);
        }

        /// <summary>Windows only lets the program that got the last input come to the front, and a hooked key
        /// does not count. Sending one unassigned key makes this program that one.</summary>
        public static void BringToFront(Form form)
        {
            if (GetForegroundWindow() != form.Handle)
            {
                keybd_event(0xE8, 0, 0, IntPtr.Zero);
                keybd_event(0xE8, 0, 2, IntPtr.Zero);
                SetForegroundWindow(form.Handle);
            }
            form.Activate();
        }

        /// <summary>True when one of this program's windows, such as the overlay or its save dialog, is in front.</summary>
        public static bool InFront()
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            return pid == GetCurrentProcessId();
        }

        public static float ScaleAt(Point p)
        {
            uint x, y;
            return GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out x, out y) == 0 ? x / 96f : 1f;
        }
    }
}
