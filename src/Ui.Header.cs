namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    public sealed partial class MainForm
    {
        FlatButton bMore;
        FlatButton[] headerButtons;
        // The buttons that fold into More, the first to go first. Refresh, Settings and Help stay.
        FlatButton[] foldOrder;
        bool fitting;
        // The account button: hidden until SetAccountButton gives it a text.
        FlatButton bAccount;

        // The buttons that do not fit in the header go into a More menu, so the title is never covered.
        void BuildHeaderFold()
        {
            bMore = Button("More", null, delegate { MoreMenu().Show(bMore, new Point(bMore.Width, bMore.Height), ToolStripDropDownDirection.BelowLeft); });
            bMore.Visible = false;
            bMore.Margin = new Padding(Dpi.S(2), 0, 0, 0);
            Tip(bMore, "More: the buttons that do not fit in the window");
            toolbar.Controls.Add(bMore);
            toolbar.Controls.SetChildIndex(bMore, toolbar.Controls.GetChildIndex(bSettings));
            headerButtons = new FlatButton[] { bRefresh, bSync, bSnapshot, bCompare, bWatch, bConnect, bExport, bLogVice, bTheme, bMore, bSettings, bHelp };
            foldOrder = new FlatButton[] { bLogVice, bTheme, bExport, bConnect, bCompare, bSnapshot, bWatch, bSync };
            header.Layout += delegate { FitHeader(); };
            foreach (FlatButton b in headerButtons) b.SizeChanged += delegate { FitHeader(); };
            Shown += delegate { FitHeader(); };
            BuildAccountButton();
            toolbar.SizeChanged += delegate { PlaceToolbar(); };
            header.Resize += delegate { PlaceToolbar(); LayoutRow2(); };
            FitHeader();
        }

        // The place for the sign-in: the right end of the header. Nothing shows until SetAccountButton is called.
        void BuildAccountButton()
        {
            bAccount = Button("Sign in", Glyphs3.Contact, delegate { if (accountClick != null) accountClick(this, EventArgs.Empty); });
            bAccount.Visible = false;
            bAccount.Margin = new Padding(Dpi.S(8), 0, 0, 0);
            toolbar.Controls.Add(bAccount);
        }

        EventHandler accountClick;

        // Shows the account button with this text, such as "Sign in" or the name of the account. A null text hides it. The button
        // stays hidden when the policy value DisableSignIn is set.
        void SetAccountButton(string text, EventHandler click)
        {
            accountClick = click;
            bool on = text != null && !Governance.SignInOff;
            if (on)
            {
                bAccount.Text = text;
                bAccount.AutoWidth();
            }
            bAccount.Visible = on;
            FitHeader();
        }

        static int Taken(FlatButton b)
        {
            return b.Width + b.Margin.Horizontal;
        }

        void FitHeader()
        {
            Control host = newLayout ? (Control)pageHead : header;
            if (fitting || bMore == null || host.ClientSize.Width <= 0) return;
            fitting = true;
            try
            {
                int room;
                if (newLayout) room = pageHead.ClientSize.Width - pageHead.TitleEdge - Dpi.S(16) - toolbar.Padding.Horizontal;
                else
                {
                    int titleW = TextRenderer.MeasureText(title.Text, title.Font).Width;
                    room = header.ClientSize.Width - title.Left - titleW - Dpi.S(28) - toolbar.Padding.Horizontal;
                }
                if (bAccount != null && bAccount.Visible) room -= Taken(bAccount);
                // The new layout has Settings and Help in the sidebar and LogVice under Vice tools, so those buttons are not in the page head.
                foreach (FlatButton b in SidebarButtons) b.Visible = !newLayout;
                List<FlatButton> shown = new List<FlatButton>();
                foreach (FlatButton b in headerButtons) if (b != bMore && !(newLayout && Array.IndexOf(SidebarButtons, b) >= 0)) shown.Add(b);
                int[] widths = new int[shown.Count];
                for (int i = 0; i < widths.Length; i++) widths[i] = Taken(shown[i]);
                List<int> orderList = new List<int>();
                foreach (FlatButton f in foldOrder) { int at = shown.IndexOf(f); if (at >= 0) orderList.Add(at); }
                int[] order = orderList.ToArray();
                bool[] hidden = NarrowFit.Hidden(widths, order, Taken(bMore), room);
                bool any = false;
                foreach (bool h in hidden) any |= h;
                toolbar.SuspendLayout();
                bMore.Visible = any;
                for (int i = 0; i < shown.Count; i++) shown[i].Visible = !hidden[i];
                toolbar.ResumeLayout(true);
                // A folded button keeps the place of More, so the menu it opens drops from there.
                foreach (FlatButton b in shown) if (!b.Visible) b.Location = bMore.Location;
            }
            finally { fitting = false; }
            PlaceToolbar();
            LayoutRow2();
        }

        // The buttons stay at the right end of the first row whatever their number.
        void PlaceToolbar()
        {
            int w = toolbar.PreferredSize.Width;
            if (newLayout)
            {
                // The buttons are centred in the page head. The toolbar has some padding above them.
                toolbar.Location = new Point(Math.Max(0, pageHead.ClientSize.Width - w - Dpi.S(14)), Math.Max(0, (pageHead.Height - Dpi.S(32)) / 2 - toolbar.Padding.Top));
                pageHead.ButtonsLeft = toolbar.Left;
                return;
            }
            toolbar.Location = new Point(Math.Max(0, header.ClientSize.Width - w - Dpi.S(8)), Dpi.S(4));
        }

        // The buttons that the sidebar replaces in the new layout.
        FlatButton[] SidebarButtons { get { return new FlatButton[] { bSettings, bHelp, bLogVice }; } }

        // The second row: where you are, the facts of the device as chips, and the search field at the right end.
        void LayoutRow2()
        {
            int w = header.ClientSize.Width;
            if (w <= 0) return;
            int y = Dpi.S(54), left = Dpi.S(20), right = Dpi.S(16);
            int searchW = Math.Min(HeaderSearch.NaturalWidth, Math.Max(Dpi.S(34), w / 4));
            if (w < Dpi.S(620)) searchW = Dpi.S(34);
            hsearch.SetBounds(w - right - searchW, y - Dpi.S(2), searchW, Dpi.S(28));
            int room = hsearch.Left - Dpi.S(12) - left;
            int crumbW = Math.Min(crumb.PreferredWidth, Math.Max(Dpi.S(80), room * 2 / 5));
            crumb.SetBounds(left, y - Dpi.S(1), Math.Max(0, crumbW), Dpi.S(26));
            int fx = left + crumbW + Dpi.S(14);
            facts.SetBounds(fx, y, Math.Max(0, hsearch.Left - Dpi.S(12) - fx), Dpi.S(24));
        }

        // "2026-12-01 20:12:34" as "20:12" for today and "2026-11-30 20:12" for another day.
        static string ShortStamp(string stamp)
        {
            DateTime t;
            if (!DateTime.TryParse(stamp, Inv, System.Globalization.DateTimeStyles.None, out t)) return stamp;
            return t.Date == DateTime.Now.Date ? t.ToString("HH:mm", Inv) : t.ToString("yyyy-MM-dd HH:mm", Inv);
        }

        // The crumb: the tab, and the setting, app or event that is selected on it.
        void UpdateCrumb()
        {
            if (tabs == null || tabIds.Count == 0) return;
            string root = reportsShown ? "Reports" : tabTitles[Math.Max(0, Math.Min(tabTitles.Count - 1, tabs.Selected))];
            string item = null;
            switch (CurrentTab)
            {
                case IdSettings: item = settings.Current == null ? null : settings.Current.DisplayName; break;
                case IdIntune: item = ime.Current == null ? null : ImeName(ime.Current); break;
                case IdEvents: item = events.Current == null ? null : events.Current.Setting; break;
                case IdChanges: item = changes.Current == null ? null : changes.Current.Setting; break;
                case IdProfiles: item = profiles.Current == null ? null : profiles.Current.Name; break;
                case IdDevices: item = devices.Current == null ? null : devices.Current.DeviceName; break;
            }
            crumbItem = string.IsNullOrEmpty(item) || reportsShown ? null : item;
            if (crumbItem == null) crumb.ShowPage(root);
            else crumb.ShowTrail(root, item);
            LayoutRow2();
            SyncShell();
        }

        // The facts of the device as chips: name, join type, tenant, account, last sync and Windows.
        void UpdateFacts()
        {
            List<string> f = new List<string>();
            if (snap != null)
            {
                if (snapFile != null) f.Add("Snapshot");
                else if (demo) f.Add("Demo data");
                // Where it was read: "This PC", or "CONTOSO-PC042 over the network", which names the PC.
                string source = SnapshotSources.Describe(snap);
                if (snap.SourceKind == SnapshotSources.KindNetwork && !string.IsNullOrEmpty(source)) f.Add(source);
                else
                {
                    f.Add(snap.Computer);
                    if (!string.IsNullOrEmpty(source)) f.Add(source);
                }
                DeviceInfo d = snap.Device ?? new DeviceInfo();
                string join = d.Get("Join type");
                if (!string.IsNullOrEmpty(join)) f.Add(join);
                string tenant = d.Get("Tenant name");
                if (!string.IsNullOrEmpty(tenant)) f.Add(tenant);
                if (SignedIn) f.Add(AccountName());
                string sync = d.Get("Last successful sync");
                if (!string.IsNullOrEmpty(sync)) f.Add("Synced " + ShortStamp(sync));
                if (!string.IsNullOrEmpty(snap.OsVersion)) f.Add(snap.OsVersion);
            }
            facts.Items = f.ToArray();
        }

        ContextMenuStrip MoreMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            foreach (FlatButton b in foldOrder)
            {
                if (b.Visible) continue;
                if (newLayout && Array.IndexOf(SidebarButtons, b) >= 0) continue;
                FlatButton button = b;
                string text = string.IsNullOrEmpty(b.Text) ? tips.GetToolTip(b) : b.Text;
                if (button == bWatch) text = watcher != null ? "Stop watching" : "Watch";
                Menus.Add(m, text, delegate { button.PerformClick(); }).Checked = b.Checked;
            }
            return m;
        }
    }
}
