using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ScreenshotTool
{
    enum Tool { None, Pen, Line, Arrow, Box, Marker, Text, Hide }

    /// <summary>One drawing on top of the screenshot, in screenshot pixels.
    /// To add a new drawing tool: add it to Tool, add a class here, and add it to Shape.Create
    /// and to the button list in Overlay.</summary>
    abstract class Shape
    {
        public Color Color;
        public int Size;

        public abstract void Draw(Graphics g);
        public virtual void DragTo(Point p) { }
        public virtual bool IsEmpty { get { return false; } }

        protected Pen MakePen(int alpha, float width)
        {
            Pen pen = new Pen(Color.FromArgb(alpha, Color), width);
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            return pen;
        }

        public static Shape Create(Tool tool, Point start, Color color, int size)
        {
            Shape s;
            switch (tool)
            {
                case Tool.Pen: s = new StrokeShape(start, false); break;
                case Tool.Marker: s = new StrokeShape(start, true); break;
                case Tool.Line: s = new LineShape(start, false); break;
                case Tool.Arrow: s = new LineShape(start, true); break;
                case Tool.Box: s = new BoxShape(start); break;
                case Tool.Text: s = new TextShape(start); break;
                case Tool.Hide: s = new HideShape(start); break;
                default: throw new ArgumentException("tool");
            }
            s.Color = color;
            s.Size = size;
            return s;
        }
    }

    /// <summary>Freehand pen, or the see-through highlighter.</summary>
    class StrokeShape : Shape
    {
        readonly List<Point> points = new List<Point>();
        readonly bool marker;

        public StrokeShape(Point start, bool marker) { points.Add(start); this.marker = marker; }

        public override void DragTo(Point p)
        {
            if (points[points.Count - 1] != p) points.Add(p);
        }

        public override void Draw(Graphics g)
        {
            float width = marker ? Size * 3 + 10 : Size;
            if (points.Count == 1)
            {
                using (Brush b = new SolidBrush(Color.FromArgb(marker ? 100 : 255, Color)))
                    g.FillEllipse(b, points[0].X - width / 2, points[0].Y - width / 2, width, width);
                return;
            }
            using (Pen pen = MakePen(marker ? 100 : 255, width))
                g.DrawLines(pen, points.ToArray());
        }
    }

    class LineShape : Shape
    {
        readonly Point a;
        Point b;
        readonly bool arrow;

        public LineShape(Point start, bool arrow) { a = b = start; this.arrow = arrow; }
        public override void DragTo(Point p) { b = p; }
        public override bool IsEmpty { get { return a == b; } }

        public override void Draw(Graphics g)
        {
            if (IsEmpty) return;
            if (!arrow)
            {
                using (Pen pen = MakePen(255, Size)) g.DrawLine(pen, a, b);
                return;
            }
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = Math.Sqrt(dx * dx + dy * dy);
            dx /= length; dy /= length;
            double head = Math.Min(length, 10 + Size * 3), half = head * 0.45;
            PointF neck = new PointF((float)(b.X - dx * head), (float)(b.Y - dy * head));
            if (length > head)
                using (Pen pen = MakePen(255, Size)) { pen.EndCap = LineCap.Flat; g.DrawLine(pen, a, neck); }
            using (Brush brush = new SolidBrush(Color))
                g.FillPolygon(brush, new PointF[] {
                    b,
                    new PointF((float)(neck.X - dy * half), (float)(neck.Y + dx * half)),
                    new PointF((float)(neck.X + dy * half), (float)(neck.Y - dx * half)) });
        }
    }

    class BoxShape : Shape
    {
        readonly Point a;
        Point b;

        public BoxShape(Point start) { a = b = start; }
        public override void DragTo(Point p) { b = p; }
        public override bool IsEmpty { get { return a == b; } }

        public override void Draw(Graphics g)
        {
            using (Pen pen = MakePen(255, Size))
                g.DrawRectangle(pen, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                    Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }
    }

    /// <summary>Covers private details. Always solid black, because see-through or blurred text can be recovered.</summary>
    class HideShape : Shape
    {
        readonly Point a;
        Point b;

        public HideShape(Point start) { a = b = start; }
        public override void DragTo(Point p) { b = p; }
        public override bool IsEmpty { get { return a == b; } }

        public override void Draw(Graphics g)
        {
            if (IsEmpty) return;
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None; // smoothed edges would let a little of the picture through
            g.FillRectangle(Brushes.Black, Math.Min(a.X, b.X), Math.Min(a.Y, b.Y),
                Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1);
            g.SmoothingMode = old;
        }
    }

    class TextShape : Shape
    {
        readonly Point at;
        public string Text = "";
        public bool Editing = true;

        public TextShape(Point start) { at = start; }
        public override bool IsEmpty { get { return Text.Trim().Length == 0; } }

        public override void Draw(Graphics g)
        {
            using (Font font = new Font("Segoe UI", 14 + Size * 3, FontStyle.Bold, GraphicsUnit.Pixel))
            using (Brush brush = new SolidBrush(Color))
            using (StringFormat f = new StringFormat(StringFormat.GenericTypographic))
            {
                f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                float line = font.GetHeight(g);
                string[] lines = Text.Split('\n');
                float top = at.Y - line / 2;
                for (int i = 0; i < lines.Length; i++)
                    g.DrawString(lines[i], font, brush, at.X, top + i * line, f);
                if (Editing)
                {
                    float x = at.X + g.MeasureString(lines[lines.Length - 1], font, PointF.Empty, f).Width + 1;
                    float y = top + (lines.Length - 1) * line;
                    using (Pen caret = new Pen(Color, 2)) g.DrawLine(caret, x, y, x, y + line);
                }
            }
        }
    }
}
