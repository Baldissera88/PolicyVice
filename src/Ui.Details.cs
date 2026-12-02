namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Text;
    using System.Windows.Forms;

    // The details pane of a setting, an app or script, an event, a change or a profile. It says what happened, the likely
    // reason and what to do, then shows the facts and puts the evidence in a box. Build it with Reset, the item methods and Done.
    // Tones: 0 plain, 1 amber, 2 red, 3 green, 4 grey.
    public sealed class DetailView : Panel, IThemed
    {
        enum Kind { Title, Section, Story, Kv, Line, Para, Evidence, Empty }

        sealed class Item
        {
            public Kind Kind;
            public string A = "", B = "", C = "";
            public int Tone;
            public bool Mono;
            public int Y, H;
        }

        // Draws the page and scrolls it. The scrollbar is a slim bar in the colours of the theme.
        sealed class Canvas : Control
        {
            readonly DetailView owner;
            int dragFrom, dragStartY;
            bool dragging, overBar;

            public Canvas(DetailView o)
            {
                owner = o;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaint(PaintEventArgs e) { owner.PaintAll(e.Graphics); }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                owner.ScrollBy(-e.Delta * Dpi.S(48) / 120);
                base.OnMouseWheel(e);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                Rectangle t = owner.Thumb();
                if (e.Button == MouseButtons.Left && !t.IsEmpty && e.X >= Width - Dpi.S(14))
                {
                    if (t.Contains(e.Location)) { dragging = true; dragFrom = e.Y; dragStartY = owner.scrollY; }
                    else owner.ScrollBy(e.Y < t.Y ? -Height * 3 / 4 : Height * 3 / 4);
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (dragging)
                {
                    int track = Math.Max(1, Height - owner.Thumb().Height);
                    owner.ScrollTo(dragStartY + (int)((long)(e.Y - dragFrom) * (owner.total - Height) / track));
                    return;
                }
                bool on = !owner.Thumb().IsEmpty && e.X >= Width - Dpi.S(14);
                if (on != overBar) { overBar = on; Invalidate(); }
            }

            protected override void OnMouseUp(MouseEventArgs e) { dragging = false; base.OnMouseUp(e); }
            protected override void OnMouseLeave(EventArgs e) { overBar = false; Invalidate(); base.OnMouseLeave(e); }
            public bool Hot { get { return overBar || dragging; } }
        }

        Theme T = Theme.Light();
        readonly List<Item> items = new List<Item>();
        readonly StringBuilder plain = new StringBuilder();
        readonly Canvas canvas;
        readonly Panel bar = new Panel();
        readonly Panel scroller = new Panel();
        int scrollY;
        readonly FlatButton bCopy = new FlatButton("Copy details", null);
        readonly FlatButton bLog = new FlatButton("Open in LogVice", null);
        Action logAction;
        int total;

        public DetailView()
        {
            DoubleBuffered = true;
            scroller.Dock = DockStyle.Fill;
            canvas = new Canvas(this);
            canvas.Dock = DockStyle.Fill;
            scroller.Controls.Add(canvas);
            canvas.Resize += delegate { Relayout(); };
            bar.Dock = DockStyle.Bottom;
            bar.Height = Dpi.S(48);
            bar.Padding = new Padding(Dpi.S(12), Dpi.S(8), Dpi.S(12), Dpi.S(8));
            bCopy.Dock = DockStyle.Left;
            bCopy.Click += Safe.Wrap(delegate { Menus.Copy(PlainText); });
            bLog.Dock = DockStyle.Right;
            bLog.Click += Safe.Wrap(delegate { if (logAction != null) logAction(); });
            bLog.Visible = false;
            bar.Controls.Add(bLog);
            bar.Controls.Add(bCopy);
            Controls.Add(scroller);
            Controls.Add(bar);
        }

        public string PlainText
        {
            get { return plain.ToString().Trim(); }
        }

        public void ApplyTheme(Theme t)
        {
            T = t;
            BackColor = t.Card;
            scroller.BackColor = t.Card;
            bar.BackColor = t.Card;
            bCopy.ApplyTheme(t);
            bLog.ApplyTheme(t);
            Relayout();
        }

        // Starts a new page. The Copy details button stays; Open in LogVice shows only when SetLogVice is given an action.
        public void Reset()
        {
            items.Clear();
            plain.Length = 0;
            logAction = null;
        }

        public void SetLogVice(Action open)
        {
            logAction = open;
        }

        void Add(Kind k, string a, string b, string c, int tone, bool mono)
        {
            Item i = new Item();
            i.Kind = k;
            i.A = a ?? "";
            i.B = b ?? "";
            i.C = c ?? "";
            i.Tone = tone;
            i.Mono = mono;
            items.Add(i);
        }

        // The heading with a pill for the state (such as Failed) and a line of facts under it.
        public void Title(string text, string pill, int tone, string sub)
        {
            Add(Kind.Title, text, pill, sub, tone, false);
            plain.Append(text).Append("\r\n");
            if (!string.IsNullOrEmpty(pill)) plain.Append(pill).Append(string.IsNullOrEmpty(sub) ? "" : " · " + sub).Append("\r\n");
            else if (!string.IsNullOrEmpty(sub)) plain.Append(sub).Append("\r\n");
        }

        public void Section(string text)
        {
            Add(Kind.Section, text, null, null, 0, false);
            plain.Append("\r\n").Append(text).Append("\r\n");
        }

        // A short paragraph with a label above it and a bar in the tone at its left: "What happened", "Likely why", "What to do".
        public void Story(string label, string text, int tone)
        {
            if (string.IsNullOrEmpty(text)) return;
            Add(Kind.Story, label, text, null, tone, false);
            plain.Append(label).Append(": ").Append(text).Append("\r\n");
        }

        public void Kv(string label, string value, bool mono)
        {
            if (string.IsNullOrEmpty(value)) return;
            Add(Kind.Kv, label, value, null, 0, mono);
            plain.Append(label).Append(": ").Append(value.Replace("\r\n", " ").Replace("\n", " ")).Append("\r\n");
        }

        public void Line(string tag, int tone, string text)
        {
            Add(Kind.Line, tag, text, null, tone, false);
            plain.Append(tag).Append("  ").Append(text).Append("\r\n");
        }

        public void Para(string text, int tone)
        {
            if (string.IsNullOrEmpty(text)) return;
            Add(Kind.Para, text, null, null, tone, false);
            plain.Append(text.Trim()).Append("\r\n");
        }

        // The raw text the pane is based on, in a box, in the monospace font.
        public void Evidence(string label, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Add(Kind.Evidence, label, text.Trim(), null, 0, true);
            plain.Append("\r\n").Append(label).Append(":\r\n").Append(text.Trim()).Append("\r\n");
        }

        public void Empty(string text)
        {
            Add(Kind.Empty, text, null, null, 4, false);
            plain.Append(text).Append("\r\n");
        }

        public void Done()
        {
            bool has = items.Count > 0 && items[0].Kind != Kind.Empty;
            bCopy.Visible = has;
            bLog.Visible = logAction != null && has;
            bar.Visible = has;
            scrollY = 0;
            Relayout();
        }

        Color ToneColor(int tone)
        {
            switch (tone)
            {
                case 1: return T.WarnFg;
                case 2: return T.ErrFg;
                case 3: return T.OkFg;
                case 4: return T.Text3;
                case 5: return T.Accent;
                default: return T.Text;
            }
        }

        const TextFormatFlags WrapFlags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.Left | TextFormatFlags.Top;

        static int Wrapped(string s, Font f, int w)
        {
            if (string.IsNullOrEmpty(s) || w <= 0) return f.Height;
            return Math.Max(f.Height, TextRenderer.MeasureText(s, f, new Size(w, int.MaxValue), WrapFlags).Height);
        }

        // Breaks lines of monospace text that are wider than the box, such as a long registry path, which word wrapping
        // cannot break because it has no spaces. It breaks after a backslash, a space or a comma when it can.
        static string WrapMono(string text, Font f, int width)
        {
            if (string.IsNullOrEmpty(text) || width <= 0) return text;
            int ten = TextRenderer.MeasureText("MMMMMMMMMM", f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            int max = Math.Max(16, width * 10 / Math.Max(1, ten) - 1);
            StringBuilder b = new StringBuilder();
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            for (int n = 0; n < lines.Length; n++)
            {
                if (n > 0) b.Append("\r\n");
                string line = lines[n];
                while (line.Length > max)
                {
                    int cut = -1;
                    for (int k = max; k > max / 2; k--)
                    {
                        char c = line[k - 1];
                        if (c == '\\' || c == ' ' || c == ',' || c == '/' || c == '-') { cut = k; break; }
                    }
                    if (cut < 0) cut = max;
                    b.Append(line.Substring(0, cut).TrimEnd()).Append("\r\n");
                    // The continuation is indented by two spaces only, so each pass makes the line shorter.
                    line = "  " + line.Substring(cut).TrimStart();
                    if (line.Trim().Length == 0) { line = ""; break; }
                }
                b.Append(line);
            }
            return b.ToString();
        }

        int PadX { get { return Dpi.S(16); } }
        int KvLabelW { get { return Dpi.S(96); } }

        bool relaying;

        void Relayout()
        {
            if (relaying) return;
            relaying = true;
            try
            {
                int w = Math.Max(Dpi.S(120), canvas.Width);
                Measure(w);
                // A scrollbar takes some width, so the page is measured again without it.
                if (total > canvas.Height) Measure(Math.Max(Dpi.S(120), w - Dpi.S(12)));
                ClampScroll();
                canvas.Invalidate();
            }
            finally { relaying = false; }
        }

        void ClampScroll()
        {
            int max = Math.Max(0, total - canvas.Height);
            if (scrollY > max) scrollY = max;
            if (scrollY < 0) scrollY = 0;
        }

        void ScrollTo(int y)
        {
            int old = scrollY;
            scrollY = y;
            ClampScroll();
            if (old != scrollY) canvas.Invalidate();
        }

        void ScrollBy(int dy) { ScrollTo(scrollY + dy); }

        // The scrollbar thumb in canvas coordinates, or an empty rectangle when the page fits.
        Rectangle Thumb()
        {
            int h = canvas.Height;
            if (total <= h || h < Dpi.S(40)) return Rectangle.Empty;
            int th = Math.Max(Dpi.S(28), (int)((long)h * h / total));
            int y = (int)((long)scrollY * (h - th) / Math.Max(1, total - h));
            return new Rectangle(canvas.Width - Dpi.S(10), y, Dpi.S(6), th);
        }

        void PaintAll(Graphics g)
        {
            ClampScroll();
            // The page is moved by shifting each item, not with a transform: Windows draws text with GDI
            // (TextRenderer), which ignores a Graphics transform, so text and boxes would scroll apart.
            foreach (Item i in items) i.Y -= scrollY;
            try { PaintItems(g); }
            finally { foreach (Item i in items) i.Y += scrollY; }
            Rectangle t = Thumb();
            if (!t.IsEmpty)
            {
                Color c = canvas.Hot ? T.Text3 : Theme.Mix(T.Card, T.Text3, 0.55f);
                Shapes.Fill(g, t, Dpi.S(3), c);
            }
        }

        void Measure(int w)
        {
            int cw = w - PadX * 2;
            int y = Dpi.S(14);
            foreach (Item i in items)
            {
                i.Y = y;
                int h;
                switch (i.Kind)
                {
                    case Kind.Title:
                        h = Wrapped(i.A, Fonts.Title, cw);
                        if (!string.IsNullOrEmpty(i.B) || !string.IsNullOrEmpty(i.C)) h += Dpi.S(8) + Dpi.S(22);
                        h += Dpi.S(12);
                        break;
                    case Kind.Section:
                        h = Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(4);
                        break;
                    case Kind.Story:
                        h = Fonts.Small.Height + Dpi.S(2) + Wrapped(i.B, Fonts.Ui, cw - Dpi.S(14)) + Dpi.S(12);
                        break;
                    case Kind.Kv:
                        h = Math.Max(Fonts.Small.Height, Wrapped(i.B, i.Mono ? Fonts.Mono : Fonts.Ui, cw - KvLabelW)) + Dpi.S(8);
                        break;
                    case Kind.Line:
                        int tw = Draw.Measure(i.A, Fonts.UiSemibold).Width + Dpi.S(10);
                        h = Wrapped(i.B, Fonts.Ui, Math.Max(Dpi.S(60), cw - tw)) + Dpi.S(6);
                        break;
                    case Kind.Evidence:
                        i.C = WrapMono(i.B, Fonts.MonoSmall, cw - Dpi.S(24));
                        h = Dpi.S(10) + Fonts.Small.Height + Dpi.S(4) + Wrapped(i.C, Fonts.MonoSmall, cw - Dpi.S(24)) + Dpi.S(12) + Dpi.S(6);
                        break;
                    case Kind.Empty:
                        h = Wrapped(i.A, Fonts.Ui, cw) + Dpi.S(8);
                        break;
                    default:
                        h = Wrapped(i.A, Fonts.Ui, cw) + Dpi.S(8);
                        break;
                }
                i.H = h;
                y += h;
            }
            total = y + Dpi.S(12);
        }

        void PaintItems(Graphics g)
        {
            g.Clear(T.Card);
            g.ResetClip();
            int w = canvas.Width - (total > canvas.Height ? Dpi.S(12) : 0);
            int cw = w - PadX * 2;
            foreach (Item i in items)
            {
                if (i.Y + i.H < 0 || i.Y > canvas.Height) continue;
                switch (i.Kind)
                {
                    case Kind.Title: PaintTitle(g, i, cw); break;
                    case Kind.Section:
                        Draw.Text(g, i.A, Fonts.UiSemibold, new Rectangle(PadX, i.Y + Dpi.S(14), cw, Fonts.UiSemibold.Height), T.Text, Draw.Line);
                        break;
                    case Kind.Story: PaintStory(g, i, cw); break;
                    case Kind.Kv:
                        Draw.Text(g, i.A, Fonts.Small, new Rectangle(PadX, i.Y + Dpi.S(1), KvLabelW - Dpi.S(6), Fonts.Small.Height + 2), T.Text3, Draw.Line);
                        Draw.Text(g, i.B, i.Mono ? Fonts.Mono : Fonts.Ui, new Rectangle(PadX + KvLabelW, i.Y, cw - KvLabelW, i.H), T.Text, WrapFlags);
                        break;
                    case Kind.Line:
                        int tw = Draw.Measure(i.A, Fonts.UiSemibold).Width + Dpi.S(10);
                        Draw.Text(g, i.A, Fonts.UiSemibold, new Rectangle(PadX, i.Y, tw, Fonts.Ui.Height + 2), ToneColor(i.Tone), Draw.Line);
                        Draw.Text(g, i.B, Fonts.Ui, new Rectangle(PadX + tw, i.Y, Math.Max(Dpi.S(60), cw - tw), i.H), T.Text2, WrapFlags);
                        break;
                    case Kind.Para:
                        Draw.Text(g, i.A, Fonts.Ui, new Rectangle(PadX, i.Y, cw, i.H), i.Tone == 0 ? T.Text2 : ToneColor(i.Tone), WrapFlags);
                        break;
                    case Kind.Evidence: PaintEvidence(g, i, cw); break;
                    case Kind.Empty:
                        Draw.Text(g, i.A, Fonts.Ui, new Rectangle(PadX, i.Y, cw, i.H), T.Text3, WrapFlags);
                        break;
                }
            }
        }

        void PaintTitle(Graphics g, Item i, int cw)
        {
            int th = Wrapped(i.A, Fonts.Title, cw);
            Draw.Text(g, i.A, Fonts.Title, new Rectangle(PadX, i.Y, cw, th), T.Text, WrapFlags);
            int y = i.Y + th + Dpi.S(8);
            int x = PadX;
            if (!string.IsNullOrEmpty(i.B))
            {
                Size ps = Draw.Measure(i.B, Fonts.SmallSemibold);
                Rectangle pr = new Rectangle(x, y, Math.Min(cw, ps.Width + Dpi.S(18)), Dpi.S(22));
                Color fg = ToneColor(i.Tone), bg = i.Tone == 2 ? T.ErrBg : i.Tone == 1 ? T.WarnBg : i.Tone == 3 ? Theme.Mix(T.Card, T.OkFg, 0.16f) : i.Tone == 5 ? T.AccentSoft : T.CardAlt;
                if (i.Tone == 0 || i.Tone == 4) fg = T.Text2;
                Shapes.Fill(g, pr, pr.Height / 2f, bg);
                Draw.Text(g, i.B, Fonts.SmallSemibold, pr, fg, Draw.Line | TextFormatFlags.HorizontalCenter);
                x += pr.Width + Dpi.S(10);
            }
            if (!string.IsNullOrEmpty(i.C))
                Draw.Text(g, i.C, Fonts.Small, new Rectangle(x, y, Math.Max(0, PadX + cw - x), Dpi.S(22)), T.Text3, Draw.Line);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, PadX, i.Y + i.H - Dpi.S(4), PadX + cw, i.Y + i.H - Dpi.S(4));
        }

        void PaintStory(Graphics g, Item i, int cw)
        {
            Color bar = i.Tone == 0 ? T.Divider : ToneColor(i.Tone);
            Shapes.Fill(g, new RectangleF(PadX, i.Y + 2, Dpi.S(3), i.H - Dpi.S(12)), Dpi.S(1.5f), bar);
            int x = PadX + Dpi.S(14);
            Draw.Text(g, i.A, Fonts.SmallSemibold, new Rectangle(x, i.Y, cw - Dpi.S(14), Fonts.Small.Height + 2), i.Tone == 0 ? T.Text3 : bar, Draw.Line);
            Draw.Text(g, i.B, Fonts.Ui, new Rectangle(x, i.Y + Fonts.Small.Height + Dpi.S(2), cw - Dpi.S(14), i.H), T.Text, WrapFlags);
        }

        void PaintEvidence(Graphics g, Item i, int cw)
        {
            Rectangle r = new Rectangle(PadX, i.Y + Dpi.S(2), cw, i.H - Dpi.S(6));
            RectangleF rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f);
            Shapes.Fill(g, rf, Dpi.S(8), T.IsDark ? T.Bg : T.CardAlt);
            Shapes.Stroke(g, rf, Dpi.S(8), T.Divider, 1f);
            Draw.Text(g, i.A, Fonts.SmallSemibold, new Rectangle(r.X + Dpi.S(12), r.Y + Dpi.S(8), r.Width - Dpi.S(24), Fonts.Small.Height + 2), T.Text3, Draw.Line);
            Draw.Text(g, string.IsNullOrEmpty(i.C) ? i.B : i.C, Fonts.MonoSmall, new Rectangle(r.X + Dpi.S(12), r.Y + Dpi.S(8) + Fonts.Small.Height + Dpi.S(4), r.Width - Dpi.S(24), r.Height), T.Text, WrapFlags);
        }
    }
}
