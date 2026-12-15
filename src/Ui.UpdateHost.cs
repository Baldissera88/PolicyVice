namespace PolicyVice
{
    using System;
    using System.Windows.Forms;

    // The update side of the main window. Package B owns this file.
    public sealed partial class MainForm
    {
        // ---------- updates ----------

        System.Windows.Forms.Timer updateTimer;

        // First check a few seconds after the window opens, then every few hours while it stays open.
        // A demo or screenshot run makes no update check.
        void StartUpdates()
        {
            if (demo || Program.Start.Shot != null) return;
            Updater.CleanUp(Program.Location);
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

        void RunUpdateCheck()
        {
            if (Updater.CheckBlocked != null || !Updater.DueAt(DateTime.UtcNow)) return;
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
