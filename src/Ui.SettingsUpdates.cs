namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // The Updates and LogVice pages of Settings. Package B owns this file.
    public sealed partial class SettingsDialog
    {
        SettingRow logViceRow, checkRow;

        // Hook: more rows for the Updates page, or any page, made by SettingsDialog.Built.
        // Package B fills this.
        internal void AddUpdateRows(string page, List<Control> l)
        {
        }

        void BuildUpdates(List<Control> l)
        {
            Toggle checkUpdates = new Toggle();
            checkUpdates.On = Updater.CheckOn;
            checkUpdates.Changed += Safe.Wrap(delegate { Updater.CheckOn = checkUpdates.On; });
            Toggle installUpdates = new Toggle();
            installUpdates.On = Updater.InstallOn;
            installUpdates.Changed += Safe.Wrap(delegate { Updater.InstallOn = installUpdates.On; });
            FlatButton bNews = null;
            FlatButton bNow = SmallButton("Check now", delegate
            {
                if (Updater.CheckBlocked != null) { checkRow.Desc = Updater.CheckBlocked; Relayout(); return; }
                checkRow.Desc = "Asking GitHub\u2026";
                Relayout();
                Updater.CheckAsync(delegate (UpdateInfo r)
                {
                    try { BeginInvoke((MethodInvoker)delegate { checkRow.Desc = UpdateText(r); if (bNews != null) { bNews.Text = r.Newer ? "Install" : "Release page"; bNews.Invalidate(); } Relayout(); }); }
                    catch (Exception) { }
                });
            });
            // Install when a newer version is known, else the release page.
            bNews = SmallButton(Updater.Last != null && Updater.Last.Newer ? "Install" : "Release page", delegate
            {
                UpdateInfo r = Updater.Last;
                if (r == null || !r.Newer)
                {
                    try { System.Diagnostics.Process.Start(r != null && !string.IsNullOrEmpty(r.Url) ? r.Url : Updater.ReleasesUrl); }
                    catch (Exception) { }
                    return;
                }
                using (UpdateDialog d = new UpdateDialog(theme, r)) d.ShowDialog(this);
            });
            SettingRow check = new SettingRow(Glyphs3.Network, "Check for updates", Updater.PolicyBlocksCheck ? Updater.CheckBlocked : null, checkUpdates);
            l.Add(Bind("updatecheck", check));
            SettingRow inst = new SettingRow(Glyphs3.Play, "Install updates from PolicyVice", Updater.PolicyBlocksInstall ? Updater.InstallBlocked : null, installUpdates);
            l.Add(Bind("updateinstall", inst));
            if (Updater.PolicyBlocksCheck) checkUpdates.Enabled = false;
            if (Updater.PolicyBlocksInstall) installUpdates.Enabled = false;
            checkRow = new SettingRow(Glyphs.Info, "Version", "Version " + AppInfo.Version + ". " + LastCheckText(), new ButtonStrip(bNow, bNews));
            l.Add(Bind("version", checkRow));
            // What's new: the built-in change log, newest first.
            // The newest three versions, and a button for the rest.
            List<ChangelogSection> sections = Changelog.Sections();
            string news = Changelog.Text(sections, 3).Replace("\r\n", "\n").TrimEnd();
            if (news.Length == 0) news = "The change log is not part of this build.";
            SettingRow whats = null;
            FlatButton bAll = null;
            if (sections.Count > 3)
                bAll = SmallButton("Show all", delegate
                {
                    bool all = whats.Desc != news;
                    whats.Desc = all ? news : Changelog.Text(sections, int.MaxValue).Replace("\r\n", "\n").TrimEnd();
                    bAll.Text = all ? "Show all" : "Show fewer";
                    bAll.Invalidate();
                    Relayout();
                });
            whats = new SettingRow(Glyphs2.Calendar, "What's new", news, bAll == null ? null : new ButtonStrip(bAll));
            whats.MonoDesc = false;
            whats.AccessoryTop = true;
            l.Add(whats);
        }

        void BuildLogVice(List<Control> l)
        {
            FlatButton bBrowse = SmallButton("Browse", delegate { Browse(); });
            FlatButton bClear = SmallButton("Clear", delegate
            {
                Prefs.Set("LogVicePath", null);
                UpdateLogVice();
                RefreshMarks();
            });
            logViceRow = new SettingRow(Glyphs2.Folder, "LogVice", "", new ButtonStrip(bBrowse, bClear));
            l.Add(Bind("logvice", logViceRow));
            UpdateLogVice();
        }

        static string LastCheckText()
        {
            DateTime? last = Updater.LastChecked;
            if (Updater.CheckBlocked != null) return Updater.CheckBlocked;
            if (Updater.Last != null) return UpdateText(Updater.Last);
            return last.HasValue ? "Last checked " + Times.Local(last.Value) + "." : "Not checked yet.";
        }

        static string UpdateText(UpdateInfo r)
        {
            if (r.Error != null) return r.Error;
            if (r.Publishing) return "PolicyVice " + r.Latest + " is being published. Try again in a few minutes.";
            if (r.Newer)
            {
                string why = Updater.WhyNotInstall(r, Updater.IsInstalled(Program.Location));
                return "PolicyVice " + r.Latest + " is available. Press Install." + (why == null ? " It can be installed from there." : " Install is not offered: " + why);
            }
            return "PolicyVice is up to date. Checked " + Times.Local(r.CheckedUtc) + ".";
        }

        void UpdateLogVice()
        {
            string custom = Prefs.Get("LogVicePath", null);
            string found = LogViceLink.Find();
            if (!string.IsNullOrEmpty(custom)) logViceRow.Desc = "Chosen: " + custom + (found == custom ? "" : " (not found)");
            else if (found != null) logViceRow.Desc = "Found: " + found;
            else logViceRow.Desc = "Not found. PolicyVice looks for the LogVice MSI install, App Paths and LogVice.exe next to PolicyVice.exe. Browse to choose it.";
            if (IsHandleCreated) Relayout();
        }

        void Browse()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "LogVice|LogVice.exe|Programs|*.exe";
                d.Title = "Locate LogVice";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Prefs.Set("LogVicePath", d.FileName);
            }
            UpdateLogVice();
        }
    }

    // Called by SettingsDialog.Built after the rows of a page are made.
    static class UpdatesUi
    {
        internal static void SettingRows(SettingsDialog dialog, string page, List<Control> rows)
        {
            dialog.AddUpdateRows(page, rows);
        }
    }
}
