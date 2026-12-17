namespace PolicyVice
{
    using System;
    using System.Threading;
    using System.Windows.Forms;

    // The update side of the main window.
    public sealed partial class MainForm
    {
        // ---------- updates ----------

        // The state of this device now, read fresh each time. Runs on any thread.
        internal UpdateContext UpdateContextNow()
        {
            return UpdateGate.Now(Program.Start.Shot != null);
        }

        // Checks at every start, right after the window is shown, in the background, and every 6 hours while it stays open (the card's driver).
        // A demo or screenshot run makes no check and shows a made-up state. Only the window sets the gate: the command line never
        // checks by itself.
        void StartUpdates()
        {
            Updater.Gate = delegate { return UpdateGate.Reason(UpdateContextNow()); };
            Updater.InstallGate = delegate { return UpdateGate.InstallReason(UpdateContextNow()); };
            if (demo || Program.Start.Shot != null) return;
            Updater.CleanUp(Program.Location);
            SayIfNotInstalled();
            ShowWhatsNewOnce();
            // At once, then every 6 hours, one check at a time: the version card on the Start page runs it and shows the answer.
            OpenVersionCard();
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
