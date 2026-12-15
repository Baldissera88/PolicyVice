namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text;
    using System.Windows.Forms;

    // The Vice tools side of the main window: the LogVice menu and the code that opens LogVice. Package B owns this file.
    public sealed partial class MainForm
    {
        ContextMenuStrip LogViceMenu()
        {
            ContextMenuStrip m = NewMenu();
            Item(m, "MDM events (Admin)", delegate { OpenInLogVice(LogViceLink.MdmAdmin); });
            Item(m, "MDM events (Operational)", delegate { OpenInLogVice(LogViceLink.MdmOperational); });
            Item(m, "Intune Management Extension logs", delegate { OpenInLogVice(LogViceLink.ImeLogs()); });
            Item(m, "Group Policy events", delegate { OpenInLogVice(LogViceLink.GroupPolicy); });
            Item(m, "Entra ID (AAD) events", delegate { OpenInLogVice(LogViceLink.Aad); });
            m.Items.Add(new ToolStripSeparator());
            Item(m, "Locate LogVice…", delegate { LocateLogVice(); });
            return m;
        }

        void OpenInLogVice(params string[] targets)
        {
            OpenInLogViceAt(targets, null, null);
        }

        string LocateLogVice()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "LogVice|LogVice.exe|Programs|*.exe";
                d.Title = "Locate LogVice";
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                Prefs.Set("LogVicePath", d.FileName);
                return d.FileName;
            }
        }

        // ---------- LogVice at the place that matters ----------

        // Opens LogVice on the targets. LogVice 2 and later also take --find and --time: it lands on the row with the text or the
        // time. An older LogVice only gets the targets.
        void OpenInLogViceAt(string[] targets, string find, DateTime? time)
        {
            if (targets == null || targets.Length == 0) return;
            if (remote != null) { Status(RemoteView.ReasonLogVice(remote.Computer)); return; }
            string exe = LogViceLink.Find();
            if (exe == null)
            {
                DialogResult r = MessageBox.Show(this, "LogVice was not found on this computer. Do you want to locate LogVice.exe?", "PolicyVice", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
                exe = LocateLogVice();
                if (exe == null) return;
            }
            try
            {
                StringBuilder args = new StringBuilder();
                foreach (string t in targets)
                {
                    if (string.IsNullOrEmpty(t)) continue;
                    if (args.Length > 0) args.Append(' ');
                    args.Append(QuoteArg(t.TrimEnd('\\').StartsWith("-", StringComparison.Ordinal) ? ".\\" + t : t.TrimEnd('\\')));
                }
                if (LogViceKnowsJump(exe))
                {
                    if (time.HasValue) args.Append(" --time ").Append(QuoteArg(time.Value.ToString("yyyy-MM-dd HH:mm:ss", Inv)));
                    if (!string.IsNullOrEmpty(find) && find.IndexOfAny(new char[] { '\r', '\n' }) < 0) args.Append(" --find ").Append(QuoteArg(find));
                    string theme = Palettes.Find(Theme.SavedName()) == null ? null : Theme.SavedName().Trim().ToLowerInvariant();
                    if (theme != null) args.Append(" --theme ").Append(theme);
                }
                ProcessStartInfo psi = new ProcessStartInfo(exe, args.ToString());
                psi.UseShellExecute = false;
                Process.Start(psi);
                List<string> names = new List<string>();
                foreach (string t in targets) names.Add(t.StartsWith("evt:") ? t.Substring(4) : Path.GetFileName(t));
                Status("Opened in LogVice: " + string.Join(", ", names.ToArray()));
            }
            catch (Exception ex) { Fail(ex); }
        }

        // LogVice 2.0.0 is the first version with --line, --time, --find and --theme.
        static bool LogViceKnowsJump(string exe)
        {
            try { return FileVersionInfo.GetVersionInfo(exe).FileMajorPart >= 2; }
            catch (Exception) { return false; }
        }

        // One argument the way CommandLineToArgvW reads it back.
        static string QuoteArg(string value)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int slashes = 0;
            foreach (char c in value ?? "")
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { sb.Append('\\', slashes * 2 + 1); sb.Append('"'); }
                else { sb.Append('\\', slashes); sb.Append(c); }
                slashes = 0;
            }
            sb.Append('\\', slashes * 2);
            sb.Append('"');
            return sb.ToString();
        }
    }
}
