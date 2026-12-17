namespace PolicyVice
{
    using System;
    using System.Threading;
    using System.Windows.Forms;

    // The update side of the main window.
    public sealed partial class MainForm
    {
        // ---------- updates ----------

        System.Windows.Forms.Timer updateTimer;

        // The state of this device now, read fresh each time. Runs on any thread.
        internal UpdateContext UpdateContextNow()
        {
            return UpdateGate.Now(Program.Start.Shot != null);
        }

        // ---------- the version card of the Start page ----------

        // The answer of the last check in this window, and whether a check runs now. The card shows them.
        UpdateInfo versionResult;
        bool versionChecking;
        bool? versionMsi;
        // A made-up state for a demo or screenshot run, which never asks GitHub.
        VersionFacts versionSample;

        void WireVersionCard()
        {
            VersionCard c = overview.Card;
            c.CheckClicked += delegate { if (versionSample != null) { Status("Demo: GitHub is not asked."); return; } RunUpdateCheck(); };
            c.WhatsNewClicked += delegate { ShowReadyNotes(); };
            c.UpdateClicked += delegate { UpdateClickedOnCard(); };
        }

        VersionFacts VersionFactsNow()
        {
            if (versionSample != null) return versionSample;
            VersionFacts f = new VersionFacts();
            f.Product = "PolicyVice";
            f.Version = AppInfo.Version;
            f.BuildDate = Program.BuildDate;
            if (versionMsi == null) versionMsi = Updater.IsInstalled(Program.Location);
            f.Msi = versionMsi.Value;
            f.PolicyCheck = Updater.PolicyBlocksCheck;
            f.PolicyInstall = Updater.Policy(Updater.PolicyInstall);
            f.BlockedReason = Updater.CheckBlocked;
            f.Checking = versionChecking;
            UpdateInfo r = versionResult;
            if (r != null)
            {
                f.HasResult = true;
                f.Publishing = r.Publishing;
                f.Failed = r.Error != null && !r.Publishing;
                f.Error = r.Error ?? "";
                f.Newer = r.Newer && r.Error == null;
                f.Latest = r.Latest ?? "";
                f.CheckedLocal = r.CheckedUtc.ToLocalTime();
                if (f.Newer) f.InstallBlockedReason = Updater.WhyNotInstall(r, f.Msi);
            }
            return f;
        }

        void RefreshVersionCard()
        {
            if (IsDisposed) return;
            overview.Card.Show(VersionStatus.Decide(VersionFactsNow()));
            overview.Relayout();
        }

        // Shows a made-up state on the card, for a demo or a screenshot. Nothing is asked from GitHub.
        // name: checking, uptodate, ready, unreachable, publishing, managed or off. Anything else is up to date.
        void ShowSampleVersion(string name)
        {
            VersionFacts f = new VersionFacts();
            f.Version = AppInfo.Version;
            f.BuildDate = Program.BuildDate;
            f.Msi = true;
            f.HasResult = true;
            f.CheckedLocal = DateTime.Today.AddHours(8).AddMinutes(41);
            f.Latest = "3.2.0";
            switch (name)
            {
                case "checking": f.Checking = true; break;
                case "ready": f.Newer = true; break;
                case "unreachable": f.Failed = true; f.Error = "GitHub could not be reached."; break;
                case "publishing": f.Publishing = true; break;
                case "managed": f.PolicyCheck = true; break;
                case "off": f.BlockedReason = "No update check while PolicyVice runs as SYSTEM."; break;
            }
            versionSample = f;
            versionResult = name == "ready" ? SampleRelease() : null;
            if (versionResult != null) versionResult.Latest = f.Latest;
            RefreshVersionCard();
        }

        // The notes of the release that is ready. Without notes, the release page.
        void ShowReadyNotes()
        {
            UpdateInfo r = versionResult;
            if (r == null || !r.Newer) return;
            string notes = r.NotesMarkdown;
            if (string.IsNullOrEmpty(notes) && !string.IsNullOrEmpty(r.Notes)) notes = r.Notes.Replace("\n\u2022 ", "\n- ").Replace("\u2022 ", "- ");
            if (string.IsNullOrEmpty(notes))
            {
                try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(r.Url, Updater.ReleasesUrl)); } catch (Exception) { }
                return;
            }
            using (NotesForm f = new NotesForm(theme, "What's new in PolicyVice " + r.Latest, "What's new in " + r.Latest, "PolicyVice " + r.Latest + " is ready. You have " + AppInfo.Version + ".", notes))
                f.ShowDialog(this);
        }

        // Update looks up the latest release again, so a release whose files were added after it was published installs. The
        // update window opens with that fresh answer.
        void UpdateClickedOnCard()
        {
            if (versionSample != null)
            {
                Status("Demo: no update is installed.");
                return;
            }
            if (!VersionStatus.MayCheck(Updater.CheckBlocked, Updater.OnHold, versionChecking))
            {
                RefreshVersionCard();
                return;
            }
            RunUpdateCheck(delegate (UpdateInfo r) { if (r != null && r.Newer && r.Error == null) ShowUpdate(); });
        }

        // Checks at every start, right after the window is shown, in the background, and every RepeatHours while it stays open.
        // A demo or screenshot run makes no check and shows a made-up state. Only the window sets the gate: the command line never
        // checks by itself.
        void StartUpdates()
        {
            Updater.Gate = delegate { return UpdateGate.Reason(UpdateContextNow()); };
            Updater.InstallGate = delegate { return UpdateGate.InstallReason(UpdateContextNow()); };
            if (demo || Program.Start.Shot != null)
            {
                ShowSampleVersion(null);
                return;
            }
            Updater.CleanUp(Program.Location);
            SayIfNotInstalled();
            ShowWhatsNewOnce();
            RefreshVersionCard();
            RunUpdateCheck();
            updateTimer = new System.Windows.Forms.Timer();
            updateTimer.Interval = Updater.RepeatHours * 3600 * 1000;
            updateTimer.Tick += Safe.Wrap(delegate { RunUpdateCheck(); });
            updateTimer.Start();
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
            RunUpdateCheck(null);
        }

        // Asks GitHub in the background and shows the answer on the card. The time of an earlier check does not matter.
        void RunUpdateCheck(Action<UpdateInfo> then)
        {
            if (!VersionStatus.MayCheck(Updater.CheckBlocked, Updater.OnHold, versionChecking)) { RefreshVersionCard(); return; }
            versionChecking = true;
            RefreshVersionCard();
            Updater.CheckAsync(delegate (UpdateInfo r)
            {
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        versionChecking = false;
                        versionResult = r;
                        RefreshVersionCard();
                        UpdateChecked(r);
                        if (then != null) then(r);
                    });
                }
                catch (Exception) { versionChecking = false; }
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
