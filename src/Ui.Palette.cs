namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    // The groups of the palette, in the order they show when nothing is typed.
    public static class PaletteGroups
    {
        public const string Needs = "Needs attention", Device = "On this device", Actions = "Actions", Pages = "Pages", Settings = "Settings", Catalog = "Catalog";

        public static int Order(string group)
        {
            switch (group)
            {
                case Needs: return 0;
                case Device: return 1;
                case Actions: return 2;
                case Pages: return 3;
                case Settings: return 4;
                case Catalog: return 5;
                default: return 6;
            }
        }

        // How many of a group show before anything is typed.
        public static int EmptyLimit(string group)
        {
            switch (group)
            {
                case Needs: return 3;
                case Actions: return 6;
                case Pages: return 3;
                default: return 0;
            }
        }
    }

    // One line of the palette: a setting on the device, a profile, an app, an event, an action, a page or a Settings page.
    public sealed class PaletteEntry
    {
        public string Group = "", Title = "", Detail = "", Keywords = "", Hint = "", Glyph;
        public Action Run;
        public bool Enabled = true;
        // Entries a search of its own found (the catalog) are shown whatever the words match.
        public bool Found;
    }

    // Ranks the entries. For each word: the title starts with it, a word of the title starts with it, the title has it, the keywords
    // or the detail have it, and the first letters of the words of the title as the last resort. Every word has to match.
    public static class PaletteSearch
    {
        public const int MaxResults = 10;
        public const int Prefix = 100, WordStart = 70, Inside = 40, KeyWordStart = 25, KeyInside = 12, Initials = 8;

        public static string[] Words(string query)
        {
            return (query ?? "").Trim().ToLowerInvariant().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }

        // -1 when the entry does not have every word, else the higher the better.
        public static int Score(string query, PaletteEntry e)
        {
            string[] words = Words(query);
            if (words.Length == 0) return 0;
            string title = (e.Title ?? "").ToLowerInvariant();
            string keys = ((e.Keywords ?? "") + " " + (e.Detail ?? "")).ToLowerInvariant();
            int total = 0;
            foreach (string w in words)
            {
                int s = WordScore(w, title, keys);
                if (s < 0) return e.Found ? 1 : -1;
                total += s;
            }
            return total;
        }

        static int WordScore(string w, string title, string keys)
        {
            if (title.StartsWith(w, StringComparison.Ordinal)) return Prefix;
            if (title.IndexOf(" " + w, StringComparison.Ordinal) >= 0 || title.IndexOf("/" + w, StringComparison.Ordinal) >= 0) return WordStart;
            if (title.IndexOf(w, StringComparison.Ordinal) >= 0) return Inside;
            if (keys.StartsWith(w, StringComparison.Ordinal) || keys.IndexOf(" " + w, StringComparison.Ordinal) >= 0) return KeyWordStart;
            if (keys.IndexOf(w, StringComparison.Ordinal) >= 0) return KeyInside;
            if (w.Length >= 2 && Initials_(title).StartsWith(w, StringComparison.Ordinal)) return Initials;
            return -1;
        }

        static string Initials_(string title)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            foreach (string part in title.Split(new char[] { ' ', '-', '/', '_' }, StringSplitOptions.RemoveEmptyEntries)) b.Append(part[0]);
            return b.ToString();
        }

        // The entries to show for a query: best first, at most MaxResults, and no group takes more than 5 when others have matches.
        public static List<PaletteEntry> Rank(List<PaletteEntry> all, string query)
        {
            List<PaletteEntry> result = new List<PaletteEntry>();
            if (string.IsNullOrWhiteSpace(query))
            {
                List<string> groups = new List<string>();
                foreach (PaletteEntry e in all) if (!groups.Contains(e.Group)) groups.Add(e.Group);
                groups.Sort(delegate (string a, string b) { return PaletteGroups.Order(a).CompareTo(PaletteGroups.Order(b)); });
                foreach (string g in groups)
                {
                    int limit = PaletteGroups.EmptyLimit(g), n = 0;
                    foreach (PaletteEntry e in all)
                    {
                        if (e.Group != g || n >= limit) continue;
                        result.Add(e);
                        n++;
                    }
                }
                return result;
            }
            List<KeyValuePair<int, PaletteEntry>> scored = new List<KeyValuePair<int, PaletteEntry>>();
            foreach (PaletteEntry e in all)
            {
                int s = Score(query, e);
                if (s >= 0) scored.Add(new KeyValuePair<int, PaletteEntry>(s, e));
            }
            // A stable sort: the best score first, then the group order, then the order they were added in.
            List<KeyValuePair<int, PaletteEntry>> sorted = new List<KeyValuePair<int, PaletteEntry>>();
            foreach (KeyValuePair<int, PaletteEntry> kv in scored)
            {
                int at = sorted.Count;
                while (at > 0 && Before(kv, sorted[at - 1])) at--;
                sorted.Insert(at, kv);
            }
            Dictionary<string, int> perGroup = new Dictionary<string, int>();
            foreach (KeyValuePair<int, PaletteEntry> kv in sorted)
            {
                int n;
                perGroup.TryGetValue(kv.Value.Group, out n);
                if (n >= 5) continue;
                perGroup[kv.Value.Group] = n + 1;
                result.Add(kv.Value);
                if (result.Count >= MaxResults) break;
            }
            // Shown by group, the group with the best match first.
            List<string> order = new List<string>();
            foreach (PaletteEntry e in result) if (!order.Contains(e.Group)) order.Add(e.Group);
            List<PaletteEntry> grouped = new List<PaletteEntry>();
            foreach (string g in order) foreach (PaletteEntry e in result) if (e.Group == g) grouped.Add(e);
            return grouped;
        }

        static bool Before(KeyValuePair<int, PaletteEntry> a, KeyValuePair<int, PaletteEntry> b)
        {
            if (a.Key != b.Key) return a.Key > b.Key;
            return PaletteGroups.Order(a.Value.Group) < PaletteGroups.Order(b.Value.Group);
        }
    }

    // The list of the palette: group headings and rows, one selected.
    sealed class PaletteList : FlatControl
    {
        public readonly List<PaletteEntry> Rows = new List<PaletteEntry>();
        public int Selected = -1;
        public event EventHandler Activated;
        int top;

        public PaletteList()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        static int RowH { get { return Dpi.S(46); } }
        static int HeadH { get { return Dpi.S(26); } }

        // Rows with the heading above the first row of each group.
        List<int> Rows_(out int total)
        {
            List<int> ys = new List<int>();
            int y = Dpi.S(4);
            string last = null;
            for (int i = 0; i < Rows.Count; i++)
            {
                if (Rows[i].Group != last) { y += HeadH; last = Rows[i].Group; }
                ys.Add(y);
                y += RowH;
            }
            total = y + Dpi.S(4);
            return ys;
        }

        public int ContentHeight
        {
            get
            {
                int t;
                Rows_(out t);
                return t;
            }
        }

        public void Step(int by)
        {
            if (Rows.Count == 0) return;
            int n = Selected + by;
            // Skip entries that cannot run.
            if (n < 0) n = Rows.Count - 1;
            if (n >= Rows.Count) n = 0;
            Selected = n;
            EnsureVisible();
            Invalidate();
        }

        public void Reset()
        {
            Selected = Rows.Count > 0 ? 0 : -1;
            top = 0;
            Invalidate();
        }

        void EnsureVisible()
        {
            int total;
            List<int> ys = Rows_(out total);
            if (Selected < 0 || Selected >= ys.Count) return;
            int y = ys[Selected];
            bool first = Selected == 0 || Rows[Selected].Group != Rows[Selected - 1].Group;
            int from = first ? y - HeadH : y;
            if (from < top) top = from;
            if (y + RowH > top + Height) top = y + RowH - Height;
            if (top < 0) top = 0;
        }

        int IndexAt(Point p)
        {
            int total;
            List<int> ys = Rows_(out total);
            for (int i = 0; i < ys.Count; i++) if (p.Y + top >= ys[i] && p.Y + top < ys[i] + RowH) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i >= 0 && i != Selected) { Selected = i; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left) { Selected = i; if (Activated != null) Activated(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int total;
            Rows_(out total);
            top = Math.Max(0, Math.Min(Math.Max(0, total - Height), top - e.Delta / 120 * RowH));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Card);
            if (Rows.Count == 0)
            {
                Draw.Text(g, "Nothing found. Try a setting, an app, a page or an action.", Fonts.Ui, new Rectangle(Dpi.S(20), Dpi.S(20), Width - Dpi.S(40), Dpi.S(40)), T.Text3, Draw.Wrap);
                return;
            }
            int total;
            List<int> ys = Rows_(out total);
            string last = null;
            for (int i = 0; i < Rows.Count; i++)
            {
                PaletteEntry r = Rows[i];
                int y = ys[i] - top;
                if (r.Group != last)
                {
                    last = r.Group;
                    Draw.Text(g, r.Group, Fonts.SmallSemibold, new Rectangle(Dpi.S(20), y - HeadH + Dpi.S(6), Width - Dpi.S(40), Fonts.Small.Height + 2), T.Text3, Draw.Line);
                }
                if (y + RowH < 0 || y > Height) continue;
                Rectangle row = new Rectangle(Dpi.S(8), y, Width - Dpi.S(16), RowH - Dpi.S(2));
                bool sel = i == Selected;
                if (sel) Shapes.Fill(g, new RectangleF(row.X, row.Y, row.Width, row.Height), Dpi.S(8), T.AccentSoft);
                Color fg = r.Enabled ? T.Text : T.Text3;
                Rectangle tile = new Rectangle(row.X + Dpi.S(8), row.Y + (row.Height - Dpi.S(30)) / 2, Dpi.S(30), Dpi.S(30));
                Shapes.Fill(g, tile, Dpi.S(8), sel ? T.Card : T.CardAlt);
                Draw.Glyph(g, r.Glyph, tile, sel ? T.Accent : T.Text2);
                int hintW = string.IsNullOrEmpty(r.Hint) ? 0 : Math.Min(Dpi.S(170), Draw.Measure(r.Hint, Fonts.Small).Width + Dpi.S(18));
                int tx = tile.Right + Dpi.S(12);
                int tw = Math.Max(Dpi.S(40), row.Right - Dpi.S(10) - hintW - tx);
                bool detail = !string.IsNullOrEmpty(r.Detail);
                int th = Fonts.Ui.Height;
                int block = th + (detail ? Fonts.Small.Height + 1 : 0);
                int ty = row.Y + (row.Height - block) / 2;
                Draw.Text(g, r.Title, Fonts.Ui, new Rectangle(tx, ty, tw, th), fg, Draw.Line);
                if (detail) Draw.Text(g, r.Detail, Fonts.Small, new Rectangle(tx, ty + th + 1, tw, Fonts.Small.Height + 2), T.Text3, Draw.Line);
                if (hintW > 0)
                {
                    Rectangle hr = new Rectangle(row.Right - Dpi.S(10) - hintW, row.Y + (row.Height - Dpi.S(22)) / 2, hintW, Dpi.S(22));
                    Shapes.Stroke(g, new RectangleF(hr.X + 0.5f, hr.Y + 0.5f, hr.Width - 1f, hr.Height - 1f), Dpi.S(6), T.Divider, 1f);
                    Draw.Text(g, r.Hint, Fonts.Small, hr, T.Text3, Draw.Line | TextFormatFlags.HorizontalCenter);
                }
            }
        }
    }

    // Search, jump or act (Ctrl+K): one box for what is on the device, the pages, the Settings pages and the actions.
    public sealed class PaletteForm : Form
    {
        readonly Theme theme;
        readonly List<PaletteEntry> all;
        readonly Func<string, List<PaletteEntry>> extra;
        readonly TextBox box = new TextBox();
        readonly PaletteList list = new PaletteList();
        readonly Label hint = new Label();
        readonly Panel head = new Panel();
        PaletteEntry chosen;

        public PaletteForm(Theme t, List<PaletteEntry> entries, Func<string, List<PaletteEntry>> more, string query)
        {
            theme = t;
            all = entries;
            extra = more;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            Font = Fonts.Ui;
            BackColor = t.Divider;
            Padding = new Padding(1);
            head.Dock = DockStyle.Top;
            head.Height = Dpi.S(54);
            head.BackColor = t.Card;
            head.Paint += delegate (object s, PaintEventArgs e)
            {
                e.Graphics.Clear(theme.Card);
                HeaderSearch.Magnifier(e.Graphics, new PointF(Dpi.S(26), head.Height / 2f - Dpi.S(1)), Dpi.S(7), theme.Text3);
                string k = "Esc";
                int kw = Draw.Measure(k, Fonts.Small).Width + Dpi.S(14);
                Rectangle kr = new Rectangle(head.Width - kw - Dpi.S(16), (head.Height - Dpi.S(22)) / 2, kw, Dpi.S(22));
                Shapes.Stroke(e.Graphics, new RectangleF(kr.X + 0.5f, kr.Y + 0.5f, kr.Width - 1f, kr.Height - 1f), Dpi.S(6), theme.Divider, 1f);
                Draw.Text(e.Graphics, k, Fonts.Small, kr, theme.Text3, Draw.Line | TextFormatFlags.HorizontalCenter);
                using (Pen p = new Pen(theme.Divider)) e.Graphics.DrawLine(p, 0, head.Height - 1, head.Width, head.Height - 1);
            };
            box.BorderStyle = BorderStyle.None;
            box.Font = new Font(Fonts.Ui.FontFamily, 12f);
            box.BackColor = t.Card;
            box.ForeColor = t.Text;
            box.SetBounds(Dpi.S(48), Dpi.S(15), 100, 28);
            head.Controls.Add(box);
            hint.Dock = DockStyle.Bottom;
            hint.Height = Dpi.S(30);
            hint.TextAlign = ContentAlignment.MiddleLeft;
            hint.Padding = new Padding(Dpi.S(20), 0, 0, 0);
            hint.Font = Fonts.Small;
            hint.BackColor = t.Card;
            hint.ForeColor = t.Text3;
            hint.Text = "Up and Down to move, Enter to open, Esc to close";
            list.Dock = DockStyle.Fill;
            list.ApplyTheme(t);
            list.Activated += delegate { Choose(); };
            Controls.Add(list);
            Controls.Add(hint);
            Controls.Add(head);
            head.Resize += delegate { box.Width = Math.Max(60, head.Width - Dpi.S(48) - Dpi.S(80)); };
            box.TextChanged += delegate { Refill(); };
            box.KeyDown += delegate (object s, KeyEventArgs e)
            {
                switch (e.KeyCode)
                {
                    case Keys.Down: list.Step(1); e.Handled = true; e.SuppressKeyPress = true; break;
                    case Keys.Up: list.Step(-1); e.Handled = true; e.SuppressKeyPress = true; break;
                    case Keys.PageDown: list.Step(5); e.Handled = true; e.SuppressKeyPress = true; break;
                    case Keys.PageUp: list.Step(-5); e.Handled = true; e.SuppressKeyPress = true; break;
                    case Keys.Enter: Choose(); e.Handled = true; e.SuppressKeyPress = true; break;
                    case Keys.Escape: Close(); e.Handled = true; e.SuppressKeyPress = true; break;
                }
            };
            Deactivate += delegate { if (!closing && Program.Start.Shot == null) Close(); };
            Shown += delegate { box.Focus(); box.SelectionStart = box.TextLength; box.SelectionLength = 0; };
            if (!string.IsNullOrEmpty(query)) { box.Text = query; box.SelectionStart = query.Length; box.SelectionLength = 0; }
            else Refill();
        }

        bool closing;

        // The entry chosen with Enter or a click. The caller runs it after the palette has closed.
        public PaletteEntry Chosen
        {
            get { return chosen; }
        }

        void Choose()
        {
            if (list.Selected < 0 || list.Selected >= list.Rows.Count) return;
            PaletteEntry e = list.Rows[list.Selected];
            if (!e.Enabled) return;
            chosen = e;
            closing = true;
            Close();
        }

        void Refill()
        {
            string q = box.Text;
            List<PaletteEntry> pool = all;
            if (extra != null && q.Trim().Length >= 3)
            {
                pool = new List<PaletteEntry>(all);
                try { pool.AddRange(extra(q)); } catch (Exception) { }
            }
            list.Rows.Clear();
            list.Rows.AddRange(PaletteSearch.Rank(pool, q));
            list.Reset();
            Fit();
        }

        // Tall enough for the rows, at most what the owner has room for.
        void Fit()
        {
            int want = head.Height + hint.Height + Math.Max(Dpi.S(90), list.ContentHeight) + 2;
            int room = Owner != null ? Owner.Height - Dpi.S(120) : Dpi.S(600);
            Height = Math.Max(Dpi.S(200), Math.Min(want, room));
        }

        // Centred in the window, a little below its top.
        public void PlaceIn(Form owner)
        {
            Width = Math.Min(Dpi.S(680), Math.Max(Dpi.S(360), owner.Width - Dpi.S(40)));
            Fit();
            Location = new Point(owner.Left + (owner.Width - Width) / 2, owner.Top + Math.Min(Dpi.S(96), Math.Max(Dpi.S(20), (owner.Height - Height) / 3)));
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // A short fade in, off when Windows animations are off or over Remote Desktop.
            if (Fx.On)
            {
                Opacity = 0;
                Tween fade = null;
                fade = new Tween(delegate
                {
                    try { Opacity = Math.Max(0.01, fade.Value); } catch (Exception) { }
                }, 120);
                fade.To(1f);
                FormClosed += delegate { fade.Dispose(); };
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // A drop shadow, as the menus have.
                cp.ClassStyle |= 0x20000;
                return cp;
            }
        }
    }

    // The palette of the main window: the entries it offers and what they do.
    public sealed partial class MainForm
    {
        PaletteForm openPalette;

        void OpenPalette()
        {
            OpenPalette(null);
        }

        void OpenPalette(string query)
        {
            if (openPalette != null) { openPalette.Activate(); return; }
            Usage.Count("palette_open");
            PaletteForm p = new PaletteForm(theme, PaletteEntries(), CatalogEntries, query);
            openPalette = p;
            p.PlaceIn(this);
            p.FormClosed += delegate
            {
                openPalette = null;
                PaletteEntry c = p.Chosen;
                if (c == null || c.Run == null) return;
                Usage.Count("palette_run");
                // After the palette is gone, so the focus lands in the window and not in a closing form.
                try { BeginInvoke((MethodInvoker)delegate { Safe.Run(c.Run); }); }
                catch (Exception) { }
            };
            if (Program.Start.Shot != null) p.Show(this);
            else p.Show(this);
        }

        static PaletteEntry Entry(string group, string title, string detail, string hint, string glyph, string keywords, Action run)
        {
            PaletteEntry e = new PaletteEntry();
            e.Group = group;
            e.Title = title;
            e.Detail = detail ?? "";
            e.Hint = hint ?? "";
            e.Glyph = glyph;
            e.Keywords = keywords ?? "";
            e.Run = run;
            return e;
        }

        // The catalog of settings that Windows knows, for a query of three letters or more.
        List<PaletteEntry> CatalogEntries(string q)
        {
            List<PaletteEntry> l = new List<PaletteEntry>();
            CspCatalog catalog = CspCatalog.Embedded();
            foreach (CspEntry c in catalog.Search(q.Trim(), 4))
            {
                CspEntry entry = c;
                PaletteEntry e = Entry(PaletteGroups.Catalog, string.IsNullOrEmpty(c.FriendlyName) ? c.Name : c.FriendlyName, c.Area + "/" + c.Name, "Look up", Glyphs.Search, null, delegate { OpenLookup(entry.Area + "/" + entry.Name); });
                e.Found = true;
                l.Add(e);
            }
            return l;
        }

        List<PaletteEntry> PaletteEntries()
        {
            List<PaletteEntry> l = new List<PaletteEntry>();
            bool live = snap != null && snapFile == null && remote == null;
            // What needs a look: the first failing items, so the empty palette points at something.
            if (snap != null)
            {
                int n = 0;
                foreach (PolicySetting p in snap.Settings)
                {
                    if (n >= 3) break;
                    if (!p.Has(FindingKinds.Error) && !p.Has(FindingKinds.Conflict)) continue;
                    PolicySetting ps = p;
                    l.Add(Entry(PaletteGroups.Needs, p.DisplayName, p.Findings.Count > 0 ? p.Findings[0].Kind + " · " + p.AreaName : p.AreaName, "Setting", Glyphs3.Warning, null, delegate { OpenLink(new OverviewLink("setting", ps.Key, "")); }));
                    n++;
                }
                foreach (ImeItem i in snap.Intune)
                {
                    if (n >= 3) break;
                    if (!i.Failed) continue;
                    ImeItem it = i;
                    l.Add(Entry(PaletteGroups.Needs, i.DisplayName, (i.Kind ?? "") + " · " + (i.Status ?? ""), "App or script", Glyphs3.Warning, null, delegate { OpenLink(new OverviewLink("ime", it.Id, "")); }));
                    n++;
                }
            }
            // On the device: settings, Intune profiles, apps and scripts, MDM events.
            if (snap != null)
            {
                foreach (PolicySetting p in snap.Settings)
                {
                    PolicySetting ps = p;
                    PaletteEntry e = Entry(PaletteGroups.Device, p.DisplayName, Join(p.AreaName, p.Source, p.Value == null ? null : Txt.Short(p.DisplayValue, 40)), "Setting", Glyphs2.Settings,
                        p.Name + " " + p.Area + " " + p.GroupPolicyName + " " + p.SourceDetail, delegate { OpenLink(new OverviewLink("setting", ps.Key, "")); });
                    l.Add(e);
                }
                foreach (IntuneProfile p in snap.IntuneProfiles)
                {
                    IntuneProfile pr = p;
                    l.Add(Entry(PaletteGroups.Device, p.Name ?? "", Join("Intune profile", p.Kind, p.StateText), "Profile", Glyphs3.Network, p.Id, delegate { ShowProfileById(pr.Id); }));
                }
                foreach (ImeItem i in snap.Intune)
                {
                    ImeItem it = i;
                    l.Add(Entry(PaletteGroups.Device, i.DisplayName ?? "", Join(i.Kind, i.Status), "App or script", Glyphs2.Apps, i.Id + " " + i.ErrorCode, delegate { OpenLink(new OverviewLink("ime", it.Id, "")); }));
                }
                int events = 0;
                foreach (MdmError ev in snap.Errors)
                {
                    if (events++ >= 300) break;
                    MdmError er = ev;
                    l.Add(Entry(PaletteGroups.Device, string.IsNullOrEmpty(ev.Setting) ? "Event " + ev.EventId : ev.Setting, Join("Event " + ev.EventId, ev.Level, ev.Time.ToString("yyyy-MM-dd HH:mm", Inv)), "Event", Glyphs3.History, ev.Result + " " + ev.CspUri,
                        delegate { OpenLink(new OverviewLink("event", er.Time.Ticks + "|" + er.EventId, "")); }));
                }
            }
            // Actions.
            l.Add(Entry(PaletteGroups.Actions, "Read this device again", "Refresh", "F5", Glyphs.Refresh, "refresh reload read", delegate { Reload(false); }));
            if (remote != null)
                l.Add(Entry(PaletteGroups.Actions, "Back to this PC", "Disconnect from " + remote.Computer, null, Glyphs2.Back, "disconnect remote network local", delegate { BackToThisPc(); }));
            l.Add(Entry(PaletteGroups.Actions, "Collect diagnostics", "Zip the MDM and Intune evidence of this PC", null, Glyphs.Export, "collect diagnostics zip logs evidence support dsregcmd mdmdiagnostics", delegate { RunCollectDiagnostics(); }));
            l.Add(Entry(PaletteGroups.Actions, "Open TrackVice", "Vice tools", null, Glyphs3.Network, "trackvice vice tools", delegate { OpenViceTool("TrackVice"); }));
            l.Add(Entry(PaletteGroups.Actions, "Connect to a PC\u2026", "Read another Windows PC over the network, read-only", null, Glyphs3.Network, "remote network computer wmi admin over the network", delegate { OpenConnect(null, false); }));
            PaletteEntry sync = Entry(PaletteGroups.Actions, "Sync with Intune", remote != null ? RemoteView.ReasonSync(remote.Computer) : "Start an MDM sync", null, Glyphs2.Sync, "mdm", delegate { Sync(); });
            sync.Enabled = live;
            l.Add(sync);
            if (!Governance.SignInOff)
            {
                if (SignedIn)
                {
                    l.Add(Entry(PaletteGroups.Actions, "Get names and profiles from Intune now", "Read again", null, Glyphs3.Network, "names profiles intune sign in read", delegate { GetNames(); }));
                    l.Add(Entry(PaletteGroups.Actions, "Sign out of Intune", AccountName(), null, Glyphs3.Contact, "sign out account", delegate { SignOut(); }));
                }
                else l.Add(Entry(PaletteGroups.Actions, "Sign in to Intune", "Read-only. Shows names, profiles and the device in Intune", null, Glyphs3.Contact, "entra account names profiles", delegate { SignIn(); }));
            }
            l.Add(Entry(PaletteGroups.Actions, "Copy for ticket", "A short text about this device", null, Glyphs.Copy, "ticket mail support", delegate { CopyTicketForDevice(); }));
            l.Add(Entry(PaletteGroups.Actions, "Export the device report", "One page, HTML and PDF", "Ctrl+E", Glyphs.Export, "report pdf html print customer", delegate { ExportDeviceReport(); }));
            l.Add(Entry(PaletteGroups.Actions, "Export an HTML report of all settings", null, null, Glyphs.Export, "report html", delegate { ExportHtml(); }));
            l.Add(Entry(PaletteGroups.Actions, "Save a snapshot", null, "Ctrl+S", Glyphs.Save, "snapshot save json", delegate { SaveSnapshot(); }));
            PaletteEntry watch = Entry(PaletteGroups.Actions, watcher != null ? "Stop watching" : "Watch for policy changes", remote != null ? RemoteView.ReasonWatch(remote.Computer) : "Record every change to the policy keys", null, Glyphs.Watch, "watch changes", delegate { ToggleWatch(); });
            watch.Enabled = live;
            l.Add(watch);
            l.Add(Entry(PaletteGroups.Actions, "Open MDM events in LogVice", null, null, Glyphs.Log, "logvice events admin", delegate { OpenInLogVice(LogViceLink.MdmAdmin); }));
            l.Add(Entry(PaletteGroups.Actions, "Open Intune Management Extension logs in LogVice", null, null, Glyphs.Log, "logvice ime intune log", delegate { OpenInLogVice(LogViceLink.ImeLogs()); }));
            l.Add(Entry(PaletteGroups.Actions, "Change the theme", "Next of the seven themes", null, Glyphs.Theme, "colours colors dark light vice terminal amber synthwave", delegate { CycleTheme(); }));
            l.Add(Entry(PaletteGroups.Actions, "Look up a setting in the catalog", "What a setting is and whether this device has it", null, Glyphs.Search, "csp catalog policy", delegate { OpenLookup(null); }));
            l.Add(Entry(PaletteGroups.Actions, "Check for updates", "Ask GitHub for the newest version", null, Glyphs3.Network, "update version new release", delegate { OpenSettingsAt(SettingsCatalog.Updates, null); }));
            l.Add(Entry(PaletteGroups.Actions, "Report a problem", null, null, Glyphs2.Help, "bug feedback", delegate { OpenProblem(); }));
            l.Add(Entry(PaletteGroups.Actions, "Suggest a feature", null, null, Glyphs2.Help, "idea feedback", delegate { using (FeatureDialog d = new FeatureDialog(theme)) d.ShowDialog(this); }));
            l.Add(Entry(PaletteGroups.Actions, "About PolicyVice", "And the command line", "F1", Glyphs.Info, "help version", delegate { About(); }));
            // The layout switch.
            if (CanSwitchLayout)
                l.Add(Entry(PaletteGroups.Actions, LayoutSwitchText, newLayout ? "Back to the tabs and the header" : "A sidebar with pages, a top bar and a time range", null, Glyphs2.Palette, "layout new classic sidebar ui interface try", delegate { SetLayout(!newLayout, true); }));
            // Pages. The new layout goes to the pages of the sidebar first, then to every tab.
            if (newLayout)
                for (int i = 0; i < ShellPlaces.All.Length; i++)
                {
                    string place = ShellPlaces.All[i];
                    l.Add(Entry(PaletteGroups.Pages, "Go to " + ShellPlaces.Label(place), ShellPlaces.Sub(place, snap == null ? null : snap.Computer), "Ctrl+" + (i + 1), Glyphs2.Folder, place, delegate { ShowPlace(place); }));
                }
            for (int i = 0; i < tabIds.Count; i++)
            {
                string id = tabIds[i];
                string name = tabTitles[i];
                if (newLayout && ShellPlaces.TabsOf(ShellPlaces.PlaceOfTab(id)).Length == 1) continue;
                l.Add(Entry(PaletteGroups.Pages, "Go to " + name, null, !newLayout && i < 10 ? "Ctrl+" + ((i + 1) % 10) : null, Glyphs2.Folder, name, delegate { SelectTab(id); }));
            }
            // The pages of Settings and every setting on them.
            foreach (SettingPage sp in SettingsCatalog.Pages)
            {
                SettingPage page = sp;
                l.Add(Entry(PaletteGroups.Settings, "Settings: " + sp.Title, sp.Summary, "Settings", Glyphs2.Settings, sp.Id, delegate { OpenSettingsAt(page.Id, null); }));
            }
            foreach (SettingDef d in SettingsCatalog.All)
            {
                SettingDef def = d;
                SettingPage pg = SettingsCatalog.Page(d.Page);
                l.Add(Entry(PaletteGroups.Settings, d.Title, pg == null ? d.Summary : pg.Title + " · " + d.Summary, "Settings", Glyphs2.Settings, d.Keywords, delegate { OpenSettingsAt(def.Page, def.Id); }));
            }
            return l;
        }

        // Settings, opened on a page and a setting.
        void OpenSettingsAt(string page, string setting)
        {
            Usage.Count("settings");
            if (newLayout) { ShowSettingsPage(SettingsPageState.Make(page, setting)); return; }
            string layoutBefore = Prefs.Get(LayoutChoice.PrefKey, null);
            using (SettingsDialog d = new SettingsDialog(theme, snap != null && !demo ? snap.Device.Get("Tenant ID") : null, page))
            {
                d.ThemeChanged += delegate
                {
                    theme = Theme.Named(Theme.SavedName());
                    ApplyTheme();
                };
                if (page != null && setting != null) d.ShowPage(page, setting);
                d.ShowDialog(this);
                if (d.RestartRequested) { RestartElevated(); return; }
                if (d.SignedOut) SignOut();
                if (d.Forgot) ClearDeviceList();
                if (d.DaysChanged && snapFile == null) Reload(false);
                bNames.Visible = !Governance.SignInOff;
                UpdateAccountButton();
            }
            FollowSavedLayout(layoutBefore);
        }
    }
}
