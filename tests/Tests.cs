using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace ScreenshotTool
{
    /// <summary>Drives the real overlay with a made-up screen, off the visible desktop.
    /// Never touches the real screen, keyboard, mouse or clipboard.</summary>
    class TestOverlay : Overlay
    {
        public bool Closed_;
        public TestOverlay(int w, int h, Settings s) : this(MakeScreen(w, h), s) { }
        public TestOverlay(Bitmap b, Settings s) : base(b, new Rectangle(-20000, -20000, b.Width, b.Height), s)
        {
            FormClosed += delegate { Closed_ = true; };
            Show();
        }

        static Bitmap MakeScreen(int w, int h)
        {
            // Every pixel says where it came from: red = x, green = y (mod 256), blue = 200.
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) b.SetPixel(x, y, Color.FromArgb(x % 256, y % 256, 200));
            return b;
        }

        public void Drag(int x1, int y1, int x2, int y2)
        {
            OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, x1, y1, 0));
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x1, y1, 0));
            if (Closed_) return; // the press was on a button that closes
            for (int i = 1; i <= 8; i++)
                OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x1 + (x2 - x1) * i / 8, y1 + (y2 - y1) * i / 8, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x2, y2, 0));
        }
        public new void Click(Point p) { Drag(p.X, p.Y, p.X, p.Y); }
        public int Menus;
        protected override void ShowMenu(Point at) { Menus++; }
        protected override void PutOnClipboard(Bitmap bmp, MemoryStream png) { }
        public string CopiedText, Message;
        protected override void PutTextOnClipboard(string text) { CopiedText = text; }
        protected override void ShowMessage(string text) { Message = text; }
        public int Opened;
        protected override void OpenFolder() { Opened++; }
        public int Guides;
        protected override void OpenGuide() { Guides++; }
        public bool Has(string id) { return !actions.Find(delegate(Btn b) { return b.Id == id; }).Rect.IsEmpty; }
        public Rectangle Where(string id) { return actions.Find(delegate(Btn b) { return b.Id == id; }).Rect; }
        public void RightClick(int x, int y)
        {
            OnMouseDown(new MouseEventArgs(MouseButtons.Right, 1, x, y, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Right, 1, x, y, 0));
        }
        public void MenuClosedByClick() { ignoreClick = true; }
        public void Key(Keys k) { OnKeyDown(new KeyEventArgs(k)); }
        public void Type(string s) { foreach (char c in s) OnKeyPress(new KeyPressEventArgs(c)); }
        public void Wheel(int d) { OnMouseWheel(new MouseEventArgs(MouseButtons.None, 0, 0, 0, d)); }
        public void Button(string id) { Click(ButtonCenter(id)); }
        public void Swatch(int i) { Rectangle r = swatches[i].Rect; Click(new Point(r.X + r.Width / 2, r.Y + r.Height / 2)); }
        Point ButtonCenter(string id)
        {
            foreach (Btn b in tools) if (b.Id == id) return Center(b.Rect);
            foreach (Btn b in actions) if (b.Id == id) return Center(b.Rect);
            throw new Exception("no button " + id);
        }
        static Point Center(Rectangle r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }
        public Rectangle Sel { get { return sel; } }
        public int ShapeCount { get { return shapes.Count; } }
        public bool StripsOk()
        {
            Rectangle all = new Rectangle(0, 0, Width, Height);
            bool inside = true;
            foreach (Btn b in actions) inside &= b.Rect.IsEmpty || actionStrip.Contains(b.Rect);
            return inside && (toolStrip.IsEmpty || all.Contains(toolStrip)) && all.Contains(actionStrip) && !toolStrip.IntersectsWith(actionStrip);
        }
        public void Picture(string path)
        {
            using (Bitmap b = new Bitmap(Width, Height))
            {
                DrawToBitmap(b, new Rectangle(0, 0, Width, Height));
                b.Save(path, ImageFormat.Png);
            }
        }
    }

    static partial class Tests
    {
        static int failed, passed;
        static void Check(string what, bool ok)
        {
            if (ok) passed++; else failed++;
            Console.WriteLine((ok ? "ok    " : "FAIL  ") + what);
        }

        static int Summary() { Console.WriteLine(passed + " passed, " + failed + " failed"); return failed; }

        [STAThread]
        static int Main(string[] args)
        {
            string dir = args[0];
            Application.EnableVisualStyles();
            if (args.Length < 2)
            {
                Console.WriteLine("choose a part: main, ui, recorder, hour, live or frame"); return 1;
            }
            if (args[1] != "main") { if (args[1] == "hour") TestHour(dir); else if (args[1] == "live") TestLive(dir); else if (args[1] == "frame") TestFrame(dir); else if (args[1] == "ui") { TestRecordChoice(dir, new Rectangle[0]); TestBar(dir); } else TestRecorder(dir); return Summary(); }
            Settings s = new Settings();
            using (TestOverlay o = new TestOverlay(1200, 800, s))
            {
                o.Picture(Path.Combine(dir, "0-start.png"));
                o.RightClick(500, 400); Check("no menu before an area is selected", o.Menus == 0);
                o.Drag(700, 500, 300, 200); // dragged backwards on purpose
                Check("drag selects exact area", o.Sel == new Rectangle(300, 200, 400, 300));
                using (Bitmap b = o.Render())
                    Check("picture is the selected pixels", b.Size == new Size(400, 300)
                        && b.GetPixel(0, 0).ToArgb() == Color.FromArgb(300 % 256, 200, 200).ToArgb()
                        && b.GetPixel(399, 299).ToArgb() == Color.FromArgb(699 % 256, 499 % 256, 200).ToArgb());
                o.RightClick(500, 400); Check("right-click opens the menu", o.Menus == 1 && o.Sel == new Rectangle(300, 200, 400, 300));
                o.MenuClosedByClick(); o.Drag(50, 50, 90, 90);
                Check("click that closes the menu keeps the area", o.Sel == new Rectangle(300, 200, 400, 300));
                o.Drag(400, 300, 450, 320);
                Check("drag inside moves", o.Sel == new Rectangle(350, 220, 400, 300));
                o.Drag(749, 519, 799, 569);
                Check("corner handle resizes", o.Sel == new Rectangle(350, 220, 450, 350));
                o.Drag(500, 400, -900, 400);
                Check("move stops at the screen edge", o.Sel == new Rectangle(0, 220, 450, 350));
                o.Drag(100, 300, 450, 300);

                Rectangle area = o.Sel;
                o.Button("box"); o.Drag(370, 240, 500, 320);
                Check("drawing does not move the area", o.Sel == area && o.ShapeCount == 1);
                o.Button("arrow"); o.Drag(520, 450, 640, 300);
                o.Button("line"); o.Drag(370, 350, 500, 380);
                o.Button("color"); o.Picture(Path.Combine(dir, "1-palette.png"));
                o.Swatch(4); Check("color picked", s.Color == Color.FromArgb(0, 120, 212));
                o.Button("pen"); o.Drag(380, 420, 480, 480);
                o.Button("marker"); o.Drag(550, 520, 750, 520);
                Check("five drawings", o.ShapeCount == 5);
                int before = s.Size; o.Wheel(120); Check("wheel changes size", s.Size == before + 1);
                o.Button("text"); o.Click(new Point(620, 260));
                o.Type("Hello Γειά\rline 2x\b");
                o.Key(Keys.Enter); Check("Enter while typing does not close", !o.Closed_);
                o.Type("\b"); o.Picture(Path.Combine(dir, "2-drawn.png"));
                o.Click(new Point(620, 400));
                Check("text kept when clicking elsewhere", o.ShapeCount == 6);
                o.Key(Keys.Escape); Check("Esc while typing only cancels the text", !o.Closed_ && o.ShapeCount == 6);
                using (Bitmap b = o.Render()) b.Save(Path.Combine(dir, "3-result.png"));
                foreach (string ext in new string[] { "png", "jpg", "bmp" })
                {
                    string f = Path.Combine(dir, "save." + ext); o.SaveTo(f);
                    using (Image i = Image.FromFile(f)) Check("saves " + ext, i.Size == area.Size);
                }
                o.Drag(50, 50, 90, 90);
                Check("click outside keeps the drawings", o.Sel == area && o.ShapeCount == 6);
                for (int i = 0; i < 6; i++) o.Key(Keys.Control | Keys.Z);
                Check("undo removes all", o.ShapeCount == 0);
                o.Drag(50, 50, 90, 95); Check("drag outside starts again", o.Sel == new Rectangle(50, 50, 40, 45));
                o.Key(Keys.Control | Keys.A); Check("Ctrl+A selects all", o.Sel == new Rectangle(0, 0, 1200, 800));
                Check("buttons on screen for full screen", o.StripsOk());
                o.Picture(Path.Combine(dir, "4-full.png"));
                o.Key(Keys.Escape); Check("Esc closes", o.Closed_);
            }
            using (TestOverlay o = new TestOverlay(1200, 800, new Settings()))
            {
                o.Drag(300, 200, 700, 500);
                o.Button("hide"); o.Click(new Point(350, 250));
                Check("a click alone hides nothing", o.ShapeCount == 0);
                o.Drag(500, 400, 400, 300); // dragged backwards on purpose
                using (Bitmap b = o.Render())
                {
                    bool covered = true;
                    for (int y = 100; y <= 200; y++) for (int x = 100; x <= 200; x++)
                        covered &= b.GetPixel(x, y).ToArgb() == Color.Black.ToArgb();
                    Check("hide covers every pixel completely, edges too", covered);
                    Check("hide leaves the pixels around it alone", b.GetPixel(99, 150).B == 200 && b.GetPixel(201, 150).B == 200
                        && b.GetPixel(150, 99).B == 200 && b.GetPixel(150, 201).B == 200);
                }
                o.Picture(Path.Combine(dir, "5-hide.png"));
                o.Key(Keys.Control | Keys.Z); Check("undo removes the hide block", o.ShapeCount == 0);
                o.Close();
            }
            Rectangle[] spots = { new Rectangle(0, 0, 20, 20), new Rectangle(1170, 0, 30, 20), new Rectangle(0, 770, 30, 30),
                new Rectangle(1170, 770, 30, 30), new Rectangle(0, 300, 1200, 100), new Rectangle(500, 0, 100, 800),
                new Rectangle(0, 0, 1200, 60), new Rectangle(1100, 0, 100, 800), new Rectangle(0, 700, 1200, 100) };
            foreach (Rectangle r in spots)
                using (TestOverlay o = new TestOverlay(1200, 800, new Settings()))
                {
                    o.Drag(r.Left, r.Top, r.Right, r.Bottom);
                    Check("buttons on screen, not overlapping, for " + r, o.Sel == r && o.StripsOk());
                    o.Close();
                }
            TestRecent(dir);
            TestCopyText(dir);
            foreach (bool key in new bool[] { false, true })
                using (TestOverlay o = new TestOverlay(1200, 800, new Settings()))
                {
                    o.Drag(300, 200, 700, 500);
                    if (key) o.Key(Keys.Control | Keys.H);
                    else { o.Picture(Path.Combine(dir, "7-history.png")); o.Button("history"); }
                    Check((key ? "Ctrl+H" : "History button") + " opens the folder and closes", o.Opened == 1 && o.Closed_);
                }
            TestRecordChoice(dir, spots);
            return Summary();
        }

        static TestOverlay WithText(string text, int px, Color ink, Color paper)
        {
            Bitmap b = new Bitmap(1200, 800, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(b))
            using (Font f = new Font("Segoe UI", px, GraphicsUnit.Pixel))
            using (Brush i = new SolidBrush(ink))
            {
                g.Clear(paper);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.DrawString(text, f, i, 320, 220);
            }
            TestOverlay o = new TestOverlay(b, new Settings());
            o.Drag(300, 200, 900, 350);
            return o;
        }

        static void TestCopyText(string dir)
        {
            Check("Greek with some English counts as Greek", Ocr.IsGreek("Το Windows Update απέτυχε"));
            Check("English with one misread letter does not", !Ocr.IsGreek("for int i = \u0398; i < items.Length; total += items"));
            Check("Greek letters that look Latin do not count", !Ocr.IsGreek("\u03A4\u0391\u03A7 ID"));
            Check("no letters is not Greek", !Ocr.IsGreek("12:30"));

            string en = "Meeting moved to Thursday at 14:30, room 208.\nPlease send the invoice to maria.k@example.com";
            string el = "Η συνάντηση μεταφέρθηκε για την Πέμπτη στις 14:30.\nΠαρακαλώ στείλτε το τιμολόγιο.";
            using (TestOverlay o = WithText(en, 16, Color.Black, Color.White))
            {
                o.Picture(Path.Combine(dir, "6-copytext.png"));
                o.Button("copytext");
                Check("button copies English text and closes", o.CopiedText == en.Replace("\n", "\r\n") && o.Closed_);
            }
            if (!Ocr.GreekInstalled) Console.WriteLine("skip  Greek text, its recognition is not installed in Windows");
            else using (TestOverlay o = WithText(el, 12, Color.Gainsboro, Color.FromArgb(30, 30, 30)))
            {
                o.Key(Keys.Control | Keys.T);
                Check("Ctrl+T copies small Greek text on a dark background", o.CopiedText == el.Replace("\n", "\r\n") && o.Closed_);
            }
            using (TestOverlay o = WithText("Password: hunter2", 24, Color.Black, Color.White))
            {
                o.Button("hide"); o.Drag(310, 210, 890, 340);
                o.Key(Keys.Control | Keys.T);
                Check("hidden text is not copied, and you are told there is none", o.CopiedText == null && o.Message != null && !o.Closed_);
                o.Close();
            }
            using (TestOverlay o = WithText(en, 16, Color.Black, Color.White))
            {
                o.Key(Keys.Control | Keys.A); o.Key(Keys.Control | Keys.T);
                Check("works on the whole screen", o.CopiedText != null && o.CopiedText.Contains("room 208"));
            }
            using (Bitmap wide = new Bitmap(11000, 60))
            {
                bool ok = true;
                try { Ocr.Read(wide); } catch (Exception) { ok = false; }
                Check("very wide pictures do not fail", ok);
            }
        }

        static void TestRecent(string dir)
        {
            string folder = Path.Combine(dir, "recent-test");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            DateTime t = new DateTime(2026, 1, 2, 3, 4, 5);
            Recent.Keep(folder, new byte[] { 7, 8 }, t);
            string first = Path.Combine(folder, "Screenshot 2026-01-02 03-04-05-000.png");
            Check("recent picture is written under its date", File.Exists(first) && File.ReadAllBytes(first).Length == 2);

            Directory.CreateDirectory(folder);
            string own = Path.Combine(folder, "My picture.png"), named = Path.Combine(folder, "Screenshot 2020-01-01 of my cat.png");
            File.WriteAllText(own, "x"); File.WriteAllText(named, "x");
            for (int i = 1; i <= Recent.Limit; i++) Recent.Keep(folder, new byte[] { 1 }, t.AddSeconds(i));
            Check("only the newest are kept", !File.Exists(first)
                && File.Exists(Path.Combine(folder, "Screenshot 2026-01-02 03-04-06-000.png"))
                && Directory.GetFiles(folder).Length == Recent.Limit + 2);
            Check("your own files in the folder are never deleted", File.Exists(own) && File.Exists(named));

            string blocked = Path.Combine(dir, "blocked"); File.WriteAllText(blocked, "a file where the folder should be");
            bool quiet = true;
            try { Recent.Keep(blocked, new byte[] { 1 }, t); } catch (Exception) { quiet = false; }
            Check("a folder that cannot be written does not disturb copying", quiet);

            // The test exe runs from the temp folder, so this is not the real folder.
            if (Directory.Exists(Recent.Folder)) Directory.Delete(Recent.Folder, true);
            foreach (bool keep in new bool[] { false, true })
            {
                Settings s = new Settings(); s.KeepRecent = keep;
                using (TestOverlay o = new TestOverlay(1200, 800, s))
                {
                    o.Drag(300, 200, 700, 500);
                    o.Button("hide"); o.Drag(400, 300, 500, 400);
                    o.Key(Keys.Control | Keys.C);
                    string[] files = Directory.Exists(Recent.Folder) ? Directory.GetFiles(Recent.Folder) : new string[0];
                    if (!keep) { Check("copy keeps nothing when switched off", o.Closed_ && files.Length == 0); continue; }
                    Check("copy keeps one picture", o.Closed_ && files.Length == 1);
                    if (files.Length != 1) continue;
                    using (Bitmap b = new Bitmap(files[0]))
                        Check("kept picture is the selected area with private details hidden", b.Size == new Size(400, 300)
                            && b.GetPixel(150, 150).ToArgb() == Color.Black.ToArgb() && b.GetPixel(10, 10).B == 200);
                }
            }

            string ini = Path.ChangeExtension(Application.ExecutablePath, ".ini");
            File.WriteAllText(ini, "size=4");
            Check("recent pictures are on with settings from an older version", Settings.Load().KeepRecent);
            Settings off = new Settings(); off.KeepRecent = false; off.Save();
            Check("switching recent pictures off is remembered", !Settings.Load().KeepRecent);
            File.Delete(ini);
        }
    }
}
