namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Reflection;
    using System.Text;
    using System.Windows.Forms;

    public interface IThemed
    {
        void ApplyTheme(Theme t);
    }

    // Catches exceptions from event handlers and reports them in the window instead of failing.
    public static class Safe
    {
        public static Action<Exception> Reporter;
        public static Action<string> Status;

        public static void Report(Exception ex)
        {
            try { if (Reporter != null && ex != null) Reporter(ex); } catch (Exception) { }
        }

        public static void Say(string text)
        {
            try { if (Status != null) Status(text); } catch (Exception) { }
        }

        public static EventHandler Wrap(EventHandler h)
        {
            return delegate (object s, EventArgs e)
            {
                try { h(s, e); }
                catch (Exception ex) { Report(ex); }
            };
        }

        public static void Run(Action a)
        {
            try { a(); }
            catch (Exception ex) { Report(ex); }
        }
    }

    public static class Menus
    {
        public static ContextMenuStrip New(Theme t)
        {
            ContextMenuStrip m = new ContextMenuStrip();
            Prepare(m, t);
            return m;
        }

        public static void Prepare(ContextMenuStrip m, Theme t)
        {
            m.Items.Clear();
            m.Renderer = new ToolStripProfessionalRenderer(new MenuColors(t));
            m.BackColor = t.Card;
            m.ForeColor = t.Text;
            m.Font = Fonts.Ui;
            m.ShowImageMargin = false;
        }

        public static ToolStripMenuItem Add(ContextMenuStrip m, string text, EventHandler click)
        {
            ToolStripMenuItem i = new ToolStripMenuItem(text, null, Safe.Wrap(click));
            i.ForeColor = m.ForeColor;
            i.Padding = new Padding(Dpi.S(4), Dpi.S(3), Dpi.S(4), Dpi.S(3));
            m.Items.Add(i);
            return i;
        }

        public static void Separator(ContextMenuStrip m)
        {
            if (m.Items.Count > 0 && !(m.Items[m.Items.Count - 1] is ToolStripSeparator)) m.Items.Add(new ToolStripSeparator());
        }

        public static bool Copy(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            try
            {
                Clipboard.SetText(text);
                Safe.Say("Copied to the clipboard.");
                return true;
            }
            catch (Exception)
            {
                Safe.Say("The clipboard is busy. Try again.");
                return false;
            }
        }
    }

    // A slim bar that slides while PolicyVice reads the device.
    public sealed class BusyBar : FlatControl
    {
        readonly Timer timer = new Timer();
        float pos;
        bool running;

        public BusyBar()
        {
            Height = Dpi.S(3);
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            timer.Interval = 30;
            timer.Tick += delegate
            {
                pos += 0.012f;
                if (pos > 1.2f) pos = -0.3f;
                Invalidate();
            };
        }

        public bool Running
        {
            get { return running; }
            set
            {
                if (running == value) return;
                running = value;
                pos = -0.3f;
                if (value) timer.Start(); else timer.Stop();
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            if (!running) return;
            int w = Math.Max(Dpi.S(60), Width / 4);
            int x = (int)(pos * Width);
            using (SolidBrush b = new SolidBrush(T.Accent)) g.FillRectangle(b, x, 0, w, Height);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    static class Shapes
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            return Fixed(r, rad * Theme.CornerScale);
        }

        // A rounded rectangle whatever the theme.
        public static GraphicsPath Fixed(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2;
            if (d <= 0 || r.Width < d || r.Height < d)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Fill(Graphics g, RectangleF r, float rad, Color c)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Round(r, rad))
            using (SolidBrush b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void Stroke(Graphics g, RectangleF r, float rad, Color c, float w)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Round(r, rad))
            using (Pen pen = new Pen(c, w)) g.DrawPath(pen, p);
        }
    }

    public class FlatControl : Control, IThemed
    {
        protected Theme T = Theme.Light();
        protected bool hover, down;

        public FlatControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Font = Fonts.Ui;
        }

        public virtual void ApplyTheme(Theme t)
        {
            T = t;
            Theme.CornerScale = t.Corners;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    }

    public sealed class FlatButton : FlatControl
    {
        public string Glyph;
        public bool Primary;
        public bool Checked;
        public bool Compact;
        // No hairline at rest, for the buttons of the header.
        public bool Quiet;

        public FlatButton(string text, string glyph)
        {
            Text = text;
            Glyph = glyph;
            Cursor = Cursors.Hand;
            Height = Dpi.S(32);
            TabStop = true;
            AutoWidth();
        }

        public void PerformClick()
        {
            OnClick(EventArgs.Empty);
        }

        public void AutoWidth()
        {
            int w = Dpi.S(Compact ? 10 : 14) * 2;
            if (!string.IsNullOrEmpty(Text)) w += TextRenderer.MeasureText(Text, Fonts.Ui).Width;
            if (HasGlyph) w += Dpi.S(string.IsNullOrEmpty(Text) ? 18 : 24);
            Width = Math.Max(w, Dpi.S(32));
        }

        bool HasGlyph
        {
            get { return Fonts.Icons != null && !string.IsNullOrEmpty(Glyph); }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            AutoWidth();
            Invalidate();
        }

        // 0 at rest, 1 under the pointer. Eases, so a button does not flip between the two.
        float glow;
        Tween glowTween;

        protected override void OnMouseEnter(EventArgs e) { Glow(1f); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Glow(0f); base.OnMouseLeave(e); }

        void Glow(float to)
        {
            if (glowTween == null) glowTween = new Tween(delegate { glow = glowTween.Value; Invalidate(); }, 140);
            glowTween.To(to);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && glowTween != null) glowTween.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fg = T.Text;
            float rad = Dpi.S(8);
            if (Primary)
            {
                Color fill = !Enabled ? T.Divider : down ? Theme.Mix(T.Accent, T.IsDark ? Color.Black : Color.White, 0.12f) : Theme.Mix(T.Accent, T.AccentHover, glow);
                Shapes.Fill(g, r, rad, fill);
                fg = Enabled ? T.OnAccent : T.Text3;
            }
            else
            {
                // A quiet button: a hairline at rest, a fill under the pointer. Compact ones have no line.
                Color bg = Checked ? T.AccentSoft : down ? T.Pressed : Theme.Mix(T.Card, T.Hover, glow);
                if (Checked || down || glow > 0.02f) Shapes.Fill(g, r, rad, Checked || down ? bg : Color.FromArgb((int)(255 * glow), T.Hover));
                if (Checked) Shapes.Stroke(g, r, rad, T.Accent, 1f);
                else if (!Quiet && Enabled) Shapes.Stroke(g, r, rad, Theme.Mix(T.Divider, T.Text3, glow * 0.6f), 1f);
                if (!Enabled) fg = T.Text3;
            }
            int x = Dpi.S(Compact ? 10 : 14);
            if (HasGlyph)
            {
                Rectangle gr = new Rectangle(x - Dpi.S(2), 0, Dpi.S(20), Height);
                TextRenderer.DrawText(g, Glyph, Fonts.Icons, gr, Checked && !Primary ? T.Accent : fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                x += Dpi.S(24);
            }
            if (!string.IsNullOrEmpty(Text))
            {
                Rectangle tr = new Rectangle(x, 0, Width - x, Height);
                if (!HasGlyph) tr = new Rectangle(0, 0, Width, Height);
                TextRenderer.DrawText(g, Text, Fonts.Ui, tr, fg, (HasGlyph ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
            if (Focused && ShowFocusCues) Shapes.Stroke(g, new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), rad, T.Accent, 1.5f);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // A clickable count that also works as a filter.
    public sealed class StatChip : FlatControl
    {
        public int Count;
        public string Label;
        public int Tone;
        public bool Selected;

        public StatChip(string label, int tone)
        {
            Label = label;
            Tone = tone;
            Cursor = Cursors.Hand;
            NaturalWidth = Math.Max(Dpi.S(124), TextRenderer.MeasureText(label, Fonts.Small).Width + Dpi.S(30));
            Size = new Size(NaturalWidth, Dpi.S(58));
        }

        // The width that fits the whole label. A narrow window makes the chip narrower.
        public readonly int NaturalWidth;

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Dpi.S(10);
            Shapes.Fill(g, r, rad, Selected ? T.AccentSoft : hover ? T.Hover : T.Card);
            Shapes.Stroke(g, r, rad, Selected ? T.Accent : hover ? T.Text3 : T.Divider, 1f);
            // The number keeps the text colour. A small dot says when the count is something to look at.
            Color dot = Count > 0 && Tone == 2 ? T.ErrFg : Count > 0 && Tone == 1 ? T.WarnFg : Color.Empty;
            int pad = Dpi.S(12);
            int lx = pad;
            if (!dot.IsEmpty)
            {
                int d = Dpi.S(6);
                Shapes.Fill(g, new RectangleF(pad, Dpi.S(11), d, d), d / 2f, dot);
                lx += d + Dpi.S(6);
            }
            TextRenderer.DrawText(g, Label, Fonts.Small, new Rectangle(lx, Dpi.S(7), Math.Max(0, Width - lx - Dpi.S(8)), Dpi.S(16)), T.Text3, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Count.ToString(), T.Num(Fonts.Title), new Rectangle(pad, Dpi.S(25), Math.Max(0, Width - pad), Dpi.S(28)), T.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    public sealed class TabStrip : FlatControl
    {
        readonly List<string> tabs = new List<string>();
        readonly List<Rectangle> hits = new List<Rectangle>();
        int selected, hot = -1;
        public event EventHandler SelectedChanged;
        // Gives a shorter name for a tab, used when the tabs do not fit in the window. When even the short names do not fit, the
        // strip scrolls to keep the selected tab in view.
        public Func<string, string> Short;

        public TabStrip()
        {
            Height = Dpi.S(38);
            Cursor = Cursors.Hand;
        }

        public void SetTabs(params string[] names)
        {
            tabs.Clear();
            tabs.AddRange(names);
            Invalidate();
        }

        public void SetText(int i, string text)
        {
            if (i >= 0 && i < tabs.Count && tabs[i] != text)
            {
                tabs[i] = text;
                Invalidate();
            }
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                if (value == selected) return;
                selected = value;
                Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        int Total(bool compact, int pad)
        {
            int total = Dpi.S(16);
            for (int i = 0; i < tabs.Count; i++) total += TextRenderer.MeasureText(TabName(i, compact), i == selected ? Fonts.UiSemibold : Fonts.Ui).Width + pad + Dpi.S(4);
            return total;
        }

        string TabName(int i, bool compact)
        {
            return compact && Short != null ? Short(tabs[i]) : tabs[i];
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
            List<Rectangle> rects = new List<Rectangle>();
            for (int i = 0; i < tabs.Count; i++)
            {
                Font f = i == selected ? Fonts.UiSemibold : Fonts.Ui;
                int w = TextRenderer.MeasureText(TabName(i, compact), f).Width + pad;
                rects.Add(new Rectangle(x, 0, w, Height));
                x += w + Dpi.S(4);
            }
            // Still too wide: shift so that the selected tab is in view.
            int shift = 0;
            if (x > Width && selected >= 0 && selected < rects.Count && rects[selected].Right > Width - Dpi.S(8))
                shift = Math.Min(rects[selected].Right - Width + Dpi.S(8), x - Width);
            for (int i = 0; i < tabs.Count; i++)
            {
                Font f = i == selected ? Fonts.UiSemibold : Fonts.Ui;
                Rectangle r = new Rectangle(rects[i].X - shift, 0, rects[i].Width, Height);
                hits.Add(r);
                if (i == hot && i != selected) Shapes.Fill(g, new RectangleF(r.X, Dpi.S(4), r.Width, Height - Dpi.S(10)), Dpi.S(5), T.Hover);
                TextRenderer.DrawText(g, TabName(i, compact), f, new Rectangle(r.X, 0, r.Width, Height - Dpi.S(4)), i == selected ? T.Text : T.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                if (i == selected) Shapes.Fill(g, new RectangleF(r.X + Dpi.S(10), Height - Dpi.S(5), r.Width - Dpi.S(20), Dpi.S(3)), Dpi.S(1.5f), T.Accent);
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
            for (int i = 0; i < hits.Count; i++) if (hits[i].Contains(e.Location)) Selected = i;
            base.OnMouseClick(e);
        }
    }

    static class Native
    {
        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        public static extern int SetWindowTheme(IntPtr hWnd, string appName, string idList);
    }

    public sealed class Column<T>
    {
        public string Header;
        public Func<T, string> Text;
        public int Width;
        public bool Fill;
        public bool Mono;
        // Draws the text as a small pill. Gives 0 for no pill, 1 amber, 2 red, 3 green, 4 the accent, 5 grey.
        public Func<T, int> Pill;

        public Column(string header, int width, Func<T, string> text)
        {
            Header = header;
            Width = width;
            Text = text;
        }
    }

    // A themed, virtual, sortable grid over a list.
    public sealed class Table<T> : IThemed where T : class
    {
        public readonly DataGridView Grid = new DataGridView();
        readonly List<Column<T>> columns = new List<Column<T>>();
        List<T> rows = new List<T>();
        int sortCol = -1;
        bool sortDesc;
        Theme theme = Theme.Light();
        public Func<T, Color> ForeColor;
        public event EventHandler SelectionChanged;
        // Adds the items for the selected row after Copy cell and Copy row.
        public Action<ContextMenuStrip, T> MenuExtras;
        // Shown in the grid when it has no rows.
        public string EmptyText;
        int menuCol = -1;

        public Table()
        {
            try
            {
                PropertyInfo db = typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (db != null) db.SetValue(Grid, true, null);
            }
            catch (Exception) { }
            Grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable;
            Grid.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.C)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    T r = Current;
                    if (r != null) Menus.Copy(RowText(r));
                }
            };
            Grid.CellMouseDown += delegate (object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button != MouseButtons.Right || e.RowIndex < 0 || e.RowIndex >= rows.Count || e.ColumnIndex < 0) return;
                menuCol = e.ColumnIndex;
                try { Grid.CurrentCell = Grid.Rows[e.RowIndex].Cells[e.ColumnIndex]; } catch (Exception) { }
            };
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Opening += delegate (object s, CancelEventArgs e)
            {
                try
                {
                    BuildMenu(menu);
                    if (menu.Items.Count == 0) e.Cancel = true;
                }
                catch (Exception ex)
                {
                    e.Cancel = true;
                    Safe.Report(ex);
                }
            };
            Grid.ContextMenuStrip = menu;
            Grid.Paint += delegate (object s, PaintEventArgs e)
            {
                if (rows.Count > 0 || string.IsNullOrEmpty(EmptyText)) return;
                Rectangle r = new Rectangle(Dpi.S(24), Grid.ColumnHeadersHeight + Dpi.S(28), Math.Max(0, Grid.ClientSize.Width - Dpi.S(48)), Dpi.S(90));
                TextRenderer.DrawText(e.Graphics, EmptyText, Fonts.Ui, r, theme.Text3, TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            };
            Grid.VirtualMode = true;
            Grid.ReadOnly = true;
            Grid.AllowUserToAddRows = false;
            Grid.AllowUserToDeleteRows = false;
            Grid.AllowUserToResizeRows = false;
            Grid.AllowUserToOrderColumns = true;
            Grid.RowHeadersVisible = false;
            Grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            Grid.MultiSelect = false;
            Grid.BorderStyle = BorderStyle.None;
            Grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            Grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            Grid.EnableHeadersVisualStyles = false;
            Grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            Grid.ColumnHeadersHeight = Dpi.S(32);
            Grid.RowTemplate.Height = Dpi.S(32);
            Grid.Dock = DockStyle.Fill;
            Grid.StandardTab = true;
            Grid.ShowCellToolTips = true;
            Grid.CellValueNeeded += delegate (object s, DataGridViewCellValueEventArgs e)
            {
                e.Value = Short(Cell(e.RowIndex, e.ColumnIndex), 300);
            };
            Grid.CellToolTipTextNeeded += delegate (object s, DataGridViewCellToolTipTextNeededEventArgs e)
            {
                string v = Cell(e.RowIndex, e.ColumnIndex);
                if (v != null && v.Length > 40) e.ToolTipText = Txt.Short(v, 1000);
            };
            Grid.CellPainting += PaintCell;
            Grid.CellFormatting += delegate (object s, DataGridViewCellFormattingEventArgs e)
            {
                if (ForeColor == null || e.RowIndex < 0 || e.RowIndex >= rows.Count) return;
                try
                {
                    Color c = ForeColor(rows[e.RowIndex]);
                    if (!c.IsEmpty)
                    {
                        e.CellStyle.ForeColor = c;
                        e.CellStyle.SelectionForeColor = c;
                    }
                }
                catch (Exception) { }
            };
            Grid.ColumnHeaderMouseClick += delegate (object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                try
                {
                    T keep = Current;
                    if (sortCol == e.ColumnIndex) sortDesc = !sortDesc;
                    else { sortCol = e.ColumnIndex; sortDesc = false; }
                    Sort();
                    for (int i = 0; i < Grid.Columns.Count; i++)
                        Grid.Columns[i].HeaderCell.SortGlyphDirection = i == sortCol ? (sortDesc ? SortOrder.Descending : SortOrder.Ascending) : SortOrder.None;
                    Grid.Invalidate();
                    Select(keep);
                }
                catch (Exception ex) { Safe.Report(ex); }
            };
            Grid.SelectionChanged += delegate { RaiseSelection(); };
            Grid.DataError += delegate (object s, DataGridViewDataErrorEventArgs e) { e.ThrowException = false; };
        }

        int FirstVisible()
        {
            DataGridViewColumn c = Grid.Columns.GetFirstColumn(DataGridViewElementStates.Visible);
            return c == null ? -1 : c.Index;
        }

        // The pills, and a bar at the left of the selected row. Everything else is the grid's own painting.
        void PaintCell(object sender, DataGridViewCellPaintingEventArgs e)
        {
            try
            {
                if (e.RowIndex < 0 || e.RowIndex >= rows.Count || e.ColumnIndex < 0 || e.ColumnIndex >= columns.Count) return;
                Column<T> col = columns[e.ColumnIndex];
                bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
                bool bar = selected && e.ColumnIndex == FirstVisible();
                int tone = 0;
                string text = null;
                if (col.Pill != null)
                {
                    text = Cell(e.RowIndex, e.ColumnIndex);
                    if (text.Length > 0) tone = col.Pill(rows[e.RowIndex]);
                }
                if (tone == 0 && !bar) return;
                Graphics g = e.Graphics;
                if (tone == 0)
                {
                    e.Paint(e.ClipBounds, DataGridViewPaintParts.All);
                }
                else
                {
                    e.Paint(e.ClipBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border | DataGridViewPaintParts.SelectionBackground);
                    Color fg, bg;
                    Pill(tone, out fg, out bg);
                    Size ts = TextRenderer.MeasureText(text, Fonts.SmallSemibold, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                    int w = Math.Min(e.CellBounds.Width - Dpi.S(10), ts.Width + Dpi.S(16));
                    int h = ts.Height + Dpi.S(4);
                    Rectangle pr = new Rectangle(e.CellBounds.X + Dpi.S(6), e.CellBounds.Y + (e.CellBounds.Height - h) / 2, Math.Max(Dpi.S(20), w), h);
                    Shapes.Fill(g, pr, pr.Height / 2f, bg);
                    TextRenderer.DrawText(g, text, Fonts.SmallSemibold, pr, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                }
                if (bar)
                {
                    using (SolidBrush b = new SolidBrush(theme.Accent)) g.FillRectangle(b, e.CellBounds.X, e.CellBounds.Y + Dpi.S(5), Dpi.S(3), e.CellBounds.Height - Dpi.S(10));
                }
                e.Handled = true;
            }
            catch (Exception) { }
        }

        void Pill(int tone, out Color fg, out Color bg)
        {
            switch (tone)
            {
                case 1: fg = theme.WarnFg; bg = theme.WarnBg; break;
                case 2: fg = theme.ErrFg; bg = theme.ErrBg; break;
                case 3: fg = theme.OkFg; bg = Theme.Mix(theme.Card, theme.OkFg, 0.16f); break;
                case 4: fg = theme.Accent; bg = theme.AccentSoft; break;
                default: fg = theme.Text2; bg = theme.CardAlt; break;
            }
        }

        void GridHandle(object sender, EventArgs e) { ThemeScrollbars(); }

        void RaiseSelection()
        {
            try { if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty); }
            catch (Exception ex) { Safe.Report(ex); }
        }

        string Cell(int row, int col)
        {
            if (row < 0 || row >= rows.Count || col < 0 || col >= columns.Count) return "";
            try { return columns[col].Text(rows[row]) ?? ""; }
            catch (Exception) { return ""; }
        }

        static string Short(string v, int max)
        {
            return string.IsNullOrEmpty(v) ? "" : Txt.Short(v, max);
        }

        // The row as tab-separated text, in the column order on screen.
        public string RowText(T r)
        {
            int i = rows.IndexOf(r);
            List<string> parts = new List<string>();
            foreach (DataGridViewColumn c in Ordered()) parts.Add(Cell(i, c.Index).Replace("\t", " ").Replace("\r", " ").Replace("\n", " "));
            return string.Join("\t", parts.ToArray());
        }

        List<DataGridViewColumn> Ordered()
        {
            List<DataGridViewColumn> list = new List<DataGridViewColumn>();
            foreach (DataGridViewColumn c in Grid.Columns) if (c.Visible) list.Add(c);
            list.Sort(delegate (DataGridViewColumn a, DataGridViewColumn b) { return a.DisplayIndex.CompareTo(b.DisplayIndex); });
            return list;
        }

        public string AllText()
        {
            StringBuilder b = new StringBuilder();
            List<string> head = new List<string>();
            foreach (DataGridViewColumn c in Ordered()) head.Add(c.HeaderText);
            b.Append(string.Join("\t", head.ToArray())).Append("\r\n");
            foreach (T r in rows) b.Append(RowText(r)).Append("\r\n");
            return b.ToString();
        }

        void BuildMenu(ContextMenuStrip m)
        {
            Menus.Prepare(m, theme);
            T row = Current;
            int col = menuCol >= 0 ? menuCol : Grid.CurrentCell != null ? Grid.CurrentCell.ColumnIndex : 0;
            menuCol = -1;
            if (row != null)
            {
                string cell = Cell(rows.IndexOf(row), col);
                Menus.Add(m, "Copy cell", delegate { Menus.Copy(cell); }).Enabled = cell.Length > 0;
                Menus.Add(m, "Copy row  (Ctrl+C)", delegate { Menus.Copy(RowText(row)); });
            }
            if (rows.Count > 0) Menus.Add(m, "Copy all rows", delegate { Menus.Copy(AllText()); });
            if (row != null && MenuExtras != null)
            {
                Menus.Separator(m);
                MenuExtras(m, row);
            }
            if (m.Items.Count > 0 && m.Items[m.Items.Count - 1] is ToolStripSeparator) m.Items.RemoveAt(m.Items.Count - 1);
        }

        public void Add(Column<T> c)
        {
            columns.Add(c);
            DataGridViewTextBoxColumn col = new DataGridViewTextBoxColumn();
            col.HeaderText = c.Header;
            col.SortMode = DataGridViewColumnSortMode.Programmatic;
            col.Width = Dpi.S(c.Width);
            col.MinimumWidth = Dpi.S(40);
            if (c.Fill)
            {
                col.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                col.FillWeight = c.Width;
            }
            if (c.Mono) col.DefaultCellStyle.Font = Fonts.Mono;
            Grid.Columns.Add(col);
        }

        public Column<T> Col(string header, int width, Func<T, string> text)
        {
            Column<T> c = new Column<T>(header, width, text);
            Add(c);
            return c;
        }

        public List<T> Rows
        {
            get { return rows; }
        }

        public void SetRows(List<T> list)
        {
            T keep = Current;
            rows = list ?? new List<T>();
            Sort();
            Grid.RowCount = 0;
            Grid.RowCount = rows.Count;
            Grid.Invalidate();
            if (keep != null && rows.Contains(keep)) Select(keep);
            else RaiseSelection();
        }

        void Sort()
        {
            if (sortCol < 0 || sortCol >= columns.Count) return;
            Func<T, string> f = columns[sortCol].Text;
            bool desc = sortDesc;
            List<KeyValuePair<string, T>> keyed = new List<KeyValuePair<string, T>>(rows.Count);
            foreach (T r in rows)
            {
                string k;
                try { k = f(r) ?? ""; } catch (Exception) { k = ""; }
                keyed.Add(new KeyValuePair<string, T>(k, r));
            }
            keyed.Sort(delegate (KeyValuePair<string, T> a, KeyValuePair<string, T> b)
            {
                int c = Natural(a.Key, b.Key);
                return desc ? -c : c;
            });
            rows = new List<T>(rows.Count);
            foreach (KeyValuePair<string, T> kv in keyed) rows.Add(kv.Value);
        }

        static int Natural(string a, string b)
        {
            double x, y;
            if (double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x) &&
                double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y)) return x.CompareTo(y);
            return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        }

        // The selected rows in list order, or the current row when none is selected.
        public List<T> SelectedItems
        {
            get
            {
                List<int> idx = new List<int>();
                foreach (DataGridViewRow r in Grid.SelectedRows) if (r.Index >= 0 && r.Index < rows.Count) idx.Add(r.Index);
                idx.Sort();
                List<T> list = new List<T>();
                foreach (int i in idx) list.Add(rows[i]);
                if (list.Count == 0 && Current != null) list.Add(Current);
                return list;
            }
        }

        public bool MultiSelect
        {
            get { return Grid.MultiSelect; }
            set { Grid.MultiSelect = value; }
        }

        public T Current
        {
            get
            {
                if (Grid.CurrentCell == null) return null;
                int i = Grid.CurrentCell.RowIndex;
                return i >= 0 && i < rows.Count ? rows[i] : null;
            }
        }

        public void Select(T item)
        {
            int i = item == null ? -1 : rows.IndexOf(item);
            if (i < 0 || Grid.ColumnCount == 0) return;
            try
            {
                int col = 0;
                while (col < Grid.ColumnCount - 1 && !Grid.Columns[col].Visible) col++;
                Grid.CurrentCell = Grid.Rows[i].Cells[col];
                if (i < Grid.FirstDisplayedScrollingRowIndex || i >= Grid.FirstDisplayedScrollingRowIndex + Grid.DisplayedRowCount(false))
                    Grid.FirstDisplayedScrollingRowIndex = Math.Max(0, i - 3);
            }
            catch (Exception) { }
        }

        // Scrollbars in the colours of the theme where Windows can do that (Windows 10 and later).
        void ThemeScrollbars()
        {
            try { if (Grid.IsHandleCreated) Native.SetWindowTheme(Grid.Handle, theme.IsDark ? "DarkMode_Explorer" : "Explorer", null); }
            catch (Exception) { }
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            Grid.HandleCreated -= GridHandle;
            Grid.HandleCreated += GridHandle;
            ThemeScrollbars();
            Grid.BackgroundColor = t.Card;
            Grid.GridColor = t.Divider;
            Grid.DefaultCellStyle.BackColor = t.Card;
            Grid.DefaultCellStyle.ForeColor = t.Text;
            Grid.DefaultCellStyle.SelectionBackColor = t.AccentSoft;
            Grid.DefaultCellStyle.SelectionForeColor = t.Text;
            Grid.DefaultCellStyle.Font = Fonts.Ui;
            Grid.DefaultCellStyle.Padding = new Padding(Dpi.S(6), 0, Dpi.S(4), 0);
            Grid.AlternatingRowsDefaultCellStyle.BackColor = t.Zebra;
            Grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = t.AccentSoft;
            Grid.ColumnHeadersDefaultCellStyle.BackColor = t.Header;
            Grid.ColumnHeadersDefaultCellStyle.ForeColor = t.Text2;
            Grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = t.Header;
            Grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = t.Text2;
            Grid.ColumnHeadersDefaultCellStyle.Font = Fonts.UiSemibold;
            Grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(Dpi.S(6), 0, Dpi.S(4), 0);
            Grid.Invalidate();
        }

        public Theme CurrentTheme
        {
            get { return theme; }
        }
    }
}
