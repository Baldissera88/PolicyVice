namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Threading;
    using System.Windows.Forms;

    // What the Vice tools group shows for one tool: the sidebar, the menu and Settings read it.
    public sealed class ViceToolInfo
    {
        public string Name, Exe, Version;

        public bool Found { get { return Exe != null; } }

        // "LogVice 3.0.0", or "LogVice (not on this PC yet)".
        public string Label
        {
            get { return Found ? Name + (Version != null ? " " + Version : "") : Name + " (not on this PC yet)"; }
        }
    }

    // A thin progress bar for a row.
    public sealed class ThinBar : FlatControl
    {
        double value;

        public ThinBar()
        {
            Size = new Size(Dpi.S(220), Dpi.S(8));
            TabStop = false;
        }

        public double Value
        {
            get { return value; }
            set { this.value = Math.Max(0, Math.Min(1, value)); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Card);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - 1);
            using (SolidBrush back = new SolidBrush(Theme.Mix(T.Card, T.Text3, 0.3f))) g.FillRectangle(back, r);
            using (SolidBrush fill = new SolidBrush(T.Accent)) g.FillRectangle(fill, r.X, r.Y, (float)(r.Width * value), r.Height);
        }
    }

    // Asks before LogVice or TrackVice is downloaded, then shows the download with its size and Cancel.
    public sealed class ToolDialog : PageForm
    {
        public ToolResult Result;
        // The user chose Find <tool>.exe instead.
        public bool FindChosen;
        // True for screenshots: nothing is asked or downloaded.
        public bool Demo;

        readonly ToolGet tool;
        readonly ToolContext ctx;
        readonly bool open;
        readonly FlatButton bGo, bFind, bPage;
        readonly ThinBar bar = new ThinBar();
        static bool cleanUpHooked;
        ToolRelease rel;
        ToolWay way;
        string reason;
        volatile bool cancel;
        bool working, closeAfter;

        public ToolDialog(Theme t, ToolContext c, bool open, ToolGet tool) : base("Get " + tool.Name, t)
        {
            this.tool = tool;
            ctx = c;
            this.open = open;
            Size = new Size(Dpi.S(700), Dpi.S(430));
            way = tool.Way(c, out reason);
            bClose.Text = "Cancel";
            bClose.Primary = false;
            bClose.AutoWidth();
            bClose.Width = Math.Max(bClose.Width + Dpi.S(8), Dpi.S(96));
            bClose.ApplyTheme(t);
            // Docked from the right: Cancel, then Find <tool>.exe, then Release page, then Download and open.
            bFind = Footer("Find " + tool.ExeName, false, delegate { FindChosen = true; DialogResult = DialogResult.OK; Close(); });
            bPage = Footer("Release page", false, delegate { try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(rel != null ? rel.Url : null, tool.ReleasesUrl)); } catch (Exception) { } });
            bGo = Footer(open ? "Download and open" : "Download", true, delegate { Start(); });
            bGo.Enabled = false;
            bPage.Visible = false;
            FormClosing += delegate (object s, FormClosingEventArgs e)
            {
                // Cancel during the download stops it; the dialog closes when the download has ended.
                if (working) { cancel = true; closeAfter = true; e.Cancel = true; Say("Cancelling", "Stopping the download…", false); }
            };
            if (way == ToolWay.Blocked || way == ToolWay.NeedsWindows)
            {
                Card(way == ToolWay.NeedsWindows ? "This is Windows PE" : tool.Name + " cannot be downloaded here", reason, false);
                bGo.Visible = false;
            }
            else Card(tool.Question(null), "Asking GitHub for the latest version of " + tool.Name + "…", false);
        }

        FlatButton Footer(string text, bool primary, MethodInvoker click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Primary = primary;
            b.AutoWidth();
            b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(96));
            b.Dock = DockStyle.Right;
            b.Click += Safe.Wrap(delegate { click(); });
            b.ApplyTheme(theme);
            Panel gap = new Panel();
            gap.Width = Dpi.S(8);
            gap.Dock = DockStyle.Right;
            footer.Controls.Add(gap);
            footer.Controls.Add(b);
            gap.BringToFront();
            b.BringToFront();
            return b;
        }

        // One card with what is going on, and the progress bar under it while downloading.
        void Card(string title, string text, bool progress)
        {
            ClearItems();
            Add(new SectionTitle(tool.Name));
            SettingRow row = new SettingRow(tool == ToolGet.LogVice ? Glyphs.Log : Glyphs.Shield, title, text, progress ? bar : null);
            row.WrapAccessory = true;
            Add(row);
            if (!progress && !working && rel != null && rel.Error == null && (way == ToolWay.Install || way == ToolWay.Keep || way == ToolWay.Temp))
                Add(new SettingRow(Glyphs.Info, "Or find it yourself", "Find " + tool.ExeName + " chooses a " + tool.Name + " that is on this PC or a share. PolicyVice remembers it.", null));
            Relayout();
        }

        void Say(string title, string text, bool progress)
        {
            Card(title, text, progress);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Demo || way == ToolWay.Blocked || way == ToolWay.NeedsWindows) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                ToolRelease r = tool.Latest();
                Ui(delegate { Asked(r); });
            });
        }

        // Shows the question with the version GitHub gave. Nothing has been downloaded yet.
        public void Asked(ToolRelease r)
        {
            rel = r;
            if (r.Error != null)
            {
                Say(tool.Name + " could not be downloaded", r.Error + " Find " + tool.ExeName + ", or download it from the release page.", false);
                bPage.Visible = true;
                return;
            }
            Say(tool.Question(r), tool.WhatHappens(way, r, open), false);
            bGo.Enabled = true;
        }

        void Start()
        {
            if (rel == null || rel.Error != null || working) return;
            string work;
            try { work = way == ToolWay.Temp ? tool.NewTempFolder() : Path.Combine(Updater.UpdatesRoot, tool.Name + "-" + Guid.NewGuid().ToString("N").Substring(0, 8)); }
            catch (Exception ex) { Failed(tool.Name + " could not be downloaded: " + ex.Message); return; }
            working = true;
            cancel = false;
            bGo.Enabled = false;
            bFind.Enabled = false;
            Progress(0, 0);
            ISettingStore prefs = new PrefsSettingStore();
            ToolRelease r = rel;
            ToolContext c = ctx;
            Thread th = new Thread(delegate ()
            {
                ToolResult res = null;
                string err = null;
                bool stopped = false;
                try { res = tool.Get(r, c, work, prefs, delegate (long done, long all) { Ui(delegate { Progress(done, all); }); }, delegate { return cancel; }); }
                catch (OperationCanceledException) { stopped = true; }
                catch (ToolException ex) { err = ex.Message; }
                catch (Exception ex) { err = tool.Name + " could not be downloaded: " + ex.Message; }
                // The download folder is not needed after the exe was copied or the MSI installed.
                if (res == null || res.Way != ToolWay.Temp)
                    try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch (Exception) { }
                Ui(delegate { Ended(res, err, stopped); });
            });
            th.IsBackground = true;
            th.Start();
        }

        public void Progress(long done, long all)
        {
            bGo.Enabled = false;
            bFind.Enabled = false;
            long size = all > 0 ? all : (way == ToolWay.Install ? SizeOf(rel.Msi) : SizeOf(rel.Exe));
            bar.Value = size > 0 ? (double)done / size : 0;
            string name = way == ToolWay.Install ? tool.MsiName : tool.ExeName;
            string text = done == 0 ? "Starting…" : ToolGet.Bytes(done) + (size > 0 ? " of " + ToolGet.Bytes(size) : "");
            Say("Downloading " + name + " " + (rel.Version ?? ""), text + ". Cancel stops the download; nothing is kept.", true);
        }

        static long SizeOf(GitHubAsset a)
        {
            return a == null ? 0 : a.Size;
        }

        void Ended(ToolResult res, string err, bool stopped)
        {
            working = false;
            bFind.Enabled = true;
            if (stopped)
            {
                if (closeAfter) { Close(); return; }
                bGo.Enabled = true;
                Say("The download was cancelled", "Nothing was kept or installed. " + tool.WhatHappens(way, rel, open), false);
                return;
            }
            if (err != null)
            {
                Failed(err);
                return;
            }
            Result = res;
            if (res.Way == ToolWay.Temp && !cleanUpHooked)
            {
                cleanUpHooked = true;
                Application.ApplicationExit += delegate { ToolGet.LogVice.CleanUpSession(); ToolGet.TrackVice.CleanUpSession(); };
            }
            DialogResult = DialogResult.OK;
            Close();
        }

        public void Failed(string err)
        {
            working = false;
            Say(tool.Name + " was not downloaded", err, false);
            bPage.Visible = true;
            bGo.Enabled = false;
        }

        void Ui(MethodInvoker a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { a(); }); }); } catch (InvalidOperationException) { }
        }

        // A made-up release, for screenshots.
        public static ToolRelease DemoRelease(ToolGet tool)
        {
            string v = tool == ToolGet.LogVice ? "3.0.0" : "3.0.0";
            string at = tool.ReleasesUrl + "/download/v" + v + "/";
            ToolRelease r = new ToolRelease();
            r.Version = v;
            r.Url = tool.ReleasesUrl + "/tag/v" + v;
            r.Exe = new GitHubAsset();
            r.Exe.Name = tool.ExeName;
            r.Exe.Url = at + tool.ExeName;
            r.Exe.Size = 1843200;
            r.Msi = new GitHubAsset();
            r.Msi.Name = tool.MsiName;
            r.Msi.Url = at + tool.MsiName;
            r.Msi.Size = 2211840;
            r.Sums = new GitHubAsset();
            r.Sums.Name = Updater.SumsName;
            r.Sums.Url = at + Updater.SumsName;
            return r;
        }
    }

    // The Vice tools side of the main window: the menu, the code that opens LogVice and TrackVice, and the download with consent.
    public sealed partial class MainForm
    {
        // What decides how a tool can be got on this PC now: the same checks as the update gate, read on this thread.
        internal ToolContext ToolContextNow()
        {
            return ToolContext.From(UpdateContextNow(), Program.IsAdmin);
        }

        // LogVice and TrackVice with their version, for the sidebar group, the menu and Settings. Reads files and the registry.
        internal List<ViceToolInfo> ViceTools()
        {
            List<ViceToolInfo> l = new List<ViceToolInfo>();
            foreach (ToolGet t in new ToolGet[] { ToolGet.LogVice, ToolGet.TrackVice })
            {
                ViceToolInfo i = new ViceToolInfo();
                i.Name = t.Name;
                i.Exe = LogViceLink.Find(t);
                i.Version = i.Exe == null ? null : ToolGet.VersionOf(i.Exe);
                l.Add(i);
            }
            return l;
        }

        // The Vice tools menu: LogVice's logs, then TrackVice. A tool that is not here yet is offered for download, after asking.
        ContextMenuStrip LogViceMenu()
        {
            ContextMenuStrip m = NewMenu();
            List<ViceToolInfo> tools = ViceTools();
            ViceToolInfo lv = tools[0], tv = tools[1];
            NameLine(m, lv.Label);
            Item(m, "MDM events (Admin)", delegate { OpenInLogVice(LogViceLink.MdmAdmin); });
            Item(m, "MDM events (Operational)", delegate { OpenInLogVice(LogViceLink.MdmOperational); });
            Item(m, "Intune Management Extension logs", delegate { OpenInLogVice(LogViceLink.ImeLogs()); });
            Item(m, "Group Policy events", delegate { OpenInLogVice(LogViceLink.GroupPolicy); });
            Item(m, "Entra ID (AAD) events", delegate { OpenInLogVice(LogViceLink.Aad); });
            m.Items.Add(new ToolStripSeparator());
            NameLine(m, tv.Label);
            Item(m, tv.Found ? "Open TrackVice" : "Get TrackVice…", delegate { OpenTrackVice(); });
            m.Items.Add(new ToolStripSeparator());
            Item(m, "Collect diagnostics…", delegate { RunCollectDiagnostics(); });
            m.Items.Add(new ToolStripSeparator());
            Item(m, "Locate LogVice…", delegate { LocateTool(ToolGet.LogVice); });
            Item(m, "Locate TrackVice…", delegate { LocateTool(ToolGet.TrackVice); });
            return m;
        }

        // A line of the menu that only names a tool and its version.
        void NameLine(ContextMenuStrip m, string text)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text);
            i.Enabled = false;
            m.Items.Add(i);
        }

        void OpenInLogVice(params string[] targets)
        {
            OpenInLogViceAt(targets, null, null);
        }

        // Opens a Vice tool by name ("LogVice" or "TrackVice"), for the sidebar group and the palette.
        internal void OpenViceTool(string name)
        {
            if (string.Equals(name, "TrackVice", StringComparison.OrdinalIgnoreCase)) OpenTrackVice();
            else OpenInLogVice(LogViceLink.MdmAdmin);
        }

        string LocateLogVice()
        {
            return LocateTool(ToolGet.LogVice);
        }

        string LocateTool(ToolGet tool)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = tool.Name + "|" + tool.ExeName + "|Programs|*.exe";
                d.Title = "Locate " + tool.Name;
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                Prefs.Set(tool.PrefName, d.FileName);
                return d.FileName;
            }
        }

        // The tool is not found: asks first, then downloads it or lets the user find it. Returns the exe, or null.
        string GetTool(ToolGet tool)
        {
            ToolContext c = ToolContextNow();
            ToolResult res;
            bool find;
            using (ToolDialog d = new ToolDialog(theme, c, true, tool))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                res = d.Result;
                find = d.FindChosen;
            }
            if (find) return LocateTool(tool);
            if (res == null) return null;
            Usage.Count("get_tool");
            string exe = LogViceLink.Find(tool) ?? res.Exe;
            Status(res.Way == ToolWay.Install ? tool.Name + " " + res.Version + " is installed." : res.Way == ToolWay.Temp ? tool.Name + " " + res.Version + " is in a temporary folder until PolicyVice closes." : tool.Name + " " + res.Version + " is in " + tool.KeepFolder + ".");
            return exe;
        }

        // Opens TrackVice in the theme of PolicyVice. Not there yet: asks, then gets it.
        void OpenTrackVice()
        {
            string exe = LogViceLink.Find(ToolGet.TrackVice);
            if (exe == null) exe = GetTool(ToolGet.TrackVice);
            if (exe == null) return;
            try
            {
                LogViceLink.OpenTrackVice(exe);
                Usage.Count("open_trackvice");
                Status("Opened TrackVice.");
            }
            catch (Exception ex) { Fail(ex); }
        }

        // ---------- LogVice at the place that matters ----------

        // Opens LogVice on the targets. LogVice 2 and later also take --find and --time: it lands on the row with the text or the
        // time. An older LogVice only gets the targets. The theme goes along for LogVice 2 and later.
        void OpenInLogViceAt(string[] targets, string find, DateTime? time)
        {
            if (targets == null || targets.Length == 0) return;
            if (remote != null) { Status(RemoteView.ReasonLogVice(remote.Computer)); return; }
            string exe = LogViceLink.Find(ToolGet.LogVice);
            if (exe == null)
            {
                exe = GetTool(ToolGet.LogVice);
                if (exe == null) return;
            }
            try
            {
                List<string> clean = new List<string>();
                foreach (string t in targets)
                {
                    if (string.IsNullOrEmpty(t)) continue;
                    clean.Add(t.StartsWith("evt:", StringComparison.Ordinal) ? t : t.TrimEnd('\\'));
                }
                LogViceJump jump = new LogViceJump();
                jump.Time = time;
                if (!string.IsNullOrEmpty(find) && find.IndexOfAny(new char[] { '\r', '\n' }) < 0) jump.Find = find;
                jump.Theme = Program.ThemeOverride ?? Theme.SavedName();
                ProcessStartInfo psi = new ProcessStartInfo(exe, ToolLink.BuildArguments(clean.ToArray(), jump, ToolGet.VersionOf(exe)));
                psi.UseShellExecute = false;
                Process.Start(psi);
                Usage.Count("open_logvice");
                List<string> names = new List<string>();
                foreach (string t in clean) names.Add(t.StartsWith("evt:", StringComparison.Ordinal) ? t.Substring(4) : Path.GetFileName(t));
                Status("Opened in LogVice: " + string.Join(", ", names.ToArray()));
            }
            catch (Exception ex) { Fail(ex); }
        }

        // Screenshots: the question before a download, the download, a failed check, Windows PE and a device that deploys.
        public static readonly string[] ViceToolPages = { "tool-get", "tool-progress", "tool-failed", "tool-pe", "tool-deploying", "trackvice-get" };

        internal Form ShotViceTool()
        {
            ToolContext c = new ToolContext();
            c.Window = true;
            string page = Program.Start.Page;
            if (page == "tool-pe") c.WinPE = true;
            if (page == "tool-deploying") c.Oobe = true;
            ToolGet tool = page == "trackvice-get" ? ToolGet.TrackVice : ToolGet.LogVice;
            ToolDialog d = new ToolDialog(theme, c, true, tool);
            d.Demo = true;
            ToolRelease r = ToolDialog.DemoRelease(tool);
            d.Shown += delegate
            {
                if (page == "tool-pe") return;
                d.Asked(r);
                if (page == "tool-progress") d.Progress(1048576, r.Exe.Size);
                else if (page == "tool-failed") d.Failed("The downloaded " + tool.ExeName + " does not match its checksum in SHA256SUMS.txt, so it was not used and nothing was installed. Try again later, or download " + tool.Name + " from " + r.Url + ".");
            };
            return d;
        }
    }
}
