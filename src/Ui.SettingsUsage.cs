namespace PolicyVice
{
    using System.Collections.Generic;
    using System.Windows.Forms;

    // The usage data rows of Settings (Data and privacy). Package B owns this file.
    static class UsageUi
    {
        // Hook: called by SettingsDialog.Built after the rows of a page are made. Add the rows for page to rows.
        // Package B fills this.
        internal static void SettingRows(SettingsDialog dialog, string page, List<Control> rows)
        {
        }
    }
}
