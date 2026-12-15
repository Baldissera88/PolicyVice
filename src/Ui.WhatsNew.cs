namespace PolicyVice
{
    using System;
    using System.Windows.Forms;

    // What's new, after an update and from Settings. Package B owns this file.
    public sealed partial class MainForm
    {
        // After an update, once: the notes of the versions since the last one this PC showed. A new install shows nothing.
        // Not in a demo, a screenshot run or a place where PolicyVice stays quiet (SYSTEM, Windows PE, setup, task sequence).
        void ShowWhatsNewOnce()
        {
            if (demo || Program.Start.Shot != null) return;
            string seen = Prefs.Get(WhatsNewRule.SeenPref, null);
            bool older = Prefs.Get("Bounds", null) != null || Prefs.Get("Theme", null) != null || Prefs.Get("UpdateChecked", null) != null;
            string notes = WhatsNewRule.Notes(ReleaseNotes.Embedded, seen, AppInfo.Version, older);
            Prefs.Set(WhatsNewRule.SeenPref, AppInfo.Version);
            if (notes == null) return;
            if (UpdateGate.UsageReason(UpdateContextNow()) != null) return;
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
            t.Interval = 2500;
            t.Tick += Safe.Wrap(delegate
            {
                t.Stop();
                t.Dispose();
                if (IsDisposed) return;
                ShowWhatsNew(notes, "PolicyVice " + AppInfo.Version + " is installed.");
            });
            t.Start();
        }

        // The What's new window: the given notes, or the whole changelog.
        internal void ShowWhatsNew(string notes, string line)
        {
            using (NotesForm f = new NotesForm(theme, "What's new in PolicyVice", "What's new", line, notes ?? ReleaseNotes.Embedded))
                f.ShowDialog(this);
        }
    }
}
