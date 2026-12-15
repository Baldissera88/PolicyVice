namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // Back and Forward between tabs and the setting that was selected on the Settings tab.
    public sealed partial class MainForm
    {
        const int WM_APPCOMMAND = 0x0319, AppBack = 1, AppForward = 2;
        readonly NavHistory nav = new NavHistory();
        bool navigating;

        // The mouse's back and forward buttons arrive as app commands, whatever control has the focus.
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_APPCOMMAND)
            {
                int cmd = (int)(((long)m.LParam >> 16) & 0xFFF);
                if (cmd == AppBack) { GoBack(); m.Result = (IntPtr)1; return; }
                if (cmd == AppForward) { GoForward(); m.Result = (IntPtr)1; return; }
            }
            base.WndProc(ref m);
        }

        string SelectedKey()
        {
            if (CurrentTab == ShellTabs.AppSettings) return settingsHost == null ? null : settingsHost.State;
            if (CurrentTab != "settings") return null;
            PolicySetting p = settings.Current;
            return p == null ? null : p.Key;
        }

        // Remembers where the user is, for Back and Forward.
        void Visited()
        {
            UpdateCrumb();
            if (navigating) return;
            nav.Go(new NavEntry(CurrentTab, SelectedKey()));
        }

        void Go(NavEntry e)
        {
            if (e == null) return;
            navigating = true;
            try
            {
                if (e.Tab == ShellTabs.AppSettings) pendingSettingsState = e.Key;
                SelectTab(e.Tab);
                if (e.Tab != ShellTabs.AppSettings && e.Key != null && snap != null)
                    foreach (PolicySetting p in settings.Rows) if (p.Key == e.Key) { settings.Select(p); break; }
            }
            finally { navigating = false; }
        }

        void GoBack() { Go(nav.Back()); }
        void GoForward() { Go(nav.Forward()); }
    }
}
