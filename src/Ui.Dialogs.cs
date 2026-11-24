namespace PolicyVice
{
    using System;
    using System.Text;
    using System.Windows.Forms;

    public sealed class AboutDialog : PageForm
    {
        public AboutDialog(Theme t) : base("About PolicyVice", t)
        {
            AboutHero hero = new AboutHero();
            hero.Version = "Version " + AppInfo.Version;
            hero.Detail = "Built " + Program.BuildDate;
            hero.Developer = AppInfo.Developer;
            hero.Blurb = "Shows what policy is set on a Windows device, who set it, and why it failed or disappeared: MDM (Intune) policy, ingested ADMX, Group Policy, the policy registry and Intune apps and scripts. A companion to LogVice, PxeVice and TrackVice.";
            hero.License = "Released under the MIT license.";
            Add(hero);
            Add(new SectionTitle("Command line"));
            KeyTable cli = new KeyTable(true, Cli.Help);
            Add(cli);
            Add(new SettingRow(Glyphs.Info, "Exit codes", "0 when done, 1 on an error, and 2 when /snapshot, /report or /csv found conflicts, errors, orphans or unmanaged values. Use Start-Process with -Wait -PassThru in PowerShell.", null));
            Add(new SectionTitle("Keyboard shortcuts"));
            Add(new KeyTable(false,
                new string[] { "F5", "Read the device again" },
                new string[] { "Ctrl+F", "Search settings" },
                new string[] { "Ctrl+K", "Look up a setting in the built-in catalog" },
                new string[] { "Ctrl+S", "Save a snapshot" },
                new string[] { "Ctrl+E", "Export an HTML report" },
                new string[] { "Ctrl+C", "Copy the selected row" },
                new string[] { "Ctrl+1 to Ctrl+9", "The first nine tabs, Overview first. Ctrl+0 is the tenth" },
                new string[] { "Alt+Left, Alt+Right", "Back and forward between tabs and selected settings. The mouse side buttons do the same" },
                new string[] { "Ctrl+,", "Settings" },
                new string[] { "F1", "This page" },
                new string[] { "Esc", "Clear the search, or close this page" }));
            Add(new SectionTitle("Privacy"));
            Add(new SettingRow(Glyphs.Shield, "PolicyVice only reads", "It writes nothing to the device except its own settings in " + Prefs.Location + " and the files you save. Sync is the one exception: it starts the MDM sync tasks that Windows itself created for each Intune enrollment. With the Entra sign-in it reads from Microsoft Graph with four read-only permissions and changes nothing in Intune.", null));

            FlatButton bCopy = new FlatButton("Copy details", Glyphs.Copy);
            bCopy.Dock = DockStyle.Left;
            bCopy.ApplyTheme(t);
            bCopy.Click += Safe.Wrap(delegate
            {
                StringBuilder b = new StringBuilder();
                b.Append("PolicyVice ").Append(AppInfo.Version).Append(" (built ").Append(Program.BuildDate).Append(") by ").Append(AppInfo.Developer).Append("\r\n");
                b.Append("Windows: ").Append(Program.OsVersion()).Append("\r\n");
                b.Append(".NET: ").Append(Environment.Version).Append(Environment.Is64BitProcess ? ", 64-bit" : ", 32-bit").Append("\r\n");
                b.Append("Administrator: ").Append(Program.IsAdmin ? "yes" : "no").Append("\r\n");
                b.Append("Program: ").Append(Program.Location).Append("\r\n\r\n").Append(cli.AsText());
                bCopy.Text = Menus.Copy(b.ToString()) ? "Copied" : "Clipboard busy";
            });
            footer.Controls.Add(bCopy);
        }
    }
}
