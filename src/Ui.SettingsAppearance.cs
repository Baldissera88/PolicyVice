namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // Settings > Appearance: the layout, the range pages start with, and the sidebar.
    public sealed partial class SettingsDialog
    {
        // The layout the window shows now, or null to read the saved choice. Set by the window before Settings opens.
        public string LayoutNow;
        // The layout picked in this dialog, or null when it was not changed. The window applies it when Settings closes
        // (or at once, on the Settings page of the new layout, when LayoutChanged is raised).
        public string LayoutPicked;
        // The layout choice changed here, by hand, by Reset or by an import.
        public event EventHandler LayoutChanged;
        // The sidebar fold changed here.
        public event EventHandler SidebarChanged;

        void BuildAppearance(List<Control> l)
        {
            PolicyLock fixedLayout;
            string policy = locks.TryGetValue("layout", out fixedLayout) ? LayoutChoice.FromPolicy() : null;
            string shown = LayoutChoice.Resolve(policy, LayoutNow ?? Prefs.Get(LayoutChoice.PrefKey, null), null, false);
            Segmented segLayout = new Segmented("Classic", "New");
            // A layout picked or imported in this dialog and not yet used shows as the choice.
            string choice = policy == null && LayoutPicked != null ? LayoutPicked : shown;
            segLayout.Selected = choice == LayoutChoice.New ? 1 : 0;
            segLayout.Changed += Safe.Wrap(delegate
            {
                string pick = segLayout.Selected == 1 ? LayoutChoice.New : LayoutChoice.Classic;
                Prefs.Set(LayoutChoice.PrefKey, pick);
                LayoutPicked = pick == shown ? null : pick;
                if (LayoutChanged != null) LayoutChanged(this, EventArgs.Empty);
            });
            l.Add(Bind("layout", new SettingRow(Glyphs.Theme, "Use the new layout", null, segLayout)));

            Segmented range = new Segmented(SettingsCatalog.RangeShort);
            int at = Array.IndexOf(SettingsCatalog.RangeIds, (Prefs.Get("TimeRange", null) ?? SettingsCatalog.DefaultRange).Trim().ToLowerInvariant());
            range.Selected = at < 0 ? Array.IndexOf(SettingsCatalog.RangeIds, SettingsCatalog.DefaultRange) : at;
            range.Changed += Safe.Wrap(delegate
            {
                string id = SettingsCatalog.RangeIds[range.Selected];
                Prefs.Set("TimeRange", id == SettingsCatalog.DefaultRange ? null : id);
            });
            l.Add(Bind("timerange", new SettingRow(Glyphs2.Calendar, "Start with time range", null, range)));

            Toggle fold = new Toggle();
            fold.On = Prefs.GetBool("SidebarFolded", false);
            fold.Changed += Safe.Wrap(delegate
            {
                Prefs.SetBool("SidebarFolded", fold.On);
                if (SidebarChanged != null) SidebarChanged(this, EventArgs.Empty);
            });
            l.Add(Bind("sidebar", new SettingRow(Glyphs2.Apps, "Fold the sidebar", null, fold)));
        }
    }
}
