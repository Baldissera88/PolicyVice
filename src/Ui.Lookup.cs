namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Look up a setting: search the built-in Policy CSP catalog by name, area, CSP URI, Group Policy name or words in the
    // description. The right side shows what the setting is and whether this device has it. Nothing is read from Intune or the device.
    public sealed class LookupDialog : Form
    {
        // The key of a setting on this device that the user asked to open, or null.
        public string OpenKey;

        readonly Theme theme;
        readonly Snapshot snap;
        readonly CspCatalog catalog;
        readonly TextBox box = new TextBox();
        readonly Label count = new Label();
        readonly Table<CspEntry> table = new Table<CspEntry>();
        readonly RichTextBox detail = new RichTextBox();
        readonly Panel top = new Panel();
        readonly Panel left = new Panel();
        readonly Panel right = new Panel();
        readonly Panel footer = new Panel();
        readonly FlatButton bClose = new FlatButton("Close", null);
        readonly FlatButton bCopy = new FlatButton("Copy", Glyphs.Copy);
        readonly FlatButton bOpen = new FlatButton("Show on the Settings tab", null);
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

        public LookupDialog(Theme t, Snapshot snapshot, string query)
        {
            theme = t;
            snap = snapshot;
            catalog = CspCatalog.Embedded();
            Text = "Look up a setting";
            Font = Fonts.Ui;
            Icon = Program.AppIcon();
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            KeyPreview = true;
            Size = new Size(Dpi.S(1040), Dpi.S(660));
            MinimumSize = new Size(Dpi.S(640), Dpi.S(420));
            BackColor = t.Bg;
            ForeColor = t.Text;

            top.Dock = DockStyle.Top;
            top.Height = Dpi.S(56);
            top.Padding = new Padding(Dpi.S(16), Dpi.S(12), Dpi.S(16), Dpi.S(6));
            box.Font = Fonts.Ui;
            box.BorderStyle = BorderStyle.FixedSingle;
            box.Dock = DockStyle.Left;
            box.Width = Dpi.S(420);
            count.Dock = DockStyle.Fill;
            count.TextAlign = ContentAlignment.MiddleLeft;
            count.Padding = new Padding(Dpi.S(12), 0, 0, 0);
            top.Controls.Add(count);
            top.Controls.Add(box);
            HandleCreated += delegate { MainForm.Cue(box, "A name, an area, a CSP URI or a Group Policy name"); };

            table.Col("Setting", 220, delegate (CspEntry e) { return e.Name; }).Fill = true;
            table.Col("Area", 120, delegate (CspEntry e) { return e.Area; }).Fill = true;
            table.Col("Set here", 84, delegate (CspEntry e) { return snap == null ? "" : Lookup.OnDevice(snap, e).Count > 0 ? "Yes" : ""; });
            table.EmptyText = "Type a name, an area, a CSP URI or a Group Policy name.";
            table.SelectionChanged += delegate { ShowEntry(table.Current); };
            left.Dock = DockStyle.Left;
            left.Width = Dpi.S(430);
            left.Padding = new Padding(Dpi.S(16), 0, Dpi.S(6), Dpi.S(8));
            Panel card = new Panel();
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(1);
            card.BackColor = t.Divider;
            table.Grid.Dock = DockStyle.Fill;
            card.Controls.Add(table.Grid);
            left.Controls.Add(card);

            detail.ReadOnly = true;
            detail.BorderStyle = BorderStyle.None;
            detail.DetectUrls = false;
            detail.ScrollBars = RichTextBoxScrollBars.Vertical;
            detail.Dock = DockStyle.Fill;
            right.Dock = DockStyle.Fill;
            right.Padding = new Padding(Dpi.S(6), 0, Dpi.S(16), Dpi.S(8));
            Panel dcard = new Panel();
            dcard.Dock = DockStyle.Fill;
            dcard.Padding = new Padding(1);
            dcard.BackColor = t.Divider;
            dcard.Controls.Add(detail);
            right.Controls.Add(dcard);

            footer.Dock = DockStyle.Bottom;
            footer.Height = Dpi.S(56);
            footer.Padding = new Padding(Dpi.S(16), Dpi.S(10), Dpi.S(16), Dpi.S(10));
            bClose.Primary = true;
            bClose.Width = Dpi.S(96);
            bClose.Dock = DockStyle.Right;
            bClose.Click += delegate { Close(); };
            bCopy.AutoWidth();
            bCopy.Dock = DockStyle.Left;
            bCopy.Click += Safe.Wrap(delegate { Menus.Copy(Lookup.Text(table.Current, snap)); });
            bOpen.AutoWidth();
            bOpen.Width += Dpi.S(8);
            bOpen.Dock = DockStyle.Left;
            bOpen.Click += Safe.Wrap(delegate { OpenOnDevice(); });
            footer.Controls.Add(bOpen);
            footer.Controls.Add(bCopy);
            footer.Controls.Add(bClose);

            Controls.Add(right);
            Controls.Add(left);
            Controls.Add(top);
            Controls.Add(footer);
            right.BringToFront();

            timer.Interval = 200;
            timer.Tick += Safe.Wrap(delegate { timer.Stop(); Search(); });
            box.TextChanged += delegate { timer.Stop(); timer.Start(); };
            box.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down) { e.Handled = true; table.Grid.Focus(); }
            };
            Colorize(t);
            HandleCreated += delegate { Draw.TitleBar(Handle, theme); };
            DialogFit.Keep(this);
            ActiveControl = box;
            if (!string.IsNullOrEmpty(query)) box.Text = query;
            Search();
        }

        void Colorize(Theme t)
        {
            foreach (Control c in new Control[] { top, left, right, footer }) c.BackColor = t.Bg;
            box.BackColor = t.Field;
            box.ForeColor = t.Text;
            count.ForeColor = t.Text3;
            count.BackColor = t.Bg;
            detail.BackColor = t.Card;
            detail.ForeColor = t.Text;
            table.ApplyTheme(t);
            bClose.ApplyTheme(t);
            bCopy.ApplyTheme(t);
            bOpen.ApplyTheme(t);
        }

        void Search()
        {
            string q = box.Text.Trim();
            List<CspEntry> list = q.Length == 0 ? new List<CspEntry>() : catalog.Search(q, Lookup.MaxResults);
            table.SetRows(list);
            count.Text = q.Length == 0 ? "The catalog has " + catalog.Count + " settings." : list.Count == 0 ? "Nothing found." : list.Count == Lookup.MaxResults ? "The first " + list.Count + " matches." : list.Count + (list.Count == 1 ? " match." : " matches.");
            if (list.Count > 0 && table.Current == null) table.Select(list[0]);
            ShowEntry(table.Current);
        }

        void ShowEntry(CspEntry e)
        {
            RichTextBox r = detail;
            r.SuspendLayout();
            r.Clear();
            r.SelectionIndent = Dpi.S(12);
            r.SelectionRightIndent = Dpi.S(8);
            bCopy.Enabled = e != null;
            bOpen.Visible = false;
            if (e == null)
            {
                r.SelectionColor = theme.Text3;
                r.AppendText("\nSearch above. The catalog is built into PolicyVice, from Microsoft's Policy CSP documentation. It does not need a sign-in.");
                r.ResumeLayout();
                return;
            }
            r.AppendText("\n");
            r.SelectionFont = Fonts.Title;
            r.SelectionColor = theme.Text;
            r.AppendText((string.IsNullOrEmpty(e.FriendlyName) ? e.Name : e.FriendlyName) + "\n");
            List<PolicySetting> here = Lookup.OnDevice(snap, e);
            r.SelectionFont = Fonts.UiSemibold;
            r.SelectionColor = here.Count > 0 ? theme.OkFg : theme.Text3;
            r.AppendText(here.Count > 0 ? "On this device  " : "This device  ");
            r.SelectionFont = Fonts.Ui;
            r.SelectionColor = theme.Text;
            r.AppendText(Lookup.OnDeviceText(snap, e) + "\n");
            foreach (KeyValuePair<string, string> f in Lookup.Fields(e))
            {
                if (f.Key == "Description")
                {
                    r.SelectionFont = Fonts.UiSemibold;
                    r.SelectionColor = theme.Text;
                    r.AppendText("\nDescription\n");
                    r.SelectionFont = Fonts.Ui;
                    r.SelectionColor = theme.Text2;
                    r.AppendText(f.Value + "\n");
                    continue;
                }
                r.SelectionFont = Fonts.Small;
                r.SelectionColor = theme.Text3;
                r.AppendText(f.Key + "\n");
                r.SelectionFont = f.Key == "CSP URI" || f.Key == "Name" || f.Key == "Registry" || f.Key == "Values" ? Fonts.Mono : Fonts.Ui;
                r.SelectionColor = theme.Text;
                r.AppendText(f.Value + "\n");
            }
            r.SelectionStart = 0;
            r.ScrollToCaret();
            r.ResumeLayout();
            bOpen.Visible = here.Count > 0;
        }

        void OpenOnDevice()
        {
            List<PolicySetting> here = Lookup.OnDevice(snap, table.Current);
            if (here.Count == 0) return;
            OpenKey = here[0].Key;
            Close();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
