using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ScreenshotTool
{
    /// <summary>Turns the crash-safe MP4 written while recording (many small pieces) into a normal one.
    /// Windows leaves the start times out of the pieces, so players have to guess and stutter. A normal MP4 has one
    /// index for everything. The index is added at the end and the video itself stays where it is, so this takes
    /// a moment even for gigabytes.</summary>
    static class Mp4
    {
        class Track
        {
            public uint Id;
            public byte[] Header, MediaHeader, Handler, SampleDescription, Dinf, MediaInfo; // whole boxes, as recorded
            public string MediaInfoType;
            public uint TimeScale;
            public long Duration;
            public readonly List<uint> Durations = new List<uint>(), Sizes = new List<uint>(), KeyFrames = new List<uint>();
            public readonly List<long> Chunks = new List<long>();
            public readonly List<uint> PerChunk = new List<uint>();
        }

        struct Box { public string Type; public long At, Size; public long Body { get { return At + 8; } } public long End { get { return At + Size; } } }

        /// <summary>Throws when the file is not such a recording. It is then left as it was.</summary>
        public static void Finish(string path)
        {
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 65536))
            {
                List<Track> tracks = new List<Track>();
                List<long> replaced = new List<long>();
                byte[] movie = null;
                long at = 0, end = 0;
                Box piece = new Box();
                while (at + 8 <= f.Length)
                {
                    Box b = Next(f, at);
                    if (b.Size < 8 || b.End > f.Length) break; // cut off by a crash
                    if (b.Type == "moov") { ReadMovie(Load(f, b), tracks, out movie); replaced.Add(b.At); end = b.End; }
                    else if (b.Type == "moof") piece = b;
                    else if (b.Type == "mdat" && piece.Size > 0)
                    {
                        ReadPiece(Load(f, piece), tracks, b);
                        replaced.Add(piece.At);
                        piece = new Box();
                        end = b.End;
                    }
                    at = b.End;
                }
                if (movie == null || replaced.Count < 2) throw new InvalidDataException("nothing was recorded");

                byte[] index = Index(movie, tracks);
                f.SetLength(end);
                f.Position = end;
                f.Write(index, 0, index.Length);
                f.Flush(true);
                // Only now that the new index is safely on the disk, switch the old ones off.
                byte[] free = Encoding.ASCII.GetBytes("free");
                foreach (long p in replaced) { f.Position = p + 4; f.Write(free, 0, 4); }
            }
        }

        // ---------------------------------------------------------------- reading

        static uint U32(byte[] b, long i) { return (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]); }
        static long U64(byte[] b, long i) { return (long)U32(b, i) << 32 | U32(b, i + 4); }

        static Box Next(Stream f, long at)
        {
            byte[] h = new byte[16];
            f.Position = at;
            int n = f.Read(h, 0, 16);
            Box b = new Box { At = at, Size = U32(h, 0), Type = Encoding.ASCII.GetString(h, 4, 4) };
            if (b.Size == 1 && n == 16) b.Size = U64(h, 8);
            return b;
        }

        static byte[] Load(Stream f, Box b)
        {
            byte[] d = new byte[b.Size];
            f.Position = b.At;
            for (int n = 0; n < d.Length; )
            {
                int got = f.Read(d, n, d.Length - n);
                if (got == 0) throw new EndOfStreamException();
                n += got;
            }
            return d;
        }

        /// <summary>The boxes inside a box that starts at the given place.</summary>
        static IEnumerable<Box> Inside(byte[] d, long at)
        {
            long end = at + U32(d, at);
            for (long i = at + 8; i + 8 <= end; )
            {
                Box b = new Box { At = i, Size = U32(d, i), Type = Encoding.ASCII.GetString(d, (int)i + 4, 4) };
                if (b.Size < 8 || b.End > end) throw new InvalidDataException("damaged box " + b.Type);
                yield return b;
                i = b.End;
            }
        }

        static byte[] Cut(byte[] d, Box b) { byte[] r = new byte[b.Size]; Array.Copy(d, b.At, r, 0, b.Size); return r; }

        static void ReadMovie(byte[] d, List<Track> tracks, out byte[] movie)
        {
            movie = null;
            foreach (Box b in Inside(d, 0))
            {
                if (b.Type == "mvhd") movie = Cut(d, b);
                if (b.Type != "trak") continue;
                Track t = new Track();
                foreach (Box c in Inside(d, b.At))
                {
                    if (c.Type == "tkhd") { t.Header = Cut(d, c); t.Id = U32(t.Header, t.Header[8] == 1 ? 28 : 20); }
                    if (c.Type != "mdia") continue;
                    foreach (Box m in Inside(d, c.At))
                    {
                        if (m.Type == "mdhd") { t.MediaHeader = Cut(d, m); t.TimeScale = U32(t.MediaHeader, t.MediaHeader[8] == 1 ? 28 : 20); }
                        if (m.Type == "hdlr") t.Handler = Cut(d, m);
                        if (m.Type != "minf") continue;
                        foreach (Box i in Inside(d, m.At))
                        {
                            if (i.Type == "vmhd" || i.Type == "smhd") { t.MediaInfo = Cut(d, i); t.MediaInfoType = i.Type; }
                            if (i.Type == "dinf") t.Dinf = Cut(d, i);
                            if (i.Type == "stbl") foreach (Box s in Inside(d, i.At)) if (s.Type == "stsd") t.SampleDescription = Cut(d, s);
                        }
                    }
                }
                tracks.Add(t);
            }
        }

        static void ReadPiece(byte[] d, List<Track> tracks, Box data)
        {
            foreach (Box b in Inside(d, 0))
            {
                if (b.Type != "traf") continue;
                Track t = null;
                long start = 0;
                foreach (Box c in Inside(d, b.At))
                {
                    uint flags = U32(d, c.Body) & 0xFFFFFF;
                    if (c.Type == "tfhd")
                    {
                        uint id = U32(d, c.Body + 4);
                        t = tracks.Find(delegate(Track x) { return x.Id == id; });
                        if ((flags & 1) == 0 || t == null) throw new InvalidDataException("unknown kind of piece");
                        start = U64(d, c.Body + 8);
                    }
                    if (c.Type != "trun") continue;
                    if (flags != 0xF01) throw new InvalidDataException("unknown kind of index"); // offset; time, size, flags and shift of each
                    uint count = U32(d, c.Body + 4);
                    long offset = start + (int)U32(d, c.Body + 8), i = c.Body + 12, size = 0;
                    if (count == 0) continue;
                    for (uint n = 0; n < count; n++, i += 16)
                    {
                        if (U32(d, i + 12) != 0) throw new InvalidDataException("pictures are not in order");
                        t.Durations.Add(U32(d, i));
                        t.Duration += U32(d, i);
                        t.Sizes.Add(U32(d, i + 4));
                        size += U32(d, i + 4);
                        if ((U32(d, i + 8) & 0x10000) == 0) t.KeyFrames.Add((uint)t.Sizes.Count);
                    }
                    if (offset < data.Body || offset + size > data.End) throw new InvalidDataException("data is not where it should be");
                    t.Chunks.Add(offset);
                    t.PerChunk.Add(count);
                }
            }
        }

        // ---------------------------------------------------------------- writing

        class Writer
        {
            readonly MemoryStream s = new MemoryStream();
            public void U32(long v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
            public void Raw(byte[] b) { s.Write(b, 0, b.Length); }
            public long Open(string type) { long at = s.Position; U32(0); Raw(Encoding.ASCII.GetBytes(type)); return at; }
            public long OpenFull(string type) { long at = Open(type); U32(0); return at; }
            public void Close(long at) { long end = s.Position; s.Position = at; U32(end - at); s.Position = end; }
            public byte[] Done() { return s.ToArray(); }
        }

        static void SetDuration(byte[] header, int place0, int place1, long value)
        {
            bool wide = header[8] == 1; // version 1 has 64-bit times
            int at = wide ? place1 + 4 : place0;
            for (int i = 0; i < 4; i++) header[at + i] = (byte)(value >> (24 - i * 8));
        }

        static byte[] Index(byte[] movie, List<Track> tracks)
        {
            uint scale = U32(movie, movie[8] == 1 ? 28 : 20);
            long longest = 0;
            tracks = tracks.FindAll(delegate(Track t) { return t.Sizes.Count > 0; });
            foreach (Track t in tracks) longest = Math.Max(longest, t.Duration * scale / t.TimeScale);
            SetDuration(movie, 24, 32, longest);

            Writer w = new Writer();
            long moov = w.Open("moov");
            w.Raw(movie);
            foreach (Track t in tracks)
            {
                SetDuration(t.Header, 28, 36, t.Duration * scale / t.TimeScale);
                SetDuration(t.MediaHeader, 24, 32, t.Duration);
                long trak = w.Open("trak");
                w.Raw(t.Header);
                long mdia = w.Open("mdia");
                w.Raw(t.MediaHeader);
                w.Raw(t.Handler);
                long minf = w.Open("minf");
                w.Raw(t.MediaInfo);
                w.Raw(t.Dinf);
                long stbl = w.Open("stbl");
                w.Raw(t.SampleDescription);

                long box = w.OpenFull("stts"); // how long each sample lasts, equal ones together
                List<uint[]> runs = Runs(t.Durations);
                w.U32(runs.Count);
                foreach (uint[] r in runs) { w.U32(r[2]); w.U32(r[0]); }
                w.Close(box);

                if (t.MediaInfoType == "vmhd")
                {
                    box = w.OpenFull("stss"); // where a player can jump to
                    w.U32(t.KeyFrames.Count);
                    foreach (uint k in t.KeyFrames) w.U32(k);
                    w.Close(box);
                }

                box = w.OpenFull("stsc"); // samples in each piece
                runs = Runs(t.PerChunk);
                w.U32(runs.Count);
                foreach (uint[] r in runs) { w.U32(r[1] + 1); w.U32(r[0]); w.U32(1); }
                w.Close(box);

                box = w.OpenFull("stsz");
                w.U32(0);
                w.U32(t.Sizes.Count);
                foreach (uint s in t.Sizes) w.U32(s);
                w.Close(box);

                box = w.OpenFull("co64"); // where each piece is
                w.U32(t.Chunks.Count);
                foreach (long c in t.Chunks) { w.U32(c >> 32); w.U32(c); }
                w.Close(box);

                w.Close(stbl); w.Close(minf); w.Close(mdia); w.Close(trak);
            }
            w.Close(moov);
            return w.Done();
        }

        /// <summary>Equal neighbours: value, index of the first, how many.</summary>
        static List<uint[]> Runs(List<uint> values)
        {
            List<uint[]> runs = new List<uint[]>();
            for (int i = 0; i < values.Count; i++)
                if (runs.Count > 0 && runs[runs.Count - 1][0] == values[i]) runs[runs.Count - 1][2]++;
                else runs.Add(new uint[] { values[i], (uint)i, 1 });
            return runs;
        }
    }
}
