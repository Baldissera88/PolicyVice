namespace PolicyVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // Screenshots for the README and the release notes: PolicyVice.exe --demo --shot <file> [--size WxH] [--page <name>] [--select <text>] [--tab <n or id>]
    // Pages: about, settings (--select picks the subject; with --layout new it is the page inside the window), help, account (the account menu),
    // lookup (--select is the search), help-problem, help-feature, help-author, update (a made-up newer release), whatsnew, palette,
    // collect (Collect diagnostics, a made-up run; --select running stops half way), usage-ask (the question), usage (What is sent),
    // tool-get, tool-progress, tool-failed, tool-pe, tool-deploying, trackvice-get (the Vice tools windows),
    // connect (Connect to a PC, --select progress or error shows those states),
    // version-checking, version-uptodate, version-ready, version-unreachable, version-publishing, version-managed and version-off (the version card
    // of the Start page in that state, with made-up values; add --layout new for Home).
    // With --layout new: home, policies, intune, events, thispc, devices and reports show that page of the sidebar (--tab picks a sub-tab).
    // --fold folds the sidebar, --range 24h, 3d, 7d, 30d or 90d sets the time range, and --scale 125 draws everything 25 percent larger.
    // --signedout starts the demo without the sign-in. --computer <name> opens the demo on a PC over the network (the remote banner).
    // --tab devices shows the Devices tab, and --select picks a device by name on it.
    // Without --page the main window is shown, on the tab given. --select then picks a setting, or a profile on the profiles tab, by name.
    public sealed partial class MainForm
    {
        bool shotStarted;

        // Waits for the first read, opens what was asked for, waits a moment and saves the picture.
        void Shot()
        {
            if (shotStarted) return;
            shotStarted = true;
            // A screenshot makes no update check, so the Updates page says "Not checked yet", not why this run does not check.
            Updater.Gate = null;
            StartOptions o = Program.Start;
            if (!o.Size.IsEmpty)
            {
                ClientSize = o.Size;
                // The window grew from the size it opened at, so it is put in the middle of the screen again.
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Left + Math.Max(0, (wa.Width - Width) / 2), wa.Top + Math.Max(0, (wa.Height - Height) / 2));
            }
            if (o.TabName != null) SelectTab(o.TabName);
            else if (o.Tab >= 0) PickTab(o.Tab);
            if (o.Select != null && o.Page == null)
            {
                if (o.Tab < 0 && o.TabName == null) SelectTab(IdSettings);
                if (CurrentTab == IdSettings)
                    foreach (PolicySetting p in settings.Rows)
                        if ((p.DisplayName ?? "").IndexOf(o.Select, StringComparison.OrdinalIgnoreCase) >= 0 || (p.Name ?? "").IndexOf(o.Select, StringComparison.OrdinalIgnoreCase) >= 0) { settings.Select(p); break; }
                if (CurrentTab == IdIntune)
                    foreach (ImeItem i in ime.Rows)
                        if ((i.DisplayName ?? "").IndexOf(o.Select, StringComparison.OrdinalIgnoreCase) >= 0) { ime.Select(i); break; }
                if (CurrentTab == IdProfiles)
                    foreach (IntuneProfile p in profiles.Rows)
                        if ((p.Name ?? "").IndexOf(o.Select, StringComparison.OrdinalIgnoreCase) >= 0) { profiles.Select(p); break; }
                if (CurrentTab == IdDevices)
                    foreach (DeviceRow dr in devices.Rows)
                        if ((dr.DeviceName ?? "").IndexOf(o.Select, StringComparison.OrdinalIgnoreCase) >= 0) { devices.Select(dr); ReadSelectedDevice(); break; }
            }
            Form page = null;
            switch (o.Page)
            {
                case "about": page = new AboutDialog(theme); break;
                case "signin": page = new SignInDialog(theme, null, null, true); break;
                case "settings":
                    SettingsDialog.RememberPage = false;
                    if (newLayout) { ShowSettingsPage(o.Select == null ? null : SettingsPageState.FromSelect(o.Select)); break; }
                    page = new SettingsDialog(theme, null, o.Select);
                    break;
                case "help-problem":
                    ProblemDialog pd = new ProblemDialog(theme, MakeProblem());
                    pd.Fill("The Source of a setting says Unmanaged, but Intune sets it.", "The Source to say Intune.", "Open the Settings tab, select the setting, read the Source.");
                    page = pd;
                    break;
                case "help-feature":
                    FeatureDialog fd = new FeatureDialog(theme);
                    fd.Fill("Show which Intune profile sets a setting.", "Finding the profile means searching the portal by hand.", "Select a setting, read the profile name, open it in Intune.");
                    page = fd;
                    break;
                case "help-author": page = new TellAuthorDialog(theme); break;
                case "update":
                    // The gates and settings say no on the machine that takes the picture, so the sample ignores them.
                    Updater.InstallGate = null;
                    Updater.Policy = delegate { return false; };
                    Updater.GetPref = delegate (string name) { return name == "UpdateInstall" ? "1" : null; };
                    page = new UpdateDialog(theme, SampleRelease());
                    break;
                case "whatsnew":
                    page = new NotesForm(theme, "What's new in PolicyVice", "What's new", "PolicyVice " + AppInfo.Version + " is installed.", ReleaseNotes.Embedded);
                    break;
                case "collect":
                    CollectDiagnosticsForm cf = new CollectDiagnosticsForm(theme, snap, null);
                    cf.Demo = true;
                    cf.OpenLogs = delegate { return true; };
                    cf.PlayDemo(o.Select == "running", o.Select != "running");
                    page = cf;
                    break;
                case "help": HelpMenu(); break;
                case "account": ShowAccountMenu(); break;
                case "lookup": page = new LookupDialog(theme, snap, o.Select); break;
                case "palette": OpenPalette(o.Select); break;
                case "connect": page = new ConnectDialog(theme, true, DemoDevices.ProblemName, false, o.Select); break;
                default: page = ShotPage(o.Page, o.Select); break;
            }
            if (page != null)
            {
                page.StartPosition = FormStartPosition.Manual;
                page.Location = new Point(Left + 40, Top + 40);
                if (!o.Size.IsEmpty) page.Size = o.Size;
                page.Show(this);
            }
            // Keep the pointer out of the picture, so nothing shows as hovered.
            try { Cursor.Position = new Point(Screen.PrimaryScreen.Bounds.Right - 2, Screen.PrimaryScreen.Bounds.Bottom - 2); } catch (Exception) { }
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 1500;
            t.Tick += delegate
            {
                t.Stop();
                try
                {
                    Rectangle b = (page != null ? page : (Form)this).Bounds;
                    // The open menu may reach past the window.
                    if (page == null && o.Page == "help" && helpMenu != null && helpMenu.Visible) b = Rectangle.Union(b, helpMenu.Bounds);
                    if (page == null && o.Page == "account" && openMenu != null && openMenu.Visible) b = Rectangle.Union(b, openMenu.Bounds);
                    if (!Screen.PrimaryScreen.Bounds.Contains(b)) Console.Error.WriteLine("The window (" + b.Width + "x" + b.Height + " at " + b.X + "," + b.Y + ") is bigger than the screen (" + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height + "). Use a larger screen, such as: xvfb-run -a -s \"-screen 0 1920x1200x24\" mono PolicyVice.exe ...");
                    using (Bitmap bmp = new Bitmap(b.Width, b.Height))
                    {
                        using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                        bmp.Save(o.Shot, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch (Exception ex) { Console.Error.WriteLine("Screenshot failed: " + ex.Message); }
                Close();
            };
            t.Start();
        }

        // A made-up release, for the screenshot of the update page. Nothing is downloaded.
        static UpdateInfo SampleRelease()
        {
            UpdateInfo r = new UpdateInfo();
            r.Latest = "3.2.0";
            r.Newer = true;
            r.Url = Updater.ReleasesUrl;
            r.MsiUrl = "https://github.com/" + Updater.Repo + "/releases/download/v3.2.0/" + Updater.MsiName;
            r.ExeUrl = "https://github.com/" + Updater.Repo + "/releases/download/v3.2.0/" + Updater.ExeName;
            r.SumsUrl = "https://github.com/" + Updater.Repo + "/releases/download/v3.2.0/" + Updater.SumsName;
            r.CheckedUtc = DateTime.UtcNow;
            r.NotesMarkdown = "### What's new\n\n- **Fixed**: the Reports page keeps its cards in line when the window is narrow.\n- **Fixed**: the time range of the top bar is kept when you switch layout.\n- A shorter text on the Devices page when nothing is read yet.";
            r.Notes = "What's new\n- Fixed: the Reports page keeps its cards in line when the window is narrow.\n- Fixed: the time range of the top bar is kept when you switch layout.\n- A shorter text on the Devices page when nothing is read yet.";
            return r;
        }
    }
}
