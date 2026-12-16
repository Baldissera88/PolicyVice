namespace PolicyVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // A themed dialog with footer buttons, for the usage data windows.
    public class FooterForm : PageForm
    {
        public FooterForm(string title, Theme t) : base(title, t)
        {
        }

        // Docked from the right, after Close: the first one given ends up next to Close.
        protected FlatButton AddFooterButton(string text, bool primary, Action click)
        {
            FlatButton b = new FlatButton(text, null);
            b.Primary = primary;
            b.AutoWidth();
            b.Width = Math.Max(b.Width + Dpi.S(8), Dpi.S(110));
            b.Dock = DockStyle.Right;
            b.ApplyTheme(theme);
            b.Click += Safe.Wrap(delegate { click(); });
            Panel gap = new Panel();
            gap.Width = Dpi.S(8);
            gap.Dock = DockStyle.Right;
            footer.Controls.Add(gap);
            footer.Controls.Add(b);
            gap.BringToFront();
            b.BringToFront();
            return b;
        }
    }

    // The question, asked once: send anonymous usage data, or not. Closing the window is No thanks.
    public sealed class UsageAskForm : FooterForm
    {
        public bool TurnOn;

        public UsageAskForm(Theme t) : base(UsageText.Title, t)
        {
            Size = new Size(Dpi.S(760), Dpi.S(500));
            Add(new SectionTitle("Send anonymous usage data?"));
            Add(new SettingRow(Glyphs.Info, "Why PolicyVice asks", UsageText.Why, null));
            Add(new SettingRow(Glyphs.Shield, "What is sent, and what never is", UsageText.What, null));
            Add(new SettingRow(Glyphs2.Settings, "Off until you say yes", "This question comes once. " + UsageText.Off, null));
            bClose.Text = "No thanks";
            bClose.Primary = false;
            AddFooterButton("Turn on", true, delegate { TurnOn = true; DialogResult = DialogResult.OK; Close(); });
            AddFooterButton("What is sent", false, delegate { using (UsageForm f = new UsageForm(theme, Usage.Data, Usage.ShotDemo ? UsageData.SampleId : null)) f.ShowDialog(this); });
        }
    }

    // Settings > What is sent: the exact text of the next message, and the install ID.
    public sealed class UsageForm : FooterForm
    {
        readonly string json;
        FlatButton copyButton;

        public UsageForm(Theme t, UsageData data, string sampleId) : base("What usage data holds", t)
        {
            Size = new Size(Dpi.S(1000), Dpi.S(760));
            string id;
            bool today;
            json = data.Preview(DateTime.UtcNow, out id, out today);
            if (sampleId != null) id = sampleId;
            bool on = data.IsOn || sampleId != null;
            Add(new SectionTitle("What is sent"));
            Add(new SettingRow(Glyphs.Info, "Why PolicyVice asks", UsageText.Why, null));
            SettingRow idRow = new SettingRow(Glyphs.Shield, "Your anonymous install ID", on
                ? "A random number made when you turned usage data on. It is not made from anything on this PC, and it is deleted when you turn usage data off."
                : "Usage data is off, so there is no ID. A random one is made when you turn it on. The text below uses an empty one as an example.", null);
            idRow.Value = on ? id : "none";
            Add(idRow);
            Add(new SectionTitle(today ? "The message for today, as it would be sent tomorrow" : "The next message, exactly as it is sent"));
            SettingRow msg = new SettingRow(Glyphs.Log, "The message", json, null);
            msg.MonoDesc = true;
            Add(msg);
            Add(new SectionTitle("Details"));
            Add(new SettingRow(Glyphs.Shield, "What is sent, and what never is", UsageText.What + " Nothing is sent from a screenshot run or the demo, on the command line, as SYSTEM, in Windows PE, during Windows setup or the ESP, or while a task sequence runs.", null));
            Add(new SettingRow(Glyphs.Info, "To the author of PolicyVice, over HTTPS", on
                ? UsageText.Where + " Sent once a day, 20 seconds after PolicyVice starts, for each earlier day that has not been sent. A crash is sent at the next start. If sending fails, PolicyVice tries again at the next start and drops days older than " + UsageData.KeepDays + " days."
                : "Nothing is sent while usage data is off. The counts above are empty because nothing is counted.", null));
            copyButton = AddFooterButton("Copy the text", false, delegate { copyButton.Text = Menus.Copy(json) ? "Copied" : "Clipboard busy"; });
        }
    }

    // The usage data side of the main window.
    public sealed partial class MainForm
    {
        // Starts usage data for this run, and asks the question once when nobody has decided. Gate: never in a screenshot run and never
        // where UpdateGate says no (SYSTEM, Windows PE, setup, a task sequence). The command line never gets here.
        void StartUsage()
        {
            Usage.Gate = delegate { return UpdateGate.UsageReason(UpdateContextNow()); };
            Usage.ThemeName = delegate { return Theme.SavedName(); };
            Usage.InstallType = delegate { return Updater.IsInstalled(Program.Location) ? "msi" : "exe"; };
            FormClosed += delegate { Usage.Exit(); };
            Usage.Start(Program.Start.Shot != null, demo);
            if (Program.Start.Shot != null) return;
            if (demo) Usage.Count("demo");
            if (demo || !Usage.CanAsk) return;
            System.Windows.Forms.Timer ask = new System.Windows.Forms.Timer();
            ask.Interval = 4000;
            ask.Tick += Safe.Wrap(delegate
            {
                ask.Stop();
                ask.Dispose();
                if (IsDisposed || !Usage.CanAsk || Form.ActiveForm != this) return;
                using (UsageAskForm f = new UsageAskForm(theme))
                {
                    f.ShowDialog(this);
                    Usage.Data.SetOn(f.TurnOn);
                    if (f.TurnOn) Usage.Count("starts");
                }
            });
            ask.Start();
        }

        // Screenshots of usage data: the question, and What is sent with made-up counts and a made-up install ID.
        internal Form ShotUsage()
        {
            Usage.ShotDemo = true;
            if (Program.Start.Page == "usage-ask") return new UsageAskForm(theme);
            MemorySettingStore store = new MemorySettingStore();
            store.Set(UsageData.StateKey, "on");
            store.Set(UsageData.IdKey, "7b0c1e52-3f8a-4d19-9a64-5e2d8c01b7f3");
            store.Set(UsageData.PendingKey, "2026-12-14:starts=2;read_local=5;snapshot_save=1;export_report=1;open_logvice=3;open_trackvice=1;settings=2");
            UsageData u = new UsageData(store, Usage.Info, delegate { return new DateTime(2026, 12, 15, 9, 30, 0); });
            u.Policy = delegate { return false; };
            u.Env = delegate
            {
                UsageEnvironment e = new UsageEnvironment();
                e.Version = AppInfo.Version;
                e.WindowsBuild = "26100";
                e.WindowsVersion = "24H2";
                e.DotNetRelease = "533320";
                e.Theme = "dark";
                e.Language = "en-US";
                e.InstallType = "msi";
                return e;
            };
            return new UsageForm(theme, u, null);
        }
    }
}
