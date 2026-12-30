using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ScreenshotTool
{
    /// <summary>The "How to use" window: topics on the left, short steps on the right.</summary>
    class Guide : Form
    {
        // "1|" is a numbered step, "k|keys|" a shortcut, "-|" a tip, "#|" a small heading, otherwise plain text.
        static readonly string[][] Topics = {
            new string[] { "Quick start",
                "Select any part of the screen, then choose what to do with it.",
                "1|Press PRT SC or Ctrl+Shift+X. The screen dims.",
                "2|Drag over the area you want. Drag its edges to resize it, or its middle to move it.",
                "3|For a picture, press Copy, then paste it anywhere with Ctrl+V.",
                "4|For a video, choose Record, then Start recording.",
                "#|Good to know",
                "-|Nothing leaves your PC. Pictures, videos and text stay on it.",
                "-|Right-click the icon next to the clock for your files, settings and Exit.",
                "-|Press Esc to close without doing anything." },
            new string[] { "Screenshots",
                "Select an area with Screenshot chosen. The drawing tools appear next to it.",
                "-|Draw with the pen, line, arrow, rectangle, highlighter or text. Turn the mouse wheel to change the size.",
                "-|Click the active tool again to go back to moving the area.",
                "-|Hide covers names, emails or passwords with solid black. It cannot be removed from the picture you copy or save.",
                "#|Then choose",
                "-|Copy puts the picture on the clipboard and keeps it in History. The newest 50 are kept.",
                "-|Copy text reads the words in the picture, in English or Greek. Check numbers, code and file paths, because it can misread them.",
                "-|Save writes a PNG, JPG or BMP file where you want it." },
            new string[] { "Recording",
                "Record any area of the screen as a video, for up to 1 hour.",
                "1|Select an area and choose Record.",
                "2|Pick the quality. The expected size of the file is shown below it.",
                "3|Switch PC sound and Microphone on or off.",
                "4|Press Start recording. It begins after 3 seconds.",
                "5|Press Stop on the bar, or Ctrl+Shift+R. Then play the video or show it in its folder.",
                "#|Good to know",
                "-|The red border shows what is recorded. The border and the bar are not in the video. You can drag the bar out of the way.",
                "-|Everything inside the area is recorded, also notifications. Hide and the other drawings do not work in videos.",
                "-|It stops by itself after 1 hour, or when the disk is nearly full, and saves the video." },
            new string[] { "Shortcuts",
                "#|Anywhere",
                "k|PRT SC|Select an area",
                "k|Ctrl+Shift+X|Select an area",
                "k|Ctrl+Shift+R|Stop the recording",
                "#|After selecting an area",
                "k|Ctrl+R|Switch between Screenshot and Record",
                "k|Enter|Copy the picture, or start recording",
                "k|Ctrl+C|Copy the picture",
                "k|Ctrl+T|Copy the text in the picture",
                "k|Ctrl+S|Save the picture as a file",
                "k|Ctrl+Z|Undo the last drawing",
                "k|Ctrl+A|Select everything, on all monitors",
                "k|Ctrl+H|Open the folder with your files",
                "k|Tab, Space|Move between the buttons, press one",
                "k|Esc|Close" },
            new string[] { "Files and problems",
                "Your files are in the folder of the program, next to ScreenToolWin.exe.",
                "k|Recent screenshots|The last 50 pictures you copied",
                "k|Recordings|Your videos. They are never deleted for you",
                "#|If something is wrong",
                "-|PRT SC does nothing: use Ctrl+Shift+X, or click the icon next to the clock.",
                "-|The microphone is not recorded: allow desktop apps to use it in Windows Settings, Privacy & security, Microphone.",
                "-|The PC turned off while recording: start this program again. It repairs the video and adds (recovered) to its name.",
                "-|The video of a film or streaming service is black: these services block recording.",
                "-|For anything else, ScreenToolWin.log next to the program notes what happened." } };

        readonly Theme theme = Theme.FromWindows();
        readonly float scale;
        readonly List<Button> menu = new List<Button>();
        readonly Page page;
        public int Topic { get; private set; }
        public static int TopicCount { get { return Topics.Length; } }

        class Page : Panel
        {
            public Page() { DoubleBuffered = true; ResizeRedraw = true; AutoScroll = true; TabStop = false; }
        }

        public Guide(int topic)
        {
            scale = Native.ScaleAt(Cursor.Position);
            Text = "How to use Screen Tool Win";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            KeyPreview = true;
            BackColor = theme.Surface;
            Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(S(780), Math.Min(S(600), screen.Height - S(60)));
            StartPosition = FormStartPosition.Manual;
            Location = new Point(screen.X + (screen.Width - Width) / 2, screen.Y + (screen.Height - Height) / 2);

            for (int i = 0; i < Topics.Length; i++)
            {
                int index = i;
                Button b = new Button();
                b.Text = Topics[i][0];
                b.TextAlign = ContentAlignment.MiddleLeft;
                b.Padding = new Padding(S(8), 0, 0, 0);
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderSize = 0;
                b.Font = Ui.Font(14, false, scale);
                b.UseMnemonic = false;
                b.Bounds = new Rectangle(S(12), S(16) + i * S(44), S(184), S(40));
                b.Click += delegate { Open(index); };
                b.GotFocus += delegate { Open(index); }; // the arrow keys and Tab turn the pages
                menu.Add(b);
                Controls.Add(b);
            }
            page = new Page();
            page.Bounds = new Rectangle(S(208), 0, ClientSize.Width - S(208), ClientSize.Height);
            page.BackColor = theme.Surface;
            page.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.TranslateTransform(0, page.AutoScrollPosition.Y);
                Draw(e.Graphics, page.ClientSize.Width);
            };
            Controls.Add(page);
            ActiveControl = menu[topic];
            Open(topic);
        }

        int S(int v) { return Ui.S(v, scale); }

        public void Open(int topic)
        {
            Topic = topic;
            for (int i = 0; i < menu.Count; i++)
            {
                bool on = i == topic;
                menu[i].BackColor = on ? Theme.Accent : theme.Surface;
                menu[i].ForeColor = on ? Color.White : theme.Text;
                menu[i].FlatAppearance.MouseOverBackColor = on ? Theme.Accent : theme.Hover;
            }
            using (Graphics g = page.CreateGraphics()) page.AutoScrollMinSize = new Size(0, Draw(g, page.ClientSize.Width));
            page.AutoScrollPosition = Point.Empty;
            page.Invalidate();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (theme.Dark) Native.DarkTitle(this);
            menu[Topic].Focus();
            Activate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F1) { e.Handled = true; Close(); }
        }

        /// <summary>Draws the page and returns its height.</summary>
        int Draw(Graphics g, int width)
        {
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            string[] lines = Topics[Topic];
            int left = S(20), right = width - S(28), y = S(20);
            y += Paragraph(g, lines[0], 24, true, theme.Text, left, y, right) + S(10);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] p = lines[i].Split('|');
                if (p.Length == 1) y += Paragraph(g, p[0], 15, false, theme.Quiet, left, y, right) + S(14);
                else if (p[0] == "#") { y += S(i == 1 ? 0 : 10); y += Paragraph(g, p[1], 16, true, theme.Text, left, y, right) + S(8); }
                else if (p[0] == "k")
                {
                    int keys = S(158), high;
                    using (Font f = Ui.Font(13, true, scale))
                    {
                        Size size = Size.Ceiling(g.MeasureString(p[1], f));
                        Rectangle cap = new Rectangle(left, y, size.Width + S(12), S(26));
                        using (System.Drawing.Drawing2D.GraphicsPath path = Ui.Rounded(cap, S(5)))
                        using (Brush b = new SolidBrush(theme.Raised)) g.FillPath(b, path);
                    }
                    Ui.Text(g, p[1], 13, true, theme.Text, new Rectangle(left + S(8), y, keys, S(26)), scale);
                    g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                    high = Paragraph(g, p[2], 14, false, theme.Text, left + keys + S(8), y + S(3), right);
                    y += Math.Max(S(26), high + S(3)) + S(6);
                }
                else
                {
                    int indent = S(34);
                    if (p[0] == "-")
                        using (Brush b = new SolidBrush(theme.Quiet)) g.FillEllipse(b, left + S(9), y + S(8), S(6), S(6));
                    else
                    {
                        Rectangle circle = new Rectangle(left, y - S(1), S(24), S(24));
                        using (Brush b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, circle);
                        using (Font f = Ui.Font(13, true, scale))
                        using (StringFormat c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                            g.DrawString(p[0], f, Brushes.White, circle, c);
                    }
                    y += Math.Max(S(24), Paragraph(g, p[1], 15, false, theme.Text, left + indent, y, right)) + S(9);
                }
            }
            return y + S(12);
        }

        int Paragraph(Graphics g, string text, float size, bool strong, Color color, int x, int y, int right)
        {
            using (Font f = Ui.Font(size, strong, scale))
            using (Brush b = new SolidBrush(color))
            {
                SizeF s = g.MeasureString(text, f, right - x);
                g.DrawString(text, f, b, new RectangleF(x, y, right - x, s.Height + 1));
                return (int)Math.Ceiling(s.Height);
            }
        }

        public void Picture(string path)
        {
            using (Bitmap b = new Bitmap(Width, Height))
            {
                DrawToBitmap(b, new Rectangle(Point.Empty, Size));
                b.Save(path);
            }
        }
    }
}
