namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Threading;
    using System.Windows.Forms;

    // The Entra sign-in, what is read from Intune with it, the Intune profiles tab, the history of reads and Copy for ticket.
    public sealed partial class MainForm
    {
        const string IdProfiles = "profiles";
        int TabProfiles { get { return TabAt(IdProfiles); } }

        readonly Table<IntuneProfile> profiles = new Table<IntuneProfile>();
        readonly DetailView profileDetail = new DetailView();
        readonly TextBox profileSearch = new TextBox();
        readonly ComboBox profileKind = Combo("All kinds");
        readonly FlatButton bProfileProblems = new FlatButton("Problems only", null);
        readonly FlatButton bProfileShow = new FlatButton("Show its settings", null);
        readonly FlatButton bProfileSignIn = new FlatButton("Sign in", null);
        readonly FlatButton bProfileFilter = new FlatButton("", null);
        readonly FlatButton bTicket = new FlatButton("Copy for ticket", null);
        readonly Label profileRead = new Label();
        bool profilesProblemsOnly;
        // Set while the Settings tab shows only the settings of one Intune profile.
        string profileFilterId, profileFilterName;

        // The sign-in of the demo is a switch, so the demo shows both states without a network.
        bool demoSignedIn = true, demoStay;
        // The newest read from Intune of this run, kept so a refresh shows it at once while the new read runs.
        IntuneResult lastIntune;
        bool intuneBusy, intunePending, namesPending, silentTried;
        readonly ManualResetEvent intuneCancel = new ManualResetEvent(false);
        // What changed since the last saved read, and the read it is compared with. Set by the reading thread.
        HistorySummary sinceLast;

        // ---------- the profiles tab ----------

        void BuildProfiles()
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = Dpi.S(44);
            bar.Padding = new Padding(0, Dpi.S(2), 0, Dpi.S(10));
            FlowLayoutPanel pfl = new FlowLayoutPanel();
            pfl.Dock = DockStyle.Fill;
            pfl.WrapContents = false;
            profileSearch.Width = Dpi.S(240);
            profileSearch.BorderStyle = BorderStyle.FixedSingle;
            profileSearch.Font = Fonts.Ui;
            profileSearch.Margin = new Padding(0, Dpi.S(6), Dpi.S(10), 0);
            Cue(profileSearch, "Search profiles");
            profileSearch.TextChanged += delegate { BindProfiles(); };
            pfl.Controls.Add(profileSearch);
            profileKind.Width = Dpi.S(170);
            profileKind.Margin = new Padding(0, Dpi.S(6), Dpi.S(8), 0);
            profileKind.SelectedIndexChanged += Safe.Wrap(delegate { BindProfiles(); });
            pfl.Controls.Add(profileKind);
            foreach (FlatButton b in new FlatButton[] { bProfileProblems, bProfileShow })
            {
                b.Compact = true;
                b.AutoWidth();
                b.Margin = new Padding(0, Dpi.S(2), Dpi.S(6), 0);
                pfl.Controls.Add(b);
                themed.Add(b);
            }
            bProfileProblems.Click += Safe.Wrap(delegate { profilesProblemsOnly = !profilesProblemsOnly; BindProfiles(); });
            bProfileShow.Click += Safe.Wrap(delegate { ShowProfileSettings(profiles.Current); });
            Tip(bProfileProblems, "Show only the profiles with an error or a conflict");
            Tip(bProfileShow, "Show the settings of the selected profile on the Settings tab (Enter or double-click)");
            bProfileSignIn.Dock = DockStyle.Right;
            bProfileSignIn.Click += Safe.Wrap(delegate { SignIn(); });
            themed.Add(bProfileSignIn);
            profileRead.Dock = DockStyle.Right;
            profileRead.Width = Dpi.S(300);
            profileRead.TextAlign = ContentAlignment.MiddleRight;
            profileRead.AutoEllipsis = true;
            profileRead.Font = Fonts.Small;
            bar.Controls.Add(pfl);
            bar.Controls.Add(profileRead);
            bar.Controls.Add(bProfileSignIn);
            bar.Resize += delegate { profileRead.Visible = bar.Width > Dpi.S(1000); };
            filterBar.Add(bar);
            filterBar.Add(pfl);

            profiles.Col("Name", 280, delegate (IntuneProfile p) { return p.Name; }).Fill = true;
            profiles.Col("Kind", 150, delegate (IntuneProfile p) { return p.Kind; });
            profiles.Col("State", 110, delegate (IntuneProfile p) { return p.StateText; }).Pill = delegate (IntuneProfile p) { return StateTone(p.State); };
            profiles.Col("Last report", 124, delegate (IntuneProfile p) { return ProfileView.LastReport(p); });
            profiles.Col("User", 120, delegate (IntuneProfile p) { return p.User; });
            profiles.Col("On device", 84, delegate (IntuneProfile p) { return p.MatchedSettings.ToString(Inv); });
            profiles.ForeColor = delegate (IntuneProfile p) { return p.State == ProfileStates.Error ? theme.ErrFg : p.State == ProfileStates.Conflict ? theme.WarnFg : Color.Empty; };
            profiles.SelectionChanged += delegate { ShowProfile(profiles.Current); };
            profiles.Grid.CellDoubleClick += delegate (object s, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) ShowProfileSettings(profiles.Current); };
            profiles.Grid.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.Handled = e.SuppressKeyPress = true; ShowProfileSettings(profiles.Current); }
            };
            profiles.MenuExtras = delegate (ContextMenuStrip m, IntuneProfile p)
            {
                Menus.Add(m, "Show its settings", delegate { ShowProfileSettings(p); }).Enabled = p.MatchedSettings > 0;
                Menus.Add(m, "Copy name", delegate { Menus.Copy(p.Name); });
                Menus.Add(m, "Copy ID", delegate { Menus.Copy(p.Id); });
            };
            InsertView(IdSettings, IdProfiles, "Intune profiles", Split(profiles.Grid, profileDetail, bar));
            themed.Add(profiles);

            // On the Settings tab: the chip of a profile filter, and Copy for ticket.
            bProfileFilter.Compact = true;
            bProfileFilter.Visible = false;
            bProfileFilter.Margin = new Padding(0, Dpi.S(2), 0, 0);
            bProfileFilter.Click += Safe.Wrap(delegate { ClearProfileFilter(); BindSettings(); });
            Tip(bProfileFilter, "Stop showing only the settings of this profile");
            themed.Add(bProfileFilter);
            bTicket.Compact = true;
            bTicket.AutoWidth();
            bTicket.Dock = DockStyle.Right;
            bTicket.Click += Safe.Wrap(delegate { CopyTicketForSetting(settings.Current); });
            Tip(bTicket, "Copy a short text about the selected setting for a mail or a ticket");
            themed.Add(bTicket);
        }

        static Color StateColor(Theme t, int state)
        {
            if (state == ProfileStates.Succeeded) return t.OkFg;
            if (state == ProfileStates.Error) return t.ErrFg;
            if (state == ProfileStates.Conflict) return t.WarnFg;
            return t.Text3;
        }

        bool bindingProfiles;

        void BindProfiles()
        {
            // Filling the kinds changes the box, which asks for BindProfiles again.
            if (bindingProfiles) return;
            bindingProfiles = true;
            try { BindProfilesNow(); }
            finally { bindingProfiles = false; }
        }

        void BindProfilesNow()
        {
            bProfileProblems.Checked = profilesProblemsOnly;
            bProfileProblems.Invalidate();
            bool signedIn = SignedIn;
            bProfileSignIn.Visible = !signedIn && !Governance.SignInOff;
            bProfileShow.Enabled = profiles.Current != null && profiles.Current.MatchedSettings > 0;
            if (snap == null) return;
            string keep = profileKind.SelectedIndex > 0 ? (string)profileKind.SelectedItem : null;
            List<string> kinds = ProfileView.Kinds(snap.IntuneProfiles);
            profileKind.BeginUpdate();
            profileKind.Items.Clear();
            profileKind.Items.Add("All kinds");
            foreach (string k in kinds) profileKind.Items.Add(k);
            int idx = keep == null ? 0 : profileKind.Items.IndexOf(keep);
            profileKind.SelectedIndex = idx < 0 ? 0 : idx;
            profileKind.EndUpdate();
            string kind = profileKind.SelectedIndex > 0 ? (string)profileKind.SelectedItem : null;
            List<IntuneProfile> list = ProfileView.Filter(snap.IntuneProfiles, profileSearch.Text, kind, profilesProblemsOnly);
            profiles.EmptyText = snap.IntuneProfiles.Count > 0 ? "No profile matches the filter."
                : remote != null ? "Intune profiles are read for this PC only. The Devices tab shows what Intune says about " + remote.Computer + "."
                : Governance.SignInOff ? "Your organization has turned off sign-in, so Intune profiles are not read."
                : signedIn ? (demo ? "No profiles." : "No Intune profiles were read. " + (snap.IntuneProblems.Count > 0 ? string.Join(" ", snap.IntuneProblems.ToArray()) : "Press Refresh."))
                : "Sign in (top right) to see the Intune profiles that apply to this device.";
            profiles.SetRows(list);
            int total = snap.IntuneProfiles.Count;
            TabText(TabProfiles, total == 0 ? "Intune profiles" : list.Count == total ? "Intune profiles (" + total + ")" : "Intune profiles (" + list.Count + " of " + total + ")");
            profileRead.Text = IntuneState.ReadText(snap, signedIn, DateTime.UtcNow);
            bProfileShow.Enabled = profiles.Current != null && profiles.Current.MatchedSettings > 0;
            ShowProfile(profiles.Current);
        }

        // Shows only the settings of one profile on the Settings tab.
        void ShowProfileSettings(IntuneProfile p)
        {
            if (p == null || snap == null) return;
            if (p.MatchedSettings == 0) { Status("PolicyVice matched no setting of this device to " + p.Name + "."); return; }
            QuickFilter(null, null, null);
            search.Text = "";
            profileFilterId = p.Id;
            profileFilterName = p.Name;
            BindSettings();
            Status(settings.Rows.Count + " settings set by " + p.Name + ".");
        }

        void ClearProfileFilter()
        {
            profileFilterId = profileFilterName = null;
        }

        void ShowProfileById(string id)
        {
            if (snap == null) return;
            profileSearch.Text = "";
            profilesProblemsOnly = false;
            profileKind.SelectedIndex = 0;
            BindProfiles();
            SelectTab(IdProfiles);
            foreach (IntuneProfile p in profiles.Rows) if (p.Id == id) { profiles.Select(p); profiles.Grid.Focus(); break; }
        }

        // ---------- the account ----------

        bool SignedIn
        {
            get
            {
                if (Governance.SignInOff) return false;
                if (demo) return demoSignedIn;
                Account a = Account.Current;
                return a != null && a.SignedIn;
            }
        }

        string AccountName()
        {
            if (demo) return "Anna Hansen";
            Account a = Account.Current;
            if (a == null) return "";
            return !string.IsNullOrEmpty(a.DisplayName) ? a.DisplayName : a.Upn ?? "Signed in";
        }

        void UpdateAccountButton()
        {
            if (Governance.SignInOff) { SetAccountButton(null, null); return; }
            UpdateFacts();
            if (SignedIn) SetAccountButton(AccountName(), delegate { AccountMenu().Show(bAccount, new Point(bAccount.Width, bAccount.Height), ToolStripDropDownDirection.BelowLeft); });
            else SetAccountButton("Sign in", delegate { SignIn(); });
            Tip(bAccount, SignedIn ? "Your Intune sign-in: Stay signed in, read again, Sign out" : "Sign in to Intune (read-only) to see the profiles, the device and the names of apps and scripts");
        }

        ContextMenuStrip AccountMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            Account a = Account.Current;
            string who = demo ? "anna.hansen@contoso.com" : a != null ? a.Upn : null;
            if (!string.IsNullOrEmpty(who)) Menus.Add(m, who, delegate { }).Enabled = false;
            Menus.Separator(m);
            if (!Governance.StayForbidden)
            {
                bool on = demo ? demoStay : a != null && a.StaySignedIn;
                ToolStripMenuItem stay = Menus.Add(m, "Stay signed in", delegate
                {
                    if (demo) { demoStay = !demoStay; Status(demoStay ? "Stay signed in is on (demo)." : "Stay signed in is off (demo)."); return; }
                    Account cur = Account.Current;
                    if (cur == null) return;
                    cur.SetStaySignedIn(!cur.StaySignedIn);
                    Status(cur.StaySignedIn ? "PolicyVice keeps the sign-in on this PC, encrypted, and signs in by itself next time." : "The saved sign-in was removed.");
                });
                stay.Checked = on;
            }
            Menus.Add(m, "Get names and profiles now", delegate { GetNames(); });
            Menus.Separator(m);
            Menus.Add(m, "Sign out", delegate { SignOut(); });
            return m;
        }

        void SignIn()
        {
            if (Governance.SignInOff)
            {
                Status("Your organization has turned off sign-in with the policy value " + Governance.DisableSignIn + ".");
                return;
            }
            if (snap == null) return;
            if (snapFile != null) { Status("A snapshot has no Intune sign-in. Open Snapshot > Back to this device first."); return; }
            if (demo && remote != null) { Usage.Count("signin"); demoSignedIn = true; RefreshIntuneViews(); Status("Signed in (demo)."); return; }
            if (demo)
            {
                Usage.Count("signin");
                demoSignedIn = true;
                Demo.AddIntune(snap);
                DemoExtras.Apply(snap, true);
                RefreshIntuneViews();
                Status("Signed in (demo). The profiles and the device come from made-up data.");
                return;
            }
            string tenant = snap.Device.Get("Tenant ID");
            using (SignInDialog d = new SignInDialog(theme, tenant, LoginHint(tenant)))
            {
                d.ShowDialog(this);
                Front.Bring(this);
                if (d.Account == null) return;
                Usage.Count("signin");
                Account.Current = d.Account;
                if (d.Stay) d.Account.SetStaySignedIn(true);
            }
            UpdateAccountButton();
            StartIntuneRead(true);
            if (remote != null) RefreshIntuneViews();
        }

        // A user name that is already known for the sign-in: the saved sign-in of this tenant, else the user who joined the device.
        string LoginHint(string tenant)
        {
            try
            {
                string upn;
                if (Names.IsGuid(tenant) && AccountStore.Default().Load(tenant, Graph.ClientId, out upn) != null && !string.IsNullOrEmpty(upn)) return upn;
                string joined = snap == null ? null : snap.Device.Get("Join user");
                return !string.IsNullOrEmpty(joined) && joined.IndexOf('@') > 0 ? joined : null;
            }
            catch (Exception) { return null; }
        }

        void SignOut()
        {
            if (demo)
            {
                demoSignedIn = false;
                if (snap != null) IntuneState.Clear(snap);
                RefreshIntuneViews();
                Status("Signed out (demo).");
                return;
            }
            Account a = Account.Current;
            if (a != null) a.SignOut();
            Account.Current = null;
            lastIntune = null;
            if (snap != null && snapFile == null)
            {
                IntuneState.Clear(snap);
                try { if (!Governance.SignInOff && GraphIntune.ApplyCached(snap)) ProfileMatcher.AddSetTwiceFindings(snap); }
                catch (Exception) { }
            }
            RefreshIntuneViews();
            Status("Signed out. The names and profiles saved for this tenant stay on this PC. Settings > Names and sign-in can remove them.");
        }

        // At start: signs in without the person when Stay signed in saved a sign-in for this tenant.
        void TrySilentSignIn()
        {
            if (demo || snapFile != null || Governance.SignInOff || snap == null) return;
            string tenant = snap.Device.Get("Tenant ID");
            if (!Names.IsGuid(tenant)) return;
            AccountStore store = AccountStore.Default();
            if (!store.Exists(tenant)) return;
            // The policy may have been set after the sign-in was saved.
            if (Governance.StayForbidden) { store.Delete(tenant); return; }
            Status("Signing in with the saved sign-in…");
            Thread th = new Thread(delegate ()
            {
                Account acc = null;
                try
                {
                    acc = Graph.NewAccount(tenant);
                    if (!acc.TrySilent(tenant)) acc = null;
                }
                catch (Exception) { acc = null; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (acc == null) { Status("The saved sign-in no longer works. Use Sign in."); return; }
                        Account.Current = acc;
                        UpdateAccountButton();
                        StartIntuneRead(true);
                    });
                }
                catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void GetNames()
        {
            if (snap == null) return;
            if (Governance.SignInOff)
            {
                Status("Your organization has turned off sign-in with the policy value " + Governance.DisableSignIn + ".");
                return;
            }
            if (demo)
            {
                if (!demoSignedIn) SignIn();
                else Status("Demo data: the names are already shown.");
                return;
            }
            if (SignedIn) StartIntuneRead(true);
            else SignIn();
        }

        // Reads the Intune device and its profiles, and the names when asked, on a thread. The window shows them when done.
        void StartIntuneRead(bool names)
        {
            // The saved Intune read of a tenant is for this PC. Another PC's view is on the Devices tab.
            if (demo || Governance.SignInOff || snap == null || snapFile != null || remote != null) return;
            Account acc = Account.Current;
            if (acc == null || !acc.SignedIn) return;
            if (intuneBusy)
            {
                intunePending = true;
                namesPending |= names;
                return;
            }
            intuneBusy = true;
            busyBar.Running = true;
            Status(names ? "Reading names and profiles from Intune…" : "Reading profiles from Intune…");
            string tenant = snap.Device.Get("Tenant ID");
            string intuneId = snap.Device.Get("Intune device ID");
            string entraId = snap.Device.Get("Device ID");
            List<ImeItem> items = new List<ImeItem>(snap.Intune);
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, string> merged = null;
                List<string> problems = new List<string>();
                List<string> details = new List<string>();
                IntuneResult res = null;
                string error = null;
                try
                {
                    string t = Names.IsGuid(tenant) ? tenant : acc.TenantId;
                    if (names)
                    {
                        // The lists first, then every ID they do not name one by one. An ID Intune says is gone is remembered as deleted.
                        Dictionary<string, string> known = NameCache.Load(t);
                        NameReadResult nr = IntuneNameReader.Read(new GraphApi(acc, intuneCancel), items, known, DateTime.UtcNow, intuneCancel);
                        problems.AddRange(nr.Problems);
                        details.AddRange(nr.Details);
                        merged = new Dictionary<string, string>(known, StringComparer.OrdinalIgnoreCase);
                        foreach (KeyValuePair<string, string> kv in nr.Names) merged[kv.Key] = kv.Value;
                        if (nr.Names.Count > 0) NameCache.Save(t, merged);
                    }
                    res = IntuneReader.Read(new GraphApi(acc, intuneCancel), intuneId, entraId, intuneCancel);
                    if (res.Device != null) IntuneCache.Save(NameCache.Folder, t, res);
                    if (res.Details != null) details.AddRange(res.Details);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex)
                {
                    GraphException ge = ex as GraphException;
                    error = ex.Message;
                    if (ge != null && ge.Technical != null) details.Add(ge.Technical);
                }
                try { BeginInvoke((MethodInvoker)delegate { IntuneDone(res, merged, problems, details, error); }); }
                catch (Exception) { }
            });
        }

        void IntuneDone(IntuneResult res, Dictionary<string, string> names, List<string> problems, List<string> details, string error)
        {
            intuneBusy = false;
            busyBar.Running = busy || syncing;
            bool again = intunePending;
            bool againNames = namesPending;
            intunePending = namesPending = false;
            try
            {
                if (snap != null && snapFile == null && !demo)
                {
                    string said = "";
                    if (names != null)
                    {
                        NameCache.Apply(snap.Intune, names);
                        int n = NameCache.Count(names);
                        said = n + (n == 1 ? " name saved. " : " names saved. ");
                    }
                    if (res != null)
                    {
                        if (res.Device != null)
                        {
                            lastIntune = res;
                            IntuneState.Apply(snap, res);
                        }
                        else snap.IntuneProblems = res.Problems;
                        said += res.Device == null ? "" : res.Profiles.Count + (res.Profiles.Count == 1 ? " profile" : " profiles") + " read. ";
                        foreach (string p in res.Problems) if (!problems.Contains(p)) problems.Add(p);
                    }
                    RefreshIntuneViews();
                    if (error != null) StatusProblem("Intune could not be read: " + error, string.Join("\r\n", details.ToArray()));
                    else if (problems.Count > 0) StatusProblem((said + string.Join(" ", problems.ToArray())).Trim(), string.Join("\r\n", details.ToArray()));
                    else Status(said.Trim());
                }
            }
            catch (Exception ex) { Safe.Report(ex); }
            if (again) StartIntuneRead(againNames);
        }

        // The window after the Intune data changed: the Device tab, the profiles, the Settings grid and the Overview.
        // Names and profiles arrive after the first read, so every view that shows a name is made again, not only the grids:
        // the apps and scripts, the profiles, the settings, the Changes, the details pane, the counts in the tabs, the header and the Overview.
        void RefreshIntuneViews()
        {
            UpdateAccountButton();
            if (demo && deviceAll.Count > 0 && !SignedIn) { deviceAll = new List<DeviceRow>(); deviceReads.Clear(); devicesStarted = false; }
            if (demo && SignedIn && deviceAll.Count == 0 && CurrentTab == IdDevices) devicesStarted = false;
            if (devicesStarted || CurrentTab == IdDevices) EnsureDevices();
            if (!demo && SignedIn && CurrentTab == IdDevices && !deviceListBusy && deviceAll.Count == 0) ReadDeviceList(false);
            if (snap == null) return;
            deviceView.SetItems(IntuneState.DeviceItems(snap), DeviceTitle(snap));
            BindIntune();
            BindProfiles();
            BindSettings();
            BindChanges();
            ShowSetting(settings.Current);
            ShowIme(ime.Current);
            ShowEvent(events.Current);
            ShowChange(changes.Current);
            UpdateFacts();
            UpdateCrumb();
            overviewSignature = "";
            RefreshOverview();
        }

        string DeviceTitle(Snapshot s)
        {
            return s.Computer + (snapFile != null ? " (snapshot " + System.IO.Path.GetFileName(snapFile) + ")" : "");
        }

        // ---------- history ----------

        // On the reading thread, after a live read: what changed since the last saved read of an earlier run, then the read is saved.
        void KeepHistory(Snapshot s, bool fromWatch)
        {
            if (demo || Program.Start.Shot != null || Governance.HistoryOff || !Prefs.GetBool("KeepHistory", true))
            {
                sinceLast = null;
                return;
            }
            try
            {
                History h = History.Default();
                // Since the last read of an earlier session, whatever was read in between.
                sinceLast = h.SinceLast(s);
                // Only complete reads are saved (SaveIfChanged checks), and a read from Watch is not.
                if (!fromWatch) h.SaveIfChanged(s, DateTime.UtcNow);
            }
            catch (Exception) { sinceLast = null; }
        }

        // The Changes tab with the changes since the last saved read.
        void ShowHistory()
        {
            HistorySummary h = sinceLast;
            if (h == null || !h.HasPrevious) { Status("There is no earlier read to compare with."); return; }
            comparison = new List<Change>(h.Changes);
            comparisonTitle = "Since " + h.SinceUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv);
            BindChanges();
            SelectTab(IdChanges);
            Status(comparison.Count + " changes since the last saved read.");
        }

        // ---------- ticket and lookup ----------

        void CopyTicketForSetting(PolicySetting p)
        {
            if (p == null || snap == null) { Status("Select a setting first."); return; }
            Menus.Copy(Ticket.ForSetting(snap, p));
        }

        void CopyTicketForDevice()
        {
            if (snap == null) return;
            Menus.Copy(Ticket.ForDevice(snap));
        }

        void OpenLookup(string query)
        {
            Usage.Count("lookup");
            using (LookupDialog d = new LookupDialog(theme, snap, query))
            {
                d.ShowDialog(this);
                if (d.OpenKey != null) OpenLink(new OverviewLink("setting", d.OpenKey, ""));
            }
        }

        // The account menu, for a screenshot.
        ContextMenuStrip openMenu;

        void ShowAccountMenu()
        {
            openMenu = AccountMenu();
            openMenu.Show(bAccount, new Point(bAccount.Width, bAccount.Height), ToolStripDropDownDirection.BelowLeft);
        }
    }
}
