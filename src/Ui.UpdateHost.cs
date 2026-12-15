namespace PolicyVice
{
    using System;
    using System.Threading;
    using System.Windows.Forms;

    // The update side of the main window. Package B owns this file.
    public sealed partial class MainForm
    {
        // ---------- updates ----------

        System.Windows.Forms.Timer updateTimer;

        // The state of this device now, read fresh each time. Runs on any thread.
        internal UpdateContext UpdateContextNow()
        {
            return UpdateGate.Now(Program.Start.Shot != null);
        }

        // First check a few seconds after the window opens, then every few hours while it stays open.
        // A demo or screenshot run makes no automatic check. Only the window sets the gate: the command line never checks by itself.
        void StartUpdates()
        {
            Updater.Gate = delegate { return UpdateGate.Reason(UpdateContextNow()); };
            Updater.InstallGate = delegate { return UpdateGate.InstallReason(UpdateContextNow()); };
            if (demo || Program.Start.Shot != null) return;
            Updater.CleanUp(Program.Location);
            SayIfNotInstalled();
            ShowWhatsNewOnce();
            System.Windows.Forms.Timer first = new System.Windows.Forms.Timer();
            first.Interval = Updater.FirstCheckSeconds * 1000;
            first.Tick += Safe.Wrap(delegate
            {
                first.Stop();
                first.Dispose();
                RunUpdateCheck();
                updateTimer = new System.Windows.Forms.Timer();
                updateTimer.Interval = Updater.RepeatHours * 3600 * 1000;
                updateTimer.Tick += Safe.Wrap(delegate { RunUpdateCheck(); });
                updateTimer.Start();
            });
            first.Start();
        }

        // An install was started before this start: say so when it did not change the version.
        void SayIfNotInstalled()
        {
            string expected = Prefs.Get(Updater.ExpectedPref, "");
            if (expected.Length == 0) return;
            Prefs.Set(Updater.ExpectedPref, null);
            string still = Updater.NotInstalled(expected, AppInfo.Version);
            if (still == null) { Usage.Count("update_installed"); return; }
            System.Windows.Forms.Timer once = new System.Windows.Forms.Timer();
            once.Interval = 1500;
            once.Tick += Safe.Wrap(delegate
            {
                once.Stop();
                once.Dispose();
                if (IsDisposed) return;
                if (MessageBox.Show(this, still + "\r\n\r\nOpen the release page?", "PolicyVice update", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    try { LaunchGuard.OpenWeb(Updater.ReleasesUrl); } catch (Exception) { }
            });
            once.Start();
        }

        void RunUpdateCheck()
        {
            if (Updater.CheckBlocked != null || Updater.OnHold || !Updater.DueAt(DateTime.UtcNow)) return;
            Updater.CheckAsync(delegate (UpdateInfo r)
            {
                try { BeginInvoke((MethodInvoker)delegate { UpdateChecked(r); }); }
                catch (Exception) { }
            });
        }

        void UpdateChecked(UpdateInfo r)
        {
            if (r != null && r.Publishing && r.Error == null) { Status("PolicyVice " + r.Latest + " is being published. It is offered when the release is complete."); return; }
            if (r == null || !r.Newer || r.Error != null) return;
            // Do not take the place of the message about administrator rights.
            if (banner.Visible) { Status("PolicyVice " + r.Latest + " is available. Settings > Updates shows what is new."); return; }
            Banner("PolicyVice " + r.Latest + " is available. You have " + AppInfo.Version + ".", false, "Update");
        }

        void ShowUpdate()
        {
            UpdateInfo r = Updater.Last;
            if (r == null || !r.Newer) return;
            using (UpdateDialog d = new UpdateDialog(theme, r)) d.ShowDialog(this);
            if (bannerAction == "Update" && !Updater.CanInstall(r, Updater.IsInstalled(Program.Location))) Banner(null, false, null);
        }
    }
}
