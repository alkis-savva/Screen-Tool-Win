using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace ScreenshotTool
{
    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        void GetStreamSelection(int s, out int on); void SetStreamSelection(int s, int on); void Slot2(); void Slot3();
        void SetCurrentMediaType(int s, IntPtr r, IMFMediaType t); void Slot5();
        [PreserveSig] int ReadSample(int s, int f, out int actual, out int flags, out long time, out IMFSample sample);
    }

    /// <summary>Plays a recorded file back, to see what is really in it.</summary>
    class Playback
    {
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateAttributes(out IMFAttributes a, int n);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMediaType(out IMFMediaType t);
        [DllImport("mfreadwrite.dll", PreserveSig = false, CharSet = CharSet.Unicode)] static extern void MFCreateSourceReaderFromURL(string u, IMFAttributes a, out IMFSourceReader r);
        public List<double> FrameTimes = new List<double>();
        public List<int> Middle = new List<int>(); // colour of the pixel in the middle of each frame
        public List<short> Sound = new List<short>(); // left channel
        public double SoundStart = -1, SoundEnd;

        public Playback(string path, Size size, bool sound)
        {
            Mf.MFStartup(0x20070, 0);
            Read(path, true, size);
            if (sound) Read(path, false, size);
        }

        void Read(string path, bool video, Size size)
        {
            Guid proc = new Guid("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), sub = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
            Guid kind = new Guid(video ? "73646976-0000-0010-8000-00AA00389B71" : "73647561-0000-0010-8000-00AA00389B71"), form = new Guid(video ? "00000016-0000-0010-8000-00AA00389B71" : "00000001-0000-0010-8000-00AA00389B71");
            IMFAttributes a; MFCreateAttributes(out a, 1); a.SetUINT32(ref proc, 1);
            IMFSourceReader r; MFCreateSourceReaderFromURL(path, a, out r);
            int stream = video ? -4 : -3; // first video, first sound
            r.SetStreamSelection(-2, 0); r.SetStreamSelection(stream, 1);
            IMFMediaType t; MFCreateMediaType(out t); t.SetGUID(ref major, ref kind); t.SetGUID(ref sub, ref form);
            r.SetCurrentMediaType(stream, IntPtr.Zero, t);
            while (true)
            {
                int actual, flags; long time; IMFSample s;
                Marshal.ThrowExceptionForHR(r.ReadSample(stream, 0, out actual, out flags, out time, out s));
                if ((flags & 2) != 0) break;
                if (s == null) continue;
                IMFMediaBuffer b; s.ConvertToContiguousBuffer(out b);
                IntPtr p; int max, n; b.Lock(out p, out max, out n);
                if (video) { FrameTimes.Add(time / 1e7); Middle.Add(Marshal.ReadInt32(p, n / size.Height * (size.Height / 2) + size.Width / 2 * 4)); CountRed(p, n); }
                else
                {
                    if (SoundStart < 0) SoundStart = time / 1e7;
                    for (int i = 0; i < n; i += 4) Sound.Add(Marshal.ReadInt16(p, i));
                    SoundEnd = time / 1e7 + n / 4.0 / AudioInput.Rate;
                }
                b.Unlock(); Marshal.ReleaseComObject(b); Marshal.ReleaseComObject(s);
            }
            Marshal.ReleaseComObject(r);
        }

        public int MostRed; // red pixels in the frame that has most of them

        void CountRed(IntPtr p, int n)
        {
            int[] all = new int[n / 4]; Marshal.Copy(p, all, 0, all.Length);
            int red = 0; foreach (int c in all) if ((c >> 16 & 0xFF) > 120 && (c >> 8 & 0xFF) < 70 && (c & 0xFF) < 70) red++;
            MostRed = Math.Max(MostRed, red);
        }

        public double FirstFlash()
        {
            for (int i = 0; i < Middle.Count; i++) if ((Middle[i] & 0xFF) > 128) return FrameTimes[i];
            return -1;
        }
        public double FirstBeep()
        {
            for (int i = 0; i < Sound.Count; i++) if (Math.Abs((int)Sound[i]) > 3000) return SoundStart + i / (double)AudioInput.Rate;
            return -1;
        }
    }

    /// <summary>A beep at a known time, delivered in 10 ms pieces like a real sound card.</summary>
    class BeepInput : AudioInput
    {
        readonly Func<double> clock; readonly double from, to, speed; long sent;
        public BeepInput(Func<double> clock, double from, double to, double speed) { this.clock = clock; this.from = from; this.to = to; this.speed = speed; }
        public override void Poll()
        {
            while ((sent + 480) / (Rate * speed) <= clock())
                for (int i = 0; i < 480; i++, sent++)
                {
                    double t = sent / (Rate * speed);
                    short v = t >= from && t < to ? (short)(12000 * Math.Sin(t * 2 * Math.PI * 440)) : (short)0;
                    Push(v, v);
                }
        }
    }

    /// <summary>The real recorder with a made-up screen that flashes white, and a made-up beep at the same moment.</summary>
    class TestRecorder : Recorder
    {
        public double FlashAt = 1, FlashEnd = 1.5, Speed = 1, Virtual = -1;
        public long Free = long.MaxValue; public bool FailSound;
        bool white, first = true;
        public TestRecorder(Rectangle r, string path, bool sound, double limit) : base(r, path, 800000, sound, false, limit) { }
        protected override double Clock() { return Virtual >= 0 ? Virtual : base.Clock(); }
        protected override void Wait() { if (Virtual >= 0) Virtual += 1.0 / Fps; else base.Wait(); }
        protected override long FreeSpace() { return Free; }
        protected override List<AudioInput> OpenInputs(bool pc, bool mic)
        {
            if (FailSound) throw new InvalidOperationException("no sound device");
            List<AudioInput> l = new List<AudioInput>();
            if (pc) l.Add(new BeepInput(Clock, FlashAt, FlashEnd, Speed));
            return l;
        }
        protected override void Grab(IntPtr dc, Rectangle area)
        {
            bool now = Clock() >= FlashAt && Clock() < FlashEnd;
            if (now == white && !first) return;
            white = now; first = false;
            using (Graphics g = Graphics.FromHdc(dc)) g.Clear(now ? Color.White : Color.Black);
        }
        public TestRecorder Go() { Start(); return this; }
        public void Finish() { WaitUntilDone(120000); }
    }

    static partial class Tests
    {
        static string Movie(string dir, string name) { string p = Path.Combine(dir, name + ".mp4"); File.Delete(p); return p; }
        static bool Near(double a, double b, double by) { return Math.Abs(a - b) <= by; }

        static void TestRecorder(string dir)
        {
            Size full = new Size(1920, 1080);
            Check("higher quality means a bigger file", Quality.VideoBits(0, full) < Quality.VideoBits(1, full) && Quality.VideoBits(1, full) < Quality.VideoBits(2, full));
            Check("full HD medium quality is about 2.3 GB an hour", Quality.SizePerHour(1, full, true).Replace(',', '.') == "2.3 GB");
            Check("a smaller area makes a smaller file", Quality.VideoBits(1, new Size(640, 360)) < Quality.VideoBits(1, full));

            // The time spent paused is much longer than the flash, which falls inside the pause.
            // Several short recordings at the same time, to keep this quick.
            Rectangle r = new Rectangle(0, 0, 641, 361); Size even = new Size(640, 360);
            TestRecorder sync = new TestRecorder(r, Movie(dir, "sync"), true, 2.5).Go();
            TestRecorder silent = new TestRecorder(new Rectangle(0, 0, 160, 120), Movie(dir, "silent"), false, 60).Go();
            TestRecorder paused = new TestRecorder(r, Movie(dir, "paused"), true, 60); paused.FlashAt = 1.2; paused.FlashEnd = 1.8; paused.Go();
            TestRecorder disk = new TestRecorder(r, Movie(dir, "disk"), false, 60).Go();
            TestRecorder broken = new TestRecorder(r, Movie(dir, "broken"), true, 60); broken.FailSound = true; broken.Go();
            foreach (TestRecorder t in new TestRecorder[] { paused, disk, silent })
                for (int i = 0; i < 1000 && t.Elapsed < 1 && !t.Done; i++) Thread.Sleep(10);
            string crashed = Path.Combine(dir, "cut"); Directory.CreateDirectory(crashed);
            foreach (string old in Directory.GetFiles(crashed)) File.Delete(old);
            using (FileStream from = new FileStream(Path.Combine(dir, "paused (unfinished).mp4"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (FileStream to = File.Create(Path.Combine(crashed, "x (unfinished).mp4"))) { from.CopyTo(to); to.Write(new byte[] { 0, 0, 9, 9, 109, 111 }, 0, 6); }
            paused.Paused = true; disk.Free = 1000; silent.Stop();
            Thread.Sleep(1000); double frozen = paused.Elapsed; Thread.Sleep(200);
            Check("time stands still while paused", paused.Elapsed == frozen && frozen >= 1 && frozen < 1.2);
            paused.Paused = false; Thread.Sleep(1000); paused.Stop();
            foreach (TestRecorder t in new TestRecorder[] { sync, silent, paused, disk, broken }) t.Finish();

            Playback p = new Playback(sync.FilePath, even, true);
            Console.WriteLine("      flash at " + p.FirstFlash().ToString("0.000") + ", beep at " + p.FirstBeep().ToString("0.000") + ", " + p.FrameTimes.Count + " frames, sound to " + p.SoundEnd.ToString("0.000"));
            bool even30 = true;
            for (int i = 1; i < p.FrameTimes.Count; i++) even30 &= Near(p.FrameTimes[i] - p.FrameTimes[i - 1], 1.0 / 30, 0.04);
            Check("frames are evenly spaced", even30);
            Check("stops by itself at the limit", sync.Reason == StopReason.Limit && Near(p.FrameTimes[p.FrameTimes.Count - 1], 2.5, 0.07));
            Check("30 frames a second", Near(p.FrameTimes.Count, 75, 3));
            Check("sound and picture are in step", Near(p.FirstFlash(), 1, 0.05) && Near(p.FirstBeep(), 1, 0.05));
            Check("sound lasts as long as the picture", Near(p.SoundEnd, 2.5, 0.08));
            Check("records without sound, in the smallest size", silent.Problem == null && silent.Reason == StopReason.User && new Playback(silent.FilePath, Recorder.Smallest, false).FrameTimes.Count > 20);
            p = new Playback(paused.FilePath, even, true);
            Check("the pause is not in the video", Near(p.FrameTimes[p.FrameTimes.Count - 1], paused.Elapsed, 0.07) && paused.Elapsed < 2.6 && p.FirstFlash() < 0 && p.FirstBeep() < 0);
            Check("stops and keeps the video when the disk is nearly full", disk.Reason == StopReason.DiskFull && new Playback(disk.FilePath, even, false).FrameTimes.Count > 20);
            Check("a recording cut off by a crash is recovered", Recorder.Recover(crashed) == 1 && new Playback(Path.Combine(crashed, "x (recovered).mp4"), even, true).FrameTimes.Count >= 9);
            Check("no unfinished files are left", Directory.GetFiles(dir, "*unfinished*").Length == 0);
            Check("says so when sound cannot be recorded, and leaves no empty file", broken.Problem == "no sound device" && !File.Exists(broken.FilePath));
        }

        /// <summary>A whole hour on a clock that runs as fast as the encoder can, with a sound card that is a little too fast.</summary>
        static void TestHour(string dir)
        {
            TestRecorder t = new TestRecorder(new Rectangle(0, 0, 160, 120), Movie(dir, "hour"), true, Recorder.OneHour);
            t.Virtual = 0; t.FlashAt = 3590; t.FlashEnd = 3591; t.Speed = 1.0002;
            System.Diagnostics.Stopwatch w = System.Diagnostics.Stopwatch.StartNew();
            t.Start(); t.WaitUntilDone(600000);
            Playback p = new Playback(t.FilePath, Recorder.Smallest, true);
            Console.WriteLine("      hour took " + w.Elapsed.TotalSeconds.ToString("0") + " s, " + p.FrameTimes.Count + " frames, flash " + p.FirstFlash().ToString("0.000") + ", beep " + p.FirstBeep().ToString("0.000"));
            Check("a recording stops at exactly one hour", t.Reason == StopReason.Limit && Near(p.FrameTimes[p.FrameTimes.Count - 1], 3600, 0.1) && Near(p.SoundEnd, 3600, 0.1));
            Check("sound is still in step after an hour", Near(p.FirstFlash(), 3590, 0.05) && Near(p.FirstBeep(), 3590, 0.08));
        }
    }
}
