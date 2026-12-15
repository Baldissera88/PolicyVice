namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // The usage data rows of Settings (Data and privacy).
    public sealed partial class SettingsDialog
    {
        // Share usage data: a toggle, and What is sent beside it. With the policy DisableUsageData both are gone and a line says so.
        internal void AddUsageRows(string page, List<Control> l)
        {
            if (page != SettingsCatalog.Data) return;
            if (!Usage.Data.Available) return;
            if (Usage.Data.PolicyOff)
            {
                l.Add(new SettingRow(Glyphs.Shield, "Share usage data", "Your organization has turned usage data off with the policy value " + Governance.DisableUsageData + ". Nothing is counted or sent.", null));
                return;
            }
            Toggle share = new Toggle();
            share.On = Usage.Data.IsOn;
            SettingRow row = new SettingRow(Glyphs.Shield, "Share usage data", UsageText.Setting, share);
            row.More = UsageText.SettingMore;
            row.WrapAccessory = true;
            row.MoreToggled += delegate { Relayout(); };
            share.Changed += Safe.Wrap(delegate
            {
                Usage.Data.SetOn(share.On);
                if (share.On) Usage.Count("starts");
            });
            l.Add(row);
            FlatButton bShow = SmallButton("Show", delegate { using (UsageForm f = new UsageForm(theme, Usage.Data, null)) f.ShowDialog(this); });
            SettingRow sent = new SettingRow(Glyphs.Log, "What is sent", "The next message exactly as it is sent, and your anonymous install ID.", new ButtonStrip(bShow));
            sent.WrapAccessory = true;
            l.Add(sent);
        }
    }

    // Called by SettingsDialog.Built after the rows of a page are made.
    static class UsageUi
    {
        internal static void SettingRows(SettingsDialog dialog, string page, List<Control> rows)
        {
            dialog.AddUsageRows(page, rows);
        }
    }
}
