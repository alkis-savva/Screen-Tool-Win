using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

namespace ScreenshotTool
{
    /// <summary>Reads the text in a picture with the text recognition inside Windows. Nothing leaves the PC.</summary>
    static class Ocr
    {
        public static bool GreekInstalled { get { return OcrEngine.IsLanguageSupported(new Language("el")); } }

        /// <summary>The text, one line per line, or "" when there is none.</summary>
        public static string Read(Bitmap picture)
        {
            using (SoftwareBitmap enlarged = Enlarge(picture))
            {
                // The Greek reader also reads English, but not as well as the English one.
                if (GreekInstalled)
                {
                    string text = Read(enlarged, OcrEngine.TryCreateFromLanguage(new Language("el")));
                    if (IsGreek(text)) return text;
                }
                OcrEngine other = OcrEngine.TryCreateFromLanguage(new Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages();
                if (other == null) throw new InvalidOperationException("Text recognition is not installed in Windows.");
                return Read(enlarged, other);
            }
        }

        /// <summary>Counts only letters that cannot be mistaken for Latin ones, and allows a few misread ones.</summary>
        public static bool IsGreek(string text)
        {
            int letters = 0, greek = 0;
            foreach (char c in text)
            {
                if (!char.IsLetter(c)) continue;
                letters++;
                if (c >= '\u0370' && c <= '\u03FF' && "ΑΒΕΖΗΙΚΜΝΟΡΤΥΧικνορυχ".IndexOf(c) < 0) greek++;
            }
            return greek > 0 && greek * 20 >= letters;
        }

        static string Read(SoftwareBitmap picture, OcrEngine engine)
        {
            IAsyncOperation<OcrResult> work = engine.RecognizeAsync(picture);
            DateTime end = DateTime.UtcNow.AddSeconds(15);
            while (work.Status == AsyncStatus.Started)
            {
                if (DateTime.UtcNow > end) { work.Cancel(); throw new TimeoutException("Reading the text took too long."); }
                Thread.Sleep(2);
            }
            StringBuilder text = new StringBuilder();
            foreach (OcrLine line in work.GetResults().Lines) text.AppendLine(line.Text);
            return text.ToString().Trim();
        }

        /// <summary>Small text is read much better at twice the size. Windows also has a largest size it accepts.</summary>
        static SoftwareBitmap Enlarge(Bitmap picture)
        {
            double zoom = Math.Min(2, (double)OcrEngine.MaxImageDimension / Math.Max(picture.Width, picture.Height));
            int w = Math.Max(1, (int)(picture.Width * zoom)), h = Math.Max(1, (int)(picture.Height * zoom));
            using (Bitmap big = new Bitmap(w, h, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(big))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(picture, 0, 0, w, h);
                }
                BitmapData d = big.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, big.PixelFormat);
                byte[] pixels = new byte[w * 4 * h]; // 4 bytes a pixel, so rows have no padding
                try { Marshal.Copy(d.Scan0, pixels, 0, pixels.Length); }
                finally { big.UnlockBits(d); }
                return SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(pixels),
                    BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Premultiplied);
            }
        }
    }
}
