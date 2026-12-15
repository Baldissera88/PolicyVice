namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class SettingsTests
    {
        public static void Run()
        {
            Catalog();
            Changed();
            Search();
            Policy();
            Transfer();
            PageState();
            Paths();
            Privacy();
        }

        static void Catalog()
        {
            HashSet<string> ids = new HashSet<string>();
            foreach (SettingDef d in SettingsCatalog.All)
            {
                T.Check(ids.Add(d.Id), "setting id is unique: " + d.Id);
                T.Check(SettingsCatalog.Page(d.Page) != null, "setting " + d.Id + " is on a known page");
                T.Check(!string.IsNullOrEmpty(d.Summary), "setting " + d.Id + " has a description");
            }
            foreach (SettingPage p in SettingsCatalog.Pages)
                T.Check(SettingsCatalog.On(p.Id).Count > 0, "page " + p.Title + " has settings");
            T.Equal(8, SettingsCatalog.Pages.Length, "General, Appearance, Reading, Names and sign-in, Updates, Vice tools, Data and privacy, What you need");
            T.Equal(SettingsCatalog.General, SettingsCatalog.Remembered("nonsense"), "an unknown saved page opens General");
            T.Equal(SettingsCatalog.Names, SettingsCatalog.Remembered("names"), "a saved page is remembered");
            // Every setting PolicyVice keeps is in the catalog, with the default the program uses.
            string[] keys = { "Theme", "OpenOnOverview", "EventDays", "WatchAfterSync", "GraphClientId", "UpdateCheck", "UpdateInstall", "LogVicePath", "SnapshotFolder" };
            foreach (string k in keys)
            {
                bool found = false;
                foreach (SettingDef d in SettingsCatalog.All) if (Array.IndexOf(d.Keys, k) >= 0) found = true;
                T.Check(found, "the value " + k + " is a setting");
            }
            T.Equal("7", SettingsCatalog.Find("eventdays").Defaults[0], "seven days is the default");
            T.Equal(Palettes.Default, SettingsCatalog.Find("theme").Defaults[0], "the theme default is the default theme");
        }

        static void Changed()
        {
            MemorySettingStore s = new MemorySettingStore();
            SettingDef days = SettingsCatalog.Find("eventdays");
            T.Check(!days.Changed(s), "nothing saved is the default");
            s.Set("EventDays", "7");
            T.Check(!days.Changed(s), "the default saved is not a change");
            s.Set("EventDays", "30");
            T.Check(days.Changed(s), "another value is a change");
            SettingDef w = SettingsCatalog.Find("watchaftersync");
            s.Set("WatchAfterSync", "false");
            T.Check(w.Changed(s), "false counts as off, which is not the default on");
            s.Set("WatchAfterSync", "1");
            T.Check(!w.Changed(s), "1 is the default");
            s.Set("OpenOnOverview", "0");
            s.Set("Theme", "Amber");
            T.Equal(1, SettingsCatalog.ChangedOn(SettingsCatalog.General, s).Count - 1, "the theme and the start tab are both changed on General");
            T.Equal(1, SettingsCatalog.ChangedOn(SettingsCatalog.Reading, s).Count, "the days are changed on Reading");
            int n = SettingsCatalog.Reset(SettingsCatalog.General, s);
            T.Equal(2, n, "Reset removes both saved values of the page");
            T.Check(s.Get("Theme") == null && s.Get("OpenOnOverview") == null, "the defaults apply again");
            T.Equal("30", s.Get("EventDays"), "other pages are left alone");
            T.Check(!SettingsCatalog.Find("clientid").Resettable, "the client ID has no default, so it is never reset");
            T.Check(SettingsCatalog.Resettable(SettingsCatalog.Names) && SettingsCatalog.On(SettingsCatalog.Names).FindAll(delegate (SettingDef d) { return d.Resettable; }).Count == 1, "the sign-in page resets only the sign-in method");
            T.Check(SettingsCatalog.Resettable(SettingsCatalog.Updates), "the updates page can be reset");
        }

        static void Search()
        {
            T.Check(SettingsCatalog.Search("").Count == 0, "an empty search finds nothing");
            List<SettingDef> hits = SettingsCatalog.Search("theme");
            T.Check(hits.Count > 0 && hits[0].Id == "theme", "the name comes first");
            hits = SettingsCatalog.Search("tenant");
            T.Check(hits.Count > 0, "the tenant is found in the sign-in settings");
            hits = SettingsCatalog.Search("disablesignin");
            T.Check(hits.Count > 0 && hits[0].Page == SettingsCatalog.Names, "the policy value is found on the sign-in page");
            T.Check(SettingsCatalog.Search("zzzzqq").Count == 0, "no match");
        }
        static void Policy()
        {
            Func<string, object> old = Governance.Read;
            try
            {
                Governance.Read = delegate (string n) { return null; };
                T.Check(SettingsPolicy.Locks().Count == 0, "policy: nothing set, nothing locked");
                Governance.Read = delegate (string n) { return n == "DisableUpdateCheck" || n == "DisableHistory" || n == "DisableUsageData" ? (object)1 : null; };
                T.Check(SettingsPolicy.Lock("updatecheck") != null && SettingsPolicy.Lock("history") != null && SettingsPolicy.Lock("usagedata") != null, "policy: a DWORD of 1 locks the setting");
                T.Check(SettingsPolicy.Lock("theme") == null, "policy: a setting without a policy is never locked");
                T.Equal(SettingsPolicy.Locks().Count, SettingsPolicy.Locks().FindAll(delegate (PolicyLock l) { return SettingsPolicy.Text(l).Length > 0; }).Count, "policy: every lock has a line to show");
                Governance.Read = delegate (string n) { return n == "DisableHistory" ? (object)0 : null; };
                T.Check(SettingsPolicy.Lock("history") == null, "policy: 0 is not a lock");
                Governance.Read = delegate (string n) { return n == "DisableHistory" ? (object)"1" : null; };
                T.Check(SettingsPolicy.Lock("history") != null, "policy: a number written as text counts the way the feature reads it");
                Governance.Read = delegate (string n) { throw new InvalidOperationException(); };
                T.Check(SettingsPolicy.Lock("history") == null, "policy: a registry that cannot be read locks nothing");
            }
            finally { Governance.Read = old; }
            foreach (PolicyDef p in SettingsPolicy.All)
                T.Check(SettingsCatalog.Find(p.Setting) != null, "policy: " + p.Name + " belongs to a setting of the catalog");
        }

        static void Transfer()
        {
            MemorySettingStore s = new MemorySettingStore();
            s.Set("Theme", "Amber");
            s.Set("EventDays", "30");
            s.Set("UsageData", "1");
            s.Set("UsageId", "abc");
            s.Set("GraphClientId", "00000000-0000-0000-0000-000000000000");
            string json = SettingsTransfer.Export(s, "3.0.0");
            T.Check(json.Contains("PolicyVice settings") && json.Contains("Amber") && json.Contains("EventDays"), "file: the settings are in the file");
            T.Check(!json.Contains("UsageId") && !json.Contains("UsageData") && !json.Contains("GraphClientId") && !json.Contains("00000000-0000"), "file: usage data, its ID and the client ID never leave");
            MemorySettingStore t = new MemorySettingStore();
            SettingsImport plan = SettingsTransfer.Plan(json, t);
            T.Check(plan.Error == null && plan.Changes.Count == 2, "file: a file from here plans two changes on a clean store");
            T.Equal(0, t.Values.Count, "file: planning writes nothing");
            T.Check(SettingsTransfer.Plan(json, s).Changes.Count == 0, "file: the same store has nothing to change");
            plan = SettingsTransfer.Plan(json, t, delegate (SettingDef d) { return d.Id == "eventdays"; });
            T.Check(plan.Changes.Count == 1 && plan.Skipped.Count == 1 && plan.Skipped[0].Contains("policy"), "file: a locked setting is skipped and said");
            T.Check(SettingsTransfer.Plan("not json", t).Error != null, "file: nonsense is refused");
            T.Check(SettingsTransfer.Plan("{\"Kind\":\"other\",\"Version\":1,\"Settings\":[]}", t).Error != null, "file: another kind of file is refused");
            T.Check(SettingsTransfer.Plan(new string('x', SettingsTransfer.MaxDocument + 1), t).Error != null, "file: a big file is refused");
            string why;
            T.Check(SettingsTransfer.Check("EventDays", "0", out why) == null && why != null, "file: 0 days is refused");
            T.Check(SettingsTransfer.Check("EventDays", "91", out why) == null, "file: 91 days is refused");
            T.Equal("90", SettingsTransfer.Check("EventDays", "90", out why), "file: 90 days is taken");
            T.Check(SettingsTransfer.Check("Theme", "Nope", out why) == null, "file: an unknown theme is refused");
            T.Equal("new", SettingsTransfer.Check("Layout", "NEW", out why), "file: the layout is normalised");
            T.Check(SettingsTransfer.Check("TimeRange", "5y", out why) == null, "file: an unknown range is refused");
            T.Equal("1", SettingsTransfer.Check("WatchAfterSync", "true", out why), "file: a boolean as text is normalised");
            T.Check(SettingsTransfer.Check("WatchAfterSync", "maybe", out why) == null, "file: a bad boolean is refused");
            T.Check(SettingsTransfer.Check("Theme", "a\u0001b", out why) == null, "file: a control character is refused");
            foreach (string k in SettingsTransfer.Keys())
                T.Check(k != "UsageData" && k != "GraphClientId" && k != "UsageId", "file: " + k + " is allowed in a file");
        }

        static void PageState()
        {
            string state = SettingsPageState.Make("names", null);
            T.Equal("page=names", state, "state: a page");
            string page, setting;
            SettingsPageState.Parse(SettingsPageState.Make(null, "eventdays"), out page, out setting);
            T.Check(page == SettingsCatalog.Reading && setting == "eventdays", "state: a setting brings its page");
            SettingsPageState.Parse("junk;;=", out page, out setting);
            T.Check(page == SettingsCatalog.General && setting == null, "state: nonsense opens General");
            T.Check(SettingsPageState.Make("nope", null) == null, "state: an unknown page has no state");
            T.Equal("page=appearance", SettingsPageState.FromSelect("appearance"), "state: --select by page");
            T.Check(SettingsPageState.FromSelect("zzz") == null, "state: --select with nothing known");
        }

        static void Paths()
        {
            bool was = ShownPath.Pretend;
            string self = ShownPath.Self;
            try
            {
                ShownPath.Pretend = false;
                T.Equal("/home/x/y", ShownPath.Of("/home/x/y"), "path: shown as it is");
                ShownPath.Pretend = true;
                ShownPath.Self = "/opt/pv/PolicyVice.exe";
                T.Equal(ShownPath.Exe, ShownPath.Of("/opt/pv/PolicyVice.exe"), "path: the exe in the demos");
                T.Check(ShownPath.InText("Kept in /opt/pv/PolicyVice.exe.").Contains(@"C:\Program Files\PolicyVice\PolicyVice.exe"), "path: a path in a sentence");
                T.Check(!ShownPath.Of("/opt/pv/PolicyVice.exe").Contains("/opt"), "path: nothing real is left");
            }
            finally { ShownPath.Pretend = was; ShownPath.Self = self; }
        }

        static void Privacy()
        {
            MemorySettingStore s = new MemorySettingStore();
            T.Check(SettingsCatalog.Find("usagedata") != null && SettingsCatalog.Find("usageinfo") != null, "privacy: the rows of the usage data exist");
            T.Check(!SettingsCatalog.Find("usagedata").Changed(s), "privacy: usage data has no default to change");
            T.Equal("7d", SettingsCatalog.Find("timerange").Defaults[0], "catalog: seven days is the range");
            T.Equal("classic", SettingsCatalog.Find("layout").Defaults[0], "catalog: Classic is the layout");
            T.Equal(SettingsCatalog.ChangedAll(s).Count, 0, "catalog: nothing is changed on a clean store");
            s.Set("TimeRange", "30d");
            s.Set("EventDays", "30");
            T.Equal(2, SettingsCatalog.ChangedAll(s).Count, "catalog: two changes across the pages");
            T.Equal(1, SettingsCatalog.ResetOne("timerange", s), "catalog: one setting reset");
            T.Check(s.Get("TimeRange") == null && s.Get("EventDays") == "30", "catalog: only that one");
            T.Check(SettingsCatalog.ReadsAgain("eventdays") && !SettingsCatalog.ReadsAgain("theme"), "catalog: the days read again");
            string all = "";
            foreach (SettingDef d in SettingsCatalog.All) all += d.Title + " " + d.Summary + " ";
            T.Check(!all.Contains("sends nothing by itself") && !all.Contains("counts nothing"), "privacy: no text says nothing is ever sent");
        }
    }
}
