using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ScreenshotTool
{
    static partial class Tests
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out int key, out byte opacity, out int flags);

        static bool Shows(Form f) { int key, flags; byte opacity; return f != null && f.Visible && GetLayeredWindowAttributes(f.Handle, out key, out opacity, out flags) && opacity == 255; }

        static QuietWindow FrameWindow()
        {
            foreach (Form f in Application.OpenForms) if (f is QuietWindow && !(f is RecordingBar) && f.Text != "backdrop") return (QuietWindow)f;
            return null;
        }

        static bool Reddish(Color c) { return c.R > 180 && c.G < 110 && c.B < 110; }

        /// <summary>Not part of the normal tests: "test.cmd frame" shows a black window with the border around it for a few
        /// seconds, looks at the real screen, and makes a silent recording to see that the border is not in it.</summary>
        static void TestFrame(string dir)
        {
            Rectangle area = new Rectangle(300, 200, 640, 360), around = Rectangle.Inflate(area, 40, 40);
            TestFrameAt(dir, "frame", area, around);
            Rectangle whole = Screen.PrimaryScreen.Bounds;
            TestFrameAt(dir, "frame-full", whole, whole);
        }

        static void TestFrameAt(string dir, string name, Rectangle area, Rectangle around)
        {
            using (Form back = new Form { Text = "backdrop", BackColor = Color.Black, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = around, TopMost = true, ShowInTaskbar = false })
            {
                back.Show(); back.Bounds = around;
                Recorder rec = null;
                using (TestBarWindow b = new TestBarWindow(area, delegate { return rec = new Recorder(area, Movie(dir, name), 8000000, false, false, 60); }))
                {
                    b.Show(); b.WaitFor(delegate { return FrameWindow() != null; });
                    QuietWindow frame = FrameWindow();
                    SetWindowDisplayAffinity(frame.Handle, 0); // only to look at it here
                    System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
                    b.WaitFor(delegate { return w.ElapsedMilliseconds > 700; });
                    using (Bitmap shot = new Bitmap(around.Width, around.Height))
                    {
                        using (Graphics g = Graphics.FromImage(shot)) g.CopyFromScreen(around.Location, Point.Empty, around.Size);
                        shot.Save(Path.Combine(dir, name + ".png"));
                        int l = area.Left - around.Left, t = area.Top - around.Top, reds = 0;
                        for (int i = -8; i < 8; i++) if (l + i >= 0 && Reddish(shot.GetPixel(l + i, t + area.Height / 2))) reds++;
                        Check(name + ": the border can be seen on the screen, " + reds + " red pixels", reds >= 3);
                    }
                    SetWindowDisplayAffinity(frame.Handle, 0x11);
                    b.Press("now");
                    b.WaitFor(delegate { return rec.Elapsed > 1; });
                    b.StopNow();
                    b.WaitFor(delegate { return b.Now == RecordingBar.Step.Saved; });
                    Check(name + ": the border is gone when it ends", FrameWindow() == null);
                    int stained = new Playback(rec.FilePath, area.Size, false).MostRed;
                    Check(name + ": the border is not in the video, " + stained + " pixels", stained == 0);
                    b.Close();
                }
            }
        }
    }
}
