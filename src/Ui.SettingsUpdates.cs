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
            // What's new: the built-in change log, rendered, newest first.
            FlatButton bNotes = SmallButton("Show", delegate
            {
                using (NotesForm f = new NotesForm(theme, "What's new in PolicyVice", "What's new", "You have PolicyVice " + AppInfo.Version + ".", ReleaseNotes.Embedded))
                    f.ShowDialog(this);
            });
            SettingRow whats = new SettingRow(Glyphs2.Calendar, "What's new", "What changed in this version and the ones before it.", new ButtonStrip(bNotes));
            whats.WrapAccessory = true;
            l.Add(whats);
        }

        SettingRow trackViceRow;

        // The Vice tools page: where LogVice and TrackVice are, and Get when one is not on this PC.
        void BuildLogVice(List<Control> l)
        {
            FlatButton bBrowse = SmallButton("Browse", delegate { BrowseTool(ToolGet.LogVice); });
            FlatButton bClear = SmallButton("Clear", delegate
            {
                Prefs.Set(ToolGet.LogVice.PrefName, null);
                UpdateLogVice();
                RefreshMarks();
            });
            FlatButton bGet = SmallButton("Get", delegate { GetToolFromSettings(ToolGet.LogVice); });
            logViceRow = new SettingRow(Glyphs2.Folder, "LogVice", "", new ButtonStrip(bBrowse, bClear, bGet));
            l.Add(Bind("logvice", logViceRow));
            FlatButton tBrowse = SmallButton("Browse", delegate { BrowseTool(ToolGet.TrackVice); });
            FlatButton tClear = SmallButton("Clear", delegate { Prefs.Set(ToolGet.TrackVice.PrefName, null); UpdateLogVice(); });
            FlatButton tGet = SmallButton("Get", delegate { GetToolFromSettings(ToolGet.TrackVice); });
            trackViceRow = new SettingRow(Glyphs2.Folder, "TrackVice", "", new ButtonStrip(tBrowse, tClear, tGet));
            trackViceRow.WrapAccessory = true;
            l.Add(trackViceRow);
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
            ToolText(ToolGet.LogVice, logViceRow, "The Open in LogVice buttons use it.");
            ToolText(ToolGet.TrackVice, trackViceRow, "Open TrackVice uses it, with the theme of PolicyVice.");
            if (IsHandleCreated) Relayout();
        }

        static void ToolText(ToolGet tool, SettingRow row, string use)
        {
            if (row == null) return;
            string custom = Prefs.Get(tool.PrefName, null);
            string found = LogViceLink.Find(tool);
            string version = found == null ? null : ToolGet.VersionOf(found);
            row.Value = version != null ? version : "";
            if (!string.IsNullOrEmpty(custom)) row.Desc = "Chosen: " + custom + (found == custom ? "" : " (not found)") + " " + use;
            else if (found != null) row.Desc = "Found: " + found + ". " + use;
            else row.Desc = "Not on this PC yet. Get downloads " + tool.ExeName + " from GitHub after you agree, and checks it against the release's " + Updater.SumsName + ". PolicyVice also looks for the " + tool.Name + " MSI install, App Paths and " + tool.ExeName + " next to PolicyVice.exe. Browse to choose it.";
        }

        void BrowseTool(ToolGet tool)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = tool.Name + "|" + tool.ExeName + "|Programs|*.exe";
                d.Title = "Locate " + tool.Name;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                Prefs.Set(tool.PrefName, d.FileName);
            }
            UpdateLogVice();
        }

        // Get in Settings: the same question and download as from the menu. Nothing is downloaded before the user agrees.
        void GetToolFromSettings(ToolGet tool)
        {
            ToolResult res;
            bool find;
            using (ToolDialog d = new ToolDialog(theme, ToolContext.From(UpdateGate.Now(Program.Start.Shot != null), Program.IsAdmin), false, tool))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                res = d.Result;
                find = d.FindChosen;
            }
            if (find) BrowseTool(tool);
            else if (res != null) { Usage.Count("get_tool"); UpdateLogVice(); }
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
