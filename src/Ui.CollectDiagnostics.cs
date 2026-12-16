namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    // Collect diagnostics: reads this PC once more, gathers the MDM and IME evidence into one zip, and offers to
    // save it or open the logs in LogVice. Nothing is sent anywhere, and nothing in the zip is masked.
    public sealed class CollectDiagnosticsForm : PageForm
    {
        readonly Snapshot given;
        readonly string unavailable;
        readonly SettingRow status;
        readonly BusyBar busy = new BusyBar();
        readonly FlatButton bStart, bSave, bLogs;
        DiagCancel cancel;
        volatile WinDiagRunner runner;
        Thread worker;
        string work, zip;
        bool running;

        // Opens log files in LogVice. Set by the caller; the button is hidden while it is null.
        public Func<string[], bool> OpenLogs;

        // The demo has no PC to read: Collect plays a made-up run and makes no zip.
        public bool Demo;

        // snap: the snapshot of this PC as shown now, or null to read it again. unavailable: why nothing can be collected, or null.
        public CollectDiagnosticsForm(Theme t, Snapshot snap, string unavailableReason) : base("Collect diagnostics", t)
        {
            given = snap;
            unavailable = unavailableReason;
            Size = new System.Drawing.Size(Dpi.S(720), Dpi.S(620));
            Add(new SettingRow(Glyphs.Export, "What this collects",
                "One zip with the PolicyVice snapshot and device report of this PC, dsregcmd /status, the Intune Management Extension registry keys and logs, the MDM admin and operational event logs, and the MDM diagnostics cab. A part that cannot be read is left out and named in the notes file.", null));
            Add(new SettingRow(Glyphs.Shield, "Check it before you send it",
                DiagnosticsPack.NotMasked + " Nothing is sent by PolicyVice: you choose where the zip goes.", null));
            status = new SettingRow(Glyphs.Info, unavailable != null ? "Not available now" : "Ready", unavailable ?? "Press Collect. It can take a minute or two. The MDM diagnostics tool is the slowest part, and some parts need administrator rights.", busy);
            Add(status);
            bStart = AddFooterButton("Collect", true, delegate { StartOrCancel(); });
            bSave = AddFooterButton("Save zip", false, delegate { SaveZip(); });
            bLogs = AddFooterButton("Open in LogVice", false, delegate { OpenInLogVice(); });
            bSave.Visible = false;
            bLogs.Visible = false;
            bClose.Primary = false;
            bClose.ApplyTheme(t);
            bStart.Enabled = unavailable == null;
            FormClosing += delegate (object s, FormClosingEventArgs e)
            {
                if (running && cancel != null) { cancel.Cancelled = true; StopRunner(); }
            };
            FormClosed += delegate { Cleanup(); };
        }

        void Say(string title, string text)
        {
            status.Title = title;
            status.Desc = text;
            status.Invalidate();
            Relayout();
        }

        void StartOrCancel()
        {
            if (running)
            {
                if (cancel != null) cancel.Cancelled = true;
                StopRunner();
                bStart.Enabled = false;
                Say("Stopping", "Finishing the part that is running.");
                return;
            }
            if (Demo) { PlayDemo(false, false); return; }
            Cleanup();
            work = Path.Combine(Path.GetTempPath(), "PolicyVice-diag-" + Guid.NewGuid().ToString("N"));
            try { DiagnosticsPack.MakePrivateFolder(work); }
            catch (Exception ex)
            {
                work = null;
                Say("Could not start", "A private folder for the collection could not be made: " + ex.Message);
                return;
            }
            running = true;
            cancel = new DiagCancel();
            bStart.Text = "Cancel";
            bStart.Invalidate();
            bSave.Visible = bLogs.Visible = false;
            busy.Running = true;
            Say("Collecting", "Starting.");
            Usage.Count("collect_diagnostics");
            string folder = work;
            DiagCancel c = cancel;
            Snapshot snap = given;
            worker = new Thread(delegate () { Work(folder, c, snap); });
            worker.IsBackground = true;
            worker.Start();
        }

        // Ends the program that runs now (the MDM diagnostics tool can take two minutes), so Cancel and Close do not wait for it.
        void StopRunner()
        {
            WinDiagRunner r = runner;
            if (r != null) r.Stop();
        }

        // The made-up run of the demo, and for screenshots (--select running shows it half way).
        public void PlayDemo(bool stopHalfway, bool finishAtOnce)
        {
            string[] steps = { "Reading this PC", "Saving the device report", "Exporting the MDM event logs", "Running dsregcmd /status", "Running the MDM diagnostics tool", "Writing the zip" };
            running = true;
            bStart.Text = "Cancel";
            bStart.Invalidate();
            bSave.Visible = bLogs.Visible = false;
            busy.Running = true;
            int at = 0;
            Say("Collecting", steps[0]);
            if (stopHalfway) { at = 4; Say("Collecting", steps[at]); return; }
            MethodInvoker done = delegate
            {
                running = false;
                busy.Running = false;
                bStart.Text = "Collect again";
                bStart.Invalidate();
                Say("Done (demo)", "9 files, 4.2 MB. 1 part was left out: see " + DiagnosticsPack.NotesName + " in the zip. This is made-up data: the demo makes no zip. " + DiagnosticsPack.NotMasked);
                bSave.Visible = true;
                bLogs.Visible = OpenLogs != null;
            };
            if (finishAtOnce) { done(); return; }
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 700;
            t.Tick += Safe.Wrap(delegate
            {
                at++;
                if (running && at < steps.Length) { Say("Collecting", steps[at]); return; }
                t.Stop();
                t.Dispose();
                if (running) done();
            });
            t.Start();
        }

        void Progress(string text)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { if (running) Say("Collecting", text); }); }
            catch (Exception) { }
        }

        void Work(string folder, DiagCancel c, Snapshot snap)
        {
            DiagResult r = null;
            try
            {
                DiagInput i = new DiagInput();
                WinDiagRunner run = new WinDiagRunner();
                runner = run;
                i.Runner = run;
                i.WorkFolder = folder;
                i.Cancel = c;
                i.Progress = Progress;
                i.Version = AppInfo.Version;
                i.NowUtc = DateTime.UtcNow;
                i.ImeLogFolder = ImeLog.DefaultFolder;
                Progress("Reading this PC");
                string note = null;
                try
                {
                    if (snap == null) snap = Program.CollectLive(7);
                    i.Computer = snap.Computer ?? "";
                    using (MemoryStream ms = new MemoryStream())
                    {
                        snap.Save(ms);
                        i.SnapshotJson = ms.ToArray();
                    }
                    i.ReportHtml = DeviceReport.Html(snap);
                    string csv = Path.Combine(folder, "settings.csv");
                    Report.Csv(snap, csv);
                    i.SettingsCsv = File.ReadAllBytes(csv);
                    File.Delete(csv);
                }
                catch (Exception ex) { note = "PolicyVice could not read this PC: " + ex.Message; }
                i.SnapshotNote = note;
                string path = Path.Combine(folder, DiagnosticsPack.ZipName(i.Computer, DateTime.Now));
                r = DiagnosticsPack.Build(path, i);
                if (r != null && r.Error == null) r.ZipPath = path;
            }
            catch (Exception ex)
            {
                r = new DiagResult();
                r.Error = ex.Message;
            }
            try
            {
                if (IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)delegate { Finished(r); });
            }
            catch (Exception) { }
        }

        void Finished(DiagResult r)
        {
            running = false;
            busy.Running = false;
            bStart.Text = "Collect again";
            bStart.Enabled = true;
            bStart.Invalidate();
            if (r == null || r.Error != null)
            {
                Say("Could not collect", r != null ? r.Error : "Nothing was collected.");
                return;
            }
            if (r.Cancelled)
            {
                Say("Cancelled", "Nothing was kept.");
                return;
            }
            zip = r.ZipPath;
            StringBuilder b = new StringBuilder();
            b.Append(r.Entries.Count).Append(r.Entries.Count == 1 ? " file, " : " files, ").Append(DiagnosticsPack.Size(r.Bytes)).Append(".");
            if (r.Failed > 0) b.Append(" ").Append(r.Failed).Append(r.Failed == 1 ? " part was left out" : " parts were left out").Append(": see ").Append(DiagnosticsPack.NotesName).Append(" in the zip.");
            b.Append(" ").Append(DiagnosticsPack.NotMasked);
            Say("Done", b.ToString());
            bSave.Visible = true;
            bLogs.Visible = OpenLogs != null;
        }

        void SaveZip()
        {
            if (Demo) { Say("Demo", "The demo made no zip, so there is nothing to save."); return; }
            if (zip == null || !File.Exists(zip)) return;
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Save the diagnostics zip";
                d.Filter = "Zip file|*.zip";
                d.FileName = Path.GetFileName(zip);
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.Copy(zip, d.FileName, true);
                    Say("Saved", "Saved to " + ShownPath.Of(d.FileName) + ". " + DiagnosticsPack.NotMasked);
                }
                catch (Exception ex) { Say("Could not save", ex.Message); }
            }
        }

        void OpenInLogVice()
        {
            if (OpenLogs == null) return;
            List<string> logs = new List<string>();
            try
            {
                string f = ImeLog.DefaultFolder;
                if (f != null && Directory.Exists(f))
                    foreach (string p in Directory.GetFiles(f, "*.log")) logs.Add(p);
            }
            catch (Exception) { }
            logs.Add(LogViceLink.MdmAdmin);
            if (!OpenLogs(logs.ToArray())) Say("LogVice did not open", "LogVice could not be started. Install it from Settings, Vice tools.");
        }

        void Cleanup()
        {
            zip = null;
            string w = work;
            work = null;
            if (w == null) return;
            try { Directory.Delete(w, true); } catch (Exception) { }
        }
    }
}
