using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ScreenshotTool
{
    /// <summary>What a recording will be, worked out from the area and the chosen quality.</summary>
    static class Quality
    {
        public static readonly string[] Names = { "Low", "Medium", "High" };
        static readonly double[] FullHdMegabits = { 2.5, 5, 10 };

        /// <summary>Bits a second for the picture. Smaller areas need fewer, but not in proportion.</summary>
        public static int VideoBits(int quality, Size area)
        {
            double share = area.Width * (double)area.Height / (1920 * 1080);
            return (int)Math.Max(500000, FullHdMegabits[quality] * 1e6 * Math.Pow(share, 0.75));
        }

        public static string SizePerHour(int quality, Size area, bool sound)
        {
            return Bytes((VideoBits(quality, area) + (sound ? (double)Recorder.SoundBits : 0)) / 8 * 3600);
        }

        public static string Bytes(double n)
        {
            return n >= 1e9 ? (n / 1e9).ToString("0.0") + " GB" : n >= 1e6 ? (n / 1e6).ToString("0") + " MB" : (n / 1e3).ToString("0") + " KB";
        }
    }

    enum StopReason { User, Limit, DiskFull, Problem }

    /// <summary>Records an area of the screen, and sound, to an MP4 file on its own thread.</summary>
    class Recorder
    {
        public const int Fps = 30, SoundBits = 128000;
        public const double OneHour = 3600;
        const long DiskReserve = 500L * 1000 * 1000;
        const double SoundDelay = AudioInput.Reserve / (double)AudioInput.Rate;
        public static readonly Size Smallest = new Size(160, 120), Largest = new Size(4096, 2304);

        public static string Folder
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "Recordings"); }
        }

        const string Unfinished = " (unfinished).mp4";

        public readonly string FilePath;
        readonly string workPath;
        readonly Rectangle area;
        readonly int bits;
        readonly bool pcSound, microphone;
        readonly double limit;
        readonly Thread thread;
        readonly Stopwatch watch = new Stopwatch();
        volatile bool stop, pause, done;
        double elapsed;
        long bytes;

        List<AudioInput> inputs = new List<AudioInput>();
        IMFSinkWriter writer;
        int video, sound;
        long soundWritten;
        IntPtr dc, bitmap, oldBitmap, pixels;

        public Recorder(Rectangle area, string path, int bits, bool pcSound, bool microphone, double limit)
        {
            this.area = new Rectangle(area.X, area.Y, area.Width & ~1, area.Height & ~1); // video needs even sizes
            FilePath = path;
            workPath = Path.ChangeExtension(path, null) + Unfinished;
            this.bits = bits;
            this.pcSound = pcSound;
            this.microphone = microphone;
            this.limit = limit;
            thread = new Thread(Run);
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.MTA);
        }

        public double Elapsed { get { return Interlocked.CompareExchange(ref elapsed, 0, 0); } }
        public long Bytes { get { return Interlocked.Read(ref bytes); } }
        public bool Done { get { return done; } }
        public bool Paused { get { return pause; } set { pause = value; } }
        public StopReason Reason { get; private set; }
        /// <summary>What went wrong, or null. The file can still exist, with everything up to that moment.</summary>
        public string Problem { get; private set; }
        public int Frames { get; private set; }

        public void Start() { thread.Start(); }
        public void Stop() { stop = true; }
        public void WaitUntilDone(int milliseconds) { thread.Join(milliseconds); }

        // Replaced in the tests by a made-up screen, sound and clock.
        protected virtual double Clock() { return watch.Elapsed.TotalSeconds; }
        protected virtual void Wait() { Thread.Sleep(1); }
        protected virtual long FreeSpace() { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(FilePath))).AvailableFreeSpace; }

        protected virtual List<AudioInput> OpenInputs(bool pcSound, bool microphone)
        {
            List<AudioInput> list = new List<AudioInput>();
            if (pcSound) list.Add(new LiveInput(false));
            if (microphone) list.Add(new LiveInput(true));
            return list;
        }

        protected virtual void Grab(IntPtr dc, Rectangle area)
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero);
            bool ok = Native.BitBlt(dc, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0xCC0020);
            Native.ReleaseDC(IntPtr.Zero, screen);
            if (ok) Native.DrawPointer(dc, area.Location); // while the PC is locked there is nothing to copy: keep the last picture
        }

        void Run()
        {
            Native.timeBeginPeriod(1);
            try
            {
                Open();
                Loop();
            }
            catch (Exception ex)
            {
                Log.Write("recording failed: " + ex);
                Reason = StopReason.Problem;
                Problem = ex is COMException ? "Windows could not record the video. (" + ex.Message.Trim() + ")" : ex.Message;
            }
            Close();
            Native.timeEndPeriod(1);
            done = true;
        }

        void Open()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            if (FreeSpace() < DiskReserve) throw new IOException("There is less than 500 MB free on the disk with the Recordings folder.");
            inputs = OpenInputs(pcSound, microphone);
            Mf.MFStartup(0x20070, 0);
            try { OpenWriter(true); }
            catch (COMException ex) // the graphics card does not take every size
            {
                Log.Write("video encoder of the graphics card not used: " + ex.Message);
                CloseWriter();
                OpenWriter(false);
            }
            int[] info = new int[11];
            info[0] = 40; info[1] = area.Width; info[2] = -area.Height; info[3] = 1 | (32 << 16);
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.CreateDIBSection(dc, info, 0, out pixels, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) throw new OutOfMemoryException("There is not enough memory to record.");
            oldBitmap = Native.SelectObject(dc, bitmap);
        }

        void OpenWriter(bool hardware)
        {
            writer = Mf.CreateWriter(workPath, hardware);
            video = Mf.AddVideo(writer, area.Width, area.Height, Fps, bits);
            if (inputs.Count > 0) sound = Mf.AddAudio(writer, SoundBits);
            writer.BeginWriting();
        }

        void Loop()
        {
            watch.Start();
            double pausedAt = 0, pausedTotal = 0, nextCheck = 0;
            bool paused = false;
            long frame = 0;
            while (!stop)
            {
                double clock = Clock();
                foreach (AudioInput i in inputs) i.Poll();
                if (pause != paused)
                {
                    paused = !paused;
                    if (paused) pausedAt = clock;
                    else
                    {
                        pausedTotal += clock - pausedAt;
                        foreach (AudioInput i in inputs) i.Clear(); // not what was heard during the pause
                    }
                }
                if (paused) { Wait(); continue; }

                double t = clock - pausedTotal;
                Interlocked.Exchange(ref elapsed, Math.Min(t, limit));
                if (t >= limit) { Reason = StopReason.Limit; break; }
                if (t >= nextCheck)
                {
                    nextCheck = t + 1;
                    Interlocked.Exchange(ref bytes, SizeOnDisk());
                    if (FreeSpace() < DiskReserve) { Reason = StopReason.DiskFull; break; }
                }
                WriteSound(t - SoundDelay, false);
                if (t * Fps >= frame)
                {
                    frame = Math.Max(frame, (long)(t * Fps)); // after a hiccup, go on from now
                    Grab(dc, area);
                    Native.GdiFlush();
                    Mf.Write(writer, video, pixels, area.Width * area.Height * 4, frame / (double)Fps, 1.0 / Fps);
                    frame++;
                    Frames++;
                }
                Wait();
            }
            // The last bit of sound is still on its way.
            double end = Elapsed;
            for (double until = Clock() + SoundDelay; !paused && inputs.Count > 0 && Clock() < until; Wait())
                foreach (AudioInput i in inputs) i.Poll();
            WriteSound(end, true);
        }

        void WriteSound(double upTo, bool all)
        {
            if (inputs.Count == 0) return;
            while (true)
            {
                int frames = (int)Math.Min(AudioInput.Rate / 10, (long)(upTo * AudioInput.Rate) - soundWritten);
                if (frames <= 0 || !all && frames < AudioInput.Rate / 100) return;
                float[] mix = new float[frames * 2];
                foreach (AudioInput i in inputs) i.MixInto(mix, frames);
                short[] result = new short[mix.Length];
                for (int i = 0; i < mix.Length; i++)
                    result[i] = (short)Math.Max(short.MinValue, Math.Min(short.MaxValue, mix[i]));
                GCHandle pin = GCHandle.Alloc(result, GCHandleType.Pinned);
                try
                {
                    Mf.Write(writer, sound, pin.AddrOfPinnedObject(), result.Length * 2,
                        soundWritten / (double)AudioInput.Rate, frames / (double)AudioInput.Rate);
                }
                finally { pin.Free(); }
                soundWritten += frames;
            }
        }

        static void Tidy(string from, string to)
        {
            try { Mp4.Finish(from); }
            catch (Exception ex) { Log.Write("recording kept as it was written: " + ex.Message); } // it still plays
            File.Move(from, to);
        }

        /// <summary>Finishes recordings that were cut off by a crash or power cut. Returns how many.</summary>
        public static int Recover(string folder)
        {
            int found = 0;
            if (!Directory.Exists(folder)) return 0;
            foreach (string file in Directory.GetFiles(folder, "*" + Unfinished))
                try
                {
                    Tidy(file, file.Substring(0, file.Length - Unfinished.Length) + " (recovered).mp4");
                    found++;
                }
                catch (Exception ex) { Log.Write("could not recover a recording: " + ex.Message); }
            return found;
        }

        long SizeOnDisk()
        {
            try { using (FileStream f = new FileStream(workPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return f.Length; }
            catch (IOException) { return bytes; }
        }

        void CloseWriter()
        {
            if (writer != null) Marshal.ReleaseComObject(writer);
            writer = null;
        }

        void Close()
        {
            foreach (AudioInput i in inputs) i.Dispose();
            if (writer != null)
            {
                try { if (Frames > 0) writer.DoFinalize(); }
                catch (Exception ex)
                {
                    Log.Write("closing the recording failed: " + ex);
                    if (Problem == null) Problem = "The end of the recording could not be saved.";
                    Reason = StopReason.Problem;
                }
                CloseWriter();
            }
            if (oldBitmap != IntPtr.Zero) Native.SelectObject(dc, oldBitmap);
            if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
            if (dc != IntPtr.Zero) Native.DeleteDC(dc);
            try
            {
                if (Frames == 0) { File.Delete(workPath); return; }
                Tidy(workPath, FilePath);
                bytes = new FileInfo(FilePath).Length;
            }
            catch (Exception ex) { Log.Write("recording file: " + ex.Message); }
        }
    }
}
