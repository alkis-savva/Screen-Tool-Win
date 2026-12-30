using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ScreenshotTool
{
    class TestBarWindow : RecordingBar
    {
        public string Problem;
        public TestBarWindow(Rectangle r, Func<Recorder> create) : base(r, create) { }
        protected override void ShowProblem(string text) { Problem = text; }
        public new void Press(string id) { base.Press(id); }
        public bool Has(string id) { return buttons.Exists(delegate(Btn b) { return b.Id == id; }); }
        public void Picture(string path) { using (Bitmap b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(Point.Empty, Size)); b.Save(path); } }
        public bool WaitFor(Func<bool> what)
        {
            for (Stopwatch w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < 15; System.Threading.Thread.Sleep(10)) { Application.DoEvents(); if (what()) return true; }
            return false;
        }
    }

    static partial class Tests
    {
        static void TestRecordChoice(string dir, Rectangle[] spots)
        {
            Settings s = new Settings();
            using (TestOverlay o = new TestOverlay(1200, 800, s))
            {
                o.Drag(300, 200, 900, 500);
                Check("a selected area offers a screenshot or a recording", o.Has("modeshot") && o.Has("moderec") && o.Has("copy") && !o.Has("start"));
                Rectangle place = o.Where("moderec");
                o.Button("box"); o.Drag(400, 250, 500, 300);
                o.Button("moderec");
                Check("Record shows its own options", o.Has("start") && o.Has("q0") && o.Has("pcsound") && o.Has("mic") && !o.Has("copy"));
                Check("the choice stays under the mouse", o.Where("moderec") == place);
                o.Picture(Path.Combine(dir, "8-record.png"));
                o.Button("q2"); o.Button("mic"); o.Button("pcsound");
                Check("quality and sound are remembered", s.Quality == 2 && s.Microphone && !s.PcSound);
                o.Key(Keys.Control | Keys.C); Check("screenshot keys do nothing while Record is chosen", !o.Closed_);
                o.Drag(600, 350, 610, 360); Check("the area can still be moved", o.Sel == new Rectangle(310, 210, 600, 300));
                o.Key(Keys.Control | Keys.R); Check("drawings come back with Screenshot", o.Has("copy") && o.ShapeCount == 1);
                o.Key(Keys.Tab); o.Key(Keys.Tab); o.Picture(Path.Combine(dir, "9-focus.png")); o.Key(Keys.Space);
                Check("Tab and Space work the buttons", o.Has("start"));
                o.Button("help"); o.Key(Keys.F1); Check("the guide opens and the area stays", o.Guides == 2 && !o.Closed_);
                o.Key(Keys.Enter);
                Check("Enter starts recording the selected area, in screen coordinates", o.Closed_ && o.RecordArea == new Rectangle(-20000 + 310, -20000 + 210, 600, 300));
            }
            using (TestOverlay o = new TestOverlay(1200, 800, new Settings()))
            {
                o.Drag(300, 200, 350, 250); o.Button("moderec"); o.Button("start");
                Check("a tiny area is refused with a reason", !o.Closed_ && o.Message != null && o.RecordArea == null);
                o.Close();
            }
            foreach (Rectangle r in spots)
                using (TestOverlay o = new TestOverlay(1200, 800, new Settings()))
                {
                    o.Drag(r.Left, r.Top, r.Right, r.Bottom); o.Key(Keys.Control | Keys.R);
                    Check("record options on screen for " + r, o.Sel == r && o.StripsOk());
                    o.Close();
                }
            string ini = Path.ChangeExtension(Application.ExecutablePath, ".ini");
            s.Save(); Settings back = Settings.Load(); File.Delete(ini);
            Check("quality and sound survive a restart", back.Quality == 2 && back.Microphone && !back.PcSound);
            for (int i = 0; i < Guide.TopicCount; i++)
                using (Guide g = new Guide(i)) { g.Location = new Point(-20000, -20000); g.Show(); g.Picture(Path.Combine(dir, "guide" + i + ".png")); Check("the guide opens at topic " + i, g.Topic == i); }
        }

        static void TestBar(string dir)
        {
            Rectangle monitor = new Rectangle(0, 0, 1920, 1080), area = new Rectangle(500, 300, 640, 360);
            Size size = new Size(440, 60);
            Check("the bar goes below the area", RecordingBar.Place(area, size, monitor, 10) == new Rectangle(600, 670, 440, 60));
            Check("the bar goes above when there is no room", RecordingBar.Place(new Rectangle(0, 500, 200, 580), size, monitor, 10) == new Rectangle(10, 430, 440, 60));
            Check("the bar stays on the screen for the full screen", monitor.Contains(RecordingBar.Place(monitor, size, monitor, 10)));

            Check("the border goes around the area", AreaFrame.Outer(area, monitor, 5) == new Rectangle(495, 295, 650, 370));
            Check("the border stays on the screen for the full screen", AreaFrame.Outer(monitor, monitor, 5) == monitor);

            Rectangle away = new Rectangle(-20000, -20000, 640, 360);
            TestRecorder rec = null;
            using (TestBarWindow b = new TestBarWindow(away, delegate { return rec = new TestRecorder(new Rectangle(0, 0, 640, 360), Movie(dir, "bar"), true, 60); }))
            {
                b.Show(); b.Location = new Point(-20000, -20000);
                b.Picture(Path.Combine(dir, "bar0.png"));
                Check("the border shows during the countdown", b.WaitFor(delegate { return Shows(FrameWindow()); }));
                Check("a countdown comes first", b.Now == RecordingBar.Step.Countdown && rec == null);
                Check("then it records", b.WaitFor(delegate { return b.Now == RecordingBar.Step.Recording && rec.Elapsed > 0.5; }));
                b.Picture(Path.Combine(dir, "bar1.png"));
                Check("the border shows while recording", Shows(FrameWindow()));
                b.Press("pause"); Check("pause", rec.Paused); b.Picture(Path.Combine(dir, "bar2.png"));
                b.Press("pause"); Check("resume", !rec.Paused);
                b.StopNow();
                Check("stop saves the file", b.WaitFor(delegate { return b.Now == RecordingBar.Step.Saved; }) && File.Exists(rec.FilePath) && b.Has("play") && b.Problem == null);
                b.Picture(Path.Combine(dir, "bar3.png"));
                b.Press("close");
            }
            using (TestBarWindow b = new TestBarWindow(away, delegate { return rec = new TestRecorder(new Rectangle(0, 0, 640, 360), Movie(dir, "bar2"), true, 60) { FailSound = true }; }))
            {
                b.Show(); b.Press("now");
                Check("a problem is shown and the bar closes", b.WaitFor(delegate { return b.Problem != null && !b.Visible; }));
            }
            bool closed = false;
            using (TestBarWindow b = new TestBarWindow(away, delegate { throw new Exception("must not start"); }))
            {
                b.FormClosed += delegate { closed = true; };
                b.Show(); b.StopNow();
                Check("stopping during the countdown cancels", closed);
            }
        }
    }
}
