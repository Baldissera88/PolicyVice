namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.IO;
    using System.Windows.Forms;

    // One card of the Reports page: a title, a sentence, the reason when it is off, and a button.
    public sealed class ReportCardView : FlatControl, IMeasured
    {
        public readonly ReportCardDef Def;
        readonly FlatButton button;
        string reason;
        public event Action<string> Run;

        public ReportCardView(ReportCardDef def)
        {
            Def = def;
            button = new FlatButton(def.Button, null);
            button.Compact = true;
            button.AutoWidth();
            button.AccessibleName = def.Button + " " + def.Title;
            button.Click += Safe.Wrap(delegate { if (Run != null) Run(Def.Id); });
            Controls.Add(button);
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            AccessibleName = def.Title;
        }

        public string Reason
        {
            get { return reason; }
            set
            {
                if (reason == value) return;
                reason = value;
                button.Enabled = value == null;
                Invalidate();
                PerformLayout();
            }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            button.ApplyTheme(t);
        }

        int Pad { get { return Dpi.S(16); } }

        int TextH(int width)
        {
            return Draw.WrapHeight(Def.Text, Fonts.Ui, Math.Max(40, width - Pad * 2));
        }

        int ReasonH(int width)
        {
            return string.IsNullOrEmpty(reason) ? 0 : Draw.WrapHeight(reason, Fonts.Small, Math.Max(40, width - Pad * 2)) + Dpi.S(6);
        }

        public int Measure(int width)
        {
            return Pad + Fonts.UiSemibold.Height + Dpi.S(6) + TextH(width) + ReasonH(width) + Dpi.S(12) + button.Height + Pad;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (button == null) return;
            button.Location = new Point(Pad, Math.Max(0, Height - Pad - button.Height));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            Draw.Card(g, new Rectangle(0, 0, Width, Height), T);
            int w = Width - Pad * 2;
            int y = Pad;
            Draw.Text(g, Def.Title, Fonts.UiSemibold, new Rectangle(Pad, y, w, Fonts.UiSemibold.Height + 2), T.Text, Draw.Line);
            y += Fonts.UiSemibold.Height + Dpi.S(6);
            int th = TextH(Width);
            Draw.Text(g, Def.Text, Fonts.Ui, new Rectangle(Pad, y, w, th), T.Text2, Draw.Wrap);
            y += th;
            if (!string.IsNullOrEmpty(reason))
                Draw.Text(g, reason, Fonts.Small, new Rectangle(Pad, y + Dpi.S(4), w, ReasonH(Width)), T.WarnFg, Draw.Wrap);
        }
    }

    // The Reports page of the new layout: cards that call the exports the classic window has. It has no data of its own.
    public sealed class ReportsPage : Panel, IThemed
    {
        readonly List<ReportCardView> cards = new List<ReportCardView>();
        readonly SectionTitle title = new SectionTitle("Reports and files");
        readonly Panel col = new Panel();
        int lastWidth;
        public event Action<string> Run;

        public ReportsPage()
        {
            AutoScroll = true;
            DoubleBuffered = true;
            Visible = false;
            Dock = DockStyle.Fill;
            AccessibleName = "Reports";
            Controls.Add(col);
            col.Controls.Add(title);
            foreach (ReportCardDef d in ReportCards.All)
            {
                ReportCardView c = new ReportCardView(d);
                c.Run += delegate (string id) { if (Run != null) Run(id); };
                cards.Add(c);
                col.Controls.Add(c);
            }
            Resize += delegate { if (Width != lastWidth) Relayout(); };
        }

        public void ApplyTheme(Theme t)
        {
            BackColor = col.BackColor = t.Bg;
            title.ApplyTheme(t);
            foreach (ReportCardView c in cards) c.ApplyTheme(t);
            Invalidate(true);
        }

        // hasData: something is read. thisPc: it is this PC. collectReady: Collect diagnostics exists in this build.
        public void SetState(bool hasData, bool thisPc, bool collectReady)
        {
            foreach (ReportCardView c in cards) c.Reason = ReportCards.Reason(c.Def.Id, hasData, thisPc, collectReady);
            Relayout();
        }

        public void Relayout()
        {
            lastWidth = Width;
            int pad = Dpi.S(8);
            int w = Math.Max(Dpi.S(240), Width - pad * 2 - SystemInformation.VerticalScrollBarWidth);
            int gap = Dpi.S(10);
            int cols = w >= Dpi.S(1060) ? 3 : w >= Dpi.S(640) ? 2 : 1;
            int colW = (w - gap * (cols - 1)) / cols;
            int y = Dpi.S(4);
            col.SuspendLayout();
            title.SetBounds(0, y, w, title.Height);
            y += title.Height + Dpi.S(6);
            for (int row = 0; row * cols < cards.Count; row++)
            {
                int h = 0;
                for (int k = row * cols; k < Math.Min(cards.Count, row * cols + cols); k++) h = Math.Max(h, cards[k].Measure(colW));
                for (int k = row * cols; k < Math.Min(cards.Count, row * cols + cols); k++) cards[k].SetBounds((k - row * cols) * (colW + gap), y, colW, h);
                y += h + gap;
            }
            col.ResumeLayout(true);
            col.SetBounds(pad, AutoScrollPosition.Y, w, y + Dpi.S(16));
            AutoScrollMinSize = new Size(0, y + Dpi.S(16));
            foreach (ReportCardView c in cards) c.Invalidate();
        }
    }

    // The Reports page and what its cards do.
    public sealed partial class MainForm
    {
        ReportsPage reportsPage;
        bool reportsShown;

        void BuildReportsPage()
        {
            reportsPage = new ReportsPage();
            reportsPage.Run += delegate (string id) { Safe.Run(delegate { RunReport(id); }); };
            content.Controls.Add(reportsPage);
            themed.Add(reportsPage);
        }

        // Whether Collect diagnostics can start from this window (the form itself says why not, when it cannot read).
        bool CollectReady
        {
            get { return true; }
        }

        bool collectOpen;

        void UpdateReportsPage()
        {
            if (reportsPage == null) return;
            reportsPage.SetState(snap != null, IsThisPc, CollectReady);
        }

        void RunReport(string id)
        {
            switch (id)
            {
                case ReportCards.Device: ExportDeviceReport(); break;
                case ReportCards.Html: ExportHtml(); break;
                case ReportCards.Csv: ExportCsv(); break;
                case ReportCards.Snapshot: SaveSnapshot(); break;
                case ReportCards.Ticket: CopyTicketForDevice(); break;
                case ReportCards.Collect: RunCollectDiagnostics(); break;
            }
        }

        void ExportCsv()
        {
            if (snap == null) return;
            string p = SaveDialog("CSV file|*.csv", FileName("csv"));
            if (p == null) return;
            try { Report.Csv(snap, p); Usage.Count("export_csv"); Status("Saved " + Path.GetFileName(p)); }
            catch (Exception ex) { Fail(ex); }
        }

        // Opens Collect diagnostics. Updates wait while it runs.
        internal void RunCollectDiagnostics()
        {
            if (collectOpen) return;
            collectOpen = true;
            Func<bool> oldHold = Updater.Hold;
            Updater.Hold = delegate { return true; };
            Usage.Count("collect_diagnostics");
            try
            {
                string why = DiagnosticsPack.UnavailableReason(remote != null, snapFile != null, false);
                using (CollectDiagnosticsForm f = new CollectDiagnosticsForm(theme, snapFile == null && remote == null && !demo ? snap : null, why))
                {
                    f.Demo = demo;
                    f.OpenLogs = delegate (string[] logs) { try { OpenInLogViceAt(logs, null, null); return true; } catch (Exception) { return false; } };
                    f.ShowDialog(this);
                }
            }
            finally
            {
                Updater.Hold = oldHold;
                collectOpen = false;
            }
        }
    }
}
