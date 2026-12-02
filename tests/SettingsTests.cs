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
            T.Equal(7, SettingsCatalog.Pages.Length, "General, Reading, Names and sign-in, Updates, LogVice, Data and privacy, What you need");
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
    }
}
