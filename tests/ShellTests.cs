namespace PolicyVice.Tests
{
    using System;

    // Package A owns this file: layout, shell and pages.
    public static class ShellTests
    {
        public static void Run()
        {
            Layout();
            Range();
            Places();
            Keys();
            Fit();
            Links();
            Cards();
            AgentContract();
            LayoutTests.Run();
        }

        static string[] A(params string[] a) { return a; }

        static void Layout()
        {
            T.Equal(LayoutChoice.Classic, LayoutChoice.Resolve(null, null, null, false), "Shell: the layout is classic when nothing is set");
            T.Equal(LayoutChoice.New, LayoutChoice.Resolve(null, "new", null, false), "Shell: the saved choice is used");
            T.Equal(LayoutChoice.Classic, LayoutChoice.Resolve(null, "junk", null, false), "Shell: an unknown saved choice is classic");
            T.Equal(LayoutChoice.Classic, LayoutChoice.Resolve("classic", "new", "new", false), "Shell: the policy wins");
            T.Equal(LayoutChoice.New, LayoutChoice.Resolve(null, "classic", "new", false), "Shell: --layout wins over the saved choice");
            T.Equal(LayoutChoice.New, LayoutChoice.Resolve("classic", null, "new", true), "Shell: a screenshot wins over the policy");
        }

        static void Range()
        {
            T.Equal("7d", TimeRange.Default.Id, "Range: default is 7 days");
            T.Equal("24h", TimeRange.Parse(" 24H ").Id, "Range: parse ignores case and spaces");
            T.Equal("7d", TimeRange.Parse("junk").Id, "Range: unknown is the default");
            T.Check(TimeRange.IsKnown("90d") && !TimeRange.IsKnown("1y") && !TimeRange.IsKnown(null), "Range: IsKnown");
            DateTime now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
            T.Check(TimeRange.Day.Contains(now.AddHours(-23), now), "Range: 23 h ago is in 24 h");
            T.Check(!TimeRange.Day.Contains(now.AddHours(-25), now), "Range: 25 h ago is not in 24 h");
            T.Check(!TimeRange.Day.Contains(now.AddHours(2), now), "Range: the future is not in the range");
            T.Equal("", TimeRange.Week.CoverageNote(7), "Range: no note when covered");
            T.Check(TimeRange.Month.CoverageNote(7).StartsWith("Read 7 days."), "Range: note when the read is shorter");
            T.Check(TimeRange.Month.CoverageNote(1).StartsWith("Read 1 day."), "Range: singular day");
            T.Equal(3, TimeRange.Day.ChartDays(14), "Range: chart has at least 3 days");
            T.Equal(7, TimeRange.Week.ChartDays(14), "Range: chart days of 7 d");
            T.Equal(14, TimeRange.Quarter.ChartDays(14), "Range: chart days capped by what is kept");
            int[] d = { 1, 2, 3, 4, 5 };
            T.Equal(3, HomeChart.Last(d, 3).Length, "Chart: last 3");
            T.Equal(5, HomeChart.Last(d, 3)[2], "Chart: the newest day is last");
            T.Equal(5, HomeChart.Last(d, 9).Length, "Chart: fewer days than asked");
            ViewState v = new ViewState();
            int fired = 0;
            v.RangeChanged += delegate { fired++; };
            v.SetRange(TimeRange.Month);
            v.SetRange(TimeRange.Month);
            T.Equal("30d", v.Range.Id, "ViewState: range set");
            T.Equal(1, fired, "ViewState: the event fires on a change only");
            v.SetRange(null);
            T.Equal("7d", v.Range.Id, "ViewState: null is the default");
        }

        static void Places()
        {
            T.Equal(7, ShellPlaces.All.Length, "Places: seven pages");
            foreach (string t in ShellTabs.Classic)
            {
                string p = ShellPlaces.PlaceOfTab(t);
                T.Check(p != null && ShellPlaces.Is(p), "Places: tab " + t + " has a page");
                T.Check(Array.IndexOf(ShellPlaces.TabsOf(p), t) >= 0, "Places: page " + p + " lists tab " + t);
            }
            foreach (string p in ShellPlaces.All)
            {
                T.Check(!string.IsNullOrEmpty(ShellPlaces.Label(p)), "Places: label of " + p);
                T.Check(UsageNames.IsCounter(ShellPlaces.Counter(p)), "Places: counter of " + p + " is in the whitelist");
                T.Equal(ShellPlaces.TabsOf(p).Length > 1, ShellPlaces.HasSubTabs(p), "Places: sub-tabs of " + p);
            }
            T.Equal("overview", ShellPlaces.TabsOf(ShellPlaces.Home)[0], "Places: Home is the overview");
            T.Equal(4, ShellPlaces.TabsOf(ShellPlaces.Policies).Length, "Places: Policies has four tabs");
            T.Equal(ShellPlaces.Reports, ShellPlaces.PlaceOfTab("reports"), "Places: reports is a page");
            T.Check(ShellPlaces.Label(ShellPlaces.ThisPc, "CONTOSO-PC042").Contains("CONTOSO-PC042"), "Places: This PC names the remote PC");
            T.Check(ShellPlaces.UsesRange(ShellPlaces.Home, "overview") && ShellPlaces.UsesRange(ShellPlaces.Events, "events"), "Places: Home and Events use the range");
            T.Check(!ShellPlaces.UsesRange(ShellPlaces.Devices, "devices") && !ShellPlaces.UsesRange(ShellPlaces.Reports, "reports"), "Places: Devices and Reports do not");
            T.Equal(ShellPlaces.Home, ShellPlaces.ByIndex(0), "Places: index 0 is Home");
        }

        static void Keys()
        {
            const int Ctrl = 0x20000, Shift = 0x10000, Alt = 0x40000;
            T.Equal(ShellPlaces.Home, ShellKeys.PlaceOf(Ctrl | 0x31), "Keys: Ctrl+1 is Home");
            T.Equal(ShellPlaces.Reports, ShellKeys.PlaceOf(Ctrl | 0x37), "Keys: Ctrl+7 is Reports");
            T.Check(ShellKeys.PlaceOf(Ctrl | 0x38) == null && ShellKeys.PlaceOf(0x31) == null, "Keys: Ctrl+8 and a bare 1 are not pages");
            T.Check(ShellKeys.IsHome(Alt | 0x24), "Keys: Alt+Home");
            T.Check(ShellKeys.IsFold(Ctrl | 0x42), "Keys: Ctrl+B");
            T.Check(ShellKeys.IsPalette(Ctrl | 0x4B) && ShellKeys.IsPalette(Ctrl | 0x50) && !ShellKeys.IsPalette(0x4B), "Keys: Ctrl+K and Ctrl+P");
            T.Equal(1, ShellKeys.TabStep(Ctrl | 0x09), "Keys: Ctrl+Tab");
            T.Equal(-1, ShellKeys.TabStep(Ctrl | Shift | 0x09), "Keys: Ctrl+Shift+Tab");
            T.Equal(1, ShellKeys.TabStep(Ctrl | 0x22), "Keys: Ctrl+PageDown");
            T.Equal(-1, ShellKeys.TabStep(Ctrl | 0x21), "Keys: Ctrl+PageUp");
            T.Equal(0, ShellKeys.TabStep(Alt | 0x25), "Keys: Alt+Left is Back, not a tab key");
            T.Equal(0, ShellKeys.TabStep(0x09), "Keys: a bare Tab is not a tab key");
        }

        static void Fit()
        {
            T.Equal(1000, ShellFold.AutoBelow, "Fold: width 1000");
            T.Check(!ShellFold.ShouldFold(1000, false, 1.0), "Fold: 1000 px stays open");
            T.Check(ShellFold.ShouldFold(999, false, 1.0), "Fold: 999 px folds");
            T.Check(ShellFold.ShouldFold(1200, true, 1.0), "Fold: a saved fold holds in a wide window");
            T.Check(!ShellFold.ShouldFold(1600, false, 1.5) && ShellFold.ShouldFold(1400, false, 1.5), "Fold: the width scales");
            T.Check(!ShellFold.ShouldFold(800, false, 1.0, true), "Fold: Ctrl+B opens it in a narrow window");
            T.Equal(44, SidebarFit.RowHeight(1000, 1f), "Sidebar: rows are 44 when there is room");
            T.Equal(30, SidebarFit.RowHeight(300, 1f), "Sidebar: rows are 30 at least");
            T.Equal(TopBarFit.Full, TopBarFit.Mode(1000, 1f), "TopBar: full");
            T.Equal(TopBarFit.Compact, TopBarFit.Mode(700, 1f), "TopBar: compact");
            T.Equal(TopBarFit.Tight, TopBarFit.Mode(500, 1f), "TopBar: tight");
        }

        static void Links()
        {
            foreach (string k in ShellLinks.Kinds)
            {
                LinkTarget t = ShellLinks.Target(k, k == "tab" ? "settings" : "x");
                T.Check(t != null && (t.Tab != null) != (t.Dialog != null), "Links: " + k + " leads to a tab or a dialog");
            }
            T.Check(ShellLinks.Target("nothing", "x") == null, "Links: an unknown kind gives null");
            T.Check(ShellLinks.Target("tab", "no-such-tab") == null, "Links: an unknown tab gives null");
            T.Equal(ShellTabs.Events, ShellLinks.Target("event", "x").Tab, "Links: events");
        }

        static void Cards()
        {
            T.Equal(6, ReportCards.All.Length, "Reports: six cards");
            T.Check(ReportCards.Reason(ReportCards.Csv, true, true, true) == null, "Reports: CSV works with data");
            T.Check(ReportCards.Reason(ReportCards.Csv, false, true, true) != null, "Reports: CSV needs data");
            T.Check(ReportCards.Reason(ReportCards.Collect, true, true, true) == null, "Reports: Collect works on this PC");
            T.Check(ReportCards.Reason(ReportCards.Collect, true, false, true) != null, "Reports: Collect needs this PC");
            T.Check(ReportCards.Reason(ReportCards.Collect, true, true, false) != null, "Reports: Collect off when not ready");
            T.Equal("Demo data", SourceChip.Text(true, null, null, "CONTOSO-PC042"), "Source: demo");
            T.Equal("This PC · CONTOSO-PC042", SourceChip.Text(false, null, null, "CONTOSO-PC042"), "Source: this PC");
            T.Equal("Snapshot: a.json", SourceChip.Text(false, @"C:\x\a.json", null, "C"), "Source: snapshot");
            T.Equal("CONTOSO-PC042 over the network", SourceChip.Text(false, null, "CONTOSO-PC042", "C"), "Source: remote");
        }

        // TrackVice runs "PolicyVice.exe /snapshot <file>" and reads exit code 0 or 2 as saved. No window, no update, no usage question.
        static void AgentContract()
        {
            StartArgs a = StartArgs.Parse(A("/snapshot", "C:\\t\\ada.json"));
            T.Check(StartRoute.IsCommandLine(a.Rest), "Agent: /snapshot is the command line");
            T.Equal(2, a.Rest.Length, "Agent: both arguments stay");
            T.Equal("/snapshot", a.Rest[0], "Agent: the verb stays first");
            a = StartArgs.Parse(A("--theme", "vice", "/snapshot", "f.json"));
            T.Check(StartRoute.IsCommandLine(a.Rest) && a.Rest[0] == "/snapshot", "Agent: window options in front do not hide the verb");
            a = StartArgs.Parse(A("--layout", "new", "/snapshot", "f.json", "--fold"));
            T.Check(StartRoute.IsCommandLine(a.Rest) && a.Rest.Length == 2, "Agent: layout options are taken out");
            a = StartArgs.Parse(A("--snapshot", "f.json"));
            T.Check(StartRoute.IsCommandLine(a.Rest), "Agent: a dash verb is the command line");
            a = StartArgs.Parse(A("--bogus"));
            T.Check(StartRoute.IsCommandLine(a.Rest) && a.Rest[0] == "--bogus", "Agent: an unknown option stays for the command line to refuse");
            a = StartArgs.Parse(A("--layout", "new", "--demo"));
            T.Check(!StartRoute.IsCommandLine(a.Rest), "Agent: --demo opens the window");
            T.Equal("new", a.Layout, "Agent: --layout new is read");
            a = StartArgs.Parse(A("c:\\x\\file.json"));
            T.Check(!StartRoute.IsCommandLine(a.Rest), "Agent: a file name opens the window");
            T.Check(!StartRoute.IsCommandLine(new string[0]) && !StartRoute.IsCommandLine(null), "Agent: no arguments open the window");
            T.Equal(0, StartRoute.ExitCode(0, 0, 0, 0), "Agent: exit 0 when nothing is found");
            T.Equal(2, StartRoute.ExitCode(0, 1, 0, 0), "Agent: exit 2 when something is found");
            T.Equal(2, StartRoute.ExitCode(0, 0, 0, 3), "Agent: unmanaged counts");
            T.Check(StartRoute.IsSavedExitCode(0) && StartRoute.IsSavedExitCode(2) && !StartRoute.IsSavedExitCode(1), "Agent: 0 and 2 are saved, 1 is not");
            a = StartArgs.Parse(A("--range", "9y", "--scale", "5", "--layout", "weird", "--theme", "nothing"));
            T.Check(a.Range == null && a.Scale == null && a.Layout == null && a.Theme == null, "Agent: invalid values are ignored");
            T.Equal(0, a.Rest.Length, "Agent: invalid values do not reach the command line");
            a = StartArgs.Parse(A("--range", "30d", "--scale", "125", "--offline", "--shot", "o.png", "--page", "reports", "--size", "1480x900"));
            T.Equal("30d", a.Range, "Args: range");
            T.Equal("125", a.Scale, "Args: scale");
            T.Check(a.Offline && a.Shot == "o.png" && a.Page == "reports" && a.Width == 1480 && a.Height == 900, "Args: shot options");
            T.Equal(0, a.Rest.Length, "Args: all options taken out");
            System.Text.RegularExpressions.Regex semver = new System.Text.RegularExpressions.Regex(@"^\d+\.\d+\.\d+$");
            T.Check(semver.IsMatch(AppInfo.Version) || AppInfo.Version.Split('.').Length >= 3, "Agent: the version is numeric: " + AppInfo.Version);
        }
    }
}
