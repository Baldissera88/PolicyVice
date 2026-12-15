namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    // What a screenshot run asks for: --shot <file>, --page <name>, --size <W>x<H>, --select <text> and --tab <n or name>.
    public sealed class StartOptions
    {
        public string Shot, Page, Select, TabName;
        // /computer <name>: the window connects to this PC at start.
        public string Computer;
        public int Tab = -1;
        // --signedout: the demo starts without the Intune sign-in.
        public bool SignedOut;
        public System.Drawing.Size Size;
    }

    public static class Program
    {
        public const string Developer = AppInfo.Developer;
        public const string BuildDate = "3 December 2026";
        public static readonly StartOptions Start = new StartOptions();
        // A theme given with --theme for this run only, or null.
        public static string ThemeOverride;

        [DllImport("kernel32.dll")]
        static extern bool AttachConsole(int pid);

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        public static string Version
        {
            get { return AppInfo.Version; }
        }

        public static string Location
        {
            get
            {
                try
                {
                    string p = typeof(Program).Assembly.Location;
                    return string.IsNullOrEmpty(p) ? Application.ExecutablePath : p;
                }
                catch (Exception) { return Application.ExecutablePath; }
            }
        }

        public static bool IsAdmin
        {
            get
            {
                try
                {
                    return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent()).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
                }
                catch (Exception) { return false; }
            }
        }

        public static string CurrentSid
        {
            get
            {
                try { return System.Security.Principal.WindowsIdentity.GetCurrent().User.Value; }
                catch (Exception) { return null; }
            }
        }

        static Icon icon;

        public static Icon AppIcon()
        {
            if (icon != null) return icon;
            try
            {
                using (Stream s = typeof(Program).Assembly.GetManifestResourceStream("PolicyVice.ico"))
                {
                    if (s != null) icon = new Icon(s);
                }
            }
            catch (Exception) { }
            return icon;
        }

        public static string OsVersion()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey hklm = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                using (Microsoft.Win32.RegistryKey k = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        string name = Convert.ToString(k.GetValue("ProductName"));
                        string disp = Convert.ToString(k.GetValue("DisplayVersion"));
                        string build = Convert.ToString(k.GetValue("CurrentBuild"));
                        object ubr = k.GetValue("UBR");
                        int b;
                        if (int.TryParse(build, out b) && b >= 22000) name = name.Replace("Windows 10", "Windows 11");
                        return (name + " " + disp).Trim() + " (" + build + (ubr != null ? "." + ubr : "") + ")";
                    }
                }
            }
            catch (Exception) { }
            return Environment.OSVersion.VersionString;
        }

        public static CollectOptions Options(int days)
        {
            CollectOptions o = new CollectOptions();
            o.EventDays = days;
            o.CurrentUserSid = CurrentSid;
            o.Computer = Environment.MachineName;
            o.UserName = Environment.UserDomainName + "\\" + Environment.UserName;
            o.OsVersion = OsVersion();
            o.Elevated = IsAdmin;
            o.Version = Version;
            return o;
        }

        static AdmxCatalog catalog;
        static string ingestionStamp;

        // The ADMX files are read once. The ingested ADMX folder is read again when a sync added or changed files.
        public static AdmxCatalog Catalog()
        {
            string stamp = FolderStamp(AdmxCatalog.IngestionFolder);
            if (catalog != null && stamp == ingestionStamp) return catalog;
            AdmxCatalog c = new AdmxCatalog();
            c.LoadFolder(AdmxCatalog.DefaultFolder);
            c.LoadIngested(AdmxCatalog.IngestionFolder);
            catalog = c;
            ingestionStamp = stamp;
            return c;
        }

        static string FolderStamp(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return "";
                long n = 0, last = 0;
                foreach (FileInfo f in new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories))
                {
                    n++;
                    last = Math.Max(last, f.LastWriteTimeUtc.Ticks);
                }
                return n.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + last.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (UnauthorizedAccessException) { return "denied"; }
            catch (Exception) { return ""; }
        }

        public static Snapshot CollectLive(int days)
        {
            Snapshot s;
            AdmxCatalog c = Catalog();
            using (LiveRegistry reg = new LiveRegistry())
            {
                s = Collector.Collect(reg, new LiveRsop(), new LiveEvents(), c, Options(days));
            }
            if (ingestionStamp == "denied")
            {
                string n = "The ingested ADMX folder " + AdmxCatalog.IngestionFolder + " could not be read, so values from ingested ADMX may show as Unmanaged. Run PolicyVice as administrator.";
                s.Notes.Add(n);
                s.Device.Add("Collection", "Note", n);
            }
            // The registry has only app IDs. The Intune Management Extension logs name them.
            try { ImeLog.FillNamesFromFolder(s.Intune, ImeLog.DefaultFolder); }
            catch (Exception) { }
            // Names saved from Intune with "Get names from Intune" replace the log names, also for scripts and remediations.
            try { NameCache.Apply(s.Intune, NameCache.Load(s.Device.Get("Tenant ID"))); }
            catch (Exception) { }
            s.SourceKind = SnapshotSources.KindLocal;
            s.SourceText = SnapshotSources.ThisPc;
            return s;
        }

        // Reads another PC over the network: the same Snapshot as CollectLive, with the source set. Blocks, so call it on a thread.
        public static Snapshot CollectRemote(RemoteOptions o, System.Threading.CancellationToken cancel)
        {
            if (string.IsNullOrEmpty(o.Version)) o.Version = Version;
            Snapshot s = RemoteCollector.Collect(o, cancel);
            s.SourceKind = SnapshotSources.KindNetwork;
            s.SourceText = SnapshotSources.OverNetwork(s.Computer);
            return s;
        }

        public static bool RestartElevated()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath);
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                System.Diagnostics.Process.Start(psi);
                return true;
            }
            catch (Exception) { return false; }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            args = args ?? new string[0];
            // "Since last time" compares with the last read saved before this moment.
            History.SessionStartUtc = DateTime.UtcNow;
            foreach (string a in args) if (string.Equals(a, "--timing", StringComparison.OrdinalIgnoreCase)) { StartTiming.Begin(); break; }
            // --theme <name> sets the theme for this run only. --shot, --page, --size, --select and --tab are for screenshots.
            {
                List<string> rest = new List<string>();
                for (int i = 0; i < args.Length; i++)
                {
                    string low = args[i].ToLowerInvariant();
                    if ((low == "--theme" || low == "/theme") && i + 1 < args.Length)
                    {
                        string want = args[++i];
                        if (Palettes.Find(want) != null || string.Equals(want, "system", StringComparison.OrdinalIgnoreCase)) ThemeOverride = want;
                    }
                    else if (low == "--shot" && i + 1 < args.Length) Start.Shot = args[++i];
                    else if (low == "--page" && i + 1 < args.Length) Start.Page = args[++i];
                    else if (low == "--timing") { }
                    else if (low == "--signedout") Start.SignedOut = true;
                    else if (low == "--select" && i + 1 < args.Length) Start.Select = args[++i];
                    else if (low == "--tab" && i + 1 < args.Length)
                    {
                        string t = args[++i];
                        if (!int.TryParse(t, out Start.Tab)) Start.TabName = t;
                    }
                    else if (low == "--size" && i + 1 < args.Length)
                    {
                        string[] wh = args[++i].ToLowerInvariant().Split('x');
                        int w, h;
                        if (wh.Length == 2 && int.TryParse(wh[0], out w) && int.TryParse(wh[1], out h)) Start.Size = new System.Drawing.Size(w, h);
                    }
                    else if (StartExtras.Take(args, ref i)) { }
                    else rest.Add(args[i]);
                }
                args = rest.ToArray();
            }
            // /computer <name> alone opens the window on that PC. With /snapshot, /report or /csv it stays on the command line.
            {
                string pc;
                bool window;
                ComputerArgs.Parse(args, out pc, out window);
                if (window)
                {
                    Start.Computer = pc;
                    List<string> keep = new List<string>();
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (string.Equals(args[i].TrimStart('/', '-'), "computer", StringComparison.OrdinalIgnoreCase)) { i++; continue; }
                        keep.Add(args[i]);
                    }
                    args = keep.ToArray();
                }
            }
            // A screenshot run saves nothing to the registry.
            if (Start.Shot != null) Prefs.ReadOnly = true;
            if (UpdateJob.Is(args))
            {
                // The helper of an update: PolicyVice has closed, or is about to.
                try { SetProcessDPIAware(); } catch (Exception) { }
                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                }
                catch (InvalidOperationException) { }
                try
                {
                    using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Dpi.Scale = Math.Max(1f, g.DpiX / 96f);
                }
                catch (Exception) { }
                UpdateJob job = new UpdateJob(args);
                Application.Run(new UpdateWindow(job));
                return job.Result;
            }
            if (args.Length > 0 && (args[0].StartsWith("/") || args[0].StartsWith("-")) && !IsDemo(args[0]))
            {
                try { AttachConsole(-1); } catch (Exception) { }
                Console.WriteLine();
                int code = Cli.Run(args);
                return code;
            }
            AppDomain.CurrentDomain.UnhandledException += delegate (object sender, UnhandledExceptionEventArgs e)
            {
                Exception ex = e.ExceptionObject as Exception;
                UsageHooks.Crashed(ex);
                // Also on stderr, so a run without a person to press OK still says what happened.
                try { Console.Error.WriteLine(ex != null ? ex.ToString() : "Unknown error"); } catch (Exception) { }
                MessageBox.Show(ex != null ? ex.ToString() : "Unknown error", "PolicyVice", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            try { SetProcessDPIAware(); } catch (Exception) { }
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
            }
            catch (InvalidOperationException) { }
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Dpi.Scale = Math.Max(1f, g.DpiX / 96f);
            }
            catch (Exception) { }
            Fonts.Init();
            try { Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); } catch (Exception) { }
            Application.ThreadException += delegate (object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                UsageHooks.Crashed(e.Exception);
                if (Safe.Reporter != null) Safe.Report(e.Exception);
                else MessageBox.Show(e.Exception.Message, "PolicyVice", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            UsageHooks.Begin();
            string open = null;
            bool demo = false;
            foreach (string a in args)
            {
                if (IsDemo(a)) demo = true;
                else if (a.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) open = a;
            }
            using (MainForm f = new MainForm(open, demo))
            {
                Application.Run(f);
            }
            return 0;
        }

        static bool IsDemo(string a)
        {
            return string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/demo", StringComparison.OrdinalIgnoreCase);
        }
    }

    // Command line use, for scripts and Intune remediations.
    public static class Cli
    {
        public static readonly string[][] Help =
        {
            new string[] { "PolicyVice.exe", "Open the window" },
            new string[] { "PolicyVice.exe <snapshot.json>", "Open a saved snapshot" },
            new string[] { "/snapshot <file.json>", "Save a snapshot of this device" },
            new string[] { "/report <file.html>", "Save an HTML report of this device" },
            new string[] { "/csv <file.csv>", "Save all settings as CSV" },
            new string[] { "/diff <a.json> <b.json>", "Compare two snapshots. Add /out <file.html> for a report" },
            new string[] { "/explain <name>", "Look a setting up in the built-in catalog. Add /out <file.txt> to write it to a file" },
            new string[] { "/computer <name>", "Read another Windows PC over the network, read-only. Alone it opens the window on that PC. With /snapshot, /report or /csv it saves a file and opens no window" },
            new string[] { "/days <n>", "Days of MDM events to read (default 7)" },
            new string[] { "/checkupdate", "Ask GitHub if there is a newer PolicyVice" },
            new string[] { "--demo", "Open the window with sample data" },
            new string[] { "--timing", "Write how long each step of the start took to %TEMP%\\PolicyVice-start.txt" },
            new string[] { "--theme <name>", "Use a theme for this run: System, Light, Dark, Vice, Terminal, Amber or Synthwave" },
        };

        public static void Usage()
        {
            Console.WriteLine("PolicyVice " + Program.Version + " - policy inspector for Intune, MDM and Group Policy");
            Console.WriteLine();
            foreach (string[] h in Help) Console.WriteLine("  " + h[0].PadRight(32) + h[1]);
            Console.WriteLine();
            Console.WriteLine("Exit codes: 0 done, 1 error or nothing found (/explain), 2 findings were found (for /snapshot, /report and /csv)");
        }

        static int CheckUpdate()
        {
            UpdateInfo r = Updater.Check();
            if (r.Error != null)
            {
                Console.WriteLine(r.Error);
                return 1;
            }
            if (r.Newer)
            {
                Console.WriteLine("PolicyVice " + r.Latest + " is available. You have " + Program.Version + ".");
                Console.WriteLine(r.Url);
            }
            else Console.WriteLine("PolicyVice " + Program.Version + " is up to date.");
            return 0;
        }

        public static int Run(string[] args)
        {
            string snapshot = null, report = null, csv = null, out_ = null, explain = null, computer = null;
            bool checkUpdate = false;
            List<string> diff = new List<string>();
            int days = 7;
            try
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i].TrimStart('/', '-').ToLowerInvariant();
                    switch (a)
                    {
                        case "snapshot": snapshot = Next(args, ref i); break;
                        case "report": report = Next(args, ref i); break;
                        case "csv": csv = Next(args, ref i); break;
                        case "out": out_ = Next(args, ref i); break;
                        case "explain": explain = Next(args, ref i); break;
                        case "computer": computer = Next(args, ref i); break;
                        case "days": days = int.Parse(Next(args, ref i)); break;
                        case "checkupdate": checkUpdate = true; break;
                        case "diff": diff.Add(Next(args, ref i)); diff.Add(Next(args, ref i)); break;
                        case "?":
                        case "h":
                        case "help": Usage(); return 0;
                        default: throw new ArgumentException("Unknown option: " + args[i]);
                    }
                }
                if (checkUpdate) return CheckUpdate();
                if (explain != null) return Explain(explain, out_);
                if (diff.Count == 2)
                {
                    Snapshot a = Snapshot.Load(diff[0]), b = Snapshot.Load(diff[1]);
                    List<Change> changes = Differ.Compare(a, b);
                    foreach (Change c in changes)
                        Console.WriteLine(c.Kind.PadRight(8) + " " + c.Layer.PadRight(8) + " " + c.Area + "\\" + c.Name + "  " + (c.OldValue ?? "") + " -> " + (c.NewValue ?? ""));
                    Console.WriteLine(changes.Count + " differences");
                    if (out_ != null) File.WriteAllText(out_, Report.DiffHtml(Title(a), Title(b), changes, Program.Version));
                    return 0;
                }
                if (snapshot == null && report == null && csv == null)
                {
                    Usage();
                    return 1;
                }
                Snapshot s = computer != null ? ReadComputer(computer, days) : Program.CollectLive(days);
                if (snapshot != null) s.Save(snapshot);
                if (report != null) File.WriteAllText(report, Report.Html(s));
                if (csv != null) Report.Csv(s, csv);
                int conflicts = s.Count(FindingKinds.Conflict), errors = s.Count(FindingKinds.Error), orphans = s.Count(FindingKinds.Orphan), unmanaged = s.Count(FindingKinds.Unmanaged);
                Console.WriteLine(s.Computer + ": " + s.CountLayer(Layers.Mdm) + " MDM settings, " + s.CountSource(Sources.GroupPolicy) + " Group Policy values, " +
                    conflicts + " conflicts, " + errors + " with errors, " + orphans + " orphans, " + unmanaged + " unmanaged");
                if (computer == null && !s.Elevated) Console.WriteLine("Not run as administrator: some keys and Resultant Set of Policy may be missing.");
                return conflicts + errors + orphans + unmanaged > 0 ? 2 : 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("PolicyVice: " + ex.Message);
                return 1;
            }
        }

        // /computer <name>: reads the PC with the account of the person who runs PolicyVice. Steps go to the console.
        static Snapshot ReadComputer(string computer, int days)
        {
            RemoteTarget target;
            RemoteIssue bad;
            if (!RemoteTarget.TryParse(computer, out target, out bad)) throw new ArgumentException(bad.ToString());
            RemoteOptions o = new RemoteOptions();
            o.Computer = target.Host;
            o.EventDays = days;
            string last = null;
            o.Progress = delegate (RemoteProgress p)
            {
                if (p.Step == last) return;
                last = p.Step;
                Console.WriteLine("  " + p.Step);
            };
            Console.WriteLine("Reading " + target.ShortName + " over the network (read-only)...");
            return Program.CollectRemote(o, System.Threading.CancellationToken.None);
        }

        // The catalog lookup of /explain. It needs no administrator rights and does not read the device.
        static int Explain(string query, string outFile)
        {
            string text = Lookup.Explain(CspCatalog.Embedded(), query, null);
            if (text == null)
            {
                Console.Error.WriteLine("PolicyVice: no setting found for \"" + query + "\".");
                return 1;
            }
            if (outFile != null) File.WriteAllText(outFile, text + "\r\n", new System.Text.UTF8Encoding(false));
            else Console.WriteLine(text);
            return 0;
        }

        public static string Title(Snapshot s)
        {
            return s.Computer + " " + s.TakenUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        }

        static string Next(string[] args, ref int i)
        {
            if (i + 1 >= args.Length) throw new ArgumentException("Missing value after " + args[i]);
            return args[++i];
        }
    }
}
