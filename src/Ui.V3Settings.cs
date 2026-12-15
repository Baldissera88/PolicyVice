namespace PolicyVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The Settings dialog of the classic layout, inside a page of the new layout. A new dialog is made each time the page
    // is shown, so it shows what is saved now. The shell page that holds this control places it and passes keys.
    //
    //   host = new SettingsHost(delegate (string page) { return new SettingsDialog(theme, tenant, page); });
    //   host.Wire = delegate (SettingsDialog d) { ...events of the dialog: ThemeChanged, LayoutChanged, ...; d.LayoutNow = ...; };
    //   host.Closed = delegate (SettingsDialog d) { ...read d.DaysChanged, d.SignedOut, d.Forgot, d.LayoutPicked ...; };
    //   host.LeaveRequested += ...;   host.StateChanged += ...;
    //   host.Open(SettingsPageState.FromSelect("updates") or the state kept in the navigation entry);
    public sealed class SettingsHost : Panel, IThemed
    {
        readonly Func<string, SettingsDialog> make;
        SettingsDialog dialog;
        Theme theme = Theme.Light();

        // Called with each new dialog before it is shown: the owner connects its events here.
        public Action<SettingsDialog> Wire;
        // Called when the dialog is done, before it is disposed: the owner reads what changed.
        public Action<SettingsDialog> Closed;
        // Esc, or code that closed the dialog: the page decides where to go.
        public event EventHandler LeaveRequested;
        // A subject was shown: the state of the page (State) changed.
        public event EventHandler StateChanged;

        public SettingsHost(Func<string, SettingsDialog> make)
        {
            this.make = make;
            AccessibleName = "Settings";
            AccessibleRole = AccessibleRole.Pane;
            Dock = DockStyle.Fill;
        }

        public SettingsDialog Dialog
        {
            get { return dialog; }
        }

        public bool IsOpen
        {
            get { return dialog != null; }
        }

        // The state to keep in the navigation entry: "page=<id>;setting=<id>", or null before Open.
        public string State
        {
            get { return dialog == null ? null : SettingsPageState.Make(dialog.CurrentPage, null); }
        }

        // Shows Settings on the subject or setting a state names (SettingsPageState.Parse; null opens on the saved subject).
        public void Open(string state)
        {
            string page, setting;
            SettingsPageState.Parse(state, out page, out setting);
            Close();
            if (string.IsNullOrEmpty(state)) page = null;
            dialog = make(page);
            if (Wire != null) Wire(dialog);
            dialog.LeaveRequested += delegate { EventHandler h = LeaveRequested; if (h != null) h(this, EventArgs.Empty); };
            dialog.PageShown += delegate { EventHandler h = StateChanged; if (h != null) h(this, EventArgs.Empty); };
            dialog.Retheme(theme);
            dialog.EmbedIn(this);
            dialog.ApplyEmbeddedLook();
            if (setting != null) dialog.ShowPage(SettingsCatalog.Find(setting).Page, setting);
        }

        // Ends the dialog: Closed runs, then the dialog is disposed. Safe to call when nothing is open.
        public void Close()
        {
            if (dialog == null) return;
            SettingsDialog d = dialog;
            dialog = null;
            d.EndEmbedded();
            if (Closed != null) Closed(d);
            d.Dispose();
        }

        public bool FocusSearch()
        {
            if (dialog == null) return false;
            dialog.FocusSearch();
            return true;
        }

        // Esc clears the search first. True when it did, so the page does not leave.
        public bool HandleEscape()
        {
            return dialog != null && dialog.SearchHasText && dialog.ClearSearch();
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            if (dialog != null) dialog.Follow(t);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) Close();
            base.Dispose(disposing);
        }
    }
}
