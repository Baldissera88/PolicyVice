namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    // The new layout: one window, one set of state, two chromes. The classic header and tab strip are hidden, and the sidebar, the top bar,
    // the page head and the strip of sub-tabs show. The views of the classic tabs are the same controls in the same places, so a switch
    // reads nothing again and keeps every selection and filter. A page of the sidebar holds one or more of those tabs.
    public sealed partial class MainForm
    {
        readonly ViewState view = new ViewState();
        ShellSidebar sidebar;
        ShellTopBar topBar;
        PageHead pageHead;
        SubTabs subTabs;
        // The layout a policy fixes ("classic" or "new"), or null.
        string layoutPolicy;
        bool newLayout, foldSaved, openedNarrow, foldNoted;
        // The tab of each page that was open last, so a page opens where you left it.
        readonly Dictionary<string, string> lastTab = new Dictionary<string, string>();
        // The names of the tabs with their counts, as the classic strip shows them.
        readonly Dictionary<string, string> tabTexts = new Dictionary<string, string>();
        string crumbItem;
        SettingsHost settingsHost;
        bool settingsShown;
        string pendingSettingsState;

        void BuildShell()
        {
            StartArgs a = StartExtras.Current;
            foldSaved = a.Fold || Prefs.GetBool("SidebarFolded", false);
            layoutPolicy = LayoutChoice.FromPolicy();
            view.Range = TimeRange.Parse(a.Range ?? Prefs.Get("TimeRange", null));
            sidebar = new ShellSidebar();
            sidebar.Visible = false;
            topBar = new ShellTopBar(view, delegate { return theme; });
            pageHead = new PageHead();
            subTabs = new SubTabs();
            subTabs.Short = ShortTab;
            BuildReportsPage();
            Controls.Add(subTabs);
            Controls.Add(pageHead);
            Controls.Add(topBar);
            Controls.Add(sidebar);
            themed.Add(sidebar);
            themed.Add(topBar);
            themed.Add(pageHead);
            themed.Add(subTabs);
            StackShell();
            sidebar.Picked += delegate (string id) { Safe.Run(delegate { SidebarPicked(id); }); };
            topBar.Back.Click += Safe.Wrap(delegate { GoBack(); });
            topBar.Forward.Click += Safe.Wrap(delegate { GoForward(); });
            topBar.Search.Click += Safe.Wrap(delegate { OpenPalette(); });
            topBar.Source.Click += Safe.Wrap(delegate { SourceMenu().Show(topBar.Source, new Point(0, topBar.Source.Height)); });
            subTabs.Picked += delegate (string id) { Safe.Run(delegate { SelectTab(id); }); };
            view.RangeChanged += delegate { Safe.Run(RangeChanged); };
            pageHead.Layout += delegate { FitHeader(); };
            Resize += delegate { FitSidebar(); };
            // The lost connection bar follows the page that is shown: the new layout says which connection each page reads over.
            offlineSource = delegate { return newLayout ? ShellConnection() : Connections.Window; };
            string choice = LayoutChoice.Resolve(layoutPolicy, Prefs.Get(LayoutChoice.PrefKey, null), a.Layout, Program.Start.Shot != null);
            if (choice == LayoutChoice.New) ShowNewChrome(true);
        }

        // The order the window docks its parts in: the sidebar first, the status bar, the top bar over the rest, then the strips of
        // the page, and the tab views last. Controls at a lower index are docked later.
        void StackShell()
        {
            Control[] order = { content, subTabs, tabs, chips, pageHead, banner, busyBar, remoteBar, topBar, header, statusBar, sidebar };
            for (int i = 0; i < order.Length; i++) Controls.SetChildIndex(order[i], i);
        }

        // Only the chrome changes. What fills the window is not touched.
        void ShowNewChrome(bool toNew)
        {
            newLayout = toNew;
            view.NewLayout = toNew;
            header.Visible = !toNew;
            tabs.Visible = !toNew;
            sidebar.Visible = toNew;
            topBar.Visible = toNew;
            pageHead.Visible = toNew;
            // The buttons of the classic header are the actions of the page head in the new layout: the same buttons, so the same state.
            if (toNew)
            {
                header.Controls.Remove(toolbar);
                pageHead.Controls.Add(toolbar);
            }
            else
            {
                pageHead.Controls.Remove(toolbar);
                header.Controls.Add(toolbar);
                reportsShown = false;
            }
            if (toNew) FitSidebar();
            FitHeader();
        }

        // Narrower than 1000 px, the sidebar folds to icons by itself. Wider, it follows the saved choice.
        void FitSidebar()
        {
            if (sidebar == null || !newLayout) return;
            sidebar.Folded = ShellFold.ShouldFold(ClientSize.Width, foldSaved, Dpi.Scale, openedNarrow);
            sidebar.FitHeight();
            topBar.Place();
        }

        // Ctrl+B and Fold to icons work at every width: in a narrow window they open or close the folded sidebar for this session, in a
        // wide one they change the saved choice.
        void ToggleSidebar()
        {
            Usage.Count("sidebar_fold");
            if (ShellFold.IsNarrow(ClientSize.Width, Dpi.Scale)) openedNarrow = !openedNarrow;
            else
            {
                foldSaved = !sidebar.Folded;
                Prefs.SetBool("SidebarFolded", foldSaved);
            }
            FitSidebar();
        }

        void SidebarPicked(string id)
        {
            if (ShellPlaces.Is(id)) { ShowPlace(id); return; }
            Rectangle r = sidebar.BoundsOf(id);
            Point at = new Point(r.Right + Dpi.S(4), r.Top);
            switch (id)
            {
                case ShellTools.Settings: OpenSettings(); break;
                case ShellTools.Help: HelpMenu(); break;
                case ShellTools.Vice: LogViceMenu().Show(sidebar, at); break;
                case ShellTools.Fold: ToggleSidebar(); break;
            }
        }

        // ---------- switching ----------

        // Always through BeginInvoke from a button or a link, never on the stack of its own click.
        void SetLayoutLater(bool toNew, bool save)
        {
            try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { SetLayout(toNew, save); }); }); }
            catch (Exception) { }
        }

        // Switches the layout without a restart. Nothing is read again.
        void SetLayout(bool toNew, bool save)
        {
            if (!LayoutChoice.CanSwitch(layoutPolicy)) return;
            if (save)
            {
                Prefs.Set(LayoutChoice.PrefKey, toNew ? LayoutChoice.New : LayoutChoice.Classic);
                Usage.Count(toNew ? "layout_new" : "layout_classic");
            }
            if (toNew == newLayout) return;
            if (openPalette != null) { try { openPalette.Close(); } catch (Exception) { } }
            SuspendLayout();
            try { ShowNewChrome(toNew); }
            finally { ResumeLayout(true); }
            ShowView();
            FitHeader();
            RefreshOverview();
            Invalidate(true);
        }

        // After Settings closed: when the saved layout changed (a switch in Settings, an import or a reset), the window follows it at once.
        void FollowSavedLayout(string savedBefore)
        {
            string now = Prefs.Get(LayoutChoice.PrefKey, null);
            if (string.Equals(now ?? "", savedBefore ?? "", StringComparison.Ordinal)) return;
            string want = LayoutChoice.Picked(newLayout ? LayoutChoice.New : LayoutChoice.Classic, now);
            if (want != null) SetLayoutLater(want == LayoutChoice.New, false);
        }

        // The text of the switch in the Help menu, the palette and the link on Home.
        string LayoutSwitchText
        {
            get { return newLayout ? "Switch to the classic layout" : "Try the new layout"; }
        }

        bool CanSwitchLayout
        {
            get { return LayoutChoice.CanSwitch(layoutPolicy); }
        }

        void ToggleLayout()
        {
            SetLayout(!newLayout, true);
        }

        // ---------- places ----------

        // Opens a page of the sidebar on the tab that was open there last.
        void ShowPlace(string place)
        {
            if (!ShellPlaces.Is(place)) return;
            string[] own = ShellPlaces.TabsOf(place);
            string tab;
            if (!lastTab.TryGetValue(place, out tab) || Array.IndexOf(own, tab) < 0) tab = own[0];
            SelectTab(tab);
        }

        void StepSubTab(int step)
        {
            string place = ShellPlaces.PlaceOfTab(CurrentTab);
            string[] own = ShellPlaces.TabsOf(place);
            if (own.Length < 2) return;
            int i = Array.IndexOf(own, CurrentTab);
            i = ((i < 0 ? 0 : i) + step + own.Length) % own.Length;
            SelectTab(own[i]);
        }

        // The name of a tab with its count: "Settings (412)".
        string TabName(string id)
        {
            string t;
            if (tabTexts.TryGetValue(id, out t)) return t;
            int i = tabIds.IndexOf(id);
            return i >= 0 ? tabTitles[i] : id;
        }

        // Sets the text of a tab in the classic strip and in the sub-tabs of the new layout.
        void TabText(int i, string text)
        {
            if (i < 0 || i >= tabIds.Count) return;
            tabTexts[tabIds[i]] = text;
            tabs.SetText(i, text);
            if (subTabs != null) subTabs.SetText(tabIds[i], text);
        }

        // Whether the counts row shows. Classic: every tab but Overview and Devices. New: the pages that are about this device.
        bool ChipsShown()
        {
            if (reportsShown || settingsShown) return false;
            if (!newLayout) return tabs.Selected != TabOverview && CurrentTab != IdDevices;
            string place = ShellPlaces.PlaceOfTab(CurrentTab);
            return place == ShellPlaces.Policies || place == ShellPlaces.Intune || place == ShellPlaces.Events || place == ShellPlaces.ThisPc;
        }

        // After the strips, the top bar, Back and Forward follow what is shown.
        void SyncShell()
        {
            if (!newLayout || sidebar == null) return;
            string tab = CurrentTab;
            string place = ShellPlaces.PlaceOfTab(tab);
            if (!settingsShown) lastTab[place] = tab;
            sidebar.Selected = settingsShown ? ShellTools.Settings : place;
            string remoteName = remote != null ? remote.Computer : null;
            sidebar.ThisPcLabel = remoteName == null ? "" : Txt.Short(remoteName, 16);
            int policies = 0, events = 0;
            if (snap != null)
            {
                policies = snap.Count(FindingKinds.Conflict) + snap.Count(FindingKinds.Error);
                foreach (MdmError e in snap.Errors) if (e.Level == "Error") events++;
            }
            sidebar.SetBadge(ShellPlaces.Policies, policies);
            sidebar.SetBadge(ShellPlaces.Intune, cFailed.Count);
            sidebar.SetBadge(ShellPlaces.Events, events);
            string[] own = ShellPlaces.TabsOf(place);
            bool multi = own.Length > 1;
            if (multi)
            {
                string[] names = new string[own.Length];
                for (int i = 0; i < own.Length; i++) names[i] = TabName(own[i]);
                subTabs.Set(own, names, tab);
            }
            if (settingsShown) multi = false;
            subTabs.Visible = multi;
            string title = settingsShown ? "Settings" : ShellPlaces.Label(place, remoteName);
            if (place == ShellPlaces.ThisPc && remoteName == null && snapFile != null && snap != null) title = snap.Computer;
            string sub = crumbItem != null ? tabTitles[TabAt(tab)] + " / " + crumbItem : ShellPlaces.Sub(place, snap == null ? null : snap.Computer);
            string note = "";
            if (tab == IdEvents && snap != null) note = view.Range.CoverageNote(snap.EventDays > 0 ? snap.EventDays : Prefs.GetInt("EventDays", 7, 1, 90));
            if (settingsShown) { sub = "Preferences of PolicyVice"; note = ""; }
            toolbar.Visible = !settingsShown;
            pageHead.Set(title, sub, note);
            topBar.Source.Text = SourceChip.Text(demo && snapFile == null && remote == null, snapFile, remoteName, snap == null ? Environment.MachineName : snap.Computer);
            topBar.SetRangeUse(ShellPlaces.UsesRange(place, tab), ShellPlaces.RangeTip(place));
            topBar.Back.Enabled = nav.CanBack;
            topBar.Forward.Enabled = nav.CanForward;
            topBar.Place();
            UpdateReportsPage();
            CountPlace(place);
            UpdateOfflineBar();
        }

        string countedPlace;

        // One count per visit to a page, when usage data is on.
        void CountPlace(string place)
        {
            if (place == countedPlace || Program.Start.Shot != null) return;
            countedPlace = place;
            Usage.Count(ShellPlaces.Counter(place));
        }

        // The connection that the page shown reads over, for the lost connection bar: Microsoft Graph for Intune and Devices, the other PC
        // when one is open, and nothing for a page that only shows what is already read.
        ReadStatus ShellConnection()
        {
            bool other = remote != null;
            switch (ShellPlaces.PlaceOfTab(CurrentTab))
            {
                case ShellPlaces.Home:
                case ShellPlaces.ThisPc: return Connections.Window;
                case ShellPlaces.Intune: return other ? Connections.Window : Connections.Graph;
                case ShellPlaces.Devices: return Connections.Graph;
                case ShellPlaces.Reports: return null;
                default: return other ? Connections.Pc : null;
            }
        }

        // The time range changed: the pages that use it read their rows again from what is already read.
        void RangeChanged()
        {
            BindEvents();
            BindChanges();
            overviewSignature = "";
            RefreshOverview();
            SyncShell();
        }

        // Where the data comes from: this PC, a PC over the network, a snapshot file or the demo.
        ContextMenuStrip SourceMenu()
        {
            ContextMenuStrip m = NewMenu();
            if (remote != null) Item(m, "Back to this PC (disconnect from " + remote.Computer + ")", delegate { BackToThisPc(); });
            else if (snapFile != null || demo) Item(m, "Back to this PC", delegate { demo = false; Reload(false); });
            else Item(m, "Read this PC again  (F5)", delegate { Reload(false); });
            Item(m, "Connect to a PC…", delegate { OpenConnect(null, false); });
            Item(m, "Open a snapshot…", delegate
            {
                string p = OpenDialog();
                if (p != null) OpenSnapshot(p);
            });
            return m;
        }

        // ---------- keys ----------

        // The keys of the new layout, before the classic ones. True when handled.
        bool NewLayoutKey(Keys keyData)
        {
            int k = (int)keyData;
            string place = ShellKeys.PlaceOf(k);
            if (place != null) { ShowPlace(place); return true; }
            if (ShellKeys.IsHome(k)) { ShowPlace(ShellPlaces.Home); return true; }
            if (ShellKeys.IsFold(k))
            {
                ToggleSidebar();
                if (!foldNoted)
                {
                    foldNoted = true;
                    Status("Ctrl+B folds the sidebar to icons and opens it again.");
                }
                return true;
            }
            int step = ShellKeys.TabStep(k);
            if (step != 0 && ShellPlaces.HasSubTabs(ShellPlaces.PlaceOfTab(CurrentTab))) { StepSubTab(step); return true; }
            if (settingsShown && settingsHost != null)
            {
                if (keyData == Keys.Escape && settingsHost.HandleEscape()) return true;
                if (keyData == (Keys.Control | Keys.F) && settingsHost.FocusSearch()) return true;
            }
            if (keyData == (Keys.Control | Keys.F)) { FocusPageSearch(); return true; }
            return false;
        }

        // Ctrl+F in the new layout goes to the search of the page that is open. A page without one goes to the search of Settings.
        void FocusPageSearch()
        {
            TextBox box = search;
            switch (CurrentTab)
            {
                case IdProfiles: box = profileSearch; break;
                case IdDevices: box = deviceSearch; break;
                default: if (CurrentTab != IdSettings) SelectTab(IdSettings); break;
            }
            box.Focus();
            box.SelectAll();
        }

        // Where a menu of the sidebar opens: right of its row. In the classic layout the menu opens under its button.
        void ShowMenuAt(ContextMenuStrip m, string sidebarId, Control button)
        {
            if (newLayout && sidebar != null && sidebar.Visible)
            {
                Rectangle r = sidebar.BoundsOf(sidebarId);
                m.Show(sidebar, new Point(r.Right + Dpi.S(4), r.Top));
            }
            else m.Show(button, new Point(button.Width, button.Height), ToolStripDropDownDirection.BelowLeft);
        }

        // ---------- Settings as a page ----------

        // The Settings dialog of the classic layout, inside the window. A new one is made each time the page is shown.
        void ShowSettingsPage(string state)
        {
            pendingSettingsState = state;
            if (settingsShown && settingsHost != null && settingsHost.IsOpen) { settingsHost.Open(state); return; }
            SelectTab(ShellTabs.AppSettings);
        }

        // Opens or closes the host to match settingsShown. Called by ShowView.
        void ShowSettingsHost()
        {
            if (settingsHost == null)
            {
                if (!settingsShown) return;
                settingsHost = new SettingsHost(delegate (string page) { return new SettingsDialog(theme, snap != null && !demo ? snap.Device.Get("Tenant ID") : null, page); });
                settingsHost.Visible = false;
                content.Controls.Add(settingsHost);
                themed.Add(settingsHost);
                settingsHost.ApplyTheme(theme);
                settingsHost.Wire = delegate (SettingsDialog d)
                {
                    d.LayoutNow = newLayout ? LayoutChoice.New : LayoutChoice.Classic;
                    d.ThemeChanged += delegate { theme = Theme.Named(Theme.SavedName()); ApplyTheme(); };
                    d.LayoutChanged += delegate { if (d.LayoutPicked != null) SetLayoutLater(d.LayoutPicked == LayoutChoice.New, false); };
                    d.SidebarChanged += delegate { foldSaved = Prefs.GetBool("SidebarFolded", false); FitSidebar(); };
                };
                settingsHost.Closed = delegate (SettingsDialog d)
                {
                    if (d.RestartRequested) { RestartElevated(); return; }
                    if (d.SignedOut) SignOut();
                    if (d.Forgot) ClearDeviceList();
                    if (d.DaysChanged && snapFile == null) Reload(false);
                    bNames.Visible = !Governance.SignInOff;
                    UpdateAccountButton();
                };
                settingsHost.LeaveRequested += delegate
                {
                    try { BeginInvoke((MethodInvoker)delegate { if (nav.CanBack) GoBack(); else ShowPlace(ShellPlaces.Home); }); } catch (Exception) { }
                };
                settingsHost.StateChanged += delegate { if (settingsShown) Visited(); };
            }
            if (settingsShown)
            {
                settingsHost.Visible = true;
                settingsHost.BringToFront();
                if (!settingsHost.IsOpen) { settingsHost.Open(pendingSettingsState); pendingSettingsState = null; }
            }
            else
            {
                settingsHost.Visible = false;
                if (settingsHost.IsOpen) settingsHost.Close();
            }
        }
    }
}
