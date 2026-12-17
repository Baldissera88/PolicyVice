namespace PolicyVice
{
    using System;
    using System.Threading;
    using System.Windows.Forms;
    using Vice.Shared;

    // The version card on the Start page, in both layouts: PolicyVice's side of src/VersionCard.cs and src/Ui.VersionCard.cs.
    public sealed partial class MainForm
    {
        VersionCardDriver versionDriver;
        // The release the card says is ready (also one that is still being published), for What's new and Update.
        UpdateInfo cardRelease;

        // A picture or the demo shows a made-up state, which never asks GitHub.
        bool VersionSample { get { return demo || Program.Start.Shot != null; } }

        VersionCardDriver VersionDriver
        {
            get
            {
                if (versionDriver != null) return versionDriver;
                versionDriver = new VersionCardDriver(new CardHost(this), this);
                if (VersionSample) VersionHost.Shot(versionDriver.Model, Program.Start.UpdateState, AppInfo.Version, DateTime.Now);
                FormClosed += delegate { versionDriver.Dispose(); };
                Updater.Learned = delegate (UpdateInfo r) { Remember(r); versionDriver.Model.Learned(VersionHost.ToCard(r)); };
                Updater.SettingChanged = delegate { versionDriver.Model.Refresh(); };
                return versionDriver;
            }
        }

        void WireVersionCard()
        {
            Vice.Shared.VersionCard c = new Vice.Shared.VersionCard(VersionDriver.Model);
            c.Font = Fonts.Ui;
            c.UiScale = Dpi.Scale;
            overview.Card = c;
        }

        // The check at once when the window is shown, then every 6 hours. Not in a demo or a picture.
        void OpenVersionCard()
        {
            if (VersionSample) return;
            VersionDriver.Open();
        }

        void Remember(UpdateInfo r)
        {
            if (r != null && r.Error == null && (r.Newer || r.Publishing)) cardRelease = r;
            else if (r != null && r.Error == null) cardRelease = null;
        }

        // The notes of the release that is ready. Without notes, the release page.
        void ShowReadyNotes()
        {
            UpdateInfo r = cardRelease;
            if (r == null || !(r.Newer || r.Publishing)) return;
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

        sealed class CardHost : IVersionHost
        {
            readonly MainForm f;
            bool? msi;

            public CardHost(MainForm f) { this.f = f; }

            public string Product { get { return "PolicyVice"; } }
            public string Version { get { return AppInfo.Version; } }
            public string BuildDate { get { return Program.BuildDate; } }

            public bool IsMsi
            {
                get
                {
                    if (f.VersionSample) return true;
                    if (!msi.HasValue) msi = Updater.IsInstalled(Program.Location);
                    return msi.Value;
                }
            }

            public VersionCardColors Colors
            {
                get
                {
                    Theme t = f.theme ?? Theme.Light();
                    VersionCardColors c = new VersionCardColors();
                    c.Back = t.Bg.ToArgb();
                    c.Card = t.Card.ToArgb();
                    c.Line = t.Stroke.ToArgb();
                    c.Text = t.Text.ToArgb();
                    c.Text2 = t.Text2.ToArgb();
                    c.Accent = t.Accent.ToArgb();
                    c.OnAccent = t.OnAccent.ToArgb();
                    c.Hover = t.Hover.ToArgb();
                    c.Ok = t.OkFg.ToArgb();
                    c.Warn = t.WarnFg.ToArgb();
                    c.Err = t.ErrFg.ToArgb();
                    return c;
                }
            }

            public string Quiet
            {
                get
                {
                    string q = VersionHost.Quiet(f.UpdateContextNow());
                    if (q == null && f.demo) q = "No update check in the demo.";
                    return q;
                }
            }

            public bool PolicyOff { get { return Updater.PolicyBlocksCheck; } }

            // A picture can show the card without Update.
            public bool InstallOff { get { return Updater.Policy(Updater.PolicyInstall) || (f.VersionSample && Program.Start.UpdateState == "noinstall"); } }

            public bool CheckOn { get { return Updater.CheckOn; } }

            public void CheckNow(Action<VersionCheck> done)
            {
                if (Updater.OnHold)
                {
                    VersionCheck busy = new VersionCheck();
                    busy.Error = "Collect diagnostics is running. Check again when it is done.";
                    busy.CheckedUtc = DateTime.UtcNow;
                    done(busy);
                    return;
                }
                // Asks every time, whatever the time of an earlier check: Updater.Check has no minimum gap.
                Updater.CheckAsync(true, delegate (UpdateInfo r)
                {
                    f.Post(delegate { f.Remember(r); f.UpdateChecked(r); });
                    done(VersionHost.ToCard(r));
                });
            }

            // Looks at the release again, then opens the update window with what it found.
            public void Install(VersionCheck shown, Action<VersionCheck> resolved)
            {
                UpdateInfo old = f.cardRelease;
                Thread th = new Thread(delegate ()
                {
                    UpdateInfo fresh = null;
                    try { fresh = Updater.Check(true); }
                    catch (Exception) { fresh = null; }
                    UpdateInfo go = VersionHost.PickForInstall(old, fresh);
                    bool publishing = go == null ? (fresh != null && fresh.Publishing) : go.Publishing;
                    resolved(fresh != null && (fresh.Error == null || fresh.Publishing) ? VersionHost.ToCard(fresh) : null);
                    f.Post(delegate
                    {
                        if (fresh != null) f.Remember(fresh);
                        if (go != null && go.Newer && go.Error == null)
                        {
                            Updater.Last = go;
                            f.ShowUpdate();
                            return;
                        }
                        if (publishing || (go != null && go.Publishing))
                            f.Status("PolicyVice " + (go != null ? go.Latest : fresh.Latest) + " is being published. Its files are added a few minutes after the release; press Update again then.");
                    });
                });
                th.IsBackground = true;
                th.Start();
            }

            public void WhatsNew() { f.ShowReadyNotes(); }
        }

        void Post(Action a)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((MethodInvoker)delegate { a(); });
            }
            catch (InvalidOperationException) { }
        }
    }
}
