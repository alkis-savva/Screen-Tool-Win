using System;
using System.Runtime.InteropServices;

namespace ScreenshotTool
{
    /// <summary>One source of sound: 48000 samples a second, stereo. Holds a short queue between the sound card,
    /// which delivers in bursts and at its own speed, and the video, which needs an exact amount.</summary>
    abstract class AudioInput : IDisposable
    {
        public const int Rate = 48000;
        /// <summary>How much is kept waiting in the queue: 60 ms. The recorder writes sound this much later,
        /// which puts it back in step with the picture.</summary>
        public const int Reserve = Rate * 60 / 1000;

        readonly short[] ring = new short[Rate * 2 * 2]; // two seconds
        int start, count;
        bool flowing;

        /// <summary>Fetches what the sound card has ready.</summary>
        public abstract void Poll();
        public virtual void Dispose() { }

        protected void Push(short left, short right)
        {
            if (count == ring.Length / 2) { start = (start + 1) % (ring.Length / 2); count--; }
            int at = (start + count++) % (ring.Length / 2) * 2;
            ring[at] = left; ring[at + 1] = right;
        }

        public void Clear() { count = 0; flowing = false; }

        /// <summary>Adds the next frames to the mix. Where nothing is playing, the mix stays silent.</summary>
        public void MixInto(float[] mix, int frames)
        {
            if (!flowing && count < Reserve) return;
            flowing = true;
            if (count - frames > Reserve * 4) Skip(count - frames - Reserve);
            // The sound card's clock is never exactly the PC's clock. One sample more or less is not audible
            // and keeps the two together for the whole hour.
            else if (count - frames > Reserve + Rate / 50) Skip(1);
            bool repeat = count - frames < Reserve - Rate / 50 && count > frames;
            for (int i = 0; i < frames; i++)
            {
                if (count == 0) { flowing = false; return; }
                mix[i * 2] += ring[start * 2];
                mix[i * 2 + 1] += ring[start * 2 + 1];
                if (repeat) repeat = false; else Skip(1);
            }
        }

        void Skip(int frames) { start = (start + frames) % (ring.Length / 2); count -= frames; }
    }

    /// <summary>What the PC plays, or the microphone. Follows the default device when it changes.</summary>
    class LiveInput : AudioInput
    {
        static readonly Guid EnumeratorId = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        readonly bool microphone;
        IMMDeviceEnumerator devices;
        IAudioClient client;
        IAudioCaptureClient capture;
        string device;
        int checkedAt;

        public LiveInput(bool microphone)
        {
            this.microphone = microphone;
            try { Open(); }
            catch (Exception ex)
            {
                Log.Write((microphone ? "microphone: " : "PC sound: ") + ex.Message);
                throw new InvalidOperationException(microphone
                    ? "The microphone could not be used. Connect one and allow it in Windows Settings > Privacy & security > Microphone, or switch Microphone off."
                    : "The PC sound could not be recorded. Check that speakers or headphones are connected, or switch PC sound off.");
            }
        }

        IMMDevice Default()
        {
            if (devices == null) devices = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumeratorId));
            IMMDevice d;
            devices.GetDefaultAudioEndpoint(microphone ? 1 : 0, 0, out d);
            return d;
        }

        void Open()
        {
            checkedAt = Environment.TickCount;
            IMMDevice d = Default();
            d.GetId(out device);
            Guid iid = typeof(IAudioClient).GUID;
            object o;
            d.Activate(ref iid, 23, IntPtr.Zero, out o);
            client = (IAudioClient)o;
            WaveFormat f = new WaveFormat { Tag = 1, Channels = 2, Rate = Rate, BytesPerSecond = Rate * 4, Block = 4, Bits = 16 };
            // Let Windows convert to our format. Loopback means: record what this output device plays.
            int flags = unchecked((int)0x88000000) | (microphone ? 0 : 0x20000);
            client.Initialize(0, flags, 10000000, 0, ref f, IntPtr.Zero); // one second of buffer
            iid = typeof(IAudioCaptureClient).GUID;
            client.GetService(ref iid, out o);
            capture = (IAudioCaptureClient)o;
            client.Start();
        }

        public override void Poll()
        {
            try
            {
                if (unchecked(Environment.TickCount - checkedAt) > 2000)
                {
                    checkedAt = Environment.TickCount;
                    string now;
                    Default().GetId(out now);
                    if (now != device || client == null) { Close(); Open(); }
                }
                if (capture == null) return;
                int frames;
                for (capture.GetNextPacketSize(out frames); frames > 0; capture.GetNextPacketSize(out frames))
                {
                    IntPtr data; int flags; long position, counter;
                    capture.GetBuffer(out data, out frames, out flags, out position, out counter);
                    bool silent = (flags & 2) != 0;
                    for (int i = 0; i < frames; i++)
                    {
                        int s = silent ? 0 : Marshal.ReadInt32(data, i * 4);
                        Push(unchecked((short)s), unchecked((short)(s >> 16)));
                    }
                    capture.ReleaseBuffer(frames);
                }
            }
            catch (Exception ex) // for example headphones unplugged: silence until there is a device again
            {
                if (client != null) Log.Write((microphone ? "microphone" : "PC sound") + " lost: " + ex.Message);
                Close();
            }
        }

        void Close()
        {
            if (client != null) try { client.Stop(); } catch (Exception) { }
            if (capture != null) Marshal.ReleaseComObject(capture);
            if (client != null) Marshal.ReleaseComObject(client);
            capture = null; client = null;
        }

        public override void Dispose() { Close(); }
    }
}
