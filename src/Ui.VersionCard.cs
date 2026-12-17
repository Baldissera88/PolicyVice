namespace PolicyVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The version card at the top of the Start page: the installed version, the answer of the update check in a pill, and the
    // buttons. It draws a VersionStatus and decides nothing itself. This file and VersionStatus.cs are the whole card, and the
    // same two files are in every Vice app. It uses the card, the pill and the buttons of the Vice look.
    public sealed class VersionCard : Panel, IThemed, IMeasured
    {
        Theme T = Theme.Light();
        VersionStatus status = new VersionStatus();
        readonly FlatButton bUpdate, bNews, bCheck;

        public event Action UpdateClicked, WhatsNewClicked, CheckClicked;

        public VersionCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.Grouping;
            bUpdate = new FlatButton(VersionStatus.UpdateText, null);
            bUpdate.Primary = true;
            bUpdate.Compact = true;
            bUpdate.AutoWidth();
            bUpdate.Click += Safe.Wrap(delegate { if (UpdateClicked != null) UpdateClicked(); });
            bNews = new FlatButton(VersionStatus.WhatsNewText, null);
            bNews.Compact = true;
            bNews.AutoWidth();
            bNews.Click += Safe.Wrap(delegate { if (WhatsNewClicked != null) WhatsNewClicked(); });
            bCheck = new FlatButton(VersionStatus.CheckNowText, null);
            bCheck.Compact = true;
            bCheck.AutoWidth();
            bCheck.Click += Safe.Wrap(delegate { if (CheckClicked != null) CheckClicked(); });
            Controls.Add(bUpdate);
            Controls.Add(bNews);
            Controls.Add(bCheck);
            Show(status);
        }

        public VersionStatus Status { get { return status; } }

        // The height can change with the text, so the page that holds the card lays itself out again after Show.
        public void Show(VersionStatus s)
        {
            status = s ?? new VersionStatus();
            bUpdate.Visible = status.ShowUpdate;
            bNews.Visible = status.ShowWhatsNew;
            bCheck.Text = status.CheckText;
            bCheck.Enabled = status.CheckEnabled;
            AccessibleName = status.Installed + ". " + status.Headline + (string.IsNullOrEmpty(status.Detail) ? "" : ". " + status.Detail);
            PerformLayout();
            Invalidate();
        }

        public void ApplyTheme(Theme t)
        {
            T = t;
            BackColor = t.Card;
            bUpdate.ApplyTheme(t);
            bNews.ApplyTheme(t);
            bCheck.ApplyTheme(t);
            Invalidate();
        }

        int Pad { get { return Dpi.S(16); } }

        int ButtonsW
        {
            get
            {
                int w = bCheck.Width;
                if (bUpdate.Visible) w += bUpdate.Width + Dpi.S(8);
                if (bNews.Visible) w += bNews.Width + Dpi.S(8);
                return w;
            }
        }

        // The buttons sit beside the text when the card is wide enough, and under it when it is not.
        bool Below(int width)
        {
            return width < Dpi.S(420) + ButtonsW;
        }

        int TextW(int width)
        {
            return Math.Max(Dpi.S(120), width - Pad * 2 - (Below(width) ? 0 : ButtonsW + Dpi.S(12)));
        }

        int PillW(int width)
        {
            return Math.Min(TextW(width), Draw.Measure(status.Headline, Fonts.SmallSemibold).Width + Dpi.S(18));
        }

        int PillH { get { return Fonts.SmallSemibold.Height + Dpi.S(6); } }

        int DetailH(int width)
        {
            return string.IsNullOrEmpty(status.Detail) ? 0 : Math.Min(Fonts.Small.Height * 2 + Dpi.S(2), Draw.WrapHeight(status.Detail, Fonts.Small, TextW(width)));
        }

        public int Measure(int width)
        {
            int h = Dpi.S(14) + Fonts.UiSemibold.Height + Dpi.S(8) + PillH;
            int d = DetailH(width);
            if (d > 0) h += Dpi.S(6) + d;
            h += Dpi.S(14);
            if (Below(width)) h += Dpi.S(6) + bCheck.Height;
            else h = Math.Max(h, bCheck.Height + Dpi.S(28));
            return h;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (bCheck == null) return;
            FlatButton[] order = new FlatButton[] { bUpdate, bNews, bCheck };
            if (Below(Width))
            {
                int x = Pad, y = Height - Dpi.S(14) - bCheck.Height;
                foreach (FlatButton b in order) if (b.Visible) { b.Location = new Point(x, y); x += b.Width + Dpi.S(8); }
            }
            else
            {
                int x = Width - Pad;
                for (int i = order.Length - 1; i >= 0; i--)
                    if (order[i].Visible) { x -= order[i].Width; order[i].Location = new Point(x, (Height - order[i].Height) / 2); x -= Dpi.S(8); }
            }
        }

        void Pill(out Color fg, out Color bg)
        {
            switch (status.Tone)
            {
                case 1: fg = T.WarnFg; bg = T.WarnBg; break;
                case 2: fg = T.ErrFg; bg = T.ErrBg; break;
                case 3: fg = T.OkFg; bg = Theme.Mix(T.Card, T.OkFg, 0.16f); break;
                case 4: fg = T.Accent; bg = T.AccentSoft; break;
                default: fg = T.Text2; bg = T.CardAlt; break;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Draw.Card(g, ClientRectangle, T);
            int tw = TextW(Width);
            int y = Dpi.S(14);
            Draw.Text(g, status.Installed, Fonts.UiSemibold, new Rectangle(Pad, y, tw, Fonts.UiSemibold.Height), T.Text, Draw.Line);
            y += Fonts.UiSemibold.Height + Dpi.S(8);
            Color fg, bg;
            Pill(out fg, out bg);
            Rectangle pr = new Rectangle(Pad, y, PillW(Width), PillH);
            Shapes.Fill(g, pr, pr.Height / 2f, bg);
            Draw.Text(g, status.Headline, Fonts.SmallSemibold, pr, fg, Draw.Line | TextFormatFlags.HorizontalCenter);
            int dh = DetailH(Width);
            if (dh > 0) Draw.Text(g, status.Detail, Fonts.Small, new Rectangle(Pad, y + PillH + Dpi.S(6), tw, dh), T.Text3, Draw.Wrap | TextFormatFlags.EndEllipsis);
        }
    }
}
