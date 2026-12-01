namespace PolicyVice
{
    using System;
    using System.Text;
    using System.Windows.Forms;

    // A problem in the status bar says it in one plain sentence. The Details link next to it opens the technical text.
    public sealed partial class MainForm
    {
        readonly FlatButton statusDetails = new FlatButton("Details", null);
        string statusProblem, statusTechnical;

        void BuildStatusDetails()
        {
            statusDetails.Compact = true;
            statusDetails.Quiet = true;
            statusDetails.AutoWidth();
            statusDetails.Height = Dpi.S(24);
            statusDetails.Dock = DockStyle.Right;
            statusDetails.Visible = false;
            statusDetails.Click += Safe.Wrap(delegate { ShowStatusDetails(); });
            themed.Add(statusDetails);
            statusBar.Controls.Add(statusDetails);
            Tip(statusDetails, "The technical text behind this message");
        }

        // Shows the sentence, and the Details link when there is technical text to read.
        void StatusProblem(string sentence, string technical)
        {
            statusLeft.Text = sentence;
            statusProblem = sentence;
            statusTechnical = technical;
            statusDetails.Visible = !string.IsNullOrEmpty(technical);
        }

        void ShowStatusDetails()
        {
            if (string.IsNullOrEmpty(statusTechnical)) return;
            using (ProblemDetailsDialog d = new ProblemDetailsDialog(theme, statusProblem, statusTechnical)) d.ShowDialog(this);
        }
    }

    public sealed class ProblemDetailsDialog : PageForm
    {
        public ProblemDetailsDialog(Theme t, string sentence, string technical) : base("Details", t)
        {
            Size = new System.Drawing.Size(Dpi.S(700), Dpi.S(460));
            Add(new SectionTitle("What PolicyVice says"));
            Add(new SettingRow(Glyphs3.Warning, sentence, null, null));
            Add(new SectionTitle("Technical text"));
            SettingRow row = new SettingRow(Glyphs.Info, "Status and error codes", technical, null);
            row.MonoDesc = true;
            Add(row);
            FlatButton copy = new FlatButton("Copy", Glyphs.Copy);
            copy.Dock = DockStyle.Left;
            copy.ApplyTheme(t);
            copy.Click += Safe.Wrap(delegate { copy.Text = Menus.Copy(sentence + "\r\n\r\n" + technical) ? "Copied" : "Clipboard busy"; });
            footer.Controls.Add(copy);
        }
    }
}
