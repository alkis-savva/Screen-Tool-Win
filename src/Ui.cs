using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ScreenshotTool
{
    /// <summary>The colors of buttons and windows. Follows the light or dark choice in Windows.
    /// Every text color has at least 4.5:1 contrast on the surface it is used on.</summary>
    class Theme
    {
        public static readonly Color Accent = Color.FromArgb(0, 103, 192), Red = Color.FromArgb(196, 43, 28);
        public Color Surface, Raised, Hover, Line, Text, Quiet, Mark, RedMark;
        public bool Dark;
        
        public static Theme Light = new Theme { Surface = Color.FromArgb(249, 249, 249), Raised = Color.FromArgb(235, 235, 235),
            Hover = Color.FromArgb(222, 226, 232), Line = Color.FromArgb(190, 190, 190), Text = Color.FromArgb(27, 27, 27), Quiet = Color.FromArgb(90, 90, 90),
            Mark = Accent, RedMark = Red };
        public static Theme DarkOne = new Theme { Dark = true, Surface = Color.FromArgb(36, 36, 36), Raised = Color.FromArgb(54, 54, 54),
            Hover = Color.FromArgb(74, 74, 74), Line = Color.FromArgb(90, 90, 90), Text = Color.FromArgb(250, 250, 250), Quiet = Color.FromArgb(196, 196, 196),
            Mark = Color.FromArgb(96, 205, 255), RedMark = Color.FromArgb(255, 130, 118) };

        public static Theme FromWindows()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k != null && 0.Equals(k.GetValue("AppsUseLightTheme")) ? DarkOne : Light;
            }
            catch (Exception) { return Light; }
        }
    }

    /// <summary>Primary and Danger are the one main action of a group. Choice is one of several, Switch is on or off.</summary>
    enum Look { Icon, Plain, Primary, Danger, Choice, Switch }

    class Btn
    {
        public string Id, Tip, Label, Glyph;
        public Tool Tool;
        public Color Swatch;
        public Rectangle Rect;
        public Look Look;
        public bool On;
        public int Width = Ui.Row;
        public Btn(string id, string tip, Tool tool) { Id = id; Tip = tip; Tool = tool; }
        public Btn(string id, string tip, Look look, string glyph, string label, int width)
        {
            Id = id; Tip = tip; Look = look; Glyph = glyph; Label = label; Width = width;
        }
    }

    /// <summary>Drawing shared by the overlay and the recording bar.</summary>
    static class Ui
    {
        public const int Row = 36; // height of a button before scaling

        public static int S(int v, float scale) { return (int)Math.Round(v * scale); }

        public static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = Math.Max(2, radius * 2);
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Panel(Graphics g, Rectangle r, Theme t, float scale)
        {
            using (GraphicsPath path = Rounded(r, S(8, scale)))
            using (Brush back = new SolidBrush(t.Surface))
            using (Pen edge = new Pen(t.Line)) { g.FillPath(back, path); g.DrawPath(edge, path); }
        }

        public static Color Ink(Btn b, Theme t)
        {
            return b.Look == Look.Primary || b.Look == Look.Danger || b.On && b.Look == Look.Icon ? Color.White : t.Text;
        }

        public static void Back(Graphics g, Btn b, bool hover, bool focus, Theme t, float scale)
        {
            Rectangle r = Rectangle.Inflate(b.Rect, -S(2, scale), -S(2, scale));
            Color? c = null;
            bool chosen = b.On && b.Look != Look.Icon;
            if (b.Look == Look.Danger) c = Theme.Red;
            else if (b.Look == Look.Primary || b.On && !chosen) c = Theme.Accent;
            else if (hover || chosen) c = t.Hover;
            else if (b.Look != Look.Icon) c = t.Raised;
            using (GraphicsPath path = Rounded(r, S(5, scale)))
            {
                if (c != null)
                    using (Brush brush = new SolidBrush(hover && c != t.Hover ? Lighter(c.Value) : c.Value)) g.FillPath(brush, path);
                if (chosen) // a line below, so that only one button of a group stands out
                    using (Pen mark = new Pen(b.Id == "moderec" ? t.RedMark : t.Mark, S(3, scale)))
                    {
                        mark.StartCap = mark.EndCap = LineCap.Round;
                        int half = r.Width / 4, y = r.Bottom - S(3, scale);
                        g.DrawLine(mark, r.X + r.Width / 2 - half, y, r.X + r.Width / 2 + half, y);
                    }
                if (focus)
                    using (Pen inner = new Pen(t.Surface, S(4, scale)))
                    using (Pen ring = new Pen(t.Text, S(2, scale))) { g.DrawPath(inner, path); g.DrawPath(ring, path); }
            }
        }

        static Color Lighter(Color c) { return Color.FromArgb(c.R + (255 - c.R) / 12, c.G + (255 - c.G) / 12, c.B + (255 - c.B) / 12); }

        /// <summary>Icon and label together, in the middle of the button.</summary>
        public static void Content(Graphics g, Btn b, Color ink, float scale)
        {
            float icon = b.Glyph == null ? 0 : 16 * scale, gap = b.Glyph != null && b.Label != null ? 7 * scale : 0;
            using (Font f = Font(13, b.Look == Look.Primary || b.Look == Look.Danger, scale))
            using (Brush brush = new SolidBrush(ink))
            using (StringFormat s = new StringFormat(StringFormat.GenericTypographic))
            {
                s.LineAlignment = StringAlignment.Center;
                s.FormatFlags |= StringFormatFlags.NoWrap;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                float text = b.Label == null ? 0 : g.MeasureString(b.Label, f, PointF.Empty, s).Width;
                float x = b.Rect.X + (b.Rect.Width - icon - gap - text) / 2;
                if (b.Glyph != null)
                    using (Font i = new Font("Segoe Fluent Icons", 16 * scale, GraphicsUnit.Pixel))
                        g.DrawString(b.Glyph, i, brush, new RectangleF(x, b.Rect.Y + scale, icon * 2, b.Rect.Height), s);
                if (b.Label != null) g.DrawString(b.Label, f, brush, new RectangleF(x + icon + gap, b.Rect.Y, text + 20, b.Rect.Height), s);
            }
        }

        public static Font Font(float size, bool strong, float scale)
        {
            return new Font(strong ? "Segoe UI Semibold" : "Segoe UI", size * scale, GraphicsUnit.Pixel);
        }

        public static void Text(Graphics g, string text, float size, bool strong, Color color, Rectangle r, float scale)
        {
            using (Font f = Font(size, strong, scale))
            using (Brush b = new SolidBrush(color))
            using (StringFormat s = new StringFormat(StringFormat.GenericTypographic))
            {
                s.LineAlignment = StringAlignment.Center;
                s.FormatFlags |= StringFormatFlags.NoWrap;
                s.Trimming = StringTrimming.EllipsisCharacter;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.DrawString(text, f, b, r, s);
            }
        }
    }
}
