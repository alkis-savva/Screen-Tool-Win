using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace ScreenshotTool
{
    static partial class Tests
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hwnd, int how);

        class LiveMic : LiveInput
        {
            public LiveMic() : base(true) { }
            public int Count() { int n = 0; for (int i = 0; i < 50; i++) { Thread.Sleep(20); Poll(); } float[] m = new float[9600]; MixInto(m, 4800); foreach (float f in m) if (f != 0) n++; return n; }
        }

        /// <summary>Not part of the normal tests: "test.cmd live" shows a small window for a few seconds, plays one soft
        /// beep and records both with the real screen and sound. The microphone is only opened, nothing is kept.</summary>
        static void TestLive(string dir)
        {
            Rectangle area = new Rectangle(200, 200, 640, 360);
            string wav = Path.Combine(dir, "beep.wav");
            using (BinaryWriter w = new BinaryWriter(File.Create(wav)))
            {
                int n = 24000;
                w.Write(new char[] { 'R', 'I', 'F', 'F' }); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
                w.Write(48000); w.Write(96000); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 2);
                for (int i = 0; i < n; i++) w.Write((short)(1500 * Math.Sin(i * 2 * Math.PI * 440 / 48000)));
            }
            using (System.Media.SoundPlayer beep = new System.Media.SoundPlayer(wav))
            using (QuietWindow screen = new QuietWindow(true) { BackColor = Color.Black, Bounds = area })
            using (QuietWindow bar = new QuietWindow(true) { BackColor = Color.Blue, Bounds = new Rectangle(400, 330, 240, 100) })
            {
                beep.Load();
                screen.Opacity = 0.999; bar.Opacity = 0.999;
                screen.Show(); SetWindowDisplayAffinity(screen.Handle, 0); bar.Show(); bar.BringToFront(); // the bar covers the middle, which is what is measured
                Recorder r = new Recorder(area, Movie(dir, "live"), 2000000, true, false, 5);
                r.Start();
                bool flashed = false;
                while (!r.Done)
                {
                    Application.DoEvents(); Thread.Sleep(2);
                    if (!flashed && r.Elapsed > 2) { flashed = true; screen.BackColor = Color.White; screen.Refresh(); beep.Play(); }
                }
                Check("live recording works: " + r.Problem, r.Problem == null);
                Playback p = new Playback(r.FilePath, area.Size, true);
                int loud = 0; double first = -1;
                for (int i = 0; i < p.Sound.Count; i++) { loud = Math.Max(loud, Math.Abs((int)p.Sound[i])); if (first < 0 && i > 48000 && Math.Abs((int)p.Sound[i]) > 400) first = i / 48000.0; }
                Console.WriteLine("      " + p.FrameTimes.Count + " frames, flash " + p.FirstFlash().ToString("0.000") + ", beep " + first.ToString("0.000") + ", loudest " + loud);
                Console.WriteLine("      colours in the middle: before " + (p.Middle[30] & 0xFFFFFF).ToString("X6") + ", after " + (p.Middle[p.Middle.Count - 5] & 0xFFFFFF).ToString("X6"));
                Check("the tool's own windows are not in the video", (p.Middle[30] & 0xFF) < 40 && (p.Middle[p.Middle.Count - 5] & 0xFFFFFF) > 0xF00000);
                Check("sound and picture are in step", first > 0 && Math.Abs(first - p.FirstFlash()) < 0.15);
            }
            try { using (LiveMic m = new LiveMic()) Console.WriteLine("      microphone opened, samples that are not silent: " + m.Count() + " of 9600"); }
            catch (Exception ex) { Console.WriteLine("      microphone: " + ex.Message); }
        }
    }
}
