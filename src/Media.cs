using System;
using System.Runtime.InteropServices;

namespace ScreenshotTool
{
    // The parts of Windows Media Foundation (video) and WASAPI (sound) that the recorder needs.
    // The order of the methods is the order in memory. "Slot" methods are there only to keep the places.

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void Slot0(); void Slot1(); void Slot2(); void Slot3(); void Slot4(); void Slot5(); void Slot6(); void Slot7(); void Slot8(); void Slot9(); void Slot10(); void Slot11(); void Slot12(); void Slot13(); void Slot14(); void Slot15(); void Slot16(); void Slot17();
        void SetUINT32(ref Guid key, int value); void SetUINT64(ref Guid key, long value); void Slot20(); void SetGUID(ref Guid key, ref Guid value);
        void Slot22(); void Slot23(); void Slot24(); void Slot25(); void Slot26(); void Slot27(); void Slot28(); void Slot29();
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaType
    {
        void Slot0(); void Slot1(); void Slot2(); void Slot3(); void Slot4(); void Slot5(); void Slot6(); void Slot7(); void Slot8(); void Slot9(); void Slot10(); void Slot11(); void Slot12(); void Slot13(); void Slot14(); void Slot15(); void Slot16(); void Slot17();
        void SetUINT32(ref Guid key, int value); void SetUINT64(ref Guid key, long value); void Slot20(); void SetGUID(ref Guid key, ref Guid value);
        void Slot22(); void Slot23(); void Slot24(); void Slot25(); void Slot26(); void Slot27(); void Slot28(); void Slot29();
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void Slot0(); void Slot1(); void Slot2(); void Slot3(); void Slot4(); void Slot5(); void Slot6(); void Slot7(); void Slot8(); void Slot9(); void Slot10(); void Slot11(); void Slot12(); void Slot13(); void Slot14(); void Slot15(); void Slot16(); void Slot17();
        void SetUINT32(ref Guid key, int value); void SetUINT64(ref Guid key, long value); void Slot20(); void SetGUID(ref Guid key, ref Guid value);
        void Slot22(); void Slot23(); void Slot24(); void Slot25(); void Slot26(); void Slot27(); void Slot28(); void Slot29();
        void GetSampleFlags(out int flags); void SetSampleFlags(int flags);
        void GetSampleTime(out long time); void SetSampleTime(long time);
        void GetSampleDuration(out long time); void SetSampleDuration(long time);
        void GetBufferCount(out int count); void GetBufferByIndex(int index, out IMFMediaBuffer buffer);
        void ConvertToContiguousBuffer(out IMFMediaBuffer buffer); void AddBuffer(IMFMediaBuffer buffer);
    }

