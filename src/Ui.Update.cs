namespace PolicyVice
{
    using System;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;

    // The window of the helper started with --apply-update: what the update is doing, until PolicyVice starts again. When the
    // install fails it says why and offers Retry, Show the log and Release page.
    public sealed class UpdateWindow : Form, IUpdateProgress
    {
        readonly Label heading = new Label();
        readonly Label status = new Label();
        readonly Label problem = new Label();
        readonly BusyBar bar = new BusyBar();
        readonly Panel buttons = new Panel();
        readonly FlatButton bRetry, bLog, bPage, bStart;
        readonly UpdateJob job;
        readonly Theme theme;
        bool done, busy;

        public UpdateWindow(UpdateJob j)
        {
            job = j;
            theme = Theme.Named(Theme.SavedName());
            Text = "PolicyVice update";
            Font = Fonts.Ui != null ? Fonts.Ui : SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            Icon appIcon = Program.AppIcon();
            if (appIcon != null) Icon = appIcon;
            ClientSize = new Size(Dpi.S(500), Dpi.S(190));
            Padding = new Padding(Dpi.S(24), Dpi.S(22), Dpi.S(24), Dpi.S(0));
            BackColor = theme.Bg;
            ForeColor = theme.Text;

            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = Dpi.S(36);
            top.BackColor = theme.Bg;
            BrandMark mark = new BrandMark();
            mark.ApplyTheme(theme);
            mark.Location = new Point(0, (top.Height - mark.Height) / 2);
            heading.Font = Fonts.Title;
            heading.AutoSize = false;
            heading.TextAlign = ContentAlignment.MiddleLeft;
            heading.Bounds = new Rectangle(mark.Width + Dpi.S(12), 0, Dpi.S(420), top.Height);
            heading.BackColor = theme.Bg;
            heading.ForeColor = theme.Text;
            heading.UseMnemonic = false;
            heading.Text = "Updating PolicyVice" + (string.IsNullOrEmpty(job.Version) ? "" : " to " + job.Version);
            top.Controls.Add(mark);
            top.Controls.Add(heading);

            bar.ApplyTheme(theme);
            bar.Height = Dpi.S(4);
            bar.Dock = DockStyle.Bottom;
            bar.Running = true;

            buttons.Dock = DockStyle.Bottom;
            buttons.Height = Dpi.S(48);
            buttons.BackColor = theme.Bg;
            buttons.Visible = false;
            bRetry = Button("Retry", true, delegate { Retry(); });
            bLog = Button("Show the log", false, delegate { ShowLog(); });
            bPage = Button("Release page", false, delegate { try { LaunchGuard.OpenWeb(Updater.ReleasesUrl); } catch (Exception) { } });
            bStart = Button("Start PolicyVice", false, delegate { StartAgain(); });
            int x = 0;
            foreach (FlatButton b in new FlatButton[] { bRetry, bLog, bPage, bStart })
            {
                b.Location = new Point(x, Dpi.S(8));
                x += b.Width + Dpi.S(8);
                buttons.Controls.Add(b);
            }

            problem.Dock = DockStyle.Fill;
            problem.Padding = new Padding(0, Dpi.S(6), 0, 0);
            problem.BackColor = theme.Bg;
            problem.ForeColor = theme.ErrFg;
            problem.UseMnemonic = false;
            problem.Visible = false;

            status.Dock = DockStyle.Top;
            status.Height = Dpi.S(44);
            status.Padding = new Padding(0, Dpi.S(10), 0, 0);
            status.BackColor = theme.Bg;
            status.ForeColor = theme.Text2;
            status.UseMnemonic = false;
            status.Text = "Starting…";

            Controls.Add(problem);
            Controls.Add(status);
            Controls.Add(top);
            Controls.Add(buttons);
            Controls.Add(bar);
            HandleCreated += delegate { Draw.TitleBar(Handle, theme); };
            FormClosing += delegate (object s, FormClosingEventArgs e)
            {
                if (!done && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            };
            Shown += delegate { Begin(); };
        }

        FlatButton Button(string text, bool primary, Action click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Primary = primary;
            b.AutoWidth();
            b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(100));
            b.ApplyTheme(theme);
            b.Click += Safe.Wrap(delegate { click(); });
            return b;
        }

        // Installs on a worker thread. A failure keeps the window open with the choices; success starts PolicyVice and closes.
        void Begin()
        {
            if (busy) return;
            busy = true;
            problem.Visible = false;
            buttons.Visible = false;
            bar.Running = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string why;
                try { why = job.Install(this); }
                catch (Exception ex) { why = "The update stopped: " + ex.Message; }
                if (why == null)
                {
                    Status("Starting PolicyVice…");
                    string again = job.Restart();
                    job.Result = 0;
                    if (again != null) Failed(again);
                    else Finish();
                    return;
                }
                Failed(why);
            });
        }

        void Failed(string text)
        {
            Ui(delegate
            {
                busy = false;
                bar.Running = false;
                status.Text = "The update did not finish.";
                problem.Text = text;
                problem.Visible = true;
                bLog.Visible = job.IsMsi;
                buttons.Visible = true;
            });
        }

        void Retry()
        {
            if (busy) return;
            Begin();
        }

        void ShowLog()
        {
            if (!LaunchGuard.OpenLog(job.LogPath)) problem.Text += "\r\n\r\nThere is no installer log yet.";
        }

        // Gives up on the update: the old PolicyVice starts again.
        void StartAgain()
        {
            job.Restart();
            done = true;
            Close();
        }

        void Ui(MethodInvoker m)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(m); }
            catch (Exception) { }
        }

        public void Status(string text)
        {
            Ui(delegate { status.Text = text; });
        }

        // IUpdateProgress: used by UpdateJob.Run, which this window does not call.
        public void Problem(string text)
        {
            Failed(text);
        }

        public void Finish()
        {
            Ui(delegate
            {
                done = true;
                Close();
            });
        }
    }

    // What is new in the release, and the buttons to install it or open the release.
    public sealed class UpdateDialog : PageForm
    {
        readonly UpdateInfo info;
        readonly SettingRow state;
        readonly FlatButton bInstall;
        bool busy;

        public UpdateDialog(Theme t, UpdateInfo r) : base("PolicyVice " + r.Latest + " is available", t)
        {
            info = r;
            Size = new Size(Dpi.S(720), Dpi.S(660));
            Add(new SectionTitle("PolicyVice " + r.Latest + " is out"));
            SettingRow have = new SettingRow(Glyphs.Info, "You have " + AppInfo.Version, "The new version is " + r.Latest + ".", null);
            have.Value = "New: " + r.Latest;
            Add(have);

            bool installed = Updater.IsInstalled(Program.Location);
            string why = Updater.WhyNotInstall(r, installed);
            string how;
            if (why != null) how = why + " You can download the new version from the release page.";
            else how = installed
                ? "PolicyVice downloads the MSI, checks it against the release's checksum, closes, installs it (Windows asks for administrator rights) and opens again."
                : "This copy is not installed with the MSI. PolicyVice downloads PolicyVice.exe, checks it against the release's checksum, closes, replaces itself and opens again.";
            state = new SettingRow(Glyphs3.Play, "Install", how, null);
            Add(state);

            Add(new SectionTitle("What's new"));
            string notes = r.NotesMarkdown;
            if (string.IsNullOrEmpty(notes) && !string.IsNullOrEmpty(r.Notes)) notes = r.Notes.Replace("\n• ", "\n- ").Replace("• ", "- ");
            Add(new NotesCard(notes));

            bClose.Text = "Not now";
            bClose.AutoWidth();
            bClose.Width = Math.Max(bClose.Width, Dpi.S(96));
            bClose.Primary = false;
            bClose.ApplyTheme(t);
            FlatButton bPage = new FlatButton("Release page", null);
            bPage.Dock = DockStyle.Left;
            bPage.ApplyTheme(t);
            bPage.Click += Safe.Wrap(delegate { try { LaunchGuard.OpenWeb(LaunchGuard.WebLinkOr(info.Url, Updater.ReleasesUrl)); } catch (Exception) { } });
            footer.Controls.Add(bPage);
            bInstall = new FlatButton("Install", Glyphs3.Play);
            bInstall.Primary = true;
            bInstall.Dock = DockStyle.Right;
            bInstall.Width = Math.Max(bInstall.Width, Dpi.S(110));
            bInstall.Visible = Updater.CanInstall(r, installed);
            bInstall.ApplyTheme(t);
            bInstall.Click += Safe.Wrap(delegate { Install(installed); });
            Panel gap = new Panel();
            gap.Dock = DockStyle.Right;
            gap.Width = Dpi.S(8);
            footer.Controls.Add(gap);
            footer.Controls.Add(bInstall);
            footer.Controls.SetChildIndex(bInstall, 0);
            footer.Controls.SetChildIndex(gap, 1);
        }

        void Install(bool installed)
        {
            if (busy) return;
            if (Updater.OnHold)
            {
                state.Desc = "PolicyVice is collecting diagnostics. Install again when it has finished.";
                Relayout();
                return;
            }
            busy = true;
            bInstall.Enabled = false;
            state.Desc = "Downloading…";
            Relayout();
            UpdateInfo r = info;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string file = null, error = null, hash = null;
                try
                {
                    file = Updater.Prepare(r, installed, delegate (int pct)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { state.Desc = "Downloading… " + pct + " %"; Relayout(); }); } catch (Exception) { }
                    }, out hash);
                }
                catch (Exception ex) { error = ex.Message; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (error == null)
                        {
                            try
                            {
                                state.Desc = "Installing…";
                                Relayout();
                                Updater.SetPref(Updater.ExpectedPref, r.Latest);
                                Updater.Launch(file, hash, Program.Location);
                            }
                            catch (Exception ex) { error = ex.Message; }
                        }
                        busy = false;
                        if (error != null)
                        {
                            Updater.SetPref(Updater.ExpectedPref, null);
                            state.Desc = error;
                            bInstall.Enabled = true;
                            Relayout();
                            return;
                        }
                        // The helper waits for PolicyVice to close.
                        Application.Exit();
                    });
                }
                catch (Exception) { }
            });
        }
    }
}
