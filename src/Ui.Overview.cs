namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Globalization;
    using System.Windows.Forms;

    // What the Overview adds to an OverviewData: the figures of the device and the changes of the last days.
    public sealed class OverviewExtra
    {
        public Snapshot Snapshot;
        // Changes per day for the last 7 days, the oldest first. Null when there is no history to count.
        public int[] Days;
        public DateTime Today;
    }

    // The tone colours shared by the cards of the Overview.
    static class Tones
    {
        public static Color Fg(Theme t, int level)
        {
            return level >= 2 ? t.ErrFg : level == 1 ? t.WarnFg : t.Text3;
        }
    }

    // The first thing on the page, the answer in one line: "2 need attention · 52 MDM settings · 22 Intune profiles".
    public sealed class AnswerHeader : FlatControl, IMeasured
    {
        public string Main = "", Rest = "", Sub = "", Where = "";
        public int Level;
        static Font hero;

        static Font Hero
        {
            get
            {
                if (hero == null) hero = new Font(Fonts.Title.FontFamily, 22f, Fonts.Title.Style);
                return hero;
            }
        }

        public AnswerHeader()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public int Measure(int width)
        {
            return Dpi.S(14) + Hero.Height + (string.IsNullOrEmpty(Sub) ? 0 : Dpi.S(4) + Fonts.Ui.Height) + Dpi.S(8);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Color main = Level >= 2 ? T.ErrFg : Level == 1 ? T.WarnFg : T.OkFg;
            int y = Dpi.S(12);
            int mw = Draw.Measure(Main, Hero).Width + 2;
            int rw = Math.Max(0, Width - Dpi.S(4));
            // The date and place at the right, when there is room for the answer as well.
            int rightW = string.IsNullOrEmpty(Where) ? 0 : Draw.Measure(Where, Fonts.Small).Width + 4;
            if (rightW > 0 && mw + Dpi.S(260) + rightW < Width)
            {
                Draw.Text(e.Graphics, Where, Fonts.Small, new Rectangle(Width - rightW - Dpi.S(4), y + Hero.Height - Fonts.Small.Height - Dpi.S(5), rightW, Fonts.Small.Height + 2), T.Text3, Draw.Line | TextFormatFlags.Right);
                rw -= rightW + Dpi.S(12);
            }
            Draw.Text(g, Main, Hero, new Rectangle(Dpi.S(2), y, Math.Min(mw, rw), Hero.Height), main, Draw.Line);
            if (!string.IsNullOrEmpty(Rest) && rw - mw > Dpi.S(60))
            {
                int dotX = Dpi.S(2) + mw + Dpi.S(8);
                Draw.Text(g, "·  " + Rest, Fonts.Title, new Rectangle(dotX, y + Dpi.S(3), Math.Max(0, rw - dotX), Hero.Height), T.Text3, Draw.Line);
            }
            if (!string.IsNullOrEmpty(Sub))
                Draw.Text(g, Sub, Fonts.Ui, new Rectangle(Dpi.S(2), y + Hero.Height + Dpi.S(4), Math.Max(0, Width - Dpi.S(4)), Fonts.Ui.Height + 2), T.Text2, Draw.Line);
        }
    }

    // A key figure: a label, a number and one line under it. Calm, and clickable when it leads somewhere.
    public sealed class FigureCard : FlatControl
    {
        public string Label = "", Foot = "";
        public int FootLevel;
        float shown;
        int target;
        Tween tween;

        public FigureCard()
        {
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Value
        {
            get { return target; }
        }

        // Counts up from 0 the first time, so a new page does not just appear.
        public void SetValue(int v, bool animate)
        {
            target = v;
            if (tween == null) tween = new Tween(delegate { shown = tween.Value; Invalidate(); }, 450);
            if (!animate) { tween.Snap(v); shown = v; Invalidate(); }
            else { tween.Snap(0); shown = 0; tween.To(v); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tween != null) tween.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Dpi.S(10);
            Shapes.Fill(g, r, rad, hover ? T.Hover : T.Card);
            Shapes.Stroke(g, r, rad, Focused && ShowFocusCues ? T.Accent : hover ? T.Text3 : T.Divider, Focused && ShowFocusCues ? 1.5f : 1f);
            int pad = Dpi.S(14);
            Draw.Text(g, Label, Fonts.Small, new Rectangle(pad, Dpi.S(12), Width - pad * 2, Fonts.Small.Height + 2), T.Text3, Draw.Line);
            Font num = T.MonoNumbers ? Fonts.MonoTitle : Fonts.Title;
            using (Font big = new Font(num.FontFamily, 20f, num.Style))
                Draw.Text(g, Math.Round(shown).ToString(CultureInfo.InvariantCulture), big, new Rectangle(pad, Dpi.S(12) + Fonts.Small.Height + Dpi.S(2), Width - pad * 2, big.Height + 2), T.Text, Draw.Line);
            if (!string.IsNullOrEmpty(Foot))
                Draw.Text(g, Foot, Fonts.Small, new Rectangle(pad, Height - Dpi.S(12) - Fonts.Small.Height, Width - pad * 2, Fonts.Small.Height + 2), Tones.Fg(T, FootLevel), Draw.Line);
        }
    }

    // A thing to look at: a dot in the tone, the title with a tag, a sentence and a link. Red ones have a red edge.
    public sealed class AttentionCard : Panel, IThemed, IMeasured
    {
        Theme T = Theme.Light();
        readonly OverviewRow row;
        readonly FlatButton link;

        public AttentionCard(OverviewRow r, Action<OverviewLink> open)
        {
            row = r;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            if (r.Link != null)
            {
                OverviewLink l = r.Link;
                link = new FlatButton(l.Text, null);
                link.Compact = true;
                link.AutoWidth();
                link.Width += Dpi.S(6);
                link.Click += Safe.Wrap(delegate { open(l); });
                Controls.Add(link);
            }
            Cursor = r.Link != null ? Cursors.Hand : Cursors.Default;
            if (r.Link != null)
            {
                OverviewLink l2 = r.Link;
                Click += Safe.Wrap(delegate { open(l2); });
            }
        }

        int Pad { get { return Dpi.S(14); } }
        int LeftX { get { return Dpi.S(34); } }
        int RightW { get { return link == null ? Pad : link.Width + Pad + Dpi.S(8); } }

        int TextW(int width)
        {
            return Math.Max(Dpi.S(80), width - LeftX - RightW);
        }

        int DetailH(int width)
        {
            if (string.IsNullOrEmpty(row.Detail)) return 0;
            return Math.Min(Fonts.Small.Height * 2 + Dpi.S(2), Draw.WrapHeight(row.Detail, Fonts.Small, TextW(width)));
        }

        public int Measure(int width)
        {
            int h = Dpi.S(12) + Fonts.UiSemibold.Height;
            int d = DetailH(width);
            if (d > 0) h += Dpi.S(3) + d;
            return Math.Max(link != null ? link.Height + Dpi.S(20) : Dpi.S(52), h + Dpi.S(12));
        }

        public void ApplyTheme(Theme t)
        {
            T = t;
            // The button clears with the colour of the card, so a red card is tinted through the background colour.
            BackColor = row.Level >= 2 ? Theme.Mix(t.Card, t.ErrBg, t.IsDark ? 0.55f : 0.45f) : t.Card;
            if (link != null) link.ApplyTheme(t);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (link != null) link.Location = new Point(Width - Pad - link.Width, (Height - link.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Dpi.S(10);
            bool red = row.Level >= 2;
            Color tone = Tones.Fg(T, row.Level);
            Shapes.Fill(g, r, rad, BackColor);
            Shapes.Stroke(g, r, rad, red ? Theme.Mix(T.Divider, T.ErrFg, 0.55f) : T.Divider, 1f);
            int d = Dpi.S(9);
            Shapes.Fill(g, new RectangleF(Dpi.S(14), Dpi.S(12) + (Fonts.UiSemibold.Height - d) / 2f, d, d), d / 2f, tone);
            int tw = TextW(Width);
            string title = row.Title ?? "";
            int tagW = 0;
            Size ts = Draw.Measure(row.Tag ?? "", Fonts.SmallSemibold);
            if (!string.IsNullOrEmpty(row.Tag) && tw > Dpi.S(160)) tagW = ts.Width + Dpi.S(18) + Dpi.S(8);
            Draw.Text(g, title, Fonts.UiSemibold, new Rectangle(LeftX, Dpi.S(12), tw - tagW, Fonts.UiSemibold.Height), T.Text, Draw.Line);
            if (tagW > 0)
            {
                int w = Math.Min(Draw.Measure(title, Fonts.UiSemibold).Width + Dpi.S(8), tw - tagW);
                Rectangle tr = new Rectangle(LeftX + w, Dpi.S(12) + (Fonts.UiSemibold.Height - ts.Height - Dpi.S(4)) / 2, ts.Width + Dpi.S(14), ts.Height + Dpi.S(4));
                Shapes.Fill(g, tr, tr.Height / 2f, row.Level >= 2 ? T.ErrBg : row.Level == 1 ? T.WarnBg : T.CardAlt);
                Draw.Text(g, row.Tag, Fonts.SmallSemibold, tr, tone, Draw.Line | TextFormatFlags.HorizontalCenter);
            }
            int dh = DetailH(Width);
            if (dh > 0)
                Draw.Text(g, row.Detail, Fonts.Small, new Rectangle(LeftX, Dpi.S(12) + Fonts.UiSemibold.Height + Dpi.S(3), tw, dh), T.Text2, Draw.Wrap | TextFormatFlags.EndEllipsis);
        }
    }

    // A titled card with rows, such as This device or Since last time. A row may end in a link.
    public sealed class RowsCard : Panel, IThemed, IMeasured
    {
        Theme T = Theme.Light();
        readonly OverviewCard card;
        readonly List<FlatButton> links = new List<FlatButton>();
        readonly FlatButton more;

        public RowsCard(OverviewCard c, Action<OverviewLink> open)
        {
            card = c;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            foreach (OverviewRow r in c.Rows)
            {
                FlatButton b = null;
                if (r.Link != null)
                {
                    OverviewLink l = r.Link;
                    b = new FlatButton(l.Text, null);
                    b.Compact = true;
                    b.Quiet = true;
                    b.AutoWidth();
                    b.Click += Safe.Wrap(delegate { open(l); });
                    Controls.Add(b);
                }
                links.Add(b);
            }
            if (c.More != null)
            {
                OverviewLink m = c.More;
                more = new FlatButton(m.Text, null);
                more.Compact = true;
                more.AutoWidth();
                more.Click += Safe.Wrap(delegate { open(m); });
                Controls.Add(more);
            }
        }

        int Pad { get { return Dpi.S(16); } }
        int TextX { get { return Dpi.S(44); } }
        int HeadH { get { return Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(8); } }

        int RightW(int i)
        {
            FlatButton b = links[i];
            OverviewRow r = card.Rows[i];
            if (b != null) return b.Width + Dpi.S(8);
            if (!string.IsNullOrEmpty(r.Tag)) return Math.Min(Draw.Measure(r.Tag, Fonts.Small).Width + Dpi.S(14), Dpi.S(280));
            return 0;
        }

        int TextW(int width, int i)
        {
            return Math.Max(Dpi.S(80), width - TextX - Pad - RightW(i));
        }

        int RowH(int width, int i)
        {
            OverviewRow r = card.Rows[i];
            int h = Dpi.S(10) + Fonts.Ui.Height;
            if (!string.IsNullOrEmpty(r.Detail)) h += Dpi.S(2) + Math.Min(Fonts.Small.Height * 3, Draw.WrapHeight(r.Detail, Fonts.Small, TextW(width, i)));
            return Math.Max(Dpi.S(46), h + Dpi.S(10));
        }

        public int Measure(int width)
        {
            int h = HeadH;
            for (int i = 0; i < card.Rows.Count; i++) h += RowH(width, i);
            if (more != null) h += Dpi.S(46);
            return h + Dpi.S(6);
        }

        public void ApplyTheme(Theme t)
        {
            T = t;
            BackColor = t.Card;
            foreach (FlatButton b in links) if (b != null) b.ApplyTheme(t);
            if (more != null) more.ApplyTheme(t);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            // Adding a button in the constructor lays out before the list of links is complete.
            if (links.Count != card.Rows.Count) return;
            int y = HeadH;
            for (int i = 0; i < card.Rows.Count; i++)
            {
                int h = RowH(Width, i);
                if (links[i] != null) links[i].Location = new Point(Width - Pad - links[i].Width, y + (h - links[i].Height) / 2);
                y += h;
            }
            if (more != null) more.Location = new Point(Pad, y + Dpi.S(6));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Draw.Card(g, ClientRectangle, T);
            Draw.Text(g, card.Title, Fonts.UiSemibold, new Rectangle(Pad, Dpi.S(14), Width - Pad * 2, Fonts.UiSemibold.Height), T.Text, Draw.Line);
            int y = HeadH;
            for (int i = 0; i < card.Rows.Count; i++)
            {
                OverviewRow r = card.Rows[i];
                int h = RowH(Width, i);
                using (Pen p = new Pen(T.Divider)) g.DrawLine(p, Pad, y, Width - Pad, y);
                Color tone = r.Level >= 1 ? Tones.Fg(T, r.Level) : T.Text2;
                Draw.Glyph(g, OverviewView.GlyphFor(r.Glyph), new Rectangle(Pad, y + Dpi.S(10), Dpi.S(20), Dpi.S(20)), tone);
                int tw = TextW(Width, i);
                Draw.Text(g, r.Title, r.Level >= 1 ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(TextX, y + Dpi.S(10), tw, Fonts.Ui.Height), r.Level >= 2 ? T.ErrFg : T.Text, Draw.Line);
                if (!string.IsNullOrEmpty(r.Detail))
                    Draw.Text(g, r.Detail, Fonts.Small, new Rectangle(TextX, y + Dpi.S(12) + Fonts.Ui.Height, tw, Math.Min(Fonts.Small.Height * 3, Draw.WrapHeight(r.Detail, Fonts.Small, tw))), T.Text3, Draw.Wrap | TextFormatFlags.EndEllipsis);
                if (links[i] == null && !string.IsNullOrEmpty(r.Tag))
                {
                    int rw = RightW(i);
                    Rectangle tr = new Rectangle(Width - Pad - rw + Dpi.S(8), y + Dpi.S(10), rw - Dpi.S(8), Fonts.Ui.Height);
                    Draw.Text(g, r.Tag, Fonts.Small, tr, r.Level >= 1 ? tone : T.Text2, Draw.Line | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
                }
                y += h;
            }
        }
    }

    // The changes of the last 7 days from the history, one bar a day.
    public sealed class ChangesChart : FlatControl, IMeasured
    {
        public int[] Days;
        public DateTime Today = DateTime.Today;
        public string Empty = "";
        float grow;
        Tween tween;

        public ChangesChart()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public void Show(int[] days, DateTime today, bool animate)
        {
            Days = days;
            Today = today;
            if (tween == null) tween = new Tween(delegate { grow = tween.Value; Invalidate(); }, 500);
            if (animate) { tween.Snap(0); grow = 0; tween.To(1); }
            else { tween.Snap(1); grow = 1; Invalidate(); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && tween != null) tween.Dispose();
            base.Dispose(disposing);
        }

        public int Measure(int width)
        {
            return Dpi.S(190);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Draw.Card(g, ClientRectangle, T);
            int pad = Dpi.S(16);
            Draw.Text(g, "Changes, last 7 days", Fonts.UiSemibold, new Rectangle(pad, Dpi.S(14), Width - pad * 2, Fonts.UiSemibold.Height), T.Text, Draw.Line);
            int total = 0, max = 1;
            if (Days != null) foreach (int d in Days) { total += d; if (d > max) max = d; }
            if (Days == null || Days.Length == 0)
            {
                Draw.Text(g, string.IsNullOrEmpty(Empty) ? "No history yet." : Empty, Fonts.Small, new Rectangle(pad, Dpi.S(48), Width - pad * 2, Height - Dpi.S(60)), T.Text3, Draw.Wrap);
                return;
            }
            string sum = total == 0 ? "Nothing changed" : total + (total == 1 ? " change" : " changes");
            Draw.Text(g, sum, Fonts.Small, new Rectangle(pad, Dpi.S(14), Width - pad * 2, Fonts.UiSemibold.Height), T.Text3, Draw.Line | TextFormatFlags.Right);
            int top = Dpi.S(52), bottom = Height - Dpi.S(34);
            int n = Days.Length;
            int slot = (Width - pad * 2) / n;
            int bw = Math.Min(Dpi.S(34), slot - Dpi.S(14));
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, pad, bottom, Width - pad, bottom);
            for (int i = 0; i < n; i++)
            {
                int cx = pad + slot * i + slot / 2;
                float frac = Days[i] / (float)max * grow;
                int bh = Days[i] == 0 ? Dpi.S(3) : Math.Max(Dpi.S(5), (int)((bottom - top - Fonts.Small.Height - Dpi.S(4)) * frac));
                RectangleF bar = new RectangleF(cx - bw / 2f, bottom - bh, bw, bh);
                bool today = i == n - 1;
                Shapes.Fill(g, bar, Dpi.S(4), Days[i] == 0 ? T.Divider : today ? T.Accent : Theme.Mix(T.Card, T.Accent, 0.55f));
                if (Days[i] > 0 && grow > 0.8f)
                    Draw.Text(g, Days[i].ToString(CultureInfo.InvariantCulture), Fonts.Small, new Rectangle(cx - slot / 2, (int)bar.Y - Fonts.Small.Height - Dpi.S(3), slot, Fonts.Small.Height + 2), T.Text2, Draw.Line | TextFormatFlags.HorizontalCenter);
                DateTime day = Today.AddDays(-(n - 1 - i));
                string label = today ? "Today" : slot >= Dpi.S(46) ? day.ToString("ddd", CultureInfo.InvariantCulture) : day.ToString("ddd", CultureInfo.InvariantCulture).Substring(0, 1);
                Draw.Text(g, label, Fonts.Small, new Rectangle(cx - slot / 2, bottom + Dpi.S(6), slot, Fonts.Small.Height + 2), today ? T.Text : T.Text3, Draw.Line | TextFormatFlags.HorizontalCenter);
            }
        }
    }

    // The home page: the answer, the key figures, what needs a look and the cards. It draws an OverviewData, so a new card is a
    // new OverviewCard and needs nothing here.
    public sealed class OverviewView : Panel, IThemed
    {
        Theme theme;
        readonly List<Control> items = new List<Control>();
        readonly Panel col = new Panel();
        // The kinds of the controls, in the order the page lays them out.
        AnswerHeader answer;
        readonly List<FigureCard> figures = new List<FigureCard>();
        SectionTitle attentionTitle, moreTitle;
        readonly List<Control> attention = new List<Control>();
        readonly List<Control> panels = new List<Control>();
        bool shownOnce;
        int lastWidth;
        // The link that switches the layout: at the top in the classic layout, at the bottom in the new one.
        readonly FlatButton layoutLink = new FlatButton("", null);
        bool layoutLinkTop;
        // The version and update card, first on the page in both layouts. It is not part of Fill, so a new page does not reset it.
        Vice.Shared.VersionCard card;

        public OverviewView()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            col.Location = new Point(0, 0);
            Controls.Add(col);
            layoutLink.Compact = true;
            layoutLink.Quiet = true;
            layoutLink.Visible = false;
            layoutLink.Click += Safe.Wrap(delegate { if (layoutLinkClick != null) layoutLinkClick(); });
            col.Controls.Add(layoutLink);
            Resize += delegate { if (FullWidth != lastWidth) Relayout(); };
        }

        // The version card, first on the page in both layouts. Set once by the window; it is not part of Fill.
        public Vice.Shared.VersionCard Card
        {
            get { return card; }
            set
            {
                if (card != null || value == null) return;
                card = value;
                card.Relayout += delegate { Relayout(); };
                col.Controls.Add(card);
                Relayout();
            }
        }

        // Shows the link that switches the layout, or hides it when text is null.
        public void SetLayoutLink(string text, bool top, Action click)
        {
            layoutLink.Visible = text != null;
            layoutLinkTop = top;
            if (text == null) return;
            layoutLink.Text = text;
            layoutLink.AutoWidth();
            layoutLink.AccessibleName = text;
            layoutLinkClick = click;
        }

        Action layoutLinkClick;

        public void ApplyTheme(Theme t)
        {
            theme = t;
            layoutLink.ApplyTheme(t);
            if (card != null) card.Invalidate();
            BackColor = col.BackColor = t.Bg;
            foreach (Control c in items) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            Invalidate(true);
        }

        void Add(Control c)
        {
            items.Add(c);
            col.Controls.Add(c);
            IThemed th = c as IThemed;
            if (th != null && theme != null) th.ApplyTheme(theme);
        }

        void Clear()
        {
            col.SuspendLayout();
            foreach (Control c in items) { col.Controls.Remove(c); c.Dispose(); }
            items.Clear();
            figures.Clear();
            attention.Clear();
            panels.Clear();
            answer = null;
            attentionTitle = moreTitle = null;
            col.ResumeLayout(false);
        }

        // The width of the control, scrollbar or not, so that the scrollbar coming or going never changes the layout.
        int FullWidth
        {
            get { return Width; }
        }

        public void Relayout()
        {
            lastWidth = FullWidth;
            int pad = Dpi.S(8);
            int w = Math.Max(Dpi.S(240), FullWidth - pad * 2 - SystemInformation.VerticalScrollBarWidth);
            int gap = Dpi.S(10);
            int cols = w >= Dpi.S(940) ? 2 : 1;
            int colW = (w - gap * (cols - 1)) / cols;
            int y = Dpi.S(4);
            col.SuspendLayout();
            if (layoutLink.Visible && layoutLinkTop)
            {
                layoutLink.Location = new Point(Math.Max(0, w - layoutLink.Width), y);
                y += layoutLink.Height + Dpi.S(2);
            }
            if (card != null && card.Visible)
            {
                int ch = card.Measure(w);
                card.SetBounds(0, y, w, ch);
                y += ch + Dpi.S(10);
            }
            if (answer != null)
            {
                int h = answer.Measure(w);
                answer.SetBounds(0, y, w, h);
                y += h + Dpi.S(8);
            }
            if (figures.Count > 0)
            {
                int per = Math.Max(1, Math.Min(figures.Count, (w + gap) / (Dpi.S(176) + gap)));
                int fw = (w - gap * (per - 1)) / per;
                int fh = Dpi.S(88);
                for (int i = 0; i < figures.Count; i++)
                    figures[i].SetBounds((i % per) * (fw + gap), y + (i / per) * (fh + gap), fw, fh);
                y += ((figures.Count + per - 1) / per) * (fh + gap);
            }
            if (attentionTitle != null)
            {
                attentionTitle.SetBounds(0, y + Dpi.S(6), w, attentionTitle.Height);
                y += attentionTitle.Height + Dpi.S(6);
                y = Grid(attention, y, cols, colW, gap, false);
            }
            if (moreTitle != null)
            {
                moreTitle.SetBounds(0, y + Dpi.S(6), w, moreTitle.Height);
                y += moreTitle.Height + Dpi.S(6);
                y = Grid(panels, y, cols, colW, gap, true);
            }
            if (layoutLink.Visible && !layoutLinkTop)
            {
                layoutLink.Location = new Point(0, y + Dpi.S(4));
                y += layoutLink.Height + Dpi.S(12);
            }
            col.ResumeLayout(true);
            col.SetBounds(pad, AutoScrollPosition.Y, w, y + Dpi.S(16));
            AutoScrollMinSize = new Size(0, y + Dpi.S(16));
            foreach (Control c in items) c.Invalidate();
        }

        // Lays controls out in columns. Rows keep their order (masonry false), or each goes under the shorter column (true).
        static int Grid(List<Control> list, int y, int cols, int colW, int gap, bool masonry)
        {
            int[] colY = new int[cols];
            for (int i = 0; i < cols; i++) colY[i] = y;
            for (int i = 0; i < list.Count; i++)
            {
                Control c = list[i];
                IMeasured m = c as IMeasured;
                int h = m != null ? m.Measure(colW) : c.Height;
                int k = i % cols;
                if (masonry)
                {
                    k = 0;
                    for (int j = 1; j < cols; j++) if (colY[j] < colY[k]) k = j;
                }
                else if (cols > 1)
                {
                    // Keep rows aligned: a row is as tall as its taller card.
                    int row = i / cols;
                    h = RowHeight(list, row, cols, colW);
                }
                c.SetBounds(k * (colW + gap), colY[k], colW, h);
                colY[k] += h + gap;
            }
            int bottom = y;
            for (int i = 0; i < cols; i++) bottom = Math.Max(bottom, colY[i]);
            return bottom;
        }

        static int RowHeight(List<Control> list, int row, int cols, int colW)
        {
            int h = 0;
            for (int j = row * cols; j < Math.Min(list.Count, row * cols + cols); j++)
            {
                IMeasured m = list[j] as IMeasured;
                h = Math.Max(h, m != null ? m.Measure(colW) : list[j].Height);
            }
            return h;
        }

        // The glyph for a name an OverviewRow carries.
        public static string GlyphFor(string name)
        {
            switch (name)
            {
                case "warning": return Glyphs3.Warning;
                case "accept": return Glyphs3.Accept;
                case "device": return Glyphs2.Device;
                case "sync": return Glyphs2.Sync;
                case "clock": return Glyphs2.Clock;
                case "settings": return Glyphs2.Settings;
                case "apps": return Glyphs2.Apps;
                case "history": return Glyphs3.History;
                case "help": return Glyphs2.Help;
                case "shield": return Glyphs.Shield;
                case "network": return Glyphs3.Network;
                case "contact": return Glyphs3.Contact;
                case "folder": return Glyphs2.Folder;
                case "log": return Glyphs.Log;
                default: return Glyphs.Info;
            }
        }

        FigureCard Figure(string label, int value, string foot, int footLevel, Action click)
        {
            FigureCard f = new FigureCard();
            f.Label = label;
            f.Foot = foot;
            f.FootLevel = footLevel;
            f.SetValue(value, !shownOnce);
            f.Click += Safe.Wrap(delegate { click(); });
            figures.Add(f);
            Add(f);
            return f;
        }

        static string Plural(int n, string one, string many)
        {
            return n + " " + (n == 1 ? one : many);
        }

        // Shows the page again. open takes the link of a row. extra has the facts that OverviewData does not carry.
        public void Fill(OverviewData o, OverviewExtra extra, Action<OverviewLink> open)
        {
            Clear();
            Snapshot s = extra == null ? null : extra.Snapshot;
            answer = new AnswerHeader();
            if (!o.HasData)
            {
                answer.Main = o.Headline;
                answer.Level = 0;
                answer.Sub = o.Lead;
            }
            else
            {
                int bad = o.Errors + o.Failed + o.Conflicts;
                answer.Level = o.NeedAttention == 0 ? 0 : bad > 0 ? 2 : 1;
                answer.Main = o.NeedAttention == 0 ? "Nothing needs attention" : o.NeedAttention + (o.NeedAttention == 1 ? " needs attention" : " need attention");
                string rest = o.Mdm + " MDM settings";
                if (s != null && s.IntuneProfiles.Count > 0) rest += "  ·  " + s.IntuneProfiles.Count + (s.IntuneProfiles.Count == 1 ? " Intune profile" : " Intune profiles");
                else if (o.Gpo > 0) rest += "  ·  " + o.Gpo + " Group Policy values";
                answer.Rest = rest;
                answer.Where = (s != null && !string.IsNullOrEmpty(s.Computer) ? s.Computer + "  ·  " : "") + DateTime.Now.ToString("dddd d MMMM", CultureInfo.CurrentCulture);
                answer.Sub = o.Lead;
            }
            Add(answer);
            if (o.HasData)
            {
                Figure("MDM settings", o.Mdm, o.Errors > 0 ? Plural(o.Errors, "has an error", "have errors") : "no errors", o.Errors > 0 ? 2 : 0, delegate { open(new OverviewLink("layer", Layers.Mdm, "")); });
                Figure("Group Policy values", o.Gpo, o.Conflicts > 0 ? Plural(o.Conflicts, "conflict with MDM", "conflicts with MDM") : "no conflicts", o.Conflicts > 0 ? 2 : 0, delegate { open(new OverviewLink("source", Sources.GroupPolicy, "")); });
                int profiles = s == null ? 0 : s.IntuneProfiles.Count, profileProblems = 0;
                if (s != null) foreach (IntuneProfile p in s.IntuneProfiles) if (p.IsProblem) profileProblems++;
                Figure("Intune profiles", profiles, profiles == 0 ? "sign in to read them" : profileProblems > 0 ? Plural(profileProblems, "has a problem", "have problems") : "none with a problem", profileProblems > 0 ? 2 : 0, delegate { open(new OverviewLink("tab", "profiles", "")); });
                int apps = s == null ? 0 : s.Intune.Count;
                Figure("Apps and scripts", apps, o.Failed > 0 ? o.Failed + " failed" : "none failed", o.Failed > 0 ? 2 : 0, delegate { open(new OverviewLink("tab", "intune", "")); });
                Figure("MDM events", s == null ? 0 : s.Errors.Count, o.MdmErrors > 0 ? Plural(o.MdmErrors, "error", "errors") : "no errors", o.MdmErrors > 0 ? 1 : 0, delegate { open(new OverviewLink("tab", "events", "")); });
                int orphan = o.Orphans + o.Unmanaged;
                Figure("Orphans and unmanaged", orphan, Plural(o.Orphans, "orphan", "orphans") + ", " + o.Unmanaged + " unmanaged", orphan > 0 ? 1 : 0, delegate { open(new OverviewLink("filter", o.Orphans > 0 ? FindingKinds.Orphan : FindingKinds.Unmanaged, "")); });
            }
            int attentionCount = 0;
            foreach (OverviewCard c in o.Cards) if (IsAttention(c)) attentionCount += c.Rows.Count;
            if (attentionCount > 0)
            {
                attentionTitle = new SectionTitle("Needs attention");
                Add(attentionTitle);
                foreach (OverviewCard c in o.Cards)
                {
                    if (!IsAttention(c)) continue;
                    foreach (OverviewRow r in c.Rows)
                    {
                        AttentionCard a = new AttentionCard(r, open);
                        attention.Add(a);
                        Add(a);
                    }
                    if (c.More != null)
                    {
                        OverviewRow m = new OverviewRow();
                        m.Glyph = "folder";
                        m.Title = c.More.Text;
                        m.Link = new OverviewLink(c.More.Kind, c.More.Arg, "Open");
                        AttentionCard a = new AttentionCard(m, open);
                        attention.Add(a);
                        Add(a);
                    }
                }
            }
            bool chartAdded = false;
            foreach (OverviewCard c in o.Cards)
            {
                if (IsAttention(c)) continue;
                if (!chartAdded && c.Order > 150 && o.HasData)
                {
                    chartAdded = true;
                    AddChart(extra);
                }
                RowsCard rc = new RowsCard(c, open);
                panels.Add(rc);
                Add(rc);
            }
            if (!chartAdded && o.HasData) AddChart(extra);
            if (panels.Count > 0)
            {
                moreTitle = new SectionTitle("Device and history");
                Add(moreTitle);
                // The title is added last, but it is laid out before the cards.
            }
            shownOnce = true;
            Relayout();
        }

        void AddChart(OverviewExtra extra)
        {
            ChangesChart ch = new ChangesChart();
            ch.Empty = "The chart fills as PolicyVice saves reads. Turn on History of reads in Settings > Data and privacy.";
            ch.Show(extra == null ? null : extra.Days, extra == null ? DateTime.Today : extra.Today, !shownOnce);
            panels.Add(ch);
            Add(ch);
        }

        // The cards that need the eye first. Needs a look and profiles with problems.
        static bool IsAttention(OverviewCard c)
        {
            return c.Id == OverviewBuilder.NeedsLook || c.Order < 140;
        }
    }
}
