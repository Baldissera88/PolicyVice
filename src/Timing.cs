namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // --timing: writes how long each step of the start took to %TEMP%\PolicyVice-start.txt, to find out why a start is slow.
    public static class StartTiming
    {
        public static bool On;
        static readonly Stopwatch watch = new Stopwatch();
        static readonly List<string> lines = new List<string>();
        static DateTime mainAt;
        // Where the file goes. Replaced in the tests.
        public static string FilePath = Path.Combine(Path.GetTempPath(), "PolicyVice-start.txt");

        public static void Begin()
        {
            On = true;
            lines.Clear();
            watch.Reset();
            mainAt = DateTime.Now;
            watch.Start();
            string before = "unknown";
            try
            {
                using (Process p = Process.GetCurrentProcess())
                    before = ((long)(mainAt - p.StartTime).TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + " ms";
            }
            catch (Exception) { }
            lines.Add("PolicyVice " + AppInfo.Version + " started " + mainAt.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
            lines.Add("Before PolicyVice's own code ran (Windows, .NET, antivirus): " + before);
            lines.Add("");
            Mark("Main");
        }

        // Call at the end of each step: Mark("Window created"), Mark("First read done"), ... Does nothing without --timing.
        public static void Mark(string step)
        {
            if (!On) return;
            lock (lines)
            {
                lines.Add(watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture).PadLeft(7) + " ms  " + step);
                Write();
            }
        }

        public static string Text()
        {
            lock (lines) return string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine;
        }

        static void Write()
        {
            try { File.WriteAllText(FilePath, string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine, Encoding.UTF8); }
            catch (Exception) { }
        }
    }
}
