using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace ScreenshotTool
{
    /// <summary>The frozen, dimmed picture of the screen on which you select an area and draw.
    /// Client coordinates are the same as screenshot pixels.</summary>
    class Overlay : Form
    {
        enum Mode { Idle, Selecting, Moving, Resizing, Drawing }

        static readonly Color[] Palette = {
            Color.FromArgb(232, 17, 35), Color.FromArgb(255, 140, 0), Color.FromArgb(255, 222, 0),
            Color.FromArgb(16, 170, 60), Color.FromArgb(0, 120, 212), Color.FromArgb(136, 60, 200),
            Color.White, Color.Black };

        readonly Bitmap screen, dimmed;
        readonly Settings settings;
        readonly Theme theme = Theme.FromWindows();
        readonly bool recordingNow;
        bool record; // the choice between a screenshot and a recording
        Btn focus; // moved with Tab

        /// <summary>Set when a recording should start: the area, in screen coordinates.</summary>
        public Rectangle? RecordArea { get; private set; }

        protected readonly List<Btn> tools = new List<Btn>(), actions = new List<Btn>(), swatches = new List<Btn>();
        protected readonly List<Shape> shapes = new List<Shape>();

        protected Rectangle sel;
        Mode mode = Mode.Idle;
        Tool tool = Tool.None;
        Shape current;
        Point anchor;
        Rectangle startSel;
        int handle = -1;
        Btn hover;
        bool paletteOpen;
        protected Rectangle toolStrip, actionStrip, paletteStrip;
        Rectangle lastDirty;
        float scale = 1f;
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        protected bool ignoreClick;

        /// <summary>Takes ownership of the bitmap. Bounds are in real screen pixels.</summary>
        public Overlay(Bitmap screen, Rectangle bounds, Settings settings, bool recordingNow = false)
        {
            this.screen = screen;
            this.settings = settings;
            this.recordingNow = recordingNow;
            dimmed = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dimmed))
            {
                Rectangle all = new Rectangle(0, 0, screen.Width, screen.Height);
                g.DrawImage(screen, all, all, GraphicsUnit.Pixel);
                using (Brush b = new SolidBrush(Color.FromArgb(120, 0, 0, 0))) g.FillRectangle(b, all);
            }

            tools.Add(new Btn("pen", "Pen", Tool.Pen));
            tools.Add(new Btn("line", "Line", Tool.Line));
            tools.Add(new Btn("arrow", "Arrow", Tool.Arrow));
            tools.Add(new Btn("box", "Rectangle", Tool.Box));
            tools.Add(new Btn("marker", "Highlighter", Tool.Marker));
            tools.Add(new Btn("text", "Text", Tool.Text));
            tools.Add(new Btn("hide", "Hide private details", Tool.Hide));
            tools.Add(new Btn("color", "Color", Tool.None));
            tools.Add(new Btn("undo", "Undo (Ctrl+Z)", Tool.None));
            actions.Add(new Btn("modeshot", "Take a screenshot of the area (Ctrl+R switches)", Look.Choice, "\uE722", "Screenshot", 112));
            actions.Add(new Btn("moderec", "Record a video of the area (Ctrl+R switches)", Look.Choice, "\uE714", "Record", 88));
            actions.Add(new Btn("copy", "Copy the picture (Ctrl+C or Enter)", Look.Primary, "\uE8C8", "Copy", 84));
            actions.Add(new Btn("copytext", "Copy the text in the picture (Ctrl+T)", Tool.None));
            actions.Add(new Btn("save", "Save as a file (Ctrl+S)", Tool.None));
            for (int i = 0; i < Quality.Names.Length; i++)
                actions.Add(new Btn("q" + i, new string[] { "Smallest file, fine for simple guides", "Good for most recordings", "Sharpest picture, largest file" }[i],
                    Look.Choice, null, Quality.Names[i], new int[] { 48, 68, 52 }[i]));
            actions.Add(new Btn("pcsound", "Record what the PC plays", Look.Switch, null, null, 124));
            actions.Add(new Btn("mic", "Record your voice", Look.Switch, null, null, 134));
            actions.Add(new Btn("start", "Start after a 3 second countdown (Enter)", Look.Danger, "\uE7C8", "Start recording", 148));
            actions.Add(new Btn("history", null, Tool.None));
            actions.Add(new Btn("help", "How to use (F1)", Tool.None));
            actions.Add(new Btn("close", "Close (Esc)", Tool.None));
            foreach (Color c in Palette)
            {
                Btn b = new Btn("swatch", null, Tool.None);
                b.Swatch = c;
                swatches.Add(b);
            }

            AddMenuItem("Copy", "Ctrl+C", CopyAndClose);
            AddMenuItem("Copy text", "Ctrl+T", CopyTextAndClose);
            AddMenuItem("Save", "Ctrl+S", SaveAndClose);
            AddMenuItem("History", "Ctrl+H", OpenHistoryAndClose);
            AddMenuItem("How to use", "F1", delegate { OpenGuide(); });
            // The click that closes the menu should do only that, not start a new area or drawing.
            menu.Closing += delegate(object s, ToolStripDropDownClosingEventArgs e)
            {
                ignoreClick = e.CloseReason == ToolStripDropDownCloseReason.AppClicked;
            };

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            Text = "Screen Tool Win";
            Cursor = Cursors.Cross;
            Bounds = bounds;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { screen.Dispose(); dimmed.Dispose(); menu.Dispose(); }
            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- result

        /// <summary>The selected area with the drawings on it.</summary>
        public Bitmap Render()
        {
            Bitmap result = new Bitmap(sel.Width, sel.Height, PixelFormat.Format24bppRgb);
            using (Graphics g = Graphics.FromImage(result))
            {
                g.DrawImage(screen, new Rectangle(0, 0, sel.Width, sel.Height), sel, GraphicsUnit.Pixel);
                g.TranslateTransform(-sel.X, -sel.Y);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (Shape s in shapes) s.Draw(g);
            }
            return result;
        }

        bool HasSelection { get { return sel.Width > 0 && sel.Height > 0; } }

        void CopyAndClose()
        {
            if (!HasSelection) return;
            FinishShape();
            try
            {
                using (Bitmap bmp = Render())
                using (MemoryStream png = new MemoryStream())
                {
                    bmp.Save(png, ImageFormat.Png);
                    PutOnClipboard(bmp, png);
                    if (settings.KeepRecent) Recent.Keep(Recent.Folder, png.ToArray(), DateTime.Now);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not copy the screenshot, because another program is using the clipboard. "
                    + "Try again.\n\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Close();
        }

        void CopyTextAndClose()
        {
            if (!HasSelection) return;
            FinishShape();
            InvalidateUi();
            string text;
            try { using (Bitmap bmp = Render()) text = Ocr.Read(bmp); }
            catch (Exception ex)
            {
                Log.Write("could not read text: " + ex);
                ShowMessage("Could not read the text.\n\n" + ex.Message);
                return;
            }
            if (text.Length == 0) { ShowMessage("No text was found in the selected area."); return; }
            try { PutTextOnClipboard(text); }
            catch (Exception ex)
            {
                ShowMessage("Could not copy the text, because another program is using the clipboard. Try again.\n\n" + ex.Message);
                return;
            }
            Close();
        }

        protected virtual void PutOnClipboard(Bitmap bmp, MemoryStream png)
        {
            DataObject data = new DataObject();
            data.SetData(DataFormats.Bitmap, true, bmp);
            data.SetData("PNG", false, png);
            Clipboard.SetDataObject(data, true, 10, 50);
        }

        protected virtual void PutTextOnClipboard(string text) { Clipboard.SetDataObject(text, true, 10, 50); }

        void OpenHistoryAndClose()
        {
            try { OpenFolder(); }
            catch (Exception ex) { ShowMessage("Could not open the folder.\n\n" + ex.Message); return; }
            Close(); // it covers the whole screen, so the folder would open behind it
        }

        protected virtual void OpenFolder()
        {
            if (record) Recent.Open(Recorder.Folder); else Recent.Open(Recent.Folder);
        }

        protected virtual void OpenGuide()
        {
            using (Guide g = new Guide(record ? 2 : 0)) { g.TopMost = true; g.ShowDialog(this); }
        }

        void SetRecord(bool on)
        {
            FinishShape();
            paletteOpen = false;
            record = on;
            focus = null;
            InvalidateUi();
        }

        void StartRecording()
        {
            if (!HasSelection) return;
            Size min = Recorder.Smallest, max = Recorder.Largest;
            if (recordingNow) { ShowMessage("A recording is already running. Stop it before you start another one."); return; }
            if (sel.Width < min.Width || sel.Height < min.Height)
            {
                ShowMessage("This area is too small to record. Make it at least " + min.Width + " × " + min.Height + ".");
                return;
            }
            if (sel.Width > max.Width || sel.Height > max.Height)
            {
                ShowMessage("This area is too large to record. Make it at most " + max.Width + " × " + max.Height + ", for example one monitor.");
                return;
            }
            RecordArea = new Rectangle(Left + sel.X, Top + sel.Y, sel.Width, sel.Height);
            Close();
        }

        protected virtual void ShowMessage(string text)
        {
            MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        void SaveAndClose()
        {
            if (!HasSelection) return;
            FinishShape();
            InvalidateUi();
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "PNG image|*.png|JPEG image|*.jpg|Bitmap|*.bmp";
                d.DefaultExt = "png";
                d.AddExtension = true;
                d.FileName = "Screenshot " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
                d.InitialDirectory = Directory.Exists(settings.SaveFolder) ? settings.SaveFolder
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try { SaveTo(d.FileName); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not save the screenshot.\n\n" + ex.Message, Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                settings.SaveFolder = Path.GetDirectoryName(d.FileName);
                settings.Save();
            }
            Close();
        }

        public void SaveTo(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            using (Bitmap bmp = Render())
            {
                if (ext == ".jpg" || ext == ".jpeg")
                {
                    ImageCodecInfo jpeg = Array.Find(ImageCodecInfo.GetImageEncoders(),
                        delegate(ImageCodecInfo c) { return c.FormatID == ImageFormat.Jpeg.Guid; });
                    using (EncoderParameters p = new EncoderParameters(1))
                    {
                        p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 95L);
                        bmp.Save(path, jpeg, p);
                    }
                }
                else bmp.Save(path, ext == ".bmp" ? ImageFormat.Bmp : ImageFormat.Png);
            }
        }

        // ---------------------------------------------------------------- right-click menu

        void AddMenuItem(string text, string keys, MethodInvoker action)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(text);
            item.ShortcutKeyDisplayString = keys;
            item.Click += delegate { BeginInvoke(action); }; // after the menu has closed
            menu.Items.Add(item);
        }

        protected virtual void ShowMenu(Point at) { menu.Show(this, at); }

        // ---------------------------------------------------------------- mouse

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            bool ignore = ignoreClick;
            ignoreClick = false;
            if (e.Button != MouseButtons.Left || mode != Mode.Idle || ignore) return;

            focus = null;
            Btn b = ButtonAt(e.Location);
            if (b != null) { Press(b); return; }
            if (OnStrip(e.Location)) return;
            if (paletteOpen) { paletteOpen = false; InvalidateUi(); return; }

            FinishShape();
            anchor = e.Location;
            startSel = sel;
            handle = HandleAt(e.Location);
            if (handle >= 0) mode = Mode.Resizing;
            else if (HasSelection && sel.Contains(e.Location))
            {
                if (tool == Tool.None || record) mode = Mode.Moving;
                else
                {
                    current = Shape.Create(tool, e.Location, settings.Color, settings.Size);
                    // Text stays open for typing, everything else follows the mouse.
                    if (tool != Tool.Text) mode = Mode.Drawing;
                }
            }
            else if (shapes.Count == 0 || record) // do not throw drawings away on a stray click
            {
                mode = Mode.Selecting;
                sel = new Rectangle(e.Location, Size.Empty);
            }
            InvalidateUi();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = new Point(Clamp(e.X, 0, screen.Width), Clamp(e.Y, 0, screen.Height));
            switch (mode)
            {
                case Mode.Selecting: sel = FromPoints(anchor, p); break;
                case Mode.Moving:
                    sel.X = Clamp(startSel.X + e.X - anchor.X, 0, screen.Width - sel.Width);
                    sel.Y = Clamp(startSel.Y + e.Y - anchor.Y, 0, screen.Height - sel.Height);
                    break;
                case Mode.Resizing: ResizeSelection(p); break;
                case Mode.Drawing: current.DragTo(e.Location); break;
                default:
                    Btn h = ButtonAt(e.Location);
                    UpdateCursor(e.Location, h);
                    if (h == hover) return;
                    hover = h;
                    break;
            }
            InvalidateUi();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && mode == Mode.Idle && HasSelection && !record) ShowMenu(e.Location);
            if (e.Button != MouseButtons.Left) return;
            if (mode == Mode.Drawing) FinishShape();
            mode = Mode.Idle;
            if (!HasSelection) sel = Rectangle.Empty;
            UpdateCursor(e.Location, ButtonAt(e.Location));
            InvalidateUi();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            settings.Size = Clamp(settings.Size + Math.Sign(e.Delta), 1, 30);
            if (current != null) current.Size = settings.Size;
            InvalidateUi();
        }

        void ResizeSelection(Point p)
        {
            // Handles: 0 1 2 / 3 _ 4 / 5 6 7
            int l = startSel.Left, t = startSel.Top, r = startSel.Right, b = startSel.Bottom;
            int dx = p.X - anchor.X, dy = p.Y - anchor.Y;
            if (handle == 0 || handle == 3 || handle == 5) l += dx;
            if (handle == 2 || handle == 4 || handle == 7) r += dx;
            if (handle <= 2) t += dy;
            if (handle >= 5) b += dy;
            Rectangle n = FromPoints(new Point(l, t), new Point(r, b));
            n.Intersect(new Rectangle(0, 0, screen.Width, screen.Height));
            sel = new Rectangle(n.X, n.Y, Math.Max(1, n.Width), Math.Max(1, n.Height));
        }

        void UpdateCursor(Point p, Btn b)
        {
            int h = HandleAt(p);
            Cursor c = Cursors.Cross;
            if (b != null) c = Cursors.Hand;
            else if (OnStrip(p)) c = Cursors.Default;
            else if (h == 0 || h == 7) c = Cursors.SizeNWSE;
            else if (h == 2 || h == 5) c = Cursors.SizeNESW;
            else if (h == 1 || h == 6) c = Cursors.SizeNS;
            else if (h == 3 || h == 4) c = Cursors.SizeWE;
            else if (HasSelection && sel.Contains(p))
                c = tool == Tool.None || record ? Cursors.SizeAll : tool == Tool.Text ? Cursors.IBeam : Cursors.Cross;
            if (Cursor != c) Cursor = c;
        }

        // ---------------------------------------------------------------- keyboard

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (mode != Mode.Idle && e.KeyCode != Keys.Escape) return;
            bool ctrl = e.Control && !e.Alt; // AltGr arrives as Ctrl+Alt and must keep typing
            if (e.KeyCode == Keys.Escape)
            {
                if (current is TextShape) { current = null; InvalidateUi(); }
                else Close();
            }
            else if (e.KeyCode == Keys.F1) OpenGuide();
            else if (e.KeyCode == Keys.Tab && !(current is TextShape)) MoveFocus(e.Shift ? -1 : 1);
            else if (focus != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) Press(focus);
            else if (ctrl && e.KeyCode == Keys.R) { if (HasSelection) SetRecord(!record); }
            else if (ctrl && e.KeyCode == Keys.H) OpenHistoryAndClose();
            else if (record && e.KeyCode == Keys.Enter) StartRecording();
            else if (record && ctrl && e.KeyCode != Keys.A) return; // the other keys are for screenshots
            else if (ctrl && e.KeyCode == Keys.C) CopyAndClose();
            else if (ctrl && e.KeyCode == Keys.T) CopyTextAndClose();
            else if (ctrl && e.KeyCode == Keys.S) SaveAndClose();
            else if (ctrl && e.KeyCode == Keys.Z) Undo();
            else if (ctrl && e.KeyCode == Keys.A)
            {
                sel = new Rectangle(0, 0, screen.Width, screen.Height);
                InvalidateUi();
            }
            else if (e.KeyCode == Keys.Enter && !(current is TextShape)) CopyAndClose();
            else return;
            e.Handled = e.SuppressKeyPress = true;
        }

        protected override bool IsInputKey(Keys key) { return (key & Keys.KeyCode) == Keys.Tab || base.IsInputKey(key); }

        void MoveFocus(int step)
        {
            if (toolStrip.IsEmpty && actionStrip.IsEmpty) return;
            List<Btn> all = new List<Btn>(actions.FindAll(delegate(Btn b) { return !b.Rect.IsEmpty; }));
            if (!record) all.AddRange(tools);
            if (paletteOpen) all.AddRange(swatches);
            int at = all.IndexOf(focus);
            focus = all[at < 0 ? (step > 0 ? 0 : all.Count - 1) : (at + step + all.Count) % all.Count];
            InvalidateUi();
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            base.OnKeyPress(e);
            TextShape t = current as TextShape;
            if (t == null) return;
            if (e.KeyChar == '\b') { if (t.Text.Length > 0) t.Text = t.Text.Substring(0, t.Text.Length - 1); }
            else if (e.KeyChar == '\r') t.Text += "\n";
            else if (!char.IsControl(e.KeyChar)) t.Text += e.KeyChar;
            e.Handled = true;
            InvalidateUi();
        }

        // ---------------------------------------------------------------- commands

        void Press(Btn b)
        {
            if (b.Id != "color" && b.Id != "swatch") paletteOpen = false;
            if (b.Tool != Tool.None)
            {
                FinishShape();
                tool = tool == b.Tool ? Tool.None : b.Tool; // press again to go back to moving the area
            }
            else switch (b.Id)
            {
                case "color": paletteOpen = !paletteOpen; break;
                case "swatch":
                    settings.Color = b.Swatch;
                    if (current != null) current.Color = b.Swatch;
                    paletteOpen = false;
                    break;
                case "undo": Undo(); break;
                case "modeshot": SetRecord(false); return;
                case "moderec": SetRecord(true); return;
                case "q0": case "q1": case "q2": settings.Quality = b.Id[1] - '0'; break;
                case "pcsound": settings.PcSound = !settings.PcSound; break;
                case "mic": settings.Microphone = !settings.Microphone; break;
                case "start": StartRecording(); return;
                case "help": OpenGuide(); return;
                case "copy": CopyAndClose(); return;
                case "copytext": CopyTextAndClose(); return;
                case "save": SaveAndClose(); return;
                case "history": OpenHistoryAndClose(); return;
                case "close": Close(); return;
            }
            InvalidateUi();
        }

        void Undo()
        {
            if (current != null) current = null;
            else if (shapes.Count > 0) shapes.RemoveAt(shapes.Count - 1);
            InvalidateUi();
        }

        void FinishShape()
        {
            if (current == null) return;
            TextShape t = current as TextShape;
            if (t != null) t.Editing = false;
            if (!current.IsEmpty) shapes.Add(current);
            current = null;
        }

        // ---------------------------------------------------------------- layout

        void LayoutStrips()
        {
            hover = hover != null && !paletteOpen && hover.Id == "swatch" ? null : hover;
            toolStrip = actionStrip = paletteStrip = Rectangle.Empty;
            if (!HasSelection || mode == Mode.Selecting) return;

            // Keep the buttons on the monitor that holds the bottom right corner of the area.
            Rectangle area = Screen.FromPoint(new Point(Left + sel.Right - 1, Top + sel.Bottom - 1)).Bounds;
            area.Offset(-Left, -Top);
            area.Intersect(new Rectangle(0, 0, screen.Width, screen.Height));
            if (area.IsEmpty) area = new Rectangle(0, 0, screen.Width, screen.Height);
            scale = Native.ScaleAt(new Point(Left + sel.Right - 1, Top + sel.Bottom - 1));

            int size = S(Ui.Row), gap = S(8), pad = S(4);
            int aw = S(504), ah = (record ? size * 3 + pad * 2 : size) + pad * 2;
            int tw = record ? 0 : size + pad * 2, th = record ? 0 : size * tools.Count + pad * 2;

            int ay = sel.Bottom + gap;
            if (ay + ah > area.Bottom) ay = sel.Top - gap - ah;
            if (ay < area.Top) ay = Math.Min(sel.Bottom, area.Bottom) - gap - ah;
            actionStrip = new Rectangle(Clamp(sel.Right - aw, area.Left, area.Right - aw),
                Clamp(ay, area.Top, area.Bottom - ah), aw, ah);

            if (record) { LayoutActions(size, pad); return; }
            int tx = sel.Right + gap;
            if (tx + tw > area.Right) tx = sel.Left - gap - tw;
            if (tx < area.Left) tx = Math.Min(sel.Right, area.Right) - gap - tw;
            toolStrip = new Rectangle(tx, Clamp(sel.Bottom - th, area.Top, area.Bottom - th), tw, th);
            if (toolStrip.IntersectsWith(actionStrip))
            {
                int above = actionStrip.Top - gap - th;
                if (above >= area.Top) toolStrip.Y = above;
                else if (actionStrip.Left - gap - tw >= area.Left) toolStrip.X = actionStrip.Left - gap - tw;
                else actionStrip.X = toolStrip.Right + gap;
            }

            for (int i = 0; i < tools.Count; i++)
                tools[i].Rect = new Rectangle(toolStrip.X + pad, toolStrip.Y + pad + i * size, size, size);
            LayoutActions(size, pad);

            if (paletteOpen)
            {
                int cell = S(28), pw = cell * 4 + pad * 2, ph = cell * 2 + pad * 2;
                Rectangle c = tools.Find(delegate(Btn b) { return b.Id == "color"; }).Rect;
                int px = toolStrip.Left - gap - pw;
                if (px < area.Left) px = toolStrip.Right + gap;
                paletteStrip = new Rectangle(px, Clamp(c.Top - ph / 2, area.Top, area.Bottom - ph), pw, ph);
                for (int i = 0; i < swatches.Count; i++)
                    swatches[i].Rect = new Rectangle(paletteStrip.X + pad + i % 4 * cell,
                        paletteStrip.Y + pad + i / 4 * cell, cell, cell);
            }
        }

        /// <summary>The first row keeps the same places in both modes, so nothing jumps when you switch.</summary>
        void LayoutActions(int size, int pad)
        {
            foreach (Btn b in actions) b.Rect = Rectangle.Empty;
            int left = actionStrip.X + pad, right = actionStrip.Right - pad, y = actionStrip.Y + pad;
            left = Place(left, y, "modeshot", "moderec") + S(8);
            if (!record) Place(left, y, "copy", "copytext", "save");
            PlaceEnd(right, y, "history", "help", "close");
            Act("modeshot").On = !record;
            Act("moderec").On = record;
            Act("history").Tip = record ? "Open the folder with your recordings (Ctrl+H)" : "Open the folder with recent screenshots (Ctrl+H)";
            if (!record) return;
            y += size + pad;
            Place(actionStrip.X + pad + S(62), y, "q0", "q1", "q2");
            PlaceEnd(right, y, "pcsound", "mic");
            PlaceEnd(right, y + size + pad, "start");
            for (int i = 0; i < Quality.Names.Length; i++) Act("q" + i).On = settings.Quality == i;
            Btn pc = Act("pcsound"), mic = Act("mic");
            pc.On = settings.PcSound; mic.On = settings.Microphone;
            pc.Glyph = pc.On ? "\uE767" : "\uE74F"; pc.Label = pc.On ? "PC sound on" : "PC sound off";
            mic.Glyph = mic.On ? "\uE720" : "\uF781"; mic.Label = mic.On ? "Microphone on" : "Microphone off";
        }

        Btn Act(string id) { return actions.Find(delegate(Btn b) { return b.Id == id; }); }

        int Place(int x, int y, params string[] ids)
        {
            foreach (string id in ids)
            {
                Btn b = Act(id);
                b.Rect = new Rectangle(x, y, S(b.Width), S(Ui.Row));
                x += b.Rect.Width;
            }
            return x;
        }

        void PlaceEnd(int right, int y, params string[] ids)
        {
            foreach (string id in ids) right -= S(Act(id).Width);
            Place(right, y, ids);
        }

        bool OnStrip(Point p)
        {
            return toolStrip.Contains(p) || actionStrip.Contains(p) || paletteStrip.Contains(p);
        }

        Btn ButtonAt(Point p)
        {
            if (paletteStrip.Contains(p))
                return swatches.Find(delegate(Btn b) { return b.Rect.Contains(p); });
            if (toolStrip.Contains(p)) return tools.Find(delegate(Btn b) { return b.Rect.Contains(p); });
            if (actionStrip.Contains(p)) return actions.Find(delegate(Btn b) { return b.Rect.Contains(p); });
            return null;
        }

        Point[] HandlePoints()
        {
            int l = sel.Left, r = sel.Right - 1, t = sel.Top, b = sel.Bottom - 1, x = (l + r) / 2, y = (t + b) / 2;
            return new Point[] { new Point(l, t), new Point(x, t), new Point(r, t), new Point(l, y),
                new Point(r, y), new Point(l, b), new Point(x, b), new Point(r, b) };
        }

        int HandleAt(Point p)
        {
            if (!HasSelection) return -1;
            Point[] h = HandlePoints();
            int reach = S(6);
            for (int i = h.Length - 1; i >= 0; i--)
                if (Math.Abs(p.X - h[i].X) <= reach && Math.Abs(p.Y - h[i].Y) <= reach) return i;
            return -1;
        }

        // ---------------------------------------------------------------- painting

        /// <summary>Repaints only what the area, its drawings and buttons cover now or covered before.</summary>
        void InvalidateUi()
        {
            LayoutStrips();
            Rectangle now = Rectangle.Empty;
            if (HasSelection)
            {
                now = Rectangle.Inflate(sel, S(40), S(40)); // room for handles and the size label
                foreach (Rectangle r in new Rectangle[] { toolStrip, actionStrip, paletteStrip })
                    if (!r.IsEmpty) now = Rectangle.Union(now, r);
                now.Inflate(S(150), S(40)); // room for tooltips and the size label of tiny areas
            }
            Invalidate(now.IsEmpty ? lastDirty : lastDirty.IsEmpty ? now : Rectangle.Union(now, lastDirty));
            lastDirty = now;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle clip = Rectangle.Intersect(e.ClipRectangle, new Rectangle(0, 0, screen.Width, screen.Height));
            if (clip.IsEmpty) return;
            Blit(g, dimmed, clip);

            if (!HasSelection)
            {
                if (mode == Mode.Idle) DrawHint(g);
                return;
            }

            Blit(g, screen, Rectangle.Intersect(clip, sel));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Region old = g.Clip;
            g.SetClip(sel, CombineMode.Intersect);
            if (!record) foreach (Shape s in shapes) s.Draw(g); // drawings are for screenshots
            if (current != null) current.Draw(g);
            g.Clip = old;

            g.SmoothingMode = SmoothingMode.None;
            using (Pen white = new Pen(Color.White), dash = new Pen(Color.Black))
            {
                Rectangle border = new Rectangle(sel.X - 1, sel.Y - 1, sel.Width + 1, sel.Height + 1);
                dash.DashPattern = new float[] { 4, 4 };
                g.DrawRectangle(white, border);
                g.DrawRectangle(dash, border);
            }
            if (mode != Mode.Selecting)
                foreach (Point p in HandlePoints())
                {
                    int r = S(3);
                    g.FillRectangle(Brushes.White, p.X - r - 1, p.Y - r - 1, r * 2 + 3, r * 2 + 3);
                    using (Brush b = new SolidBrush(record ? Theme.Red : Theme.Accent)) g.FillRectangle(b, p.X - r, p.Y - r, r * 2 + 1, r * 2 + 1);
                }
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int ly = sel.Top - S(28);
            if (ly < 0) ly = sel.Top + S(8);
            DrawLabel(g, sel.Width + " × " + sel.Height, new Point(sel.Left, ly));

            if (actionStrip.IsEmpty) return;
            if (!record) DrawStrip(g, toolStrip, tools);
            DrawStrip(g, actionStrip, actions);
            if (record) DrawRecordTexts(g);
            if (paletteOpen) DrawStrip(g, paletteStrip, swatches);
            if (hover != null && hover.Tip != null && !paletteOpen && mode == Mode.Idle) DrawTip(g);
        }

        static void Blit(Graphics g, Bitmap src, Rectangle r)
        {
            if (r.IsEmpty) return;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(src, r, r, GraphicsUnit.Pixel);
            g.CompositingMode = CompositingMode.SourceOver;
        }

        void DrawHint(Graphics g)
        {
            Rectangle m = Screen.PrimaryScreen.Bounds;
            m.Offset(-Left, -Top);
            scale = Native.ScaleAt(Screen.PrimaryScreen.Bounds.Location);
            string text = "Drag to select an area to capture or record.   Ctrl+A everything   F1 help   Esc close";
            Size size = LabelSize(g, text);
            DrawLabel(g, text, new Point(m.X + (m.Width - size.Width) / 2, m.Y + S(40)));
        }

        Font LabelFont() { return new Font("Segoe UI", 13 * scale, GraphicsUnit.Pixel); }

        Size LabelSize(Graphics g, string text)
        {
            using (Font f = LabelFont())
            {
                SizeF s = g.MeasureString(text, f);
                return new Size((int)s.Width + S(8), (int)s.Height + S(4));
            }
        }

        void DrawLabel(Graphics g, string text, Point at)
        {
            Rectangle r = new Rectangle(at, LabelSize(g, text));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Ui.Rounded(r, S(4)))
            using (Brush back = new SolidBrush(Color.FromArgb(225, 32, 32, 32))) g.FillPath(back, path);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (Font f = LabelFont()) g.DrawString(text, f, Brushes.White, r.X + S(4), r.Y + S(2));
        }

        void DrawTip(Graphics g)
        {
            string text = hover.Tool != Tool.None && hover.Tool != Tool.Hide ? hover.Tip + "  (scroll for size: " + settings.Size + ")" : hover.Tip;
            Size size = LabelSize(g, text);
            Point at = actions.Contains(hover)
                ? new Point(hover.Rect.Right - size.Width, actionStrip.Bottom + S(4))
                : new Point(toolStrip.Left - S(4) - size.Width, hover.Rect.Y + (hover.Rect.Height - size.Height) / 2);
            if (at.Y + size.Height > screen.Height) at.Y = actionStrip.Top - S(4) - size.Height;
            if (at.X < 0) at.X = tools.Contains(hover) ? toolStrip.Right + S(4) : 0;
            DrawLabel(g, text, at);
        }

        void DrawStrip(Graphics g, Rectangle strip, List<Btn> buttons)
        {
            Ui.Panel(g, strip, theme, scale);
            foreach (Btn b in buttons)
            {
                if (b.Rect.IsEmpty) continue;
                if (b.Tool != Tool.None) b.On = b.Tool == tool;
                Ui.Back(g, b, b == hover, b == focus, theme, scale);
                DrawIcon(g, b, Ui.Ink(b, theme));
            }
        }

        void DrawRecordTexts(Graphics g)
        {
            int x = actionStrip.X + S(14);
            Ui.Text(g, "Quality", 13, false, theme.Text, new Rectangle(x, Act("q0").Rect.Y, S(60), S(Ui.Row)), scale);
            Rectangle start = Act("start").Rect;
            Rectangle line = new Rectangle(x, start.Y + S(1), start.X - x - S(8), S(17));
            Ui.Text(g, "Up to about " + Quality.SizePerHour(settings.Quality, sel.Size, settings.PcSound || settings.Microphone)
                + " for one hour", 13, true, theme.Text, line, scale);
            line.Y += S(17);
            Ui.Text(g, "Stops by itself after 1 hour. Saved as MP4.", 12, false, theme.Quiet, line, scale);
        }

        void DrawIcon(Graphics g, Btn b, Color ink)
        {
            if (b.Label != null) { Ui.Content(g, b, ink, scale); return; }
            string glyph = null;
            switch (b.Id)
            {
                case "pen": glyph = "\uE70F"; break;
                case "marker": glyph = "\uE7E6"; break;
                case "undo": glyph = "\uE7A7"; break;
                case "save": glyph = "\uE74E"; break;
                case "history": glyph = "\uE81C"; break;
                case "help": glyph = "\uE897"; break;
                case "close": glyph = "\uE711"; break;
            }
            Rectangle r = b.Rect;
            if (glyph != null || b.Id == "text")
            {
                using (Font f = glyph != null ? new Font("Segoe Fluent Icons", 16 * scale, GraphicsUnit.Pixel)
                    : new Font("Segoe UI", 18 * scale, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Brush brush = new SolidBrush(ink))
                using (StringFormat c = new StringFormat(StringFormat.GenericTypographic))
                {
                    c.Alignment = c.LineAlignment = StringAlignment.Center;
                    g.TextRenderingHint = TextRenderingHint.AntiAlias;
                    g.DrawString(glyph ?? "T", f, brush, r, c);
                }
                return;
            }
            int m = S(11);
            Rectangle i = Rectangle.Inflate(r, -m, -m);
            if (b.Id == "color" || b.Id == "swatch")
            {
                Color fill = b.Id == "color" ? settings.Color : b.Swatch;
                Rectangle c = Rectangle.Inflate(r, -S(8), -S(8));
                using (Brush brush = new SolidBrush(fill)) g.FillEllipse(brush, c);
                using (Pen pen = new Pen(Color.FromArgb(110, 110, 110), Math.Max(1, scale))) g.DrawEllipse(pen, c);
                return;
            }
            using (Pen pen = new Pen(ink, 1.6f * scale))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (b.Id == "copytext") // corners of a frame around lines of text
                {
                    int c = S(4);
                    foreach (int x in new int[] { i.Left, i.Right })
                        foreach (int y in new int[] { i.Top, i.Bottom })
                        {
                            g.DrawLine(pen, x, y, x == i.Left ? x + c : x - c, y);
                            g.DrawLine(pen, x, y, x, y == i.Top ? y + c : y - c);
                        }
                    g.DrawLine(pen, i.Left + c, i.Top + S(5), i.Right - c, i.Top + S(5));
                    g.DrawLine(pen, i.Left + c, i.Bottom - S(5), i.Right - c - S(2), i.Bottom - S(5));
                    return;
                }
                if (b.Id == "box") { g.DrawRectangle(pen, i.X, i.Y + S(1), i.Width, i.Height - S(2)); return; }
                if (b.Id == "hide") { using (Brush brush = new SolidBrush(ink)) g.FillRectangle(brush, i.X, i.Y + S(1), i.Width, i.Height - S(2)); return; }
                g.DrawLine(pen, i.Left, i.Bottom, i.Right, i.Top);
                if (b.Id == "arrow")
                {
                    g.DrawLine(pen, i.Right, i.Top, i.Right - S(8), i.Top);
                    g.DrawLine(pen, i.Right, i.Top, i.Right, i.Top + S(8));
                }
            }
        }

        // ---------------------------------------------------------------- helpers

        int S(int v) { return (int)Math.Round(v * scale); }

        static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(v, max)); }

        static Rectangle FromPoints(Point a, Point b)
        {
            return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }
    }
}
