using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ScreenshotTool
{
    /// <summary>Keeps the last copied screenshots in a folder next to the exe, because the next copy
    /// replaces them on the clipboard.</summary>
    static class Recent
    {
        public const int Limit = 50;

        // Only files with exactly this name are ever deleted, so anything else put in the folder is safe.
        static readonly Regex OwnName = new Regex(@"^Screenshot \d{4}-\d\d-\d\d \d\d-\d\d-\d\d-\d{3}\.png$");

        public static string Folder
        {
            get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "Recent screenshots"); }
        }

        public static void Open(string folder)
        {
            Directory.CreateDirectory(folder);
            using (System.Diagnostics.Process.Start(folder)) { }
        }

        /// <summary>Never throws: the picture is already on the clipboard, which matters more.</summary>
        public static void Keep(string folder, byte[] png, DateTime taken)
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "Screenshot " + taken.ToString("yyyy-MM-dd HH-mm-ss-fff",
                    System.Globalization.CultureInfo.InvariantCulture) + ".png"), png);
                string[] own = Array.FindAll(Directory.GetFiles(folder), delegate(string f) { return OwnName.IsMatch(Path.GetFileName(f)); });
                Array.Sort(own, StringComparer.Ordinal); // the name starts with the date, so oldest first
                for (int i = 0; i < own.Length - Limit; i++) File.Delete(own[i]);
            }
            catch (Exception ex) { Log.Write("could not keep a recent screenshot: " + ex.Message); }
        }
    }
}