    [ComImport, Guid("045FA593-8799-42b8-BC8D-8968C6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer
    {
        void Lock(out IntPtr data, out int max, out int current); void Unlock();
        void GetCurrentLength(out int length); void SetCurrentLength(int length);
    }

    [ComImport, Guid("3137f1cd-fe5e-4805-a5d8-fb477448cb3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSinkWriter
    {
        void AddStream(IMFMediaType type, out int stream);
        void SetInputMediaType(int stream, IMFMediaType type, IMFAttributes options);
        void BeginWriting();
        void WriteSample(int stream, IMFSample sample);
        void SendStreamTick(int stream, long time); void PlaceMarker(int stream, IntPtr context);
        void NotifyEndOfSegment(int stream); void Flush(int stream);
        void DoFinalize();
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        void Activate(ref Guid iid, int context, IntPtr options, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void OpenPropertyStore(int access, out IntPtr store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        void Initialize(int mode, int flags, long buffer, long period, ref WaveFormat format, IntPtr session);
        void GetBufferSize(out int frames); void GetStreamLatency(out long latency); void GetCurrentPadding(out int frames);
        void IsFormatSupported(int mode, IntPtr format, out IntPtr closest); void GetMixFormat(out IntPtr format);
        void GetDevicePeriod(out long usual, out long shortest);
        void Start(); void Stop(); void Reset(); void SetEventHandle(IntPtr handle);
        void GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        void GetBuffer(out IntPtr data, out int frames, out int flags, out long position, out long counter);
        void ReleaseBuffer(int frames);
        void GetNextPacketSize(out int frames);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    struct WaveFormat { public short Tag, Channels; public int Rate, BytesPerSecond; public short Block, Bits, Extra; }

    static class Mf
    {
        [DllImport("mfplat.dll", PreserveSig = false)] public static extern void MFStartup(int version, int flags);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateAttributes(out IMFAttributes a, int size);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMediaType(out IMFMediaType type);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateSample(out IMFSample sample);
        [DllImport("mfplat.dll", PreserveSig = false)] static extern void MFCreateMemoryBuffer(int size, out IMFMediaBuffer buffer);
        [DllImport("mfreadwrite.dll", PreserveSig = false, CharSet = CharSet.Unicode)]
        static extern void MFCreateSinkWriterFromURL(string url, IntPtr stream, IMFAttributes options, out IMFSinkWriter writer);
        [DllImport("kernel32.dll")] static extern void CopyMemory(IntPtr to, IntPtr from, IntPtr size);

        static Guid Major = new Guid("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Subtype = new Guid("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"),
            BitRate = new Guid("20332624-fb0d-4d9e-bd0d-cbf6786c102e"), Interlace = new Guid("e2724bb8-e676-4806-b4b2-a8d6efb44ccd"),
            FrameSize = new Guid("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new Guid("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
            PixelShape = new Guid("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6"), Stride = new Guid("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"),
            Channels = new Guid("37e48bf5-645e-4c5b-89de-ada9e29b696a"), SampleRate = new Guid("5faeeae7-0290-4c31-9e8a-c534f68d9dba"),
            BytesPerSecond = new Guid("1aab75c8-cfef-451c-ab95-ac034b8e1731"), Block = new Guid("322de230-9eeb-43bd-ab7a-ff412251541d"),
            BPictures = new Guid("8d390aac-dc5c-4200-b57f-814d04babab2"), KeyDistance = new Guid("95f31b26-95a4-41aa-9303-246a7fc6eef1"),
            Bits = new Guid("f2deb57f-40fa-4764-aa33-ed4f2d1ff669"),
            Hardware = new Guid("a634a91c-822b-41b9-a494-4de4643612b0"), Container = new Guid("150ff23f-4abc-478b-ac4f-e1916fba1cca"),
            FragmentedMp4 = new Guid("9ba876f1-419f-4b77-a1e0-35959d9d4004");
        static readonly Guid Video = new Guid("73646976-0000-0010-8000-00AA00389B71"), Audio = new Guid("73647561-0000-0010-8000-00AA00389B71"),
            H264 = new Guid("34363248-0000-0010-8000-00AA00389B71"), Rgb32 = new Guid("00000016-0000-0010-8000-00AA00389B71"),
            Aac = new Guid("00001610-0000-0010-8000-00AA00389B71"), Pcm = new Guid("00000001-0000-0010-8000-00AA00389B71");

        /// <summary>An MP4 that is written in short pieces, so what was recorded survives a crash or power cut.</summary>
        public static IMFSinkWriter CreateWriter(string path, bool hardware)
        {
            IMFAttributes a; MFCreateAttributes(out a, 2);
            a.SetUINT32(ref Hardware, hardware ? 1 : 0);
            a.SetGUID(ref Container, ref FragmentedMp4);
            IMFSinkWriter writer; MFCreateSinkWriterFromURL(path, IntPtr.Zero, a, out writer);
            return writer;
        }

        static IMFMediaType NewType(Guid major, Guid subtype)
        {
            IMFMediaType t; MFCreateMediaType(out t);
            t.SetGUID(ref Major, ref major); t.SetGUID(ref Subtype, ref subtype);
            return t;
        }

        static IMFMediaType VideoType(Guid subtype, int width, int height, int fps)
        {
            IMFMediaType t = NewType(Video, subtype);
            t.SetUINT32(ref Interlace, 2); // progressive
            t.SetUINT64(ref FrameSize, ((long)width << 32) | (uint)height);
            t.SetUINT64(ref FrameRate, ((long)fps << 32) | 1);
            t.SetUINT64(ref PixelShape, (1L << 32) | 1);
            return t;
        }

        static IMFMediaType AudioType(Guid subtype, int bytesPerSecond)
        {
            IMFMediaType t = NewType(Audio, subtype);
            t.SetUINT32(ref Channels, 2); t.SetUINT32(ref SampleRate, AudioInput.Rate); t.SetUINT32(ref Bits, 16);
            t.SetUINT32(ref BytesPerSecond, bytesPerSecond);
            return t;
        }

        public static int AddVideo(IMFSinkWriter writer, int width, int height, int fps, int bitRate)
        {
            int stream;
            IMFMediaType to = VideoType(H264, width, height, fps), from = VideoType(Rgb32, width, height, fps);
            to.SetUINT32(ref BitRate, bitRate);
            writer.AddStream(to, out stream);
            from.SetUINT32(ref Stride, width * 4); // positive: the top row comes first
            // No B-frames: pictures stay in order, which Mp4.Finish needs.
            IMFAttributes options; MFCreateAttributes(out options, 2);
            options.SetUINT32(ref BPictures, 0);
            options.SetUINT32(ref KeyDistance, fps * 2);
            writer.SetInputMediaType(stream, from, options);
            return stream;
        }

        public static int AddAudio(IMFSinkWriter writer, int bitRate)
        {
            int stream;
            IMFMediaType from = AudioType(Pcm, AudioInput.Rate * 4);
            from.SetUINT32(ref Block, 4);
            writer.AddStream(AudioType(Aac, bitRate / 8), out stream);
            writer.SetInputMediaType(stream, from, null);
            return stream;
        }

        /// <summary>Times are in seconds.</summary>
        public static void Write(IMFSinkWriter writer, int stream, IntPtr data, int size, double time, double duration)
        {
            IMFMediaBuffer buffer; MFCreateMemoryBuffer(size, out buffer);
            IMFSample sample = null;
            try
            {
                IntPtr to; int max, current;
                buffer.Lock(out to, out max, out current);
                CopyMemory(to, data, (IntPtr)size);
                buffer.Unlock();
                buffer.SetCurrentLength(size);
                MFCreateSample(out sample);
                sample.AddBuffer(buffer);
                sample.SetSampleTime((long)(time * 1e7));
                sample.SetSampleDuration((long)(duration * 1e7));
                writer.WriteSample(stream, sample);
            }
            finally // release now, these are megabytes each
            {
                if (sample != null) Marshal.ReleaseComObject(sample);
                Marshal.ReleaseComObject(buffer);
            }
        }
    }
}
