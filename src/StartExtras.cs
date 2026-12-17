namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // What the command line asked for, after the options of the window were taken out. Rest is what is left for the command line
    // mode (/snapshot, /report and so on) or the file to open.
    public sealed class StartArgs
    {
        public string Shot, Page, Select, TabName, Theme, Layout, Range, Scale, Update;
        public int Tab = -1, Width, Height;
        public bool SignedOut, Fold, Offline;
        public string[] Rest = new string[0];

        // Takes --theme, --shot, --page, --timing, --signedout, --select, --tab, --size and the options of the new layout (--layout,
        // --fold, --range, --scale, --update) out of the arguments. A value that is not valid is ignored. Everything else stays in Rest, in order,
        // so /snapshot <file> and the other command line options reach Cli.Run unchanged.
        public static StartArgs Parse(string[] args)
        {
            StartArgs a = new StartArgs();
            List<string> rest = new List<string>();
            args = args ?? new string[0];
            for (int i = 0; i < args.Length; i++)
            {
                string low = (args[i] ?? "").ToLowerInvariant();
                bool more = i + 1 < args.Length;
                if ((low == "--theme" || low == "/theme") && more)
                {
                    string want = args[++i];
                    if (Palettes.Find(want) != null || string.Equals(want, "system", StringComparison.OrdinalIgnoreCase)) a.Theme = want;
                }
                else if (low == "--shot" && more) a.Shot = args[++i];
                else if (low == "--page" && more) a.Page = args[++i];
                else if (low == "--timing") { }
                else if (low == "--signedout") a.SignedOut = true;
                else if (low == "--select" && more) a.Select = args[++i];
                else if (low == "--tab" && more)
                {
                    string t = args[++i];
                    if (!int.TryParse(t, out a.Tab)) a.TabName = t;
                }
                else if (low == "--size" && more)
                {
                    string[] wh = args[++i].ToLowerInvariant().Split('x');
                    int w, h;
                    if (wh.Length == 2 && int.TryParse(wh[0], out w) && int.TryParse(wh[1], out h)) { a.Width = w; a.Height = h; }
                }
                else if (TakeInto(a, args, ref i)) { }
                else rest.Add(args[i]);
            }
            a.Rest = rest.ToArray();
            return a;
        }

        // The options of the new layout. True when args[i] was one of them; i then points at its last argument.
        public static bool TakeInto(StartArgs a, string[] args, ref int i)
        {
            string low = (args[i] ?? "").ToLowerInvariant();
            bool more = i + 1 < args.Length;
            if (low == "--layout" && more)
            {
                a.Layout = LayoutChoice.Norm(args[++i]);
                return true;
            }
            if (low == "--update" && more)
            {
                a.Update = args[++i].ToLowerInvariant();
                return true;
            }
            if (low == "--offline")
            {
                a.Offline = true;
                return true;
            }
            if (low == "--fold")
            {
                a.Fold = true;
                return true;
            }
            if (low == "--range" && more)
            {
                string r = args[++i];
                if (TimeRange.IsKnown(r)) a.Range = TimeRange.Parse(r).Id;
                return true;
            }
            if (low == "--scale" && more)
            {
                string s = args[++i];
                double p;
                if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out p) && p >= 100 && p <= 400) a.Scale = s;
                return true;
            }
            return false;
        }
    }

    // Command line options that only the window uses (--layout, --fold, --range, --scale).
    public static class StartExtras
    {
        // The options of this run. Set by Program.Main.
        public static StartArgs Current = new StartArgs();

        // The first way in for an option of the new layout. Kept for callers that parse one argument at a time.
        public static bool Take(string[] args, ref int i)
        {
            return StartArgs.TakeInto(Current, args, ref i);
        }
    }

    // How Program.Main decides between the command line and the window. TrackVice starts PolicyVice as
    // "PolicyVice.exe /snapshot <file>" and reads exit code 0 or 2 as saved, so this contract does not change.
    public static class StartRoute
    {
        public static bool IsDemo(string a)
        {
            return string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/demo", StringComparison.OrdinalIgnoreCase);
        }

        // True when the arguments left after the window options were taken out are for the command line: the first one starts with
        // "/" or "-" and is not --demo. No window, no update check, no usage question.
        public static bool IsCommandLine(string[] rest)
        {
            return rest != null && rest.Length > 0 && rest[0] != null && (rest[0].StartsWith("/") || rest[0].StartsWith("-")) && !IsDemo(rest[0]);
        }

        // The exit code of /snapshot, /report and /csv: 2 when any finding was counted, else 0. TrackVice takes 0 and 2 as saved.
        public static int ExitCode(int conflicts, int errors, int orphans, int unmanaged)
        {
            return conflicts + errors + orphans + unmanaged > 0 ? 2 : 0;
        }

        public static bool IsSavedExitCode(int code)
        {
            return code == 0 || code == 2;
        }
    }
}
