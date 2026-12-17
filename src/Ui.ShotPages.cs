namespace PolicyVice
{
    using System;
    using System.Windows.Forms;

    // Screenshot pages of the new layout. --page home, policies, intune, events, thispc, devices or reports shows that page of the
    // sidebar in the main window (add --layout new; in the classic layout it shows the first tab of the page). --tab picks a sub-tab and
    // --select picks a row on it.
    public sealed partial class MainForm
    {
        // Called by Shot() for a --page name it does not know. Returns the dialog to show, or null when the page is shown in the main window.
        Form ShotPage(string page, string select)
        {
            if (page != null && page.StartsWith("version-", StringComparison.Ordinal))
            {
                ShowSampleVersion(page.Substring(8));
                if (newLayout) ShowPlace(ShellPlaces.Home);
                else SelectTab(IdOverview);
                return null;
            }
            if (page == "usage" || page == "usage-ask") return ShotUsage();
            if (Array.IndexOf(ViceToolPages, page) >= 0) return ShotViceTool();
            if (page == "collect") return new CollectDiagnosticsForm(theme, snap, DiagnosticsPack.UnavailableReason(false, false, demo));
            if (page == "settingspage" && newLayout) { ShowSettingsPage(null); return null; }
            if (!ShellPlaces.Is(page)) return null;
            // --tab names the sub-tab; the page opens on it.
            if (Program.Start.TabName != null && ShellPlaces.PlaceOfTab(Program.Start.TabName) == page) SelectTab(Program.Start.TabName);
            else ShowPlace(page);
            if (select != null) ShotSelect(select);
            return null;
        }

        // Selects the first row of the open tab whose name has the text.
        void ShotSelect(string text)
        {
            switch (CurrentTab)
            {
                case IdSettings:
                    foreach (PolicySetting p in settings.Rows)
                        if ((p.DisplayName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) { settings.Select(p); break; }
                    break;
                case IdIntune:
                    foreach (ImeItem i in ime.Rows)
                        if ((i.DisplayName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) { ime.Select(i); break; }
                    break;
                case IdProfiles:
                    foreach (IntuneProfile p in profiles.Rows)
                        if ((p.Name ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) { profiles.Select(p); break; }
                    break;
                case IdDevices:
                    foreach (DeviceRow dr in devices.Rows)
                        if ((dr.DeviceName ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) { devices.Select(dr); ReadSelectedDevice(); break; }
                    break;
            }
        }
    }
}
