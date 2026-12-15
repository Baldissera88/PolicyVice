namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Threading;
    using System.Windows.Forms;

    // One PC that the window shows over the network: how it was reached, the account (in memory only) and the Remote Registry
    // service PolicyVice started, if the user agreed.
    public sealed class RemoteSession
    {
        public string Computer;
        public RemoteCredentials Credentials;
        public RemoteRegistryStarter Starter;
        public Snapshot Snap;
        public bool Demo;
        public bool GroupPolicy = true, Events = true;

        public bool NeedsRestore
        {
            get { return Starter != null && Starter.NeedsRestore; }
        }

        public RemoteOptions Options(RemoteProgressHandler progress, RemoteRegistryMode mode)
        {
            RemoteOptions o = new RemoteOptions();
            o.Computer = Computer;
            o.Credentials = Credentials;
            o.Registry = mode;
            o.EventDays = Prefs.GetInt("EventDays", 7, 1, 90);
            o.ReadGroupPolicy = GroupPolicy;
            o.ReadEvents = Events;
            o.Progress = progress;
            return o;
        }

        // Starts the Remote Registry service of the PC. Only called after the user said yes. Returns null on success, else why not.
        public RemoteIssue StartRemoteRegistry()
        {
            RemoteTarget t;
            RemoteIssue bad;
            if (!RemoteTarget.TryParse(Computer, out t, out bad)) return bad;
            RemoteRegistryStarter st = null;
            try
            {
                PreflightResult pre = RemotePreflight.Run(t, RemoteTarget.DefaultSuffix(), new LiveNetProbe(), CancellationToken.None);
                string host = string.IsNullOrEmpty(pre.Host) ? t.Host : pre.Host;
                st = new RemoteRegistryStarter(new WmiServiceControl(new WmiLink(host, Credentials, TimeSpan.FromSeconds(15))), t.ShortName, RemoteView.PendingFile(NameCache.Folder));
                RemoteIssue issue = st.Start();
                if (issue != null)
                {
                    st.Dispose();
                    return issue;
                }
                Starter = st;
                return null;
            }
            catch (Exception ex)
            {
                try { if (st != null) st.Dispose(); } catch (Exception) { }
                return RemoteErrors.Explain(ex, "The Remote Registry service", t.ShortName);
            }
        }

        // Puts the service back as it was and forgets the account. Blocks while it talks to the PC, so call it on a thread.
        public RemoteIssue Close()
        {
            RemoteIssue issue = null;
            try
            {
                if (Starter != null)
                {
                    issue = Starter.Restore();
                    Starter.Dispose();
                    Starter = null;
                }
            }
            catch (Exception ex) { issue = RemoteErrors.Explain(ex, "The Remote Registry service", Computer); }
            try { if (Credentials != null) Credentials.Dispose(); }
            catch (Exception) { }
            Credentials = null;
            return issue;
        }
    }

    // A bar that fills from the left, for the progress of a read.
    public sealed class PercentBar : FlatControl
    {
        int value;

        public PercentBar()
        {
            Size = new Size(Dpi.S(220), Dpi.S(8));
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public int Value
        {
            get { return value; }
            set { this.value = Math.Max(0, Math.Min(100, value)); Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            Shapes.Fill(g, r, r.Height / 2f, T.Divider);
            int w = (int)(r.Width * value / 100.0);
            if (w >= r.Height) Shapes.Fill(g, new Rectangle(0, 0, w, r.Height), r.Height / 2f, T.Accent);
        }
    }

    // Connect to a PC: the name, an optional other account, Connect, progress and Cancel. It reads the PC on a background thread and
    // closes with OK when the read worked. Session then holds the PC.
    public sealed class ConnectDialog : PageForm
    {
        public RemoteSession Session;

        readonly bool demo;
        readonly TextBox name = new TextBox();
        readonly TextBox account = new TextBox();
        readonly TextBox password = new TextBox();
        readonly Toggle other = new Toggle();
        readonly Toggle groupPolicy = new Toggle();
        readonly Toggle events = new Toggle();
        readonly PercentBar bar = new PercentBar();
        readonly SettingRow nameRow, otherRow, accountRow, passwordRow, gpRow, evRow, progressRow, needsRow;
        SettingRow errorRow, offerRow;
        readonly FlatButton bConnect = new FlatButton("Connect", Glyphs3.Network);
        readonly FlatButton bCancel = new FlatButton("Cancel", null);
        readonly FlatButton bOffer;
        CancellationTokenSource cts;
        System.Windows.Forms.Timer demoTimer;
        int demoStep;
        bool running, closed;
        string pc;

        public ConnectDialog(Theme t, bool demo, string computer, bool autoStart, string preview) : base("Connect to a PC", t)
        {
            this.demo = demo;
            Size = new Size(Dpi.S(700), Dpi.S(720));
            name.Width = Dpi.S(260);
            name.Font = Fonts.Ui;
            name.BorderStyle = BorderStyle.FixedSingle;
            name.Text = computer ?? "";
            name.BackColor = t.Field;
            name.ForeColor = t.Text;
            name.HandleCreated += delegate { MainForm.Cue(name, "CONTOSO-PC042"); };
            account.Width = Dpi.S(260);
            account.Font = Fonts.Ui;
            account.BorderStyle = BorderStyle.FixedSingle;
            account.BackColor = t.Field;
            account.ForeColor = t.Text;
            account.HandleCreated += delegate { MainForm.Cue(account, "CONTOSO\\admin or admin@contoso.com"); };
            password.Width = Dpi.S(260);
            password.Font = Fonts.Ui;
            password.BorderStyle = BorderStyle.FixedSingle;
            password.UseSystemPasswordChar = true;
            password.BackColor = t.Field;
            password.ForeColor = t.Text;
            groupPolicy.On = true;
            events.On = true;
            nameRow = new SettingRow(Glyphs3.Network, "Computer name", "A Windows PC that you can reach on your network or over VPN, such as CONTOSO-PC042 or CONTOSO-PC042.contoso.com.", name);
            otherRow = new SettingRow(Glyphs3.Contact, "Use another account", "Off: PolicyVice uses your own Windows account. The account must be an administrator on that PC.", other);
            accountRow = new SettingRow(Glyphs3.Contact, "Account", "DOMAIN\\user or user@contoso.com.", account);
            passwordRow = new SettingRow(Glyphs.Shield, "Password", "Held in memory while you are connected. Never saved, and forgotten when you disconnect.", password);
            gpRow = new SettingRow(Glyphs2.Folder, "Group Policy", "Reads the Group Policy that applied to that PC. Turn it off for a faster read.", groupPolicy);
            evRow = new SettingRow(Glyphs3.History, "MDM events", "Reads the MDM errors and warnings of the last days. Turn it off for a faster read.", events);
            progressRow = new SettingRow(Glyphs2.Clock, "Connecting…", "", bar);
            needsRow = new SettingRow(Glyphs.Info, "What this needs",
                "Administrator rights on that PC, and a path to it: WMI and Remote Event Log Management allowed in its firewall, and file sharing (port 445) for the names of apps and scripts. " +
                "On VPN, the PC must answer by name. PolicyVice only reads. It changes nothing on that PC, unless you ask it to start the Remote Registry service.", null);
            bOffer = SmallButton("Start Remote Registry and read again", delegate { OfferRegistry(); });
            bConnect.Primary = true;
            bConnect.Dock = DockStyle.Right;
            bConnect.Width = Dpi.S(130);
            bConnect.ApplyTheme(t);
            bConnect.Click += Safe.Wrap(delegate { StartRead(false); });
            bCancel.Dock = DockStyle.Right;
            bCancel.ApplyTheme(t);
            bCancel.Click += Safe.Wrap(delegate { CancelOrClose(); });
            bClose.Visible = false;
            footer.Controls.Add(bCancel);
            footer.Controls.Add(bConnect);
            other.Changed += delegate { BuildItems(); };
            FormClosing += delegate { closed = true; if (cts != null) cts.Cancel(); if (demoTimer != null) demoTimer.Stop(); };
            BuildItems();
            Shown += delegate
            {
                if (preview == "progress")
                {
                    SetBusy(true);
                    BuildItems();
                    RemoteProgress p = new RemoteProgress();
                    p.Step = RemoteSteps.Registry;
                    p.Percent = 46;
                    p.Detail = "SOFTWARE\\Microsoft\\PolicyManager";
                    ShowProgress(p);
                    return;
                }
                if (preview == "error")
                {
                    ShowIssue(new RemoteIssue(RemoteProblem.ServiceStopped, "The Remote Registry service on " + (string.IsNullOrEmpty(name.Text) ? "that PC" : name.Text.Trim()) + " is stopped.",
                        "WMI did not answer, and this PC can only be read through the Remote Registry service. PolicyVice can start it for you, if you agree. It puts the service back when you disconnect.", true));
                    return;
                }
                if (autoStart && name.Text.Trim().Length > 0) StartRead(false);
                else name.Focus();
            };
        }

        // The rows for the state: the account fields only when another account is on, then progress or the error.
        void BuildItems()
        {
            ClearItems();
            Add(new SectionTitle("PC"));
            Add(nameRow);
            Add(new SectionTitle("Account"));
            Add(otherRow);
            if (other.On)
            {
                Add(accountRow);
                Add(passwordRow);
            }
            Add(new SectionTitle("Read"));
            Add(gpRow);
            Add(evRow);
            if (running)
            {
                Add(new SectionTitle("Progress"));
                Add(progressRow);
            }
            if (errorRow != null)
            {
                Add(new SectionTitle("What went wrong"));
                Add(errorRow);
                if (offerRow != null) Add(offerRow);
            }
            Add(new SectionTitle("About"));
            Add(needsRow);
            Relayout();
        }

        void SetBusy(bool on)
        {
            running = on;
            name.Enabled = !on;
            account.Enabled = !on;
            password.Enabled = !on;
            other.Enabled = !on;
            groupPolicy.Enabled = !on;
            events.Enabled = !on;
            bConnect.Enabled = !on;
            bCancel.Text = "Cancel";
        }

        void CancelOrClose()
        {
            if (running)
            {
                if (cts != null) cts.Cancel();
                if (demoTimer != null) { demoTimer.Stop(); FinishCancelled(); }
                else progressRow.Title = "Stopping…";
                Relayout();
                return;
            }
            DialogResult = DialogResult.Cancel;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && running)
            {
                CancelOrClose();
                return true;
            }
            if (keyData == Keys.Enter && !running && ActiveControl is TextBox)
            {
                StartRead(false);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void ShowProgress(RemoteProgress p)
        {
            bar.Value = p.Percent;
            progressRow.Title = p.ToString();
            progressRow.Desc = string.IsNullOrEmpty(p.Detail) ? "Reading " + (pc ?? name.Text.Trim()) + "…" : p.Detail;
            progressRow.Invalidate();
            Relayout();
        }

        void ShowIssue(RemoteIssue issue)
        {
            errorRow = new SettingRow(Glyphs3.Warning, issue.Sentence, issue.Todo, null);
            errorRow.Danger = true;
            errorRow.ApplyTheme(theme);
            offerRow = null;
            if (issue.Problem == RemoteProblem.ServiceStopped)
            {
                offerRow = new SettingRow(Glyphs3.Play, "Start the Remote Registry service?",
                    "This changes the PC: PolicyVice starts the service, and sets it to Manual first if it is turned off. It puts the service back as it was when you disconnect. PolicyVice only does this when you press the button.", new ButtonStrip(bOffer));
                offerRow.WrapAccessory = true;
                offerRow.ApplyTheme(theme);
            }
            SetBusy(false);
            BuildItems();
        }

        // ---------- the read ----------

        void StartRead(bool startRegistry)
        {
            RemoteTarget target;
            string sentence;
            if (!ConnectInput.Check(name.Text, other.On, account.Text, password.Text, out target, out sentence))
            {
                errorRow = new SettingRow(Glyphs3.Warning, sentence, null, null);
                errorRow.Danger = true;
                errorRow.ApplyTheme(theme);
                offerRow = null;
                BuildItems();
                return;
            }
            errorRow = null;
            offerRow = null;
            pc = target.ShortName;
            RemoteSession s = new RemoteSession();
            s.Computer = target.Host;
            s.Demo = demo;
            s.GroupPolicy = groupPolicy.On;
            s.Events = events.On;
            if (other.On && !demo) s.Credentials = new RemoteCredentials(account.Text.Trim(), RemoteCredentials.Secure(password.Text));
            SetBusy(true);
            bar.Value = 0;
            progressRow.Title = "Connecting…";
            progressRow.Desc = "Looking for " + pc + " on the network.";
            BuildItems();
            if (demo)
            {
                StartDemo(s, target);
                return;
            }
            cts = new CancellationTokenSource();
            CancellationToken token = cts.Token;
            Thread th = new Thread(delegate ()
            {
                Snapshot snap = null;
                RemoteIssue issue = null;
                bool cancelled = false;
                try
                {
                    RemoteRegistryMode mode = RemoteRegistryMode.Auto;
                    if (startRegistry)
                    {
                        Post(delegate { ShowProgress(Step(RemoteSteps.Connecting, 5, "Starting the Remote Registry service on " + pc)); });
                        issue = s.StartRemoteRegistry();
                        if (issue != null) throw new RemoteException(issue);
                        mode = RemoteRegistryMode.RemoteRegistry;
                    }
                    snap = Program.CollectRemote(s.Options(delegate (RemoteProgress p) { Post(delegate { ShowProgress(p); }); }, mode), token);
                }
                catch (OperationCanceledException) { cancelled = true; }
                catch (RemoteException ex) { issue = ex.Issue; }
                catch (Exception ex) { issue = RemoteErrors.Explain(ex, "The PC", pc); }
                if (!Post(delegate { Finished(s, snap, issue, cancelled); }))
                {
                    // The dialog is gone: put back what was changed.
                    s.Close();
                }
            });
            th.IsBackground = true;
            th.Name = "PolicyVice connect";
            th.Start();
        }

        static RemoteProgress Step(string step, int percent, string detail)
        {
            RemoteProgress p = new RemoteProgress();
            p.Step = step;
            p.Percent = percent;
            p.Detail = detail;
            return p;
        }

        // Runs on the window thread. False when the window is gone.
        bool Post(MethodInvoker m)
        {
            try
            {
                if (closed || IsDisposed || !IsHandleCreated) return false;
                BeginInvoke(m);
                return true;
            }
            catch (Exception) { return false; }
        }

        void Finished(RemoteSession s, Snapshot snap, RemoteIssue issue, bool cancelled)
        {
            if (closed) { s.Close(); return; }
            if (snap != null)
            {
                s.Snap = snap;
                Session = s;
                DialogResult = DialogResult.OK;
                Close();
                return;
            }
            // A failed read puts back a service that PolicyVice started for it.
            Thread restore = new Thread(delegate () { s.Close(); });
            restore.IsBackground = true;
            restore.Start();
            if (cancelled) { FinishCancelled(); return; }
            ShowIssue(issue ?? new RemoteIssue(RemoteProblem.Other, "The PC could not be read.", "", false));
        }

        void FinishCancelled()
        {
            SetBusy(false);
            errorRow = new SettingRow(Glyphs.Info, "Stopped. Nothing was read.", null, null);
            errorRow.ApplyTheme(theme);
            offerRow = null;
            BuildItems();
        }

        void OfferRegistry()
        {
            string who = string.IsNullOrEmpty(pc) ? name.Text.Trim() : pc;
            DialogResult r = MessageBox.Show(this, RemoteView.OfferText(who, false), "Start Remote Registry", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r == DialogResult.Yes) StartRead(true);
        }

        // ---------- the demo: no network, made-up steps ----------

        void StartDemo(RemoteSession s, RemoteTarget target)
        {
            demoStep = 0;
            string[] steps = { RemoteSteps.Network, RemoteSteps.Connecting, RemoteSteps.Registry, RemoteSteps.Registry, RemoteSteps.GroupPolicy, RemoteSteps.Events, RemoteSteps.IntuneLogs, RemoteSteps.Facts };
            int[] pct = { 3, 10, 30, 60, 78, 88, 94, 98 };
            demoTimer = new System.Windows.Forms.Timer();
            demoTimer.Interval = 220;
            demoTimer.Tick += delegate
            {
                if (demoStep < steps.Length)
                {
                    ShowProgress(Step(steps[demoStep], pct[demoStep], null));
                    demoStep++;
                    return;
                }
                demoTimer.Stop();
                if (string.Equals(target.ShortName, "CONTOSO-OFFLINE", StringComparison.OrdinalIgnoreCase))
                {
                    ShowIssue(new RemoteIssue(RemoteProblem.NameNotFound, "The name CONTOSO-OFFLINE was not found.", "Check the spelling, or use the full name, such as CONTOSO-OFFLINE.contoso.com. On VPN, make sure you are connected.", true));
                    return;
                }
                s.Snap = Demo.Remote(target.ShortName, 0);
                Session = s;
                DialogResult = DialogResult.OK;
                Close();
            };
            demoTimer.Start();
        }
    }

    // The window while it shows another PC.
    public sealed partial class MainForm
    {
        readonly Panel remoteBar = new Panel();
        readonly Label remoteText = new Label();
        readonly Label remoteInfo = new Label();
        readonly FlatButton bBack = new FlatButton("Back to this PC", Glyphs2.Back);
        readonly FlatButton bRemoteCancel = new FlatButton("Cancel", null);
        readonly FlatButton bRemoteFast = new FlatButton("Faster read…", null);
        RemoteSession remote;
        CancellationTokenSource remoteCts;
        FlatButton bConnect;

        // True while the window shows this PC itself: Watch, Sync and LogVice work then.
        bool IsThisPc
        {
            get { return snapFile == null && remote == null; }
        }

        void BuildRemoteBar()
        {
            remoteBar.Dock = DockStyle.Top;
            remoteBar.Height = Dpi.S(46);
            remoteBar.Padding = new Padding(Dpi.S(20), Dpi.S(6), Dpi.S(20), Dpi.S(6));
            remoteBar.Visible = false;
            remoteText.Dock = DockStyle.Left;
            remoteText.AutoSize = false;
            remoteText.Width = Dpi.S(300);
            remoteText.TextAlign = ContentAlignment.MiddleLeft;
            remoteText.Font = Fonts.UiSemibold;
            remoteText.AutoEllipsis = true;
            remoteInfo.Dock = DockStyle.Fill;
            remoteInfo.TextAlign = ContentAlignment.MiddleLeft;
            remoteInfo.AutoEllipsis = true;
            remoteInfo.Font = Fonts.Small;
            bBack.Primary = true;
            bBack.Dock = DockStyle.Right;
            bBack.AutoWidth();
            bBack.Click += Safe.Wrap(delegate { BackToThisPc(); });
            Tip(bBack, "Disconnect from the other PC and show this PC again");
            bRemoteCancel.Dock = DockStyle.Right;
            bRemoteCancel.Visible = false;
            bRemoteCancel.Click += Safe.Wrap(delegate { if (remoteCts != null) remoteCts.Cancel(); Status("Stopping the read…"); });
            bRemoteFast.Dock = DockStyle.Right;
            bRemoteFast.Compact = true;
            bRemoteFast.Quiet = true;
            bRemoteFast.AutoWidth();
            bRemoteFast.Visible = false;
            bRemoteFast.Click += Safe.Wrap(delegate { OfferRemoteRegistry(); });
            Tip(bRemoteFast, "Start the Remote Registry service on that PC, if you agree, so reads are faster. PolicyVice puts it back when you disconnect.");
            themed.Add(bBack);
            themed.Add(bRemoteCancel);
            themed.Add(bRemoteFast);
            remoteBar.Controls.Add(remoteInfo);
            remoteBar.Controls.Add(remoteText);
            remoteBar.Controls.Add(bRemoteFast);
            remoteBar.Controls.Add(bRemoteCancel);
            remoteBar.Controls.Add(bBack);
        }

        void RemoteColors()
        {
            remoteBar.BackColor = theme.AccentSoft;
            remoteText.BackColor = theme.AccentSoft;
            remoteInfo.BackColor = theme.AccentSoft;
            remoteText.ForeColor = theme.Accent;
            remoteInfo.ForeColor = theme.Text2;
        }

        // The state of the buttons that work on this PC only, and the bar with the reason.
        void ApplyLocalOnly()
        {
            bool local = IsThisPc;
            bWatch.Enabled = local;
            bSync.Enabled = local && !syncing;
            bLogVice.Enabled = remote == null;
            string pcName = remote == null ? null : remote.Computer;
            Tip(bWatch, remote != null ? RemoteView.ReasonWatch(pcName) : "Watch the policy registry keys and record every change");
            Tip(bSync, remote != null ? RemoteView.ReasonSync(pcName) : "Start an MDM sync with Intune, like Sync under Access work or school");
            Tip(bLogVice, remote != null ? RemoteView.ReasonLogVice(pcName) : "Open MDM and Intune logs in LogVice");
            remoteBar.Visible = remote != null;
            if (remote != null && snap != null)
            {
                remoteText.Text = RemoteView.Banner(snap);
                string how = RemoteFacts.HowRead(snap);
                remoteInfo.Text = (how != null ? "Read " + how + ". " : "") + RemoteView.OffLine();
                bRemoteFast.Visible = RemoteView.CanOfferRemoteRegistry(snap);
            }
            else bRemoteFast.Visible = false;
            bBack.Visible = remote != null;
            bConnect.Enabled = true;
        }

        // The Connect to a PC dialog. A PC that is read replaces what the window shows.
        void OpenConnect(string computer, bool autoStart)
        {
            Usage.Count("connect_pc");
            if (busy) { Status("Wait until the read is done."); return; }
            using (ConnectDialog d = new ConnectDialog(theme, demo, computer, autoStart, null))
            {
                d.ShowDialog(this);
                Front.Bring(this);
                if (d.Session != null) EnterRemote(d.Session);
            }
        }

        // /computer <name>: the dialog opens and reads at once. When it fails or is cancelled, this PC is read as usual.
        void ConnectFromCommandLine(string computer)
        {
            using (ConnectDialog d = new ConnectDialog(theme, demo, computer, true, null))
            {
                d.ShowDialog(this);
                Front.Bring(this);
                if (d.Session != null) { EnterRemote(d.Session); return; }
            }
            Reload(false);
        }

        void EnterRemote(RemoteSession s)
        {
            RemoteSession old = remote;
            if (watcher != null) ToggleWatch();
            remote = s;
            snapFile = null;
            sinceLast = null;
            comparison = null;
            if (old != null) CloseRemote(old);
            Bind(s.Snap);
            string secs = s.Snap.Device.Get("Time to read");
            Status("Read " + s.Snap.Computer + " over the network" + (secs != null ? " in " + secs : "") + ". " + s.Snap.Settings.Count + " settings.");
        }

        // Disconnects, puts back a service that PolicyVice started, and shows this PC again.
        void BackToThisPc()
        {
            RemoteSession old = remote;
            if (old == null) return;
            remote = null;
            if (remoteCts != null) remoteCts.Cancel();
            CloseRemote(old);
            snapFile = null;
            ApplyLocalOnly();
            Reload(false);
        }

        // Forgets the account and restores the Remote Registry service in the background, and says so.
        void CloseRemote(RemoteSession old)
        {
            bool restore = old.NeedsRestore;
            string pcName = old.Computer;
            if (restore) Status("Putting the Remote Registry service on " + pcName + " back as it was…");
            Thread th = new Thread(delegate ()
            {
                RemoteIssue issue = old.Close();
                if (!restore && issue == null) return;
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (issue != null) StatusProblem("The Remote Registry service on " + pcName + " could not be put back. " + issue.ToString(), "PolicyVice writes what it changed to " + RemoteView.PendingFile(NameCache.Folder) + " and tries again when it starts.");
                        else Status("The Remote Registry service on " + pcName + " is back as it was.");
                    });
                }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // F5 while a PC is shown: read it again with the same account.
        void ReadRemoteAgain(bool startRegistry)
        {
            RemoteSession s = remote;
            if (s == null) return;
            busy = true;
            bRefresh.Enabled = false;
            busyBar.Running = true;
            bRemoteCancel.Visible = true;
            bBack.Enabled = true;
            Cursor = Cursors.AppStarting;
            Status("Reading " + s.Computer + " over the network…");
            CancellationTokenSource cts = new CancellationTokenSource();
            remoteCts = cts;
            bool sim = s.Demo;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Snapshot n = null;
                RemoteIssue issue = null;
                try
                {
                    if (sim)
                    {
                        if (cts.Token.WaitHandle.WaitOne(700)) throw new OperationCanceledException();
                        n = Demo.Remote(s.Computer, 1);
                    }
                    else
                    {
                        RemoteRegistryMode mode = RemoteRegistryMode.Auto;
                        if (startRegistry)
                        {
                            issue = s.StartRemoteRegistry();
                            if (issue != null) throw new RemoteException(issue);
                            mode = RemoteRegistryMode.RemoteRegistry;
                        }
                        n = Program.CollectRemote(s.Options(delegate (RemoteProgress p)
                        {
                            try { BeginInvoke((MethodInvoker)delegate { if (busy && remote == s) Status(p.ToString() + (string.IsNullOrEmpty(p.Detail) ? "" : " " + Txt.Short(p.Detail, 60))); }); }
                            catch (Exception) { }
                        }, mode), cts.Token);
                    }
                }
                catch (OperationCanceledException) { }
                catch (RemoteException ex) { issue = ex.Issue; }
                catch (Exception ex) { issue = RemoteErrors.Explain(ex, "The PC", s.Computer); }
                try { BeginInvoke((MethodInvoker)delegate { RemoteRead(s, n, issue); }); }
                catch (Exception) { }
            });
        }

        void RemoteRead(RemoteSession s, Snapshot n, RemoteIssue issue)
        {
            busy = false;
            bRefresh.Enabled = true;
            busyBar.Running = syncing || intuneBusy || deviceListBusy;
            bRemoteCancel.Visible = false;
            Cursor = Cursors.Default;
            try
            {
                if (remote == s)
                {
                    if (n != null)
                    {
                        s.Snap = n;
                        Bind(n);
                        string secs = n.Device.Get("Time to read");
                        Status("Read " + n.Computer + " over the network" + (secs != null ? " in " + secs : "") + ". " + n.Settings.Count + " settings.");
                    }
                    else if (issue != null) StatusProblem(issue.Sentence + " " + issue.Todo, null);
                    else Status("Stopped. The view of " + s.Computer + " is the one from before.");
                }
            }
            catch (Exception ex) { Safe.Report(ex); }
            if (pending)
            {
                bool w = pendingWatch;
                pending = pendingWatch = false;
                Reload(w);
            }
        }

        // The user agrees to start the Remote Registry service, then the PC is read again through it.
        void OfferRemoteRegistry()
        {
            RemoteSession s = remote;
            if (s == null || snap == null || busy) return;
            string state = snap.Device.Get(RemoteCollector.LabelRemoteRegistry) ?? "";
            DialogResult r = MessageBox.Show(this, RemoteView.OfferText(s.Computer, state.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) >= 0), "Start Remote Registry", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return;
            ReadRemoteAgain(true);
        }

        // At start: puts back a Remote Registry service that an earlier run started and could not put back.
        void RestorePendingRemoteRegistry()
        {
            if (demo || Program.Start.Shot != null) return;
            string file = RemoteView.PendingFile(NameCache.Folder);
            string[] p = RemoteRegistryStarter.ReadPending(file);
            if (p == null) return;
            string pcName = p[0];
            Status("Putting the Remote Registry service on " + pcName + " back as it was…");
            Thread th = new Thread(delegate ()
            {
                RemoteIssue issue = null;
                try
                {
                    using (WmiServiceControl svc = new WmiServiceControl(new WmiLink(pcName, null, TimeSpan.FromSeconds(15))))
                        issue = RemoteRegistryStarter.RestorePending(file, svc);
                }
                catch (Exception ex) { issue = RemoteErrors.Explain(ex, "The PC", pcName); }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (issue == null) Status("The Remote Registry service on " + pcName + " is back as it was.");
                        else StatusProblem("The Remote Registry service on " + pcName + " could not be put back: " + issue.Sentence + " PolicyVice tries again the next time it starts.", issue.ToString());
                    });
                }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // On close: a service PolicyVice started is put back before the window goes.
        void RestoreRemoteOnClose()
        {
            RemoteSession s = remote;
            if (s == null) return;
            try { if (remoteCts != null) remoteCts.Cancel(); } catch (Exception) { }
            if (!s.NeedsRestore) { s.Close(); return; }
            Thread th = new Thread(delegate () { s.Close(); });
            th.IsBackground = true;
            th.Start();
            th.Join(10000);
        }
    }
}
