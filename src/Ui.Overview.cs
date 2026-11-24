namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The home page: what the device looks like, what needs a look, and where to go next. It draws the cards of an
    // OverviewData, so a new card is a new OverviewCard and needs nothing here.
    public sealed class OverviewView : Panel, IThemed
    {
        Theme theme;
        readonly List<Control> items = new List<Control>();
        readonly Panel col = new Panel();

        public OverviewView()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            col.Location = new Point(0, 0);
            Controls.Add(col);
            Resize += delegate { Relayout(); };
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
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
            col.ResumeLayout(false);
        }

        public void Relayout()
        {
            int pad = Dpi.S(8);
            int w = Math.Max(Dpi.S(240), ClientSize.Width - pad * 2 - SystemInformation.VerticalScrollBarWidth);
            int y = Dpi.S(4);
            col.SuspendLayout();
            foreach (Control c in items)
            {
                IMeasured m = c as IMeasured;
                int h = m != null ? m.Measure(w) : c.Height;
                if (c is SectionTitle && y > Dpi.S(8)) y += Dpi.S(10);
                c.SetBounds(0, y, w, h);
                y += h + (c is SectionTitle ? Dpi.S(2) : Dpi.S(6));
            }
            col.ResumeLayout(true);
            col.SetBounds(pad, AutoScrollPosition.Y, w, y + Dpi.S(16));
            AutoScrollMinSize = new Size(0, y + Dpi.S(16));
            foreach (Control c in items) c.Invalidate();
        }

        FlatButton Small(string text, Action click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Compact = true;
            b.AutoWidth();
            b.Width += Dpi.S(8);
            b.Click += Safe.Wrap(delegate { click(); });
            return b;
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

        // Shows the page again. open takes the link of a row.
        public void Fill(OverviewData o, Action<OverviewLink> open)
        {
            Clear();
            SettingRow head = new SettingRow(o.HasData && o.NeedAttention == 0 ? Glyphs3.Accept : Glyphs3.Warning, o.Headline, o.Lead, null);
            if (o.Errors + o.Failed > 0)
            {
                head.Danger = true;
                head.RiskTag = (o.Errors > 0 ? o.Errors + (o.Errors == 1 ? " error" : " errors") : "") + (o.Errors > 0 && o.Failed > 0 ? ", " : "") + (o.Failed > 0 ? o.Failed + " failed" : "");
            }
            else if (o.HasData && o.NeedAttention > 0) head.Warn = true;
            Add(head);
            foreach (OverviewCard c in o.Cards)
            {
                Add(new SectionTitle(c.Title));
                foreach (OverviewRow r in c.Rows) Add(Row(r, open));
                if (c.More != null)
                {
                    OverviewLink more = c.More;
                    Add(new SettingRow(Glyphs2.Folder, more.Text, null, new ButtonStrip(Small("Open", delegate { open(more); }))));
                }
            }
            Relayout();
        }

        SettingRow Row(OverviewRow r, Action<OverviewLink> open)
        {
            Control accessory = null;
            if (r.Link != null)
            {
                OverviewLink link = r.Link;
                accessory = new ButtonStrip(Small(link.Text, delegate { open(link); }));
            }
            SettingRow row = new SettingRow(GlyphFor(r.Glyph), r.Title, r.Detail, accessory);
            if (r.Level >= 2) { row.Danger = true; row.RiskTag = r.Tag; }
            else if (r.Level == 1) { row.Warn = true; row.RiskTag = r.Tag; }
            else if (accessory == null) row.Value = r.Tag;
            return row;
        }
    }
}
