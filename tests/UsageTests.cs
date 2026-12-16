namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Usage data: opt-in, counts only, the message equals what What is sent shows.
    public static class UsageTests
    {
        static DateTime now = new DateTime(2026, 12, 15, 9, 0, 0);

        static UsageEnvironment Env()
        {
            UsageEnvironment e = new UsageEnvironment();
            e.Version = "3.0.0";
            e.WindowsBuild = "26100";
            e.WindowsVersion = "24H2";
            e.DotNetRelease = "533320";
            e.Theme = "vice";
            e.Language = "en-US";
            e.InstallType = "msi";
            return e;
        }

        static UsageData Make(MemorySettingStore store, List<string> sent)
        {
            UsageData u = new UsageData(store, ConnectionInfo.Parse(Usage.ConnectionString), delegate { return now; });
            u.Policy = delegate { return false; };
            u.Env = Env;
            if (sent != null) u.Post = delegate (string url, string body) { sent.Add(url); sent.Add(body); return true; };
            return u;
        }

        public static void Run()
        {
            // The connection string is the one of the other Vice tools, and nothing but https.
            ConnectionInfo ci = ConnectionInfo.Parse(Usage.ConnectionString);
            T.Check(ci != null, "the connection string reads");
            T.Equal("https://northeurope-2.in.applicationinsights.azure.com/v2/track", ci.TrackUrl, "messages go to the track address");
            T.Equal("Microsoft.ApplicationInsights.79bde6ec049e459f9f16d927278deb8e.Event", ci.EnvelopeName, "envelope name from the key");
            T.Check(ConnectionInfo.Parse("InstrumentationKey=79bde6ec-049e-459f-9f16-d927278deb8e;IngestionEndpoint=http://example.com/") == null, "an http endpoint is refused");
            T.Check(ConnectionInfo.Parse("InstrumentationKey=nope") == null && ConnectionInfo.Parse(null) == null && ConnectionInfo.Parse("") == null, "no key, no usage data");

            // The fixed list of counters: the names that the code uses are in it, others are dropped.
            string[] needed = { "starts", "settings", "update_installed", "demo", "compare", "layout_new", "layout_classic", "palette_open", "palette_run", "sidebar_fold",
                "page_home", "page_policies", "page_intune", "page_events", "page_pc", "page_devices", "page_reports",
                "read_local", "connect_pc", "snapshot_open", "snapshot_save", "sync", "watch", "devices_open", "export_report", "export_csv",
                "collect_diagnostics", "open_logvice", "open_trackvice", "get_tool", "lookup", "signin" };
            foreach (string n in needed) T.Check(UsageNames.IsCounter(n), "counter " + n + " exists");
            T.Equal(needed.Length, UsageNames.Counters.Length, "no counter that is not planned");
            T.Check(!UsageNames.IsCounter("customers") && !UsageNames.IsCounter("PC-1") && !UsageNames.IsCounter(null), "other names are not counters");
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            foreach (string n in UsageNames.Counters) { T.Check(!seen.ContainsKey(n), "counter " + n + " is listed once"); seen[n] = true; }

            // Off until turned on: nothing is counted, the question is due.
            MemorySettingStore store = new MemorySettingStore();
            List<string> sent = new List<string>();
            UsageData u = Make(store, sent);
            T.Check(!u.IsOn && u.NeedsQuestion && u.Available, "off by default, the question is due");
            u.Count("starts");
            T.Equal(0, u.Counted("starts"), "nothing is counted while it is off");
            T.Check(store.Values.Count == 0, "nothing is stored while it is off");
            T.Check(!u.SendPending(DateTime.UtcNow) && sent.Count == 0, "nothing is sent while it is off");

            // Turned on: an install ID, counts, the unknown names dropped.
            u.SetOn(true);
            T.Check(u.IsOn && !u.NeedsQuestion, "on after Turn on, no second question");
            T.Check(!string.IsNullOrEmpty(u.InstallId) && u.InstallId.Length == 36, "an install ID is made");
            u.Count("starts");
            u.Count("starts");
            u.Count("read_local");
            u.Count("not_a_counter");
            T.Equal(2, u.Counted("starts"), "two starts");
            T.Equal(0, u.Counted("not_a_counter"), "a name that is not in the list is dropped");
            u.Flush();
            T.Equal("2026-12-15", store.Get(UsageData.DayKey), "the day is stored");
            T.Check(store.Get(UsageData.CountsKey).Contains("starts=2") && !store.Get(UsageData.CountsKey).Contains("not_a_counter"), "the counts are stored");
            List<KeyValuePair<string, int>> back = UsageData.DecodeCounts("starts=2;bogus=4;read_local=x;settings=0;sync=3");
            T.Check(back.Count == 2 && back[0].Key == "starts" && back[1].Key == "sync", "counts are read back, bad entries dropped");

            // The day rolls on the first count after midnight and the finished day waits to be sent.
            now = new DateTime(2026, 12, 16, 8, 0, 0);
            u.Count("settings");
            List<string> days = u.PendingDays();
            T.Check(days.Count == 1 && days[0] == "2026-12-15", "yesterday waits to be sent");
            T.Equal(1, u.Counted("settings"), "today starts again");
            T.Equal(0, u.Counted("starts"), "yesterday's counts are not today's");

            // What is sent is what What is sent shows.
            string id;
            bool today;
            DateTime utc = new DateTime(2026, 12, 16, 7, 0, 0, DateTimeKind.Utc);
            string preview = u.Preview(utc, out id, out today);
            T.Check(!today && id == u.InstallId, "the preview shows the oldest day waiting");
            T.Check(u.SendPending(utc), "the day is sent");
            T.Equal(2, sent.Count, "one post");
            T.Equal(ci.TrackUrl, sent[0], "to the track address");
            T.Equal(preview, UsageJson.Pretty(sent[1]), "What is sent shows the message as it is sent");
            string body = sent[1];
            T.Check(body.StartsWith("[{") && body.EndsWith("}]"), "a list of envelopes");
            T.Check(body.Contains("\"ai.cloud.roleInstance\":\"PolicyVice\""), "the role is PolicyVice, so the workbook tells the tools apart");
            T.Check(body.Contains("\"ai.internal.sdkVersion\":\"policyvice:3.0.0\"") && body.Contains("\"ai.application.ver\":\"3.0.0\""), "version tags");
            T.Check(body.Contains("\"ai.location.ip\":\"0.0.0.0\""), "the address of the PC is not kept");
            T.Check(body.Contains("\"ai.device.osVersion\":\"10.0.26100\"") && body.Contains("\"name\":\"DailyUsage\""), "OS build and event name");
            T.Check(body.Contains("\"starts\":2") && body.Contains("\"read_local\":1"), "the counts of the day are measurements");
            T.Check(body.Contains("\"installType\":\"msi\"") && body.Contains("\"theme\":\"vice\"") && body.Contains("\"uiLanguage\":\"en-US\"") && body.Contains("\"windowsVersion\":\"24H2\"") && body.Contains("\"dotnetRelease\":\"533320\""), "the properties of the whitelist");
            T.Check(!body.Contains("customers") && !body.Contains("destinations") && !body.Contains("ways") && !body.Contains("TrackVice") && !body.Contains("LogVice"), "nothing from the other tools");
            T.Check(u.PendingDays().Count == 0, "a sent day is gone");

            // Failure keeps the day for the next start; a day older than a week is dropped.
            sent.Clear();
            u.Post = delegate (string url, string b) { return false; };
            now = new DateTime(2026, 12, 17, 8, 0, 0);
            u.Count("sync");
            T.Check(!u.SendPending(utc) && u.PendingDays().Count == 1, "a failed post keeps the day");
            MemorySettingStore old = new MemorySettingStore();
            old.Set(UsageData.StateKey, "on");
            old.Set(UsageData.IdKey, "11111111-1111-1111-1111-111111111111");
            old.Set(UsageData.PendingKey, "2026-12-01:starts=1|2026-12-12:starts=2");
            now = new DateTime(2026, 12, 17, 8, 0, 0);
            UsageData o = Make(old, null);
            o.Load();
            days = o.PendingDays();
            T.Check(days.Count == 1 && days[0] == "2026-12-12", "days older than " + UsageData.KeepDays + " days are dropped");

            // Every value is cleaned and cut; a name outside the lists never gets in.
            UsageEnvironment bad = Env();
            bad.Theme = "dark\"; DROP TABLE x /* C:\\Users\\ada */";
            bad.Language = new string('x', 1000);
            List<KeyValuePair<string, string>> extra = new List<KeyValuePair<string, string>>();
            extra.Add(new KeyValuePair<string, string>("computerName", "CONTOSO-PC042"));
            List<KeyValuePair<string, int>> meas = new List<KeyValuePair<string, int>>();
            meas.Add(new KeyValuePair<string, int>("starts", 1));
            meas.Add(new KeyValuePair<string, int>("secret", 9));
            string env = UsageJson.Envelope(ci, "DailyUsage", utc, "id", "2026-12-16", bad, extra, meas);
            T.Check(!env.Contains("CONTOSO") && !env.Contains("computerName") && !env.Contains("secret") && !env.Contains("C:") && !env.Contains("DROP TABLE"), "a value is cleaned and a name outside the lists is dropped");
            T.Check(env.Contains("\"starts\":1"), "a counter of the list stays");
            T.Check(!env.Contains(new string('x', 401)), "a value is at most 400 characters");

            // Turned off: everything is deleted.
            u.SetOn(false);
            T.Check(!u.IsOn && store.Get(UsageData.StateKey) == "off", "off is stored, so there is no second question");
            T.Check(!u.NeedsQuestion, "no question after No thanks");
            foreach (string k in new string[] { UsageData.IdKey, UsageData.DayKey, UsageData.CountsKey, UsageData.PendingKey, UsageData.CrashKey })
                T.Check(store.Get(k) == null, "turning off deletes " + k);
            u.Count("starts");
            T.Equal(0, u.Counted("starts"), "nothing is counted after it was turned off");

            // The policy beats the setting, and nothing turns it on.
            MemorySettingStore pol = new MemorySettingStore();
            pol.Set(UsageData.StateKey, "on");
            UsageData p = Make(pol, null);
            p.Policy = delegate { return true; };
            T.Check(!p.IsOn && !p.NeedsQuestion && p.PolicyOff, "DisableUsageData forces it off and hides the question");
            p.Count("starts");
            T.Equal(0, p.Counted("starts"), "nothing is counted by policy");
            MemorySettingStore pol2 = new MemorySettingStore();
            UsageData p2 = Make(pol2, null);
            p2.Policy = delegate { return true; };
            p2.SetOn(true);
            T.Check(!p2.IsOn && pol2.Get(UsageData.StateKey) == null, "Turn on does nothing under the policy");
            Func<string, object> real = Governance.Read;
            try
            {
                Governance.Read = delegate (string name) { return name == Governance.DisableUsageData ? (object)1 : null; };
                T.Check(Governance.UsageDataOff, "the policy value is read from HKLM\\SOFTWARE\\Policies\\PolicyVice");
                UsageData byValue = new UsageData(new MemorySettingStore(), ci, null);
                T.Check(byValue.PolicyOff, "the default policy reader is the Governance value");
                Governance.Read = delegate (string name) { return null; };
                T.Check(!Governance.UsageDataOff && !new UsageData(new MemorySettingStore(), ci, null).PolicyOff, "not set: not off");
            }
            finally { Governance.Read = real; }
            T.Equal("HKLM\\SOFTWARE\\Policies\\PolicyVice", UsageData.PolicyKey, "the policy key");
            T.Equal("DisableUsageData", UsageData.PolicyValue, "the policy value");

            // A crash: the type and the names of PolicyVice's own methods, never the message.
            Exception boom = null;
            try { throw new InvalidOperationException("secret C:\\Users\\ada\\file.txt CONTOSO-PC042"); }
            catch (Exception ex) { boom = ex; }
            string crash = UsageData.CrashText(boom);
            T.Check(crash.StartsWith("System.InvalidOperationException") && crash.Contains("PolicyVice.Tests.UsageTests.Run"), "the crash text has the type and the PolicyVice frames");
            T.Check(!crash.Contains("secret") && !crash.Contains("CONTOSO") && !crash.Contains("ada"), "the crash text has no message");
            MemorySettingStore cs = new MemorySettingStore();
            List<string> csent = new List<string>();
            UsageData c = Make(cs, csent);
            c.SetOn(true);
            now = new DateTime(2026, 12, 20, 9, 0, 0);
            c.RecordCrash(boom);
            T.Check(cs.Get(UsageData.CrashKey) != null, "the crash waits for the next start");
            T.Check(c.SendPending(utc) && csent.Count == 2 && csent[1].Contains("\"name\":\"Crash\"") && csent[1].Contains("\"exception\":\"System.InvalidOperationException\"") && csent[1].Contains("\"frames\""), "the crash is sent as a Crash event");
            T.Check(cs.Get(UsageData.CrashKey) == null, "a sent crash is gone");

            // The run: only the window counts, not the command line, a screenshot run or a blocked place.
            Usage.Reset();
            Func<string> gate = Usage.Gate;
            try
            {
                MemorySettingStore rs = new MemorySettingStore();
                UsageData d = Make(rs, null);
                d.SetOn(true);
                Usage.Use(d);
                Usage.Count("starts");
                T.Equal(0, d.Counted("starts"), "before Start nothing is counted (the command line never starts it)");
                Usage.Gate = delegate { return UpdateGate.NoWindow; };
                T.Check(Usage.Blocked != null, "without a window gate nothing is allowed");
                Usage.Start(true);
                Usage.Count("starts");
                T.Equal(0, d.Counted("starts"), "a screenshot run counts nothing");
                Usage.Start(false);
                T.Check(!Usage.Running, "a blocked place counts nothing");
                Usage.Count("starts");
                T.Equal(0, d.Counted("starts"), "blocked: nothing is counted");
                Usage.Reset();
                Usage.Use(d);
                Usage.Gate = delegate { return null; };
                Usage.Start(false);
                T.Check(Usage.Running && d.Counted("starts") == 1, "the window counts the start");
                T.Check(Usage.SendArmed, "the window sends the waiting days after 20 seconds");
                Usage.Count("settings");
                T.Equal(1, d.Counted("settings"), "a count of the window");
                Usage.Crash(boom);
                T.Check(rs.Get(UsageData.CrashKey) != null, "the window records a crash");
                Usage.Exit();
                T.Check(rs.Get(UsageData.CountsKey).Contains("settings=1"), "the counts are written at exit");
            }
            finally
            {
                Usage.Exit();
                Usage.Reset();
                Usage.Gate = gate;
            }
            // A demo run counts but never arms the timer that sends.
            try
            {
                Usage.Reset();
                MemorySettingStore ds = new MemorySettingStore();
                UsageData dd = Make(ds, null);
                dd.SetOn(true);
                Usage.Use(dd);
                Usage.Gate = delegate { return null; };
                Usage.Start(false, true);
                T.Check(Usage.Running && dd.Counted("starts") == 1, "a demo run counts");
                T.Check(!Usage.SendArmed, "a demo run sends nothing");
            }
            finally
            {
                Usage.Exit();
                Usage.Reset();
                Usage.Gate = gate;
            }
            UsageHooks.Crashed(boom);
            T.Check(true, "the crash hook outside a window run does nothing");

            // The words.
            foreach (string text in new string[] { UsageText.Title, UsageText.Why, UsageText.What, UsageText.Off, UsageText.Setting, UsageText.SettingMore, UsageText.Short, UsageText.Where })
                T.Check(!text.Contains("TrackVice") && !text.Contains("LogVice") && !text.Contains("customer"), "the usage text is about PolicyVice only");
            T.Check(UsageText.What.Contains("/snapshot") && UsageText.SettingMore.Contains("DisableUsageData") && UsageText.SettingMore.Contains("HKLM\\SOFTWARE\\Policies\\PolicyVice"), "the text names the policy and the command line");
            T.Check(UsageText.Where.Contains("90 days") && UsageText.Where.Contains("EU"), "the text says where and how long");
            now = new DateTime(2026, 12, 15, 9, 0, 0);
        }
    }
}
