namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    // Settings: the subjects on the left, one page on the right and a search over all of them.
    public sealed partial class SettingsDialog : PageForm
    {
        public event EventHandler ThemeChanged;
        // A subject was shown. The Settings page of the new layout keeps it in its navigation state.
        public event EventHandler PageShown;
        // Set when the days of MDM events changed, so the window reads the device again.
        public bool DaysChanged;
        // Set when the user asked to start again as administrator.
        public bool RestartRequested;
        // Off for screenshots, so the subject shown is not saved.
        public static bool RememberPage = true;

        static readonly string[] PageGlyphs = { Glyphs2.Settings, Glyphs.Theme, Glyphs.Watch, Glyphs.Shield, Glyphs2.Sync, Glyphs.Log, Glyphs2.Folder, Glyphs.Info };

        readonly ISettingStore store = new PrefsSettingStore();
        readonly string tenantId;
        // Forget removed the saved names, profiles and device list during this dialog.
        public bool Forgot;
        readonly SubjectList subjects;
        readonly Panel head = new Panel();
        readonly TextBox search = new TextBox();
        readonly Dictionary<string, List<Control>> built = new Dictionary<string, List<Control>>();
        readonly Dictionary<string, SettingsHeader> headers = new Dictionary<string, SettingsHeader>();
        readonly Dictionary<string, SettingRow> rows = new Dictionary<string, SettingRow>();
        readonly Dictionary<string, Control> cards = new Dictionary<string, Control>();
        readonly List<Control> results = new List<Control>();
        // The settings a policy sets, read once when Settings opens.
        readonly Dictionary<string, PolicyLock> locks = new Dictionary<string, PolicyLock>();
        readonly FlatButton changedButton = new FlatButton("Changed", null);
        bool showingChanged;
        // Embedded only: the "Locked by policy" chips, by row.
        readonly Dictionary<SettingRow, LockChip> chips = new Dictionary<SettingRow, LockChip>();
        string current;
        SettingRow lit;
        Control pendingScroll;
        bool quiet;
        SettingRow namesRow, accountRow, historyRow;
        // Set when Sign out was pressed here, so the window drops what it read from Intune.
        public bool SignedOut;

        public SettingsDialog(Theme t, string tenant) : this(t, tenant, null)
        {
        }

        // tenant is the tenant ID of this device, for the names saved for it. page is a subject to open on.
        public SettingsDialog(Theme t, string tenant, string page) : base("PolicyVice settings", t)
        {
            tenantId = tenant;
            subjects = new SubjectList(SettingsCatalog.Pages, PageGlyphs);
            subjects.AccessibleName = "Settings subjects";
            subjects.Dock = DockStyle.Left;
            subjects.Width = Dpi.S(208);
            subjects.ApplyTheme(t);
            subjects.Picked += Safe.Wrap(delegate
            {
                quiet = true;
                search.Text = "";
                quiet = false;
                ShowPage(subjects.Selected, null);
            });
            head.Dock = DockStyle.Top;
            head.Height = Dpi.S(52);
            search.BorderStyle = BorderStyle.FixedSingle;
            search.Font = Fonts.Ui;
            head.Paint += delegate (object s, PaintEventArgs e)
            {
                if (Embedded) Draw.Text(e.Graphics, "Settings", Fonts.Title, new Rectangle(Dpi.S(20), 0, Math.Max(Dpi.S(40), search.Left - Dpi.S(28)), head.Height), theme.Text, Draw.Line);
                else Draw.Text(e.Graphics, SearchLabel, Fonts.Ui, new Rectangle(Dpi.S(16), 0, search.Left - Dpi.S(16), head.Height), theme.Text2, Draw.Line);
            };
            search.Location = new Point(Dpi.S(16) + Draw.Measure(SearchLabel, Fonts.Ui).Width + Dpi.S(12), Dpi.S(14));
            search.TextChanged += Safe.Wrap(delegate { if (!quiet) Searched(); });
            search.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && search.Text.Trim().Length > 0)
                {
                    e.Handled = e.SuppressKeyPress = true;
                    List<SettingDef> hits = SettingsCatalog.Search(search.Text);
                    if (hits.Count > 0) Open(hits[0]);
                }
                else if (e.KeyCode == Keys.Down) { e.Handled = true; subjects.Focus(); }
            };
            head.Controls.Add(search);
            changedButton.Compact = true;
            changedButton.AutoWidth();
            changedButton.ApplyTheme(t);
            changedButton.Click += Safe.Wrap(delegate { ShowChanged(); });
            head.Controls.Add(changedButton);
            foreach (PolicyLock k in SettingsPolicy.Locks()) locks[k.Policy.Setting] = k;
            HandleCreated += delegate
            {
                try { Draw.Cue(search, "Name or description (Ctrl+F)"); } catch (Exception) { }
            };
            Controls.Add(subjects);
            Controls.Add(head);
            Resize += delegate { Fit(); };
            PaintChrome(t);
            Fit();
            ActiveControl = search;
            string first = SettingsCatalog.Page(page) != null ? SettingsCatalog.Page(page).Id : SettingsCatalog.Remembered(Prefs.Get(SettingsCatalog.LastPagePref, null));
            ShowPage(first, null);
        }

        const string SearchLabel = "Search";

        public string CurrentPage
        {
            get { return current; }
        }

        void PaintChrome(Theme t)
        {
            head.BackColor = t.Bg;
            head.Invalidate();
            search.BackColor = t.Field;
            search.ForeColor = t.Text;
            subjects.ApplyTheme(t);
            changedButton.ApplyTheme(t);
        }

        void ApplyNewTheme(Theme t)
        {
            Retheme(t);
            PaintChrome(t);
            foreach (KeyValuePair<string, List<Control>> p in built)
                foreach (Control c in p.Value) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            if (ThemeChanged != null) ThemeChanged(this, EventArgs.Empty);
        }

        // Narrow windows keep only the icons or first letters of the subjects.
        void Fit()
        {
            bool narrow = ClientSize.Width < Dpi.S(700);
            subjects.Compact = narrow;
            subjects.Width = narrow ? Dpi.S(60) : Dpi.S(208);
            if (Embedded)
            {
                // The search and Changed sit at the right edge, under the title of the page.
                changedButton.Location = new Point(Math.Max(Dpi.S(8), ClientSize.Width - changedButton.Width - Dpi.S(8)), search.Top + (search.Height - changedButton.Height) / 2);
                search.Width = Math.Max(Dpi.S(120), Math.Min(Dpi.S(320), changedButton.Left - Dpi.S(12) - Dpi.S(150)));
                search.Left = Math.Max(Dpi.S(150), changedButton.Left - Dpi.S(12) - search.Width);
                head.Invalidate();
                return;
            }
            search.Width = Math.Max(Dpi.S(120), Math.Min(Dpi.S(380), ClientSize.Width - search.Left - changedButton.Width - Dpi.S(28)));
            changedButton.Location = new Point(search.Right + Dpi.S(12), search.Top + (search.Height - changedButton.Height) / 2);
        }

        // ---------- the Settings page of the new layout (embedded only) ----------

        // After EmbedIn: the page title, the search and Changed at the right, no footer, "Locked by policy" chips.
        public void ApplyEmbeddedLook()
        {
            if (!Embedded) return;
            footer.Visible = false;
            head.Height = Dpi.S(60);
            search.Top = Dpi.S(16);
            Fit();
            foreach (KeyValuePair<string, SettingRow> kv in rows) ChipLocked(kv.Value);
            RefreshMarks();
        }

        // Clears the search box. False when it was already empty.
        public bool ClearSearch()
        {
            if (search.Text.Length == 0) return false;
            search.Text = "";
            return true;
        }

        public void FocusSearch()
        {
            search.Focus();
            search.SelectAll();
        }

        public bool SearchHasText
        {
            get { return search.Text.Length > 0; }
        }

        // The theme changed outside the dialog (the shell, or the page was made again). ThemeChanged is not raised.
        public void Follow(Theme t)
        {
            Retheme(t);
            PaintChrome(t);
            foreach (KeyValuePair<string, List<Control>> p in built)
                foreach (Control c in p.Value) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            foreach (LockChip c in chips.Values) c.ApplyTheme(t);
        }

        void ChipLocked(SettingRow r)
        {
            if (!Embedded || !r.Locked || chips.ContainsKey(r)) return;
            LockChip c = new LockChip(r);
            c.ApplyTheme(theme);
            r.Controls.Add(c);
            chips[r] = c;
            c.Place();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (pendingScroll != null) { ScrollTo(pendingScroll); pendingScroll = null; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && search.Text.Length > 0)
            {
                search.Text = "";
                return true;
            }
            if (keyData == (Keys.Control | Keys.F))
            {
                search.Focus();
                search.SelectAll();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void ShowPage(string id, string highlight)
        {
            if (SettingsCatalog.Page(id) == null) id = SettingsCatalog.General;
            if (lit != null) { lit.Highlight = false; lit.Invalidate(); lit = null; }
            current = id;
            showingChanged = false;
            changedButton.Checked = false;
            changedButton.Invalidate();
            subjects.Selected = id;
            ClearResults();
            ClearItems();
            foreach (Control c in Built(id)) Add(c);
            RefreshMarks();
            Relayout();
            if (RememberPage) Prefs.Set(SettingsCatalog.LastPagePref, id);
            if (PageShown != null) PageShown(this, EventArgs.Empty);
            SettingRow row;
            Control card;
            if (highlight != null && rows.TryGetValue(highlight, out row) && cards.TryGetValue(highlight, out card))
            {
                row.Highlight = true;
                row.Invalidate();
                lit = row;
                if (Visible) ScrollTo(card);
                else pendingScroll = card;
            }
        }

        List<Control> Built(string id)
        {
            List<Control> l;
            if (built.TryGetValue(id, out l)) return l;
            SettingPage p = SettingsCatalog.Page(id);
            SettingsHeader h = new SettingsHeader(p.Title, p.Summary);
            string page = id;
            h.Reset.Click += Safe.Wrap(delegate { ResetPage(page); });
            headers[id] = h;
            l = new List<Control>();
            l.Add(h);
            switch (id)
            {
                case SettingsCatalog.General: BuildGeneral(l); break;
                case SettingsCatalog.Appearance: BuildAppearance(l); break;
                case SettingsCatalog.Reading: BuildReading(l); break;
                case SettingsCatalog.Names: BuildNames(l); break;
                case SettingsCatalog.Updates: BuildUpdates(l); break;
                case SettingsCatalog.LogVice: BuildLogVice(l); break;
                case SettingsCatalog.Data: BuildData(l); break;
                case SettingsCatalog.Needs: BuildNeeds(l); break;
            }
            UpdatesUi.SettingRows(this, id, l);
            UsageUi.SettingRows(this, id, l);
            // Rows that other parts of PolicyVice make are matched by their title.
            foreach (Control c in l)
            {
                SettingRow r = RowOf(c);
                if (r == null || rows.ContainsValue(r)) continue;
                foreach (SettingDef d in SettingsCatalog.On(id))
                {
                    if ((d.Row ?? d.Title) != r.Title || rows.ContainsKey(d.Id)) continue;
                    rows[d.Id] = r;
                    cards[d.Id] = c;
                    r.WrapAccessory = true;
                    r.MoreToggled += delegate { Relayout(); };
                    if (d.Resettable) { string one = d.Id; r.ResetClicked += Safe.Wrap(delegate { ResetSetting(one); }); }
                    break;
                }
            }
            foreach (SettingDef d in SettingsCatalog.On(id))
            {
                SettingRow r;
                PolicyLock k;
                if (rows.TryGetValue(d.Id, out r) && locks.TryGetValue(d.Id, out k)) { ShowLock(d, r, k); ChipLocked(r); }
            }
            built[id] = l;
            return l;
        }

        // A setting a policy sets: the row says so first, and its control cannot be changed.
        static void ShowLock(SettingDef d, SettingRow r, PolicyLock k)
        {
            string desc = r.Desc ?? "";
            // A row that explains the policy in its own words gets the same words as every other locked row.
            if (desc.IndexOf(k.Policy.Name, StringComparison.Ordinal) >= 0) desc = d.Summary;
            r.Desc = SettingsPolicy.Text(k) + (desc.Length > 0 ? " " + desc : "");
            r.Locked = true;
            if (r.Accessory != null) r.Accessory.Enabled = false;
        }

        static SettingRow RowOf(Control c)
        {
            SettingRow r = c as SettingRow;
            if (r != null) return r;
            foreach (Control k in c.Controls) { r = k as SettingRow; if (r != null) return r; }
            return null;
        }

        // Registers the row of a setting, with its description from the catalog when the row has none.
        SettingRow Bind(string id, SettingRow row)
        {
            SettingDef d = SettingsCatalog.Find(id);
            if (row.Desc == null) row.Desc = d.Summary;
            if (row.More == null) row.More = d.More;
            string at = d.Resettable ? SettingsCatalog.ApplyTextOf(id) : null;
            if (at != null && (row.Desc ?? "").IndexOf(at, StringComparison.Ordinal) < 0) row.Desc = (row.Desc ?? "") + " " + at;
            row.WrapAccessory = true;
            rows[id] = row;
            cards[id] = row;
            row.MoreToggled += delegate { Relayout(); };
            if (d.Resettable) row.ResetClicked += Safe.Wrap(delegate { ResetSetting(id); });
            Watch(row.Accessory);
            return row;
        }

        // The changed marks follow every change of a toggle, a choice or a field.
        void Watch(Control c)
        {
            Toggle tg = c as Toggle;
            if (tg != null) { tg.Changed += delegate { RefreshMarks(); }; return; }
            Segmented sg = c as Segmented;
            if (sg != null) { sg.Changed += delegate { RefreshMarks(); }; return; }
            ThemePicker tp = c as ThemePicker;
            if (tp != null) { tp.Changed += delegate { RefreshMarks(); }; return; }
            TextBox tb = c as TextBox;
            if (tb != null) tb.TextChanged += delegate { RefreshMarks(); };
        }

        void RefreshMarks()
        {
            foreach (SettingDef d in SettingsCatalog.All)
            {
                SettingRow r;
                if (!rows.TryGetValue(d.Id, out r)) continue;
                bool m = d.Changed(store);
                if (m != r.Marked) { r.Marked = m; r.Invalidate(); }
            }
            List<string> pages = new List<string>();
            foreach (SettingPage p in SettingsCatalog.Pages) if (SettingsCatalog.ChangedOn(p.Id, store).Count > 0) pages.Add(p.Id);
            subjects.SetChanged(pages);
            foreach (KeyValuePair<string, SettingsHeader> kv in headers) UpdateHeader(kv.Key, kv.Value);
            foreach (LockChip c in chips.Values) c.Place();
            int n = SettingsCatalog.ChangedAll(store).Count;
            string text = n == 0 ? "Changed" : (Embedded ? "Changed " + n : "Changed (" + n + ")");
            if (changedButton.Text != text)
            {
                changedButton.Text = text;
                changedButton.AutoWidth();
                Fit();
                changedButton.Invalidate();
            }
        }

        void UpdateHeader(string page, SettingsHeader h)
        {
            bool can = SettingsCatalog.Resettable(page);
            int n = SettingsCatalog.ChangedOn(page, store).Count;
            h.Reset.Visible = can;
            h.Reset.Enabled = n > 0;
            h.NoteMark = n > 0;
            if (!can) h.Note = page == SettingsCatalog.Data ? null : "Nothing here is reset.";
            else if (n > 0) h.Note = "Changed from the default. Reset puts back the defaults of this page.";
            else h.Note = "Every setting here has its default.";
            h.Invalidate();
        }

        void ResetPage(string page)
        {
            List<SettingDef> changed = SettingsCatalog.ChangedOn(page, store);
            if (changed.Count == 0) return;
            List<string> names = new List<string>();
            foreach (SettingDef d in changed) names.Add(d.Title);
            string what = string.Join(", ", names.ToArray());
            if (MessageBox.Show(this, "Put back the default of " + what + "? Saved names are not changed.", "Reset " + SettingsCatalog.Page(page).Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            SettingsCatalog.Reset(page, store);
            Changed(changed, delegate { ShowPage(page, null); });
        }

        // Reset beside one changed setting, on its page or in the list of changes.
        void ResetSetting(string id)
        {
            SettingDef d = SettingsCatalog.Find(id);
            if (d == null || !d.Changed(store)) return;
            SettingsCatalog.ResetOne(id, store);
            List<SettingDef> one = new List<SettingDef>();
            one.Add(d);
            bool list = showingChanged;
            string page = current;
            Changed(one, delegate { if (list) ShowChanged(); else ShowPage(page, id); });
        }

        // After Reset or an import: what the changed settings drive is used at once, and their pages are made again so
        // their controls show the new values.
        void Changed(List<SettingDef> defs, MethodInvoker show)
        {
            bool themeChanged = false, layout = false, sidebar = false;
            List<string> pages = new List<string>();
            foreach (SettingDef d in defs)
            {
                if (!pages.Contains(d.Page)) pages.Add(d.Page);
                if (d.Id == "theme") themeChanged = true;
                else if (d.Id == "layout") layout = true;
                else if (d.Id == "sidebar") sidebar = true;
                if (SettingsCatalog.ReadsAgain(d.Id)) DaysChanged = true;
            }
            List<Control> old = new List<Control>();
            foreach (string page in pages)
            {
                List<Control> was;
                if (!built.TryGetValue(page, out was)) continue;
                built.Remove(page);
                headers.Remove(page);
                foreach (SettingDef d in SettingsCatalog.On(page)) { rows.Remove(d.Id); cards.Remove(d.Id); }
                old.AddRange(was);
            }
            if (sidebar && SidebarChanged != null) SidebarChanged(this, EventArgs.Empty);
            // An imported or reset layout is used as a picked one: at once on the Settings page, when the dialog closes
            // in classic. A policy keeps its layout.
            if (layout && !locks.ContainsKey("layout"))
            {
                LayoutPicked = LayoutChoice.Picked(LayoutNow, store.Get(LayoutChoice.PrefKey));
                if (LayoutChanged != null) LayoutChanged(this, EventArgs.Empty);
            }
            show();
            if (themeChanged) ApplyNewTheme(Theme.Named(Theme.SavedName()));
            foreach (Control c in old) c.Dispose();
            List<SettingRow> gone = new List<SettingRow>();
            foreach (KeyValuePair<SettingRow, LockChip> kv in chips) if (kv.Key.IsDisposed) gone.Add(kv.Key);
            foreach (SettingRow r in gone) chips.Remove(r);
        }

        // ---------- changed from the defaults ----------

        // Every setting that is not at its default, on one page, with its value, the default and Reset.
        void ShowChanged()
        {
            if (lit != null) { lit.Highlight = false; lit.Invalidate(); lit = null; }
            quiet = true;
            search.Text = "";
            quiet = false;
            subjects.Selected = null;
            ClearResults();
            ClearItems();
            showingChanged = true;
            changedButton.Checked = true;
            changedButton.Invalidate();
            List<SettingDef> changed = SettingsCatalog.ChangedAll(store);
            SettingsHeader h = new SettingsHeader("Changed from the defaults", changed.Count == 0
                ? "Every setting has its default."
                : (changed.Count == 1 ? "1 setting is" : changed.Count + " settings are") + " not at the default. Reset puts back the default of one; Show opens its page.");
            h.Reset.Visible = false;
            results.Add(h);
            foreach (SettingDef d in changed)
            {
                SettingDef one = d;
                SettingPage p = SettingsCatalog.Page(d.Page);
                FlatButton show = SmallButton("Show", delegate { Open(one); });
                FlatButton reset = SmallButton("Reset", delegate { ResetSetting(one.Id); });
                PolicyLock k;
                bool locked = locks.TryGetValue(d.Id, out k);
                reset.Enabled = !locked;
                string desc = p.Title + ". Now: " + SettingValues.Now(d, store) + ". Default: " + SettingValues.Default(d) + ".";
                if (locked) desc = SettingsPolicy.Text(k) + " " + desc + " Your own value is used when the policy is removed.";
                SettingRow r = new SettingRow(PageGlyphs[Array.IndexOf(SettingsCatalog.Pages, p)], d.Title, desc, new ButtonStrip(show, reset));
                r.Marked = true;
                r.Locked = locked;
                r.WrapAccessory = true;
                r.ApplyTheme(theme);
                results.Add(r);
            }
            foreach (Control c in results) Add(c);
            Relayout();
        }

        // ---------- search ----------

        void Searched()
        {
            string text = search.Text.Trim();
            if (text.Length == 0) { ShowPage(current, null); return; }
            if (lit != null) { lit.Highlight = false; lit.Invalidate(); lit = null; }
            subjects.Selected = null;
            showingChanged = false;
            changedButton.Checked = false;
            changedButton.Invalidate();
            ClearResults();
            ClearItems();
            List<SettingDef> hits = SettingsCatalog.Search(text);
            SettingsHeader h = new SettingsHeader("Search", hits.Count == 0
                ? "No setting matches “" + text + "”."
                : hits.Count + (hits.Count == 1 ? " setting matches “" : " settings match “") + text + "”. Enter opens the first.");
            h.Reset.Visible = false;
            results.Add(h);
            foreach (SettingDef d in hits)
            {
                SettingDef one = d;
                SettingPage p = SettingsCatalog.Page(d.Page);
                FlatButton show = SmallButton("Show", delegate { Open(one); });
                PolicyLock k;
                string lockText = locks.TryGetValue(d.Id, out k) ? SettingsPolicy.Text(k) + " " : "";
                SettingRow r = new SettingRow(PageGlyphs[Array.IndexOf(SettingsCatalog.Pages, p)], d.Title, lockText + p.Title + ": " + d.Summary, show);
                r.Marked = d.Changed(store);
                r.Locked = k != null;
                results.Add(r);
            }
            foreach (Control c in results) Add(c);
            Relayout();
        }

        void ClearResults()
        {
            if (results.Count == 0) return;
            ClearItems();
            foreach (Control c in results) c.Dispose();
            results.Clear();
        }

        void Open(SettingDef d)
        {
            quiet = true;
            search.Text = "";
            quiet = false;
            ShowPage(d.Page, d.Id);
        }


        // ---------- the pages ----------

        void BuildGeneral(List<Control> l)
        {
            ThemePicker segTheme = new ThemePicker(Palettes.Choices);
            segTheme.SelectedName = Theme.SavedName();
            segTheme.Changed += Safe.Wrap(delegate
            {
                Prefs.Set("Theme", segTheme.SelectedName);
                ApplyNewTheme(Theme.Named(segTheme.SelectedName));
            });
            l.Add(Bind("theme", new SettingRow(Glyphs2.Palette, "Theme", null, segTheme)));
            Toggle onStart = new Toggle();
            onStart.On = Prefs.GetBool("OpenOnOverview", true);
            onStart.Changed += Safe.Wrap(delegate { Prefs.SetBool("OpenOnOverview", onStart.On); });
            l.Add(Bind("openoverview", new SettingRow(Glyphs2.Apps, "Open on the Overview", null, onStart)));
        }

        void BuildReading(List<Control> l)
        {
            NumericUpDown days = new NumericUpDown();
            days.Minimum = 1;
            days.Maximum = 90;
            days.Value = Prefs.GetInt("EventDays", 7, 1, 90);
            days.Width = Dpi.S(80);
            days.Font = Fonts.Ui;
            days.BorderStyle = BorderStyle.FixedSingle;
            days.TextAlign = HorizontalAlignment.Right;
            days.BackColor = theme.Field;
            days.ForeColor = theme.Text;
            days.ValueChanged += Safe.Wrap(delegate
            {
                int n = (int)days.Value;
                if (n == 7) Prefs.Set("EventDays", null);
                else Prefs.Set("EventDays", n.ToString(System.Globalization.CultureInfo.InvariantCulture));
                DaysChanged = true;
                RefreshMarks();
            });
            l.Add(Bind("eventdays", new SettingRow(Glyphs2.Calendar, "Days of MDM events", null, days)));
            Toggle watch = new Toggle();
            watch.On = Prefs.GetBool("WatchAfterSync", true);
            watch.Changed += Safe.Wrap(delegate { Prefs.SetBool("WatchAfterSync", watch.On); });
            l.Add(Bind("watchaftersync", new SettingRow(Glyphs.Watch, "Start Watch after Sync", null, watch)));
            if (Program.IsAdmin)
            {
                SettingRow admin = new SettingRow(Glyphs.Shield, "Administrator rights", "PolicyVice is running as administrator, so it can read every policy key and Resultant Set of Policy, and start a sync.", null);
                admin.Value = "On";
                l.Add(Bind("adminrights", admin));
            }
            else
            {
                FlatButton bAdmin = SmallButton("Restart as administrator", delegate
                {
                    RestartRequested = true;
                    Close();
                });
                l.Add(Bind("adminrights", new SettingRow(Glyphs.Shield, "Administrator rights", null, new ButtonStrip(bAdmin))));
            }
        }

        string AccountText()
        {
            Account a = Account.Current;
            if (Governance.SignInOff) return "Sign-in is turned off by your organization (DisableSignIn).";
            if (a == null || !a.SignedIn) return "Not signed in. Use the account button at the top of the window.";
            return "Signed in as " + (string.IsNullOrEmpty(a.Upn) ? a.DisplayName : a.Upn) + ".";
        }

        void BuildNames(List<Control> l)
        {
            FlatButton bOut = SmallButton("Sign out", delegate
            {
                Account a = Account.Current;
                if (a != null) a.SignOut();
                SignedOut = true;
                accountRow.Desc = "Signed out.";
                Relayout();
            });
            accountRow = new SettingRow(Glyphs3.Contact, "Account", AccountText(), new ButtonStrip(bOut));
            bOut.Enabled = Account.Current != null && Account.Current.SignedIn;
            l.Add(Bind("account", accountRow));
            string policyMethod = Governance.PolicyMethod;
            Segmented method = new Segmented("Browser", "A code");
            method.Selected = SignInMethods.Resolve(policyMethod, Prefs.Get("SignInMethod", null)) == SignInMethods.DeviceCode ? 1 : 0;
            method.Enabled = policyMethod == null;
            method.Changed += Safe.Wrap(delegate { Prefs.Set("SignInMethod", method.Selected == 1 ? SignInMethods.DeviceCode : SignInMethods.Browser); });
            l.Add(Bind("signinmethod", new SettingRow(Glyphs.Shield, "Sign in with", policyMethod != null ? "Set by your organization with the policy value SignInMethod. It takes the place of this choice." : null, method)));
            Toggle stay = new Toggle();
            Account cur = Account.Current;
            stay.On = cur != null && cur.StaySignedIn && !Governance.StayForbidden;
            stay.Enabled = cur != null && cur.SignedIn && !Governance.StayForbidden;
            stay.Changed += Safe.Wrap(delegate
            {
                Account a = Account.Current;
                if (a != null) a.SetStaySignedIn(stay.On);
            });
            l.Add(Bind("stayin", new SettingRow(Glyphs2.Folder, "Stay signed in", Governance.StayForbidden ? "Your organization does not allow it (StaySignedIn is 0)." : cur == null || !cur.SignedIn ? "Sign in first." : null, stay)));
            string policyId = Governance.PolicyClientId;
            TextBox client = new TextBox();
            client.Width = Dpi.S(300);
            client.Font = Fonts.Mono;
            client.BorderStyle = BorderStyle.FixedSingle;
            client.BackColor = theme.Field;
            client.ForeColor = theme.Text;
            client.Text = policyId ?? Prefs.Get("GraphClientId", "");
            client.Enabled = policyId == null;
            client.HandleCreated += delegate { MainForm.Cue(client, Graph.DefaultClientId); };
            client.TextChanged += Safe.Wrap(delegate
            {
                string v = client.Text.Trim();
                if (v.Length == 0) Prefs.Set("GraphClientId", null);
                else if (Names.IsGuid(v)) Prefs.Set("GraphClientId", v);
                RefreshMarks();
            });
            SettingRow clientRow = new SettingRow(Glyphs2.Code, "Client ID", policyId != null ? "Set by your organization with the policy value ClientId. It takes the place of this one." : null, client);
            l.Add(Bind("clientid", clientRow));
            Toggle groups = new Toggle();
            groups.On = SignInConfig.GroupsWanted;
            groups.Changed += Safe.Wrap(delegate { Prefs.SetBool("DeviceGroups", groups.On); RefreshMarks(); });
            l.Add(Bind("devicegroups", new SettingRow(Glyphs3.Network, "Groups of a device", null, groups)));
            FlatButton bForget = SmallButton("Forget", delegate
            {
                NameCache.Delete(tenantId);
                IntuneCache.Delete(NameCache.Folder, tenantId);
                GraphDevices.ForgetList(tenantId);
                if (Account.Current != null && Names.IsGuid(Account.Current.TenantId)) GraphDevices.ForgetList(Account.Current.TenantId);
                Forgot = true;
                AccountStore.Default().Delete(tenantId);
                Account a = Account.Current;
                // Without this the saved sign-in would be written again at the next renewal.
                if (a != null) a.SetStaySignedIn(false);
                namesRow.Desc = SavedNamesText();
                Relayout();
            });
            namesRow = new SettingRow(Glyphs2.Apps, "Saved names and profiles", SavedNamesText(), new ButtonStrip(bForget));
            l.Add(Bind("savednames", namesRow));
            List<string> active = Governance.Active();
            string rules = active.Count == 0 ? "No rule is set on this PC." : string.Join("\n", active.ToArray());
            SettingRow pol = new SettingRow(Glyphs.Shield, "Set by your organization", rules, null);
            l.Add(Bind("signinpolicy", pol));
        }

        string SavedNamesText()
        {
            if (!Names.IsGuid(tenantId)) return "The tenant of this device is not known, so nothing is saved for it.";
            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            DateTime? names = NameCache.Updated(tenantId);
            IntuneCache c = IntuneCache.Load(NameCache.Folder, tenantId, null);
            bool kept = AccountStore.Default().Exists(tenantId);
            DeviceListCache list = GraphDevices.LoadCached(tenantId);
            return "Names: " + (names.HasValue ? "saved " + names.Value.ToString("yyyy-MM-dd HH:mm", inv) : "none") + "\n" +
                "Profiles: " + (c != null ? "read " + c.ReadUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", inv) : "none") + "\n" +
                "Devices: " + (list != null ? "list of " + list.Devices.Count + " read " + list.ReadUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", inv) : "none") + "\n" +
                "Sign-in: " + (kept ? "kept on this PC, encrypted" : "not kept") + "\n" +
                NameCache.Folder + "\\IntuneNames-" + tenantId + ".tsv, IntuneProfiles-" + tenantId + ".json, IntuneDevices-" + tenantId + ".json, account-" + tenantId + ".bin";
        }

        void BuildNeeds(List<Control> l)
        {
            l.Add(Bind("needspolicy", new SettingRow(Glyphs.Shield, "Reading policy", null, null)));
            l.Add(Bind("needssync", new SettingRow(Glyphs2.Sync, "Sync", null, null)));
            l.Add(Bind("needsnames", new SettingRow(Glyphs2.Apps, "Intune sign-in", null, null)));
            l.Add(Bind("needsinstall", new SettingRow(Glyphs3.Play, "Installing updates", null, null)));
        }

        void BuildData(List<Control> l)
        {
            SettingRow store = new SettingRow(Glyphs2.Settings, "Where settings are stored", Prefs.Location, null);
            store.MonoDesc = true;
            l.Add(Bind("settingsfile", store));
            l.Add(Bind("settingsexport", new SettingRow(Glyphs.Export, "Settings file", null, new ButtonStrip(SmallButton("Export\u2026", delegate { ExportSettings(); }), SmallButton("Import\u2026", delegate { ImportSettings(); })))));
            FlatButton bNames = SmallButton("Open folder", delegate { MainForm.OpenPath(NameCache.Folder); });
            SettingRow names = new SettingRow(Glyphs2.Apps, "Saved names and profiles", NameCache.Folder + "\nIntuneNames-<tenant>.tsv and IntuneProfiles-<tenant>.json", new ButtonStrip(bNames));
            names.MonoDesc = true;
            l.Add(Bind("namecachefile", names));
            FlatButton bDevices = SmallButton("Open folder", delegate { MainForm.OpenPath(NameCache.Folder); });
            SettingRow devs = new SettingRow(Glyphs3.Network, "Saved list of Intune devices", NameCache.Folder + "\nIntuneDevices-<tenant>.json", new ButtonStrip(bDevices));
            devs.MonoDesc = true;
            l.Add(Bind("devicelistfile", devs));
            Toggle keep = new Toggle();
            keep.On = Prefs.GetBool("KeepHistory", true) && !Governance.HistoryOff;
            keep.Enabled = !Governance.HistoryOff;
            keep.Changed += Safe.Wrap(delegate { Prefs.SetBool("KeepHistory", keep.On); RefreshMarks(); });
            FlatButton bHistory = SmallButton("Open folder", delegate { MainForm.OpenPath(History.Default().Folder); });
            FlatButton bClearHistory = SmallButton("Clear", delegate
            {
                int n = 0;
                foreach (HistoryEntry e in History.Default().List())
                {
                    try { System.IO.File.Delete(e.Path); n++; }
                    catch (Exception) { }
                }
                historyRow.Desc = HistoryText(n + (n == 1 ? " read removed. " : " reads removed. "));
                Relayout();
            });
            historyRow = new SettingRow(Glyphs3.History, "History of reads", HistoryText(""), keep);
            l.Add(Bind("history", historyRow));
            l.Add(Bind("historyfiles", new SettingRow(Glyphs2.Folder, "Saved history", null, new ButtonStrip(bHistory, bClearHistory))));
            l.Add(Bind("accountfile", new SettingRow(Glyphs.Shield, "Saved sign-in", NameCache.Folder + "\\account-<tenant>.bin", null)));
            l.Add(Bind("snapshots", new SettingRow(Glyphs.Save, "Snapshots and reports", null, null)));
            l.Add(Bind("nothingsent", new SettingRow(Glyphs3.Network, "What PolicyVice sends", null, null)));
        }

        // ---------- settings file ----------

        void ExportSettings()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = SettingsTransfer.FileFilter;
                d.FileName = "PolicyVice-settings.json";
                d.Title = "Save the settings";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    System.IO.File.WriteAllText(d.FileName, SettingsTransfer.Export(store, Program.Version), new System.Text.UTF8Encoding(false));
                    Safe.Say("Saved " + d.FileName + ".");
                }
                catch (Exception ex) { Safe.Say("The settings could not be saved: " + ex.Message); }
            }
        }

        void ImportSettings()
        {
            string text;
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = SettingsTransfer.FileFilter;
                d.Title = "Read settings";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (new System.IO.FileInfo(d.FileName).Length > SettingsTransfer.MaxDocument) { Safe.Say("The file is too big for a settings file."); return; }
                    text = System.IO.File.ReadAllText(d.FileName);
                }
                catch (Exception ex) { Safe.Say("The file could not be read: " + ex.Message); return; }
            }
            SettingsImport plan = SettingsTransfer.Plan(text, store, delegate (SettingDef d) { return locks.ContainsKey(d.Id); });
            if (plan.Error != null || plan.Changes.Count == 0) { Safe.Say(SettingsTransfer.Describe(plan)); return; }
            if (MessageBox.Show(this, "Import these settings?\r\n\r\n" + SettingsTransfer.Describe(plan), "Import settings", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            SettingsTransfer.Apply(plan, store);
            Changed(SettingsTransfer.Touched(plan), delegate { ShowPage(SettingsCatalog.Data, "settingsexport"); });
        }

        // ---------- helpers ----------

        static string HistoryText(string lead)
        {
            if (Governance.HistoryOff) return "Turned off by your organization (DisableHistory).";
            int n = History.Default().List().Count;
            return lead + n + (n == 1 ? " read" : " reads") + " saved in " + History.Default().Folder + ". 30 days, at most 200.";
        }
    }
}
