namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Globalization;
    using System.Windows.Forms;

    // Glyphs of the new layout that the classic window does not use, by code point in Segoe Fluent Icons and Segoe MDL2 Assets.
    public static class ShellGlyphs
    {
        public const string Forward = "", Home = "", Tools = "";
    }

    // The sidebar of the new layout: the pages, then Vice tools, and at the bottom Settings, Help and Fold.
    public sealed class ShellSidebar : FlatControl
    {
        sealed class Item
        {
            public string Id, Label, Glyph, Key;
            public bool Bottom;
        }

        static Item I(string id, string label, string glyph, bool bottom, string key)
        {
            Item i = new Item();
            i.Id = id;
            i.Label = label;
            i.Glyph = glyph;
            i.Bottom = bottom;
            i.Key = key;
            return i;
        }

        static readonly Item[] items =
        {
            I(ShellPlaces.Home, "Home", Glyphs2.Apps, false, "Ctrl+1"),
            I(ShellPlaces.Policies, "Policies", Glyphs.Shield, false, "Ctrl+2"),
            I(ShellPlaces.Intune, "Intune", Glyphs3.Network, false, "Ctrl+3"),
            I(ShellPlaces.Events, "Events", Glyphs3.History, false, "Ctrl+4"),
            I(ShellPlaces.ThisPc, "This PC", Glyphs2.Device, false, "Ctrl+5"),
            I(ShellPlaces.Devices, "Devices", Glyphs3.Server, false, "Ctrl+6"),
            I(ShellPlaces.Reports, "Reports", Glyphs.Export, false, "Ctrl+7"),
            I(ShellTools.Vice, "Vice tools", ShellGlyphs.Tools, false, null),
            I(ShellTools.Settings, "Settings", Glyphs2.Settings, true, "Ctrl+,"),
            I(ShellTools.Help, "Help", Glyphs2.Help, true, "F1"),
            I(ShellTools.Fold, "Fold to icons", Glyphs2.Back, true, "Ctrl+B")
        };

        public static int OpenWidth { get { return Dpi.S(208); } }
        public static int FoldedWidth { get { return Dpi.S(56); } }

        readonly ToolTip tip = new ToolTip();
        readonly BrandMark brand = new BrandMark();
        string selected = ShellPlaces.Home, thisPcLabel = "";
        // How many things need a look on a page, for the small count at the right of the row.
        readonly Dictionary<string, int> badges = new Dictionary<string, int>();
        int hot = -1, cursor, rowH;
        bool folded;
        public event Action<string> Picked;

        public ShellSidebar()
        {
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleName = "Main";
            AccessibleRole = AccessibleRole.List;
            Dock = DockStyle.Left;
            Width = OpenWidth;
            rowH = Dpi.S(44);
            Controls.Add(brand);
            brand.Cursor = Cursors.Default;
            LayoutBrand();
        }

        public bool Folded
        {
            get { return folded; }
            set
            {
                if (folded == value && Width == (value ? FoldedWidth : OpenWidth)) return;
                folded = value;
                Width = folded ? FoldedWidth : OpenWidth;
                LayoutBrand();
                Invalidate();
            }
        }

        public string Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; Invalidate(); }
        }

        // The name of the PC open over the network, or empty: it replaces "This PC".
        public string ThisPcLabel
        {
            get { return thisPcLabel; }
            set { value = value ?? ""; if (thisPcLabel == value) return; thisPcLabel = value; Invalidate(); }
        }

        public int RowHeight { get { return rowH; } }

        public void SetBadge(string place, int count)
        {
            int old;
            badges.TryGetValue(place, out old);
            if (old == count) return;
            badges[place] = count;
            Invalidate();
        }

        void LayoutBrand()
        {
            brand.Location = new Point(folded ? (FoldedWidth - brand.Width) / 2 : Dpi.S(20), Dpi.S(14));
        }

        public void FitHeight()
        {
            int h = SidebarFit.RowHeight(Height, Dpi.Scale);
            if (h == rowH) return;
            rowH = h;
            Invalidate();
        }

        int FirstTop { get { return Dpi.S(14) + brand.Height + Dpi.S(18); } }

        Rectangle RowRect(int i)
        {
            int top, n = 0;
            for (int k = 0; k < items.Length; k++) if (items[k].Bottom) n++;
            if (!items[i].Bottom) top = FirstTop + i * rowH;
            else
            {
                int j = i - (items.Length - n);
                top = Height - Dpi.S(10) - (n - j) * rowH;
            }
            return new Rectangle(Dpi.S(8), top, Math.Max(0, Width - Dpi.S(16)), rowH - Dpi.S(4));
        }

        public Rectangle BoundsOf(string id)
        {
            for (int i = 0; i < items.Length; i++) if (items[i].Id == id) return RowRect(i);
            return Rectangle.Empty;
        }

        int IndexAt(Point p)
        {
            for (int i = 0; i < items.Length; i++) if (RowRect(i).Contains(p)) return i;
            return -1;
        }

        int SelectedIndex
        {
            get
            {
                for (int i = 0; i < items.Length; i++) if (items[i].Id == selected) return i;
                return -1;
            }
        }

        string LabelOf(int i)
        {
            Item it = items[i];
            if (it.Id == ShellTools.Fold && folded) return "Unfold";
            if (it.Id == ShellPlaces.ThisPc && thisPcLabel.Length > 0) return thisPcLabel;
            return it.Label;
        }

        string TipOf(int i)
        {
            string t = LabelOf(i);
            int n;
            if (badges.TryGetValue(items[i].Id, out n) && n > 0) t += ": " + n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " needs a look" : " need a look");
            return items[i].Key != null ? t + " (" + items[i].Key + ")" : t;
        }

        void Pick(int i)
        {
            if (i < 0 || i >= items.Length) return;
            cursor = i;
            if (Picked != null) Picked(items[i].Id);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitHeight();
            Invalidate();
        }

        static string Count(int n)
        {
            return n > 99 ? "99+" : n.ToString(CultureInfo.InvariantCulture);
        }

        // A small pill with a count at the right of a row. Gives its width.
        int Pill(Graphics g, Rectangle r, string text, Color fill, Color fg)
        {
            int tw = Draw.Measure(text, Fonts.SmallSemibold).Width;
            int w = Math.Max(Dpi.S(22), tw + Dpi.S(12)), h = Dpi.S(18);
            Rectangle pr = new Rectangle(r.Right - Dpi.S(10) - w, r.Y + (r.Height - h) / 2, w, h);
            Shapes.Fill(g, pr, h / 2f, fill);
            Draw.Text(g, text, Fonts.SmallSemibold, pr, fg, Draw.Line | TextFormatFlags.HorizontalCenter);
            return w + Dpi.S(14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            bool icons = Fonts.Icons != null;
            if (!folded) Draw.Text(g, "PolicyVice", Fonts.Title, new Rectangle(brand.Right + Dpi.S(10), brand.Top, Width - brand.Right - Dpi.S(16), brand.Height), T.Text, Draw.Line);
            for (int i = 0; i < items.Length; i++)
            {
                Item it = items[i];
                Rectangle r = RowRect(i);
                bool sel = it.Id == selected;
                if (sel)
                {
                    Shapes.Fill(g, r, Dpi.S(8), Theme.Mix(T.Bg, T.Accent, T.IsDark ? 0.22f : 0.13f));
                    Shapes.Fill(g, new RectangleF(r.X, r.Y + Dpi.S(10), Dpi.S(3), Math.Max(Dpi.S(6), r.Height - Dpi.S(20))), 1.5f, T.Accent);
                }
                else if (i == hot) Shapes.Fill(g, r, Dpi.S(8), T.Hover);
                Color fg = sel ? T.Text : T.Text2;
                Font f = sel ? Fonts.UiSemibold : Fonts.Ui;
                string label = LabelOf(i);
                bool fold = it.Id == ShellTools.Fold;
                int badge;
                badges.TryGetValue(it.Id, out badge);
                if (folded)
                {
                    if (fold) Draw.Text(g, "»", f, r, fg, Draw.Line | TextFormatFlags.HorizontalCenter);
                    else if (icons) Draw.Glyph(g, it.Glyph, r, sel ? T.Accent : fg);
                    else Draw.Text(g, label.Substring(0, 1), f, r, sel ? T.Accent : fg, Draw.Line | TextFormatFlags.HorizontalCenter);
                    if (badge > 0)
                    {
                        int d = Dpi.S(8);
                        Shapes.Fill(g, new RectangleF(r.Right - Dpi.S(12) - d, r.Y + Dpi.S(5), d, d), d / 2f, T.ErrFg);
                    }
                }
                else if (fold)
                {
                    Draw.Text(g, "« " + label, f, new Rectangle(r.X + Dpi.S(14), r.Y, Math.Max(0, r.Width - Dpi.S(20)), r.Height), T.Text3, Draw.Line);
                }
                else
                {
                    int x = r.X + Dpi.S(14);
                    if (icons)
                    {
                        Draw.Glyph(g, it.Glyph, new Rectangle(x - Dpi.S(2), r.Y, Dpi.S(20), r.Height), sel ? T.Accent : fg);
                        x += Dpi.S(30);
                    }
                    int right = r.Right - Dpi.S(8);
                    if (badge > 0) right -= Pill(g, r, Count(badge), T.ErrFg, T.OnAccent);
                    Draw.Text(g, label, f, new Rectangle(x, r.Y, Math.Max(0, right - x), r.Height), fg, Draw.Line);
                }
            }
            if (Focused && ShowFocusCues && cursor >= 0 && cursor < items.Length) Shapes.Stroke(g, RowRect(cursor), Dpi.S(8), T.Text, 2f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hot)
            {
                hot = i;
                Invalidate();
                tip.SetToolTip(this, i >= 0 && (folded || items[i].Key != null) ? TipOf(i) : null);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            Pick(IndexAt(e.Location));
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) { MoveCursor(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { MoveCursor(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Pick(cursor); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // The arrow keys move the cursor; a screen reader hears the item it is on.
        void MoveCursor(int d)
        {
            cursor = Math.Max(0, Math.Min(items.Length - 1, cursor + d));
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, cursor);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            int s = SelectedIndex;
            if (s >= 0) cursor = s;
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    // A field with a chevron that opens a menu. Greys out when it does not apply.
    public class ShellDrop : FlatControl
    {
        public int MinWidth, MaxWidth;
        // The range button carries the accent.
        public bool Accented;

        public ShellDrop(string text)
        {
            Text = text;
            AccessibleRole = AccessibleRole.ButtonDropDown;
            Cursor = Cursors.Hand;
            Height = Dpi.S(32);
            TabStop = true;
            Fit();
        }

        public int NaturalWidth
        {
            get { return Math.Max(MinWidth, Dpi.S(12) + Draw.Measure(Text, Fonts.UiSemibold).Width + Dpi.S(14) + Dpi.S(10) + Dpi.S(10)); }
        }

        public void Fit()
        {
            int w = NaturalWidth;
            if (MaxWidth > 0 && w > MaxWidth) w = MaxWidth;
            if (Width != w) Width = w;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Fit();
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            TabStop = Enabled;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            bool on = Enabled;
            bool focus = on && Focused && ShowFocusCues;
            float w = focus ? 1.5f : 1f;
            RectangleF r = new RectangleF(w / 2, w / 2, Width - w - 0.5f, Height - w - 0.5f);
            Color fill = !on ? T.Bg : Accented ? Theme.Mix(T.Field, T.Accent, T.IsDark ? 0.18f : 0.1f) : down ? T.Pressed : hover ? Theme.Mix(T.Field, T.Hover, 0.8f) : T.Field;
            Shapes.Fill(g, r, Dpi.S(8), fill);
            Shapes.Stroke(g, r, Dpi.S(8), focus ? T.Accent : !on ? T.Divider : Accented ? T.Accent : hover ? T.Text3 : T.FieldStroke, w);
            Color fg = on ? T.Text : T.Text3;
            int cw = Dpi.S(10);
            Draw.Text(g, Text, Accented && on ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(Dpi.S(12), 0, Math.Max(0, Width - Dpi.S(12) - cw - Dpi.S(20)), Height), fg, Draw.Line);
            float cx = Width - Dpi.S(12) - cw / 2f, cy = Height / 2f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen p = new Pen(on ? T.Text2 : T.Text3, Math.Max(1.25f, Dpi.S(1.5f))))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;
                g.DrawLines(p, new PointF[] { new PointF(cx - cw / 2f, cy - cw / 4f), new PointF(cx, cy + cw / 4f), new PointF(cx + cw / 2f, cy - cw / 4f) });
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // The time range of the top bar. A change is for this session only.
    public sealed class RangeButton : ShellDrop
    {
        readonly ViewState view;
        readonly Func<Theme> theme;
        bool compact;

        public RangeButton(ViewState view, Func<Theme> theme) : base(view.Range.Label)
        {
            this.view = view;
            this.theme = theme;
            Accented = true;
            MinWidth = Dpi.S(150);
            Fit();
            AccessibleName = "Time range";
            view.RangeChanged += Changed;
            Click += Safe.Wrap(delegate { Menu().Show(this, new Point(0, Height)); });
        }

        void Changed(object sender, EventArgs e)
        {
            ShowText();
        }

        void ShowText()
        {
            Text = compact ? view.Range.Short : view.Range.Label;
        }

        // A narrow bar shows "7 d" instead of "Last 7 days".
        public bool Compact
        {
            get { return compact; }
            set
            {
                if (compact == value) return;
                compact = value;
                MinWidth = value ? Dpi.S(78) : Dpi.S(150);
                ShowText();
                Fit();
            }
        }

        public ContextMenuStrip Menu()
        {
            ContextMenuStrip m = Menus.New(theme());
            foreach (TimeRange r in TimeRange.All)
            {
                TimeRange pick = r;
                Menus.Add(m, pick.Label, delegate { view.SetRange(pick); }).Checked = pick == view.Range;
            }
            return m;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) view.RangeChanged -= Changed;
            base.Dispose(disposing);
        }
    }

    // The bar over every page of the new layout: Back and Forward, search, where the data comes from, and the time range.
    public sealed class ShellTopBar : Panel, IThemed
    {
        public readonly FlatButton Back = new FlatButton("", Glyphs2.Back);
        public readonly FlatButton Forward = new FlatButton("", ShellGlyphs.Forward);
        public readonly HeaderSearch Search = new HeaderSearch();
        public readonly ShellDrop Source = new ShellDrop("This PC");
        public readonly RangeButton Range;
        readonly ToolTip tip = new ToolTip();
        Theme theme = Theme.Light();
        bool placing;

        public ShellTopBar(ViewState view, Func<Theme> themeOf)
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(52);
            Visible = false;
            DoubleBuffered = true;
            AccessibleName = "Top bar";
            Range = new RangeButton(view, themeOf);
            Source.MinWidth = Dpi.S(110);
            Source.AccessibleName = "Where the data comes from";
            if (Fonts.Icons == null) { Back.Text = "‹"; Forward.Text = "›"; }
            foreach (FlatButton b in new FlatButton[] { Back, Forward }) { b.Quiet = true; b.Compact = true; b.AutoWidth(); }
            Back.AccessibleName = "Back";
            Forward.AccessibleName = "Forward";
            tip.SetToolTip(Back, "Back (Alt+Left, or the mouse back button)");
            tip.SetToolTip(Forward, "Forward (Alt+Right)");
            tip.SetToolTip(Search, "Search the device, jump to a page or run an action (Ctrl+K)");
            tip.SetToolTip(Source, "Where the data comes from. Click to read this PC, connect to a PC or open a snapshot");
            Controls.Add(Back);
            Controls.Add(Forward);
            Controls.Add(Search);
            Controls.Add(Source);
            Controls.Add(Range);
            Place();
        }

        // A page that does not use the range greys the button and says why.
        public void SetRangeUse(bool on, string why)
        {
            Range.Enabled = on;
            tip.SetToolTip(Range, on ? "The time range of this page" : why);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        // Left: Back and Forward, then the search. Right: the source and the range. The search shrinks first, then the source.
        public void Place()
        {
            if (placing || Search == null || Range == null || Width <= 0) return;
            placing = true;
            try
            {
                int mode = TopBarFit.Mode(Width, Dpi.Scale);
                Range.Compact = mode != TopBarFit.Full;
                int pad = Dpi.S(16), gap = Dpi.S(8), y = (Height - Dpi.S(32)) / 2;
                int x = pad;
                Back.SetBounds(x, (Height - Back.Height) / 2, Back.Width, Back.Height);
                x = Back.Right + Dpi.S(2);
                Forward.SetBounds(x, (Height - Forward.Height) / 2, Forward.Width, Forward.Height);
                x = Forward.Right + gap + Dpi.S(4);
                int right = Width - pad;
                Range.Location = new Point(right - Range.Width, y);
                right = Range.Left - gap;
                int minSearch = mode == TopBarFit.Tight ? Dpi.S(34) : Dpi.S(160);
                // The source takes what is left after the search has its minimum, up to its natural width.
                Source.MaxWidth = 0;
                int natural = Source.NaturalWidth;
                int room = right - x - minSearch - gap;
                int sw = Math.Max(Dpi.S(90), Math.Min(natural, Math.Min(Dpi.S(300), room)));
                Source.MaxWidth = sw;
                Source.Fit();
                Source.Location = new Point(right - Source.Width, y);
                int searchRoom = Source.Left - gap - x;
                int w = Math.Max(Dpi.S(34), Math.Min(Dpi.S(420), searchRoom));
                Search.SetBounds(x, (Height - Dpi.S(28)) / 2, w, Dpi.S(28));
                Invalidate();
            }
            finally { placing = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            using (Pen p = new Pen(theme.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Control c in Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    // The strip over a page: its title, the sentence or the selected item next to it, and the buttons of the page at the right.
    public sealed class PageHead : Panel, IThemed
    {
        string title = "", sub = "", note = "";
        Theme theme = Theme.Light();

        public PageHead()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(50);
            Visible = false;
            DoubleBuffered = true;
            AccessibleName = "Page";
        }

        public void Set(string t, string s, string n)
        {
            t = t ?? "";
            s = s ?? "";
            n = n ?? "";
            if (t == title && s == sub && n == note) return;
            title = t;
            sub = s;
            note = n;
            Invalidate();
        }

        public int TitleEdge
        {
            get { return Dpi.S(20) + Draw.Measure(title, Fonts.Title).Width + Dpi.S(12); }
        }

        // The text cut to the width with an ellipsis, so a long line never stops in the middle of a word without a sign.
        public static string Fit(string text, Font f, int width)
        {
            if (string.IsNullOrEmpty(text) || Draw.Measure(text, f).Width <= width) return text;
            int n = text.Length;
            while (n > 1 && Draw.Measure(text.Substring(0, n).TrimEnd() + "\u2026", f).Width > width) n--;
            return text.Substring(0, n).TrimEnd() + "\u2026";
        }

        // The place the buttons start at: nothing is drawn right of it.
        int buttonsLeft = int.MaxValue;

        public int ButtonsLeft
        {
            get { return buttonsLeft; }
            set { if (buttonsLeft == value) return; buttonsLeft = value; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            int edge = Math.Min(Width, buttonsLeft) - Dpi.S(12);
            Draw.Text(g, title, Fonts.Title, new Rectangle(Dpi.S(20), 0, Math.Max(0, edge - Dpi.S(20)), Height), theme.Text, Draw.Line);
            int x = TitleEdge;
            string line = note.Length > 0 ? note : sub;
            Color c = note.Length > 0 ? theme.WarnFg : theme.Text3;
            if (edge - x >= Dpi.S(90)) Draw.Text(g, Fit(line, Fonts.Ui, edge - x), Fonts.Ui, new Rectangle(x, 0, edge - x, Height), c, Draw.Line);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            Invalidate(true);
        }
    }

    // The strip of sub-tabs of a page that holds more than one classic tab. It shows the same names as the classic tabs, with their counts.
    public sealed class SubTabs : FlatControl
    {
        readonly List<string> ids = new List<string>(), names = new List<string>();
        readonly List<Rectangle> hits = new List<Rectangle>();
        int selected = -1, hot = -1;
        public event Action<string> Picked;
        public Func<string, string> Short;

        public SubTabs()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(38);
            Cursor = Cursors.Hand;
            Visible = false;
            AccessibleName = "Sub-pages";
        }

        public void Set(string[] tabIds, string[] tabNames, string selectedId)
        {
            ids.Clear();
            names.Clear();
            ids.AddRange(tabIds);
            names.AddRange(tabNames);
            selected = ids.IndexOf(selectedId);
            Invalidate();
        }

        public int Count { get { return ids.Count; } }

        public string SelectedId
        {
            get { return selected >= 0 && selected < ids.Count ? ids[selected] : null; }
        }

        public void Select(string id)
        {
            int i = ids.IndexOf(id);
            if (i == selected) return;
            selected = i;
            Invalidate();
        }

        public void SetText(string id, string text)
        {
            int i = ids.IndexOf(id);
            if (i < 0 || names[i] == text) return;
            names[i] = text;
            Invalidate();
        }

        string NameOf(int i, bool compact)
        {
            return compact && Short != null ? Short(names[i]) : names[i];
        }

        int Total(bool compact, int pad)
        {
            int total = Dpi.S(16);
            for (int i = 0; i < names.Count; i++) total += TextRenderer.MeasureText(NameOf(i, compact), i == selected ? Fonts.UiSemibold : Fonts.Ui).Width + pad + Dpi.S(4);
            return total;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            hits.Clear();
            int pad = Dpi.S(20);
            bool compact = false;
            if (Total(false, pad) > Width) pad = Dpi.S(8);
            if (Total(false, pad) > Width) { compact = true; pad = Dpi.S(5); }
            int x = Dpi.S(16);
            for (int i = 0; i < names.Count; i++)
            {
                Font f = i == selected ? Fonts.UiSemibold : Fonts.Ui;
                int w = TextRenderer.MeasureText(NameOf(i, compact), f).Width + pad;
                Rectangle r = new Rectangle(x, 0, w, Height);
                hits.Add(r);
                if (i == hot && i != selected) Shapes.Fill(g, new RectangleF(r.X, Dpi.S(4), r.Width, Height - Dpi.S(10)), Dpi.S(5), T.Hover);
                TextRenderer.DrawText(g, NameOf(i, compact), f, new Rectangle(r.X, 0, r.Width, Height - Dpi.S(4)), i == selected ? T.Text : T.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                if (i == selected) Shapes.Fill(g, new RectangleF(r.X + Dpi.S(10), Height - Dpi.S(5), Math.Max(Dpi.S(4), r.Width - Dpi.S(20)), Dpi.S(3)), Dpi.S(1.5f), T.Accent);
                x += w + Dpi.S(4);
            }
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            for (int i = 0; i < hits.Count; i++) if (hits[i].Contains(e.Location)) h = i;
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hot = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            for (int i = 0; i < hits.Count; i++)
                if (hits[i].Contains(e.Location) && Picked != null) { Picked(ids[i]); break; }
            base.OnMouseClick(e);
        }
    }
}
