namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    // The Overview page and the Help menu.
    public sealed partial class MainForm
    {
        void RefreshOverview()
        {
            OverviewContext ctx = new OverviewContext();
            ctx.Snapshot = snap;
            ctx.NowUtc = DateTime.UtcNow;
            ctx.Demo = demo;
            ctx.FromFile = snapFile != null || remote != null;
            ctx.Since = snapFile == null && remote == null ? sinceLast : null;
            ctx.SignedIn = SignedIn;
            ctx.SignInOff = Governance.SignInOff;
            OverviewData o = OverviewBuilder.From(ctx);
            // The page is only made again when it says something different, so it does not jump while the user scrolls.
            OverviewExtra extra = new OverviewExtra();
            extra.Snapshot = snap;
            // The new layout shows as many days of the chart as its time range asks for, and no more than are kept.
            extra.Days = newLayout && changeDays != null ? HomeChart.Last(changeDays, view.Range.ChartDays(changeDays.Length)) : changeDays;
            extra.Today = DateTime.Today;
            int profiles = 0, problems = 0;
            if (snap != null) { profiles = snap.IntuneProfiles.Count; foreach (IntuneProfile p in snap.IntuneProfiles) if (p.IsProblem) problems++; }
            string sig = OverviewBuilder.Signature(o) + "|" + profiles + "," + problems + "," + (snap == null ? 0 : snap.Intune.Count + snap.Errors.Count) + "|" + (changeDays == null ? "-" : string.Join(",", Array.ConvertAll(changeDays, delegate (int d) { return d.ToString(Inv); }))) + "|" + (theme == null ? "" : theme.Name) + "|" + (CanSwitchLayout ? LayoutSwitchText : "") + "|" + (extra.Days == null ? 0 : extra.Days.Length);
            if (sig == overviewSignature) return;
            overviewSignature = sig;
            overview.SetLayoutLink(CanSwitchLayout ? LayoutSwitchText : null, !newLayout, delegate { SetLayoutLater(!newLayout, true); });
            overview.Fill(o, extra, OpenLink);
        }

        // Follows a link of the Overview.
        void OpenLink(OverviewLink l)
        {
            if (l == null) return;
            switch (l.Kind)
            {
                case "tab": SelectTab(l.Arg); break;
                case "setting":
                    ClearFilters();
                    SelectTab(IdSettings);
                    foreach (PolicySetting p in settings.Rows) if (p.Key == l.Arg) { settings.Select(p); settings.Grid.Focus(); break; }
                    break;
                case "ime":
                    FilterIme(false);
                    SelectTab(IdIntune);
                    foreach (ImeItem i in ime.Rows) if (i.Id == l.Arg) { ime.Select(i); ime.Grid.Focus(); break; }
                    break;
                case "event":
                    SelectTab(IdEvents);
                    string[] p2 = (l.Arg ?? "").Split('|');
                    long ticks;
                    int id;
                    if (p2.Length == 2 && long.TryParse(p2[0], NumberStyles.Integer, Inv, out ticks) && int.TryParse(p2[1], NumberStyles.Integer, Inv, out id))
                        foreach (MdmError e in events.Rows) if (e.Time.Ticks == ticks && e.EventId == id) { events.Select(e); events.Grid.Focus(); break; }
                    break;
                case "filter":
                    if (l.Arg == FindingKinds.Conflict || l.Arg == FindingKinds.Error || l.Arg == FindingKinds.Orphan || l.Arg == FindingKinds.Unmanaged || l.Arg == FindingKinds.SetTwice) QuickFilter(l.Arg, null, null);
                    break;
                case "layer": QuickFilter(null, l.Arg, null); break;
                case "source": QuickFilter(null, null, l.Arg); break;
                case "history": ShowHistory(); break;
                case "profile": ShowProfileById(l.Arg); break;
                case "signin": SignIn(); break;
                case "settings": OpenSettings(); break;
                case "help": HelpMenu(); break;
                case "about": About(); break;
            }
            Visited();
        }

        void ClearFilters()
        {
            search.Text = "";
            searchTimer.Stop();
            QuickFilter(null, null, null);
        }

        // Help: the GitHub page, Report a problem, Suggest a feature, Tell the author, About.
        ContextMenuStrip helpMenu;

        void HelpMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            helpMenu = m;
            Menus.Add(m, "Look up a setting…", delegate { OpenLookup(null); });
            Menus.Separator(m);
            Menus.Add(m, "PolicyVice on GitHub", delegate { OpenUrl("https://github.com/" + Updater.Repo); });
            Menus.Separator(m);
            Menus.Add(m, "Report a problem…", delegate { OpenProblem(); });
            Menus.Add(m, "Suggest a feature…", delegate { using (FeatureDialog d = new FeatureDialog(theme)) d.ShowDialog(this); });
            Menus.Add(m, "Tell the author you use PolicyVice…", delegate { using (TellAuthorDialog d = new TellAuthorDialog(theme)) d.ShowDialog(this); });
            Menus.Separator(m);
            if (CanSwitchLayout)
            {
                Menus.Add(m, LayoutSwitchText, delegate { SetLayoutLater(!newLayout, true); });
                Menus.Separator(m);
            }
            Menus.Add(m, "About PolicyVice and the command line  (F1)", delegate { About(); });
            ShowMenuAt(m, ShellTools.Help, bHelp);
        }

        void OpenUrl(string url)
        {
            try { Process.Start(url); }
            catch (Exception) { Status(Menus.Copy(url) ? "Could not open the browser. The link is on the clipboard." : "Could not open the browser: " + url); }
        }

        // The names PolicyVice takes out of what it adds to a report: this computer, the user, the domain, the tenant, the account.
        ProblemReport MakeProblem()
        {
            List<string> names = new List<string>();
            names.Add(Environment.MachineName);
            names.Add(Environment.UserName);
            names.Add(Environment.UserDomainName);
            if (snap != null)
            {
                names.Add(snap.Computer);
                names.Add(snap.UserName);
                if (!string.IsNullOrEmpty(snap.UserName) && snap.UserName.IndexOf('\\') > 0) names.Add(snap.UserName.Substring(snap.UserName.IndexOf('\\') + 1));
                foreach (string k in new string[] { "Tenant name", "Domain", "Workgroup", "Join user", "Identity provider", "Enrolled user" })
                    names.Add(snap.Device.Get(k));
                foreach (Enrollment e in snap.Enrollments) names.Add(e.Upn);
            }
            return ProblemReport.Make(AppInfo.Version, Program.OsVersion(), Feedback.ModeName(demo, snapFile != null), ProblemLog.Recent(), names);
        }

        void OpenProblem()
        {
            using (ProblemDialog d = new ProblemDialog(theme, MakeProblem())) d.ShowDialog(this);
        }
    }
}
