namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Windows.Forms;

    // The subjects on the left of Settings. When the window is narrow, only their icons or first letters show.
    public sealed class SubjectList : FlatControl
    {
        readonly SettingPage[] pages;
        readonly string[] glyphs;
        readonly HashSet<string> changed = new HashSet<string>();
        readonly ToolTip tip = new ToolTip();
        string selected;
        int hot = -1;
        bool compact;
        public event EventHandler Picked;

        public SubjectList(SettingPage[] pages, string[] glyphs)
        {
            this.pages = pages;
            this.glyphs = glyphs;
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public string Selected
        {
            get { return selected; }
            set { selected = value; Invalidate(); }
        }

        public bool Compact
        {
            get { return compact; }
            set { if (compact == value) return; compact = value; Invalidate(); }
        }

        public void SetChanged(ICollection<string> ids)
        {
            changed.Clear();
            foreach (string id in ids) changed.Add(id);
            Invalidate();
        }

        int RowH
        {
            get { return Dpi.S(38); }
        }

        Rectangle RowRect(int i)
        {
            return new Rectangle(Dpi.S(8), Dpi.S(6) + i * RowH, Math.Max(0, Width - Dpi.S(17)), RowH - Dpi.S(4));
        }

        int IndexAt(Point p)
        {
            for (int i = 0; i < pages.Length; i++) if (RowRect(i).Contains(p)) return i;
            return -1;
        }

        int SelectedIndex
        {
            get
            {
                for (int i = 0; i < pages.Length; i++) if (pages[i].Id == selected) return i;
                return -1;
            }
        }

        // A screen reader hears the subjects as a list, the shown one selected.
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.ItemRole = AccessibleRole.ListItem;
            a.Count = delegate { return pages.Length; };
            a.ItemName = delegate (int i) { return pages[i].Title + (changed.Contains(pages[i].Id) ? " (changed)" : ""); };
            a.ItemBounds = RowRect;
            a.ItemSelected = delegate (int i) { return pages[i].Id == selected; };
            a.Pick = Pick;
            a.ValueText = delegate { int i = SelectedIndex; return i >= 0 ? pages[i].Title : ""; };
            return a;
        }

        void Pick(int i)
        {
            if (i < 0 || i >= pages.Length) return;
            selected = pages[i].Id;
            Invalidate();
            if (Picked != null) Picked(this, EventArgs.Empty);
        }

        static string Initials(string title)
        {
            string t = title.Replace("/", " ").Trim();
            string[] w = t.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (w.Length >= 2 && char.IsUpper(w[1][0])) return w[0].Substring(0, 1) + w[1].Substring(0, 1);
            return t.Length >= 2 ? t.Substring(0, 2) : t;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            bool icons = Fonts.Icons != null;
            for (int i = 0; i < pages.Length; i++)
            {
                Rectangle r = RowRect(i);
                bool sel = pages[i].Id == selected;
                if (sel)
                {
                    Shapes.Fill(g, r, Dpi.S(5), Theme.Mix(T.Bg, T.Accent, T.IsDark ? 0.22f : 0.13f));
                    Shapes.Fill(g, new RectangleF(r.X, r.Y + Dpi.S(9), Dpi.S(3), r.Height - Dpi.S(18)), 1.5f, T.Accent);
                }
                else if (i == hot) Shapes.Fill(g, r, Dpi.S(5), T.Hover);
                Color fg = sel ? T.Text : T.Text2;
                Font f = sel ? Fonts.UiSemibold : Fonts.Ui;
                if (compact)
                {
                    if (icons) Draw.Glyph(g, glyphs[i], r, sel ? T.Accent : fg);
                    else Draw.Text(g, Initials(pages[i].Title), f, r, sel ? T.Accent : fg, Draw.Line | TextFormatFlags.HorizontalCenter);
                }
                else
                {
                    int x = r.X + Dpi.S(14);
                    if (icons)
                    {
                        Draw.Glyph(g, glyphs[i], new Rectangle(x - Dpi.S(2), r.Y, Dpi.S(20), r.Height), sel ? T.Accent : fg);
                        x += Dpi.S(28);
                    }
                    Draw.Text(g, pages[i].Title, f, new Rectangle(x, r.Y, r.Right - x - Dpi.S(20), r.Height), fg, Draw.Line);
                }
                if (changed.Contains(pages[i].Id))
                {
                    int d = Dpi.S(6);
                    float cx = compact ? r.Right - Dpi.S(8) - d : r.Right - Dpi.S(10) - d;
                    float cy = compact ? r.Y + Dpi.S(6) : r.Y + (r.Height - d) / 2f;
                    Shapes.Fill(g, new RectangleF(cx, cy, d, d), d / 2f, T.Accent);
                }
            }
            int si = SelectedIndex;
            if (Focused && ShowFocusCues && si >= 0) Shapes.Stroke(g, RowRect(si), Dpi.S(5), T.Text, 2f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexAt(e.Location);
            if (i != hot)
            {
                hot = i;
                Invalidate();
                tip.SetToolTip(this, compact && i >= 0 ? pages[i].Title : null);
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
            return k == Keys.Up || k == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int si = SelectedIndex;
            if (e.KeyCode == Keys.Up) { Pick(si <= 0 ? 0 : si - 1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { Pick(Math.Min(pages.Length - 1, si + 1)); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    // "Locked by policy" beside the title of a row, in the new layout only. It is a small control on the row; the row's
    // own text and marks are not changed.
    sealed class LockChip : Control, IThemed
    {
        public const string Words = "Locked by policy";
        readonly SettingRow row;
        Theme theme = Theme.Light();

        public LockChip(SettingRow row)
        {
            this.row = row;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            AccessibleName = Words;
            AccessibleRole = AccessibleRole.StaticText;
            Size = new Size(Draw.Measure(Words, Fonts.Small).Width + Dpi.S(18), Fonts.Small.Height + Dpi.S(6));
            row.Layout += delegate { Place(); };
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            Invalidate();
        }

        // After the title (and the changed mark), on the title line of the row.
        public void Place()
        {
            if (row.IsDisposed || row.Width <= 0) return;
            int tx = Fonts.Icons != null && !string.IsNullOrEmpty(row.Glyph) ? Dpi.S(56) : Dpi.S(20);
            bool under = row.Accessory != null && NarrowFit.AccessoryUnder(row.Width - tx, row.Accessory.Width + Dpi.S(32), row.WrapAccessory, Dpi.S(SettingRow.MinTextWidth));
            int right = under ? Dpi.S(16) : row.Accessory != null ? row.Accessory.Width + Dpi.S(32) : Dpi.S(16);
            int tw = Math.Max(Dpi.S(80), row.Width - tx - right);
            Font df = row.MonoDesc ? Fonts.MonoSmall : Fonts.Small;
            int dh = string.IsNullOrEmpty(row.Desc) ? 0 : Draw.WrapHeight(row.Desc, df, tw);
            int mh = 0;
            if (!string.IsNullOrEmpty(row.More))
            {
                mh = Dpi.S(2) + Fonts.Small.Height;
                if (row.Expanded) mh += Dpi.S(4) + Draw.WrapHeight(row.More, Fonts.Small, tw);
            }
            int th = Fonts.Ui.Height;
            int block = th + (dh > 0 ? Dpi.S(2) + dh : 0) + mh;
            int y = under ? Dpi.S(14) : (row.Height - block) / 2;
            int x = tx + Math.Min(tw - Width, Draw.Measure(row.Title, Fonts.Ui).Width + Dpi.S(8));
            if (row.Marked) x += Dpi.S(7) + Dpi.S(8);
            Location = new Point(Math.Max(tx, x), y + (th - Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Card);
            Shapes.Fill(g, new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f, theme.Divider);
            Draw.Text(g, Words, Fonts.Small, new Rectangle(0, 0, Width, Height), theme.Text2, Draw.Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // The top of a Settings page: its subject, what it holds, and Reset.
    sealed class SettingsHeader : Panel, IThemed, IMeasured
    {
        Theme theme = Theme.Light();
        public string Title, Summary, Note;
        // Draws the changed mark before the note, so the note explains it.
        public bool NoteMark;
        public readonly FlatButton Reset = new FlatButton("Reset", null);

        public SettingsHeader(string title, string summary)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Title = title;
            Summary = summary;
            Reset.Compact = true;
            Reset.AutoWidth();
            Reset.Width += Dpi.S(8);
            Controls.Add(Reset);
        }

        int TextW(int width)
        {
            return Math.Max(Dpi.S(80), width - (Reset.Visible ? Reset.Width + Dpi.S(16) : 0));
        }

        int MarkW
        {
            get { return NoteMark ? Dpi.S(14) : 0; }
        }

        public int Measure(int width)
        {
            int tw = TextW(width);
            int h = Dpi.S(8) + Fonts.Title.Height + Dpi.S(4) + Draw.WrapHeight(Summary, Fonts.Ui, tw);
            if (!string.IsNullOrEmpty(Note)) h += Dpi.S(6) + Draw.WrapHeight(Note, Fonts.Small, tw - MarkW);
            return h + Dpi.S(8);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            Reset.ApplyTheme(t);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            Reset.Location = new Point(Width - Reset.Width, Dpi.S(8));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            int tw = TextW(Width);
            int y = Dpi.S(8);
            Draw.Text(g, Title, Fonts.Title, new Rectangle(Dpi.S(2), y, tw, Fonts.Title.Height + 2), theme.Text, Draw.Line);
            y += Fonts.Title.Height + Dpi.S(4);
            int sh = Draw.WrapHeight(Summary, Fonts.Ui, tw);
            Draw.Text(g, Summary, Fonts.Ui, new Rectangle(Dpi.S(2), y, tw, sh + 2), theme.Text2, Draw.Wrap);
            y += sh;
            if (string.IsNullOrEmpty(Note)) return;
            y += Dpi.S(6);
            if (NoteMark)
            {
                int d = Dpi.S(7);
                Shapes.Fill(g, new RectangleF(Dpi.S(3), y + (Fonts.Small.Height - d) / 2f, d, d), d / 2f, theme.Accent);
            }
            int nh = Draw.WrapHeight(Note, Fonts.Small, tw - MarkW);
            Draw.Text(g, Note, Fonts.Small, new Rectangle(Dpi.S(2) + MarkW, y, tw - MarkW, nh + 2), theme.Text3, Draw.Wrap);
        }
    }

    // Settings: a list of subjects on the left, one page on the right, and a search box over all of them.
}
