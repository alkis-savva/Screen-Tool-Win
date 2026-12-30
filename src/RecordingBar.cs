using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace ScreenshotTool
{
    /// <summary>A window that never takes the focus from the program you are recording.</summary>
    class QuietWindow : Form
    {
        readonly bool clickThrough;

        public QuietWindow(bool clickThrough)
        {
            this.clickThrough = clickThrough;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            DoubleBuffered = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80 | 0x8; // no focus, not in Alt+Tab, on top
                if (clickThrough) p.ExStyle |= 0x20 | 0x80000;
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (clickThrough) Native.MakeVisible(this);
            Native.HideFromCapture(this);
        }
    }

    /// <summary>The border around the area while it is recorded: red with a white edge, so it shows on any background.
    /// It is just outside the area, or just inside where the area touches the edge of the screen. Never in the video.</summary>
    class AreaFrame : QuietWindow
    {
        readonly int edge;

        public AreaFrame(Rectangle area, Rectangle screen, float scale) : base(true)
        {
            int line = Ui.S(5, scale);
            edge = Ui.S(1, scale);
            BackColor = Theme.Red;
            Bounds = Outer(area, screen, line);
            Region ring = new Region(new Rectangle(Point.Empty, Size));
            ring.Exclude(new Rectangle(line, line, Width - 2 * line, Height - 2 * line));
            Region = ring;
        }

        public static Rectangle Outer(Rectangle area, Rectangle screen, int line)
        {
            Rectangle r = Rectangle.Inflate(area, line, line);
            return screen.Contains(area) ? Rectangle.Intersect(r, screen) : r;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.FillRectangle(Brushes.White, ClientRectangle);
            using (Brush red = new SolidBrush(BackColor)) e.Graphics.FillRectangle(red, Rectangle.Inflate(ClientRectangle, -edge, -edge));
        }
    }

    /// <summary>The small bar that belongs to one recording: countdown, time, pause, stop, and where the file is.</summary>
    class RecordingBar : QuietWindow
    {
        public enum Step { Countdown, Recording, Saving, Saved }

        const int Wide = 440, High = 60, StopHotkey = 3;
        readonly Rectangle area;
        readonly Func<Recorder> create;
        readonly Theme theme = Theme.FromWindows();
        readonly Timer timer = new Timer();
        readonly Stopwatch since = Stopwatch.StartNew();
        readonly ToolTip tips = new ToolTip();
        readonly float scale;
        protected readonly List<Btn> buttons = new List<Btn>();
        QuietWindow frame;
        Btn hover;
        Point? dragFrom;
        Recorder recorder;
        bool stopKey;

        public Step Now { get; private set; }

        public RecordingBar(Rectangle area, Func<Recorder> create) : base(false)
        {
            this.area = area;
            this.create = create;
            Point corner = new Point(area.Left + area.Width / 2, area.Bottom - 1);
            scale = Native.ScaleAt(corner);
            Text = "Recording";
            BackColor = theme.Surface;
            Bounds = Place(area, new Size(S(Wide), S(High)), Screen.FromPoint(corner).WorkingArea, S(10));
            SetButtons();
            timer.Interval = 100;
            timer.Tick += delegate { Tick(); };
        }

        /// <summary>Below the area, else above it, else inside at the bottom. It is never part of the video.</summary>
        public static Rectangle Place(Rectangle area, Size size, Rectangle monitor, int gap)
        {
            int x = Math.Max(monitor.Left + gap, Math.Min(area.Left + (area.Width - size.Width) / 2, monitor.Right - size.Width - gap));
            int y = area.Bottom + gap;
            if (y + size.Height > monitor.Bottom) y = area.Top - gap - size.Height;
            if (y < monitor.Top) y = Math.Min(area.Bottom, monitor.Bottom) - gap - size.Height;
            return new Rectangle(new Point(x, y), size);
        }

        int S(int v) { return Ui.S(v, scale); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.RoundCorners(this);
            ShowFrame();
            since.Restart();
            timer.Start();
        }

        void ShowFrame()
        {
            Rectangle screen = Screen.FromRectangle(area).Bounds;
            frame = new AreaFrame(area, screen.Contains(area) ? screen : SystemInformation.VirtualScreen, scale);
            frame.Show();
        }

        // ---------------------------------------------------------------- what happens

        void Tick()
        {
            if (Now == Step.Countdown && since.Elapsed.TotalSeconds >= 3) Begin();
            else if ((Now == Step.Recording || Now == Step.Saving) && recorder.Done) Finished();
            else if (Now == Step.Saved && since.Elapsed.TotalSeconds > 15)
            {
                if (Bounds.Contains(MousePosition)) since.Restart(); // do not vanish under the mouse
                else { Close(); return; }
            }
            Invalidate();
        }

        void Go(Step step)
        {
            Now = step;
            since.Restart();
            SetButtons();
            Invalidate();
        }

        void Begin()
        {
            recorder = create();
            recorder.Start();
            stopKey = Native.RegisterHotKey(Handle, StopHotkey, Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT, Native.VK_R);
            Log.Write("recording " + area.Width + "x" + area.Height + ", stop key: " + stopKey);
            Go(Step.Recording);
        }

        /// <summary>Stops the recording, or the countdown.</summary>
        public void StopNow()
        {
            if (Now == Step.Countdown) { Close(); return; }
            if (Now != Step.Recording) return;
            recorder.Stop();
            Go(Step.Saving);
        }

        void Finished()
        {
            Log.Write("recording ended: " + recorder.Reason + ", " + Clock(recorder.Elapsed) + ", " + Quality.Bytes(recorder.Bytes) + ", " + recorder.Frames + " frames");
            HideFrame();
            DropKey();
            bool exists = File.Exists(recorder.FilePath);
            if (exists) Go(Step.Saved);
            if (recorder.Problem != null)
                ShowProblem(recorder.Problem + (exists ? "\n\nWhat was recorded until then is saved." : ""));
            if (!exists) Close();
        }

        protected virtual void ShowProblem(string text)
        {
            timer.Stop();
            MessageBox.Show(text, "Screen Tool Win", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            timer.Start();
        }

        /// <summary>For leaving the program: stops and waits until the file is safe.</summary>
        public void StopAndWait()
        {
            timer.Stop();
            if (recorder != null) { recorder.Stop(); recorder.WaitUntilDone(20000); }
            Close();
        }

        void HideFrame() { if (frame != null) frame.Dispose(); frame = null; }
        void DropKey() { if (stopKey) Native.UnregisterHotKey(Handle, StopHotkey); stopKey = false; }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY) StopNow();
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Dispose();
            tips.Dispose();
            HideFrame();
            DropKey();
            base.OnFormClosed(e);
        }

        // ---------------------------------------------------------------- buttons

        void SetButtons()
        {
            hover = null;
            tips.RemoveAll();
            buttons.Clear();
            if (Now == Step.Countdown)
            {
                buttons.Add(new Btn("now", null, Look.Danger, null, "Start now", 92));
                buttons.Add(new Btn("cancel", null, Look.Plain, null, "Cancel", 76));
            }
            else if (Now == Step.Recording)
            {
                bool paused = recorder.Paused;
                buttons.Add(new Btn("pause", null, Look.Plain, paused ? "\uE768" : "\uE769", paused ? "Resume" : "Pause", 96));
                buttons.Add(new Btn("stop", "Stop and save (Ctrl+Shift+R)", Look.Danger, "\uE71A", "Stop", 84));
            }
            else if (Now == Step.Saved)
            {
                buttons.Add(new Btn("play", null, Look.Primary, "\uE768", "Play", 80));
                buttons.Add(new Btn("folder", null, Look.Plain, null, "Show in folder", 112));
                buttons.Add(new Btn("close", "Close", Look.Icon, "\uE711", null, Ui.Row));
            }
            int x = Width - S(10);
            for (int i = buttons.Count - 1; i >= 0; i--)
            {
                x -= S(buttons[i].Width);
                buttons[i].Rect = new Rectangle(x, (Height - S(Ui.Row)) / 2, S(buttons[i].Width), S(Ui.Row));
            }
        }

        protected void Press(string id)
        {
            switch (id)
            {
                case "now": Begin(); break;
                case "cancel": case "close": Close(); break;
                case "pause": recorder.Paused = !recorder.Paused; SetButtons(); Invalidate(); break;
                case "stop": StopNow(); break;
                case "play": Open(recorder.FilePath, null); break;
                case "folder": Open("explorer.exe", "/select,\"" + recorder.FilePath + "\""); break;
            }
        }

        void Open(string what, string arguments)
        {
            try { using (Process.Start(what, arguments ?? "")) { } }
            catch (Exception ex) { ShowProblem("Could not open the recording.\n\n" + ex.Message); }
        }

        Btn At(Point p) { return buttons.Find(delegate(Btn b) { return b.Rect.Contains(p); }); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Btn b = At(e.Location);
            if (b != null) Press(b.Id); else dragFrom = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragFrom != null)
            {
                Location = new Point(Left + e.X - dragFrom.Value.X, Top + e.Y - dragFrom.Value.Y);
                return;
            }
            Btn b = At(e.Location);
            if (b == hover) return;
            hover = b;
            Cursor = b != null ? Cursors.Hand : Cursors.SizeAll;
            tips.SetToolTip(this, b != null ? b.Tip : null);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragFrom = null; }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = null; Invalidate(); }

        // ---------------------------------------------------------------- painting

        public static string Clock(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds((long)seconds);
            return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            string first, second;
            Color dot = Theme.Red;
            if (Now == Step.Countdown)
            {
                first = "Starting in " + Math.Max(1, 3 - (int)since.Elapsed.TotalSeconds);
                second = "Get your screen ready";
            }
            else if (Now == Step.Saved)
            {
                first = "Recording saved";
                second = Clock(recorder.Elapsed) + ", " + Quality.Bytes(recorder.Bytes);
                if (recorder.Reason == StopReason.Limit) first = "Saved at the 1 hour limit";
                if (recorder.Reason == StopReason.DiskFull) first = "Saved, disk is nearly full";
            }
            else
            {
                first = (Now == Step.Saving ? "Saving " : recorder.Paused ? "Paused " : "Recording ") + Clock(recorder.Elapsed);
                second = Quality.Bytes(recorder.Bytes) + ", stops at 1:00:00";
                if (recorder.Paused) dot = theme.Quiet;
            }
            int size = S(12);
            Rectangle d = new Rectangle(S(16), (Height - size) / 2, size, size);
            if (Now == Step.Saved) Ui.Text(g, "\u2713", 18, true, theme.Text, new Rectangle(S(13), 0, S(24), Height), scale);
            else using (Brush b = new SolidBrush(dot)) g.FillEllipse(b, d);
            int right = buttons.Count > 0 ? buttons[0].Rect.X : Width;
            Ui.Text(g, first, 15, true, theme.Text, new Rectangle(S(40), S(9), right - S(44), S(22)), scale);
            Ui.Text(g, second, 12, false, theme.Quiet, new Rectangle(S(40), S(31), right - S(44), S(18)), scale);
            foreach (Btn b in buttons)
            {
                Ui.Back(g, b, b == hover, false, theme, scale);
                Ui.Content(g, b, Ui.Ink(b, theme), scale);
            }
        }
    }
}
