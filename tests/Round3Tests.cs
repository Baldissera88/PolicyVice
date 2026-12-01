namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // Names, throttling, history noise, owners of policy values, orphans, safe files, device report, changelog, timing.
    public static class Round3Tests
    {
        const string Pm = @"HKLM\SOFTWARE\Microsoft\PolicyManager";
        const string Intune = "3A1B2C3D-0000-4000-8000-000000000001";
        const string Other = "7E5F6A7B-0000-4000-8000-000000000002";
        const string Gone = "9C8D7E6F-0000-4000-8000-000000000003";
        const string UserSid = "S-1-5-21-1-2-3-1001";

        static void Check(bool ok, string what) { T.Check(ok, "round3: " + what); }

        static string TempDir(string name)
        {
            string d = Path.Combine(Path.GetTempPath(), "policyvice-r3-" + name + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(d);
            return d;
        }

        // ---- a fake Graph ----

        sealed class FakeApi : IGraphApi
        {
            public Dictionary<string, GraphReply> Answers = new Dictionary<string, GraphReply>(StringComparer.OrdinalIgnoreCase);
            public List<string> Calls = new List<string>();

            public GraphReply Get(string url)
            {
                Calls.Add(url);
                GraphReply r;
                if (Answers.TryGetValue(url, out r)) return r;
                foreach (KeyValuePair<string, GraphReply> kv in Answers)
                    if (url.StartsWith(kv.Key + "?", StringComparison.OrdinalIgnoreCase)) return kv.Value;
                return Reply(404, "{\"error\":{\"code\":\"ResourceNotFound\",\"message\":\"Resource not found\"}}");
            }

            public GraphReply Post(string path, string body)
            {
                Calls.Add("POST " + path);
                GraphReply r;
                return Answers.TryGetValue("POST " + path, out r) ? r : Reply(404, "{}");
            }
        }

        static GraphReply Reply(int status, string json)
        {
            GraphReply r = new GraphReply();
            r.Status = status;
            r.Json = ImeJson.Parse(json) as Dictionary<string, object>;
            return r;
        }

        static ImeItem Item(string kind, string id)
        {
            ImeItem i = new ImeItem();
            i.Kind = kind;
            i.Id = id;
            return i;
        }

        static PolicySetting Find(Snapshot s, string layer, string area, string name)
        {
            foreach (PolicySetting p in s.Settings)
                if (p.Layer == layer && string.Equals(p.Area, area, StringComparison.OrdinalIgnoreCase) && p.Name == name) return p;
            return null;
        }

        public static void Run()
        {
            NameTests();
            Throttle();
            Files();
            HistoryNoise();
            OwnerRules();
            OrphanRules();
            Reports();
            Misc();
        }

        // ---------------------------------------------------------------- names

        static void NameTests()
        {
            Check(IdKey.Normalize("{5C2E9A71-3B4D-4F08-A6E1-90D2C7B4E318}") == "5c2e9a71-3b4d-4f08-a6e1-90d2c7b4e318", "braces and capitals");
            Check(IdKey.Normalize("5C2E9A71-3B4D-4F08-A6E1-90D2C7B4E318_3") == "5c2e9a71-3b4d-4f08-a6e1-90d2c7b4e318", "revision suffix");
            Check(IdKey.Normalize("5c2e9a71-3b4d-4f08-a6e1-90d2c7b4e318_b3a2c1") == "5c2e9a71-3b4d-4f08-a6e1-90d2c7b4e318", "hash suffix");
            Check(IdKey.Normalize("IntuneManagementExtension") == null, "no GUID");
            Check(IdKey.Short("{5C2E9A71-3B4D-4F08-A6E1-90D2C7B4E318}") == "5c2e9a71", "short id");

            // The lists: two pages, upper-case ID, and an app type that is not a Win32 app.
            FakeApi api = new FakeApi();
            api.Answers["/beta/deviceAppManagement/mobileApps?$select=id,displayName"] = Reply(200, "{\"value\":[{\"id\":\"AAAAAAAA-0000-4000-8000-000000000001\",\"displayName\":\"Contoso Win32 App\"}],\"@odata.nextLink\":\"https://graph.microsoft.com/beta/deviceAppManagement/mobileApps?$skiptoken=2\"}");
            api.Answers["https://graph.microsoft.com/beta/deviceAppManagement/mobileApps?$skiptoken=2"] = Reply(200, "{\"value\":[{\"id\":\"aaaaaaaa-0000-4000-8000-000000000002\",\"displayName\":\"Contoso Store App\",\"@odata.type\":\"#microsoft.graph.winGetApp\"}]}");
            api.Answers["/beta/deviceManagement/deviceManagementScripts?$select=id,displayName"] = Reply(200, "{\"value\":[{\"id\":\"bbbbbbbb-0000-4000-8000-000000000001\",\"displayName\":\"Contoso Script\"}]}");
            api.Answers["/beta/deviceManagement/deviceHealthScripts?$select=id,displayName"] = Reply(200, "{\"value\":[]}");
            // An ID the lists do not have: found one by one. Another is gone (404 everywhere).
            api.Answers["/beta/deviceAppManagement/mobileApps/cccccccc-0000-4000-8000-000000000001"] = Reply(200, "{\"id\":\"cccccccc-0000-4000-8000-000000000001\",\"displayName\":\"Contoso Hidden App\"}");
            IntuneNameReader.PauseMs = 0;
            List<ImeItem> items = new List<ImeItem>();
            items.Add(Item(ImeKinds.Win32App, "AAAAAAAA-0000-4000-8000-000000000001_2"));
            items.Add(Item(ImeKinds.Win32App, "{aaaaaaaa-0000-4000-8000-000000000002}"));
            items.Add(Item(ImeKinds.Win32App, "cccccccc-0000-4000-8000-000000000001"));
            items.Add(Item(ImeKinds.Win32App, "dddddddd-0000-4000-8000-000000000001"));
            items.Add(Item(ImeKinds.PlatformScript, "bbbbbbbb-0000-4000-8000-000000000001"));
            DateTime now = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
            NameReadResult r = IntuneNameReader.Read(api, items, null, now, null);
            Check(r.FromLists == 3, "three names from the lists across pages: " + r.FromLists);
            Check(r.FromLookups == 1 && r.Deleted == 1, "one found one by one, one deleted: " + r.FromLookups + "/" + r.Deleted);
            Check(r.Problems.Count == 0, "no problems: " + string.Join("; ", r.Problems.ToArray()));
            Check(api.Calls.Contains("/beta/deviceAppManagement/mobileApps/dddddddd-0000-4000-8000-000000000001") && api.Calls.Contains("/beta/deviceManagement/deviceHealthScripts/dddddddd-0000-4000-8000-000000000001"), "a missing ID is asked in every kind before it is called deleted");
            Check(!api.Calls.Contains("/beta/deviceAppManagement/mobileApps/aaaaaaaa-0000-4000-8000-000000000001"), "named IDs are not asked again");
            int named = NameCache.Apply(items, r.Names);
            Check(named == 4, "four items named: " + named);
            Check(items[0].DisplayName == "Contoso Win32 App" && items[1].DisplayName == "Contoso Store App" && items[2].DisplayName == "Contoso Hidden App", "names applied for every ID form");
            Check(items[3].Deleted && items[3].DisplayName == "Deleted in Intune (dddddddd)", "deleted shown with the short ID: " + items[3].DisplayName);

            // The deleted mark is saved and not asked again, until 30 days have passed.
            string dir = TempDir("names");
            string file = Path.Combine(dir, "names.tsv");
            NameCache.SaveFile(file, r.Names);
            Dictionary<string, string> back = NameCache.LoadFile(file);
            Check(back.Count == r.Names.Count && NameCache.IsDeleted(back["dddddddd-0000-4000-8000-000000000001"]), "deleted mark survives a save");
            Check(NameCache.Count(back) == 4, "names counted without marks");
            Check(NameCache.Unresolved(items, back, now.AddDays(1)).Count == 0, "nothing asked again the next day");
            Check(NameCache.Unresolved(items, back, now.AddDays(40)).Count == 1, "a deleted mark is checked again after 30 days");
            List<ImeItem> fresh = new List<ImeItem>();
            fresh.Add(Item(ImeKinds.Win32App, "dddddddd-0000-4000-8000-000000000001"));
            NameCache.Apply(fresh, back);
            Check(fresh[0].Deleted, "a start without sign-in shows Deleted in Intune");

            // A throttled one-by-one lookup stops after the first and says so.
            FakeApi busy = new FakeApi();
            busy.Answers["/beta/deviceAppManagement/mobileApps?$select=id,displayName"] = Reply(429, "{ \"_version\": 3, \"Message\": \"Too many requests\", \"CustomApiErrorPhrase\": \"\", \"RetryAfter\": null }");
            busy.Answers["/beta/deviceAppManagement/mobileApps/eeeeeeee-0000-4000-8000-000000000001"] = Reply(429, "{\"x\":1}");
            List<ImeItem> two = new List<ImeItem>();
            two.Add(Item(ImeKinds.Win32App, "eeeeeeee-0000-4000-8000-000000000001"));
            two.Add(Item(ImeKinds.Win32App, "eeeeeeee-0000-4000-8000-000000000002"));
            NameReadResult rb = IntuneNameReader.Read(busy, two, null, now, null);
            Check(rb.Deleted == 0, "a busy service never means deleted");
            Check(rb.Problems.Count >= 1 && rb.Problems[0].Contains("busy") && !rb.Problems[0].Contains("{") && !rb.Problems[0].Contains("_version"), "plain sentence, no JSON: " + string.Join("|", rb.Problems.ToArray()));
            int asked = 0;
            foreach (string c in busy.Calls) if (c.Contains("eeeeeeee-0000-4000-8000-00000000000")) asked++;
            Check(asked == 1, "stops after the first throttled lookup: " + asked);

            // A next page outside Microsoft Graph is not followed.
            FakeApi evil = new FakeApi();
            evil.Answers["/beta/deviceAppManagement/mobileApps?$select=id,displayName"] = Reply(200, "{\"value\":[],\"@odata.nextLink\":\"https://evil.example.com/steal\"}");
            NameReadResult re = IntuneNameReader.Read(evil, null, null, now, null);
            Check(re.Problems.Exists(delegate (string x) { return x.Contains("outside Microsoft Graph"); }) && !evil.Calls.Contains("https://evil.example.com/steal"), "foreign next link refused");

            Check(IntuneNameReader.IsNotFound(Reply(400, "{\"error\":{\"code\":\"BadRequest\",\"message\":\"Resource not found for the segment\"}}")), "400 with not found text");
            Check(!IntuneNameReader.IsNotFound(Reply(400, "{\"error\":{\"code\":\"BadRequest\",\"message\":\"Bad filter\"}}")), "other 400 is no deletion");

            // Provider and path names.
            Snapshot s = new Snapshot();
            Enrollment e = new Enrollment();
            e.Id = Intune; e.ProviderId = "MS DM Server"; e.Upn = "anna@contoso.com";
            s.Enrollments.Add(e);
            Enrollment u = new Enrollment();
            u.Id = Other; u.ProviderId = null; u.EnrollmentType = 32;
            s.Enrollments.Add(u);
            Enrollment cm = new Enrollment();
            cm.Id = Gone; cm.ProviderId = "WMI_Bridge_SCCM_Server"; cm.EnrollmentType = 12;
            s.Enrollments.Add(cm);
            Check(Names.ProviderLabel(s, "{" + Intune + "}") == "Intune (anna@contoso.com)", "Intune provider named");
            Check(Names.ProviderLabel(s, Other) == "Windows Update deployment service", "type 32 named: " + Names.ProviderLabel(s, Other));
            Check(Names.ProviderLabel(s, Gone) == "Configuration Manager (co-management)", "co-management named");
            Check(Names.ProviderLabel(s, "11111111-0000-4000-8000-000000000009") == "removed enrollment 11111111", "unknown provider named as removed");
            string pl = Names.PathLabel(s, @"HKLM\SOFTWARE\Microsoft\PolicyManager\providers\" + Intune + @"\default\Device");
            Check(pl.Contains("Intune (anna@contoso.com)") && pl.Contains("one MDM provider"), "denied path named: " + pl);
            Check(Enrollment.TypeName(31) == "Cloud authority (Windows)" && Enrollment.TypeName(26).StartsWith("Microsoft management platform"), "enrollment type names");

            // Profile without a name.
            List<ReportRow> rows = new List<ReportRow>();
            ReportRow rr = new ReportRow();
            rr.PolicyId = "ffffffff-0000-4000-8000-000000000001"; rr.PolicyName = ""; rr.BaseType = "DeviceManagementConfigurationPolicy"; rr.Status = 2;
            rows.Add(rr);
            List<IntuneProfile> prof = IntuneReport.ToProfiles(rows);
            Check(prof.Count == 1 && prof[0].Name == "Unnamed profile (ffffffff)", "an unnamed profile is not a bare GUID: " + prof[0].Name);
        }

        // ---------------------------------------------------------------- throttling and errors

        static void Throttle()
        {
            DateTime now = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            Check(Retry.ParseRetryAfter("7", now) == TimeSpan.FromSeconds(7), "Retry-After seconds");
            Check(Retry.ParseRetryAfter(" 120 ", now) == TimeSpan.FromSeconds(120), "Retry-After with spaces");
            TimeSpan? d = Retry.ParseRetryAfter("Tue, 01 Dec 2026 12:00:30 GMT", now);
            Check(d.HasValue && Math.Abs(d.Value.TotalSeconds - 30) < 0.5, "Retry-After HTTP date");
            Check(Retry.ParseRetryAfter("Tue, 01 Dec 2026 11:00:00 GMT", now) == TimeSpan.Zero, "a date in the past is zero");
            Check(Retry.ParseRetryAfter("soon", now) == null && Retry.ParseRetryAfter("", now) == null && Retry.ParseRetryAfter(null, now) == null, "junk Retry-After");
            Check(Retry.ParseRetryAfter("-5", now) == null && Retry.ParseRetryAfter("99999999", now) == null, "negative and absurd Retry-After");

            Random rng = new Random(1);
            TimeSpan? w = Retry.Delay(0, TimeSpan.FromSeconds(10), TimeSpan.Zero, rng);
            Check(w.HasValue && w.Value.TotalSeconds >= 10 && w.Value.TotalSeconds < 14, "wait is Retry-After plus a little: " + (w.HasValue ? w.Value.TotalSeconds.ToString() : "null"));
            Check(Retry.Delay(0, TimeSpan.FromSeconds(70), TimeSpan.Zero, rng) == null, "a wait over the 60 s budget gives up");
            Check(Retry.Delay(1, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(40), rng) == null, "budget counts the time already spent");
            TimeSpan? g0 = Retry.Delay(0, null, TimeSpan.Zero, rng), g2 = Retry.Delay(2, null, TimeSpan.Zero, rng);
            Check(g0.HasValue && g2.HasValue && g0.Value.TotalSeconds >= 2 && g2.Value.TotalSeconds >= 8, "growing wait without Retry-After");
            Check(Retry.Delay(Retry.MaxAttempts, null, TimeSpan.Zero, rng) == null, "attempts are limited");
            Check(Retry.IsRetryable(429) && Retry.IsRetryable(503) && !Retry.IsRetryable(404) && !Retry.IsRetryable(403), "retryable statuses");

            string t429 = GraphErrors.Explain(429, "{ \"_version\": 3, \"Message\": \"x\" }", "the profile states", "DeviceManagementManagedDevices.Read.All");
            Check(t429 == "Intune is busy (too many requests), so the profile states could not be read. Try again in a minute.", "429 sentence: " + t429);
            Check(GraphErrors.Explain(503, null, "the profiles", null).Contains("not answering") && GraphErrors.Explain(401, null, "x", null).StartsWith("The sign-in has expired"), "503 and 401 sentences");
            Check(GraphErrors.Explain(403, null, "the profiles", "P.Read.All").Contains("consent to P.Read.All"), "403 names the permission");
            Check(GraphErrors.Explain(404, null, "the Intune device", null) == "The Intune device was not found.", "404 sentence");
            Check(GraphErrors.Explain(500, "{ \"_version\": 3, \"Messa", "the profiles", null) == "Could not read the profiles (HTTP 500).", "raw JSON is dropped");
            Check(GraphErrors.Explain(500, "The service failed", "the profiles", null) == "Could not read the profiles (HTTP 500: The service failed).", "plain message is kept");
            Check(GraphErrors.Plain("<html>Bad gateway</html>", 100) == null && GraphErrors.Plain("[1,2]", 100) == null, "HTML and arrays are dropped");
            Check(GraphErrors.Sentence(new GraphException("{ \"a\": 1 }")) == "Intune could not be read.", "exception with JSON text");
            Check(GraphErrors.Explain(302, null, "the profiles", null).Contains("does not follow"), "redirect sentence");

            // The reader: a 429 on the template states is one plain sentence and the other parts still come.
            FakeApi api = new FakeApi();
            api.Answers["/beta/deviceManagement/managedDevices/11111111-2222-4333-8444-555555555555"] = Reply(200, "{\"id\":\"11111111-2222-4333-8444-555555555555\",\"deviceName\":\"CONTOSO-LT0417\",\"complianceState\":\"compliant\",\"azureADDeviceId\":\"22222222-2222-4333-8444-555555555555\"}");
            api.Answers["POST " + IntuneReport.Path] = Reply(200, "{\"TotalRowCount\":0,\"Schema\":[],\"Values\":[]}");
            api.Answers["/beta/deviceManagement/managedDevices/11111111-2222-4333-8444-555555555555/deviceConfigurationStates"] = Reply(429, "{ \"_version\": 3, \"Message\": \"Too many\" }");
            IntuneReader.PauseMs = 0;
            IntuneResult res = IntuneReader.Read(api, "11111111-2222-4333-8444-555555555555", null, null);
            bool plain = res.Problems.Count == 1 && res.Problems[0].StartsWith("Intune is busy") && res.Problems[0].IndexOf('{') < 0;
            Check(plain, "reader problem is one plain sentence: " + string.Join("|", res.Problems.ToArray()));
            Check(res.Details.Count == 1 && res.Details[0].Contains("429"), "technical text kept for Details");
            Check(GraphErrors.Join(res.Problems, 200).StartsWith("Intune is busy"), "status bar text");

            Check(NetSafety.IsTokenUrl("https://graph.microsoft.com/beta/x") && NetSafety.IsTokenUrl("https://login.microsoftonline.com/organizations/oauth2/v2.0/token"), "token hosts");
            Check(!NetSafety.IsTokenUrl("http://graph.microsoft.com/beta/x") && !NetSafety.IsTokenUrl("https://graph.microsoft.com.evil.example/x") && !NetSafety.IsTokenUrl("https://evil.example/graph.microsoft.com") && !NetSafety.IsTokenUrl("https://user@graph.microsoft.com/x") && !NetSafety.IsTokenUrl("https://graph.microsoft.com:8443/x") && !NetSafety.IsTokenUrl(null), "other hosts refused");
            Check(NetSafety.IsGraphUrl("https://graph.microsoft.com/v1.0/me") && !NetSafety.IsGraphUrl("https://login.microsoftonline.com/x"), "graph only");
        }

        // ---------------------------------------------------------------- files

        static void Files()
        {
            string dir = TempDir("files");
            string f = Path.Combine(dir, "a.txt");
            SafeIo.WriteAtomic(f, Encoding.UTF8.GetBytes("one"));
            SafeIo.WriteAtomic(f, Encoding.UTF8.GetBytes("two"));
            Check(File.ReadAllText(f) == "two" && Directory.GetFiles(dir).Length == 1, "atomic write replaces and leaves no temporary file");
            File.WriteAllBytes(Path.Combine(dir, "big.bin"), new byte[2000]);
            bool threw = false;
            try { SafeIo.ReadLimited(Path.Combine(dir, "big.bin"), 1000); } catch (InvalidDataException) { threw = true; }
            Check(threw, "a file over the limit is not read");
            string q = SafeIo.Quarantine(f);
            Check(q != null && !File.Exists(f) && File.Exists(q) && q.Contains(".broken-"), "quarantine keeps the file aside");
            for (int i = 0; i < 6; i++) { File.WriteAllText(f, "x" + i); SafeIo.Quarantine(f); }
            Check(Directory.GetFiles(dir, "a.txt.broken-*").Length <= 3, "only the newest three broken files are kept");

            // A broken names file is kept aside and the names start empty.
            string names = Path.Combine(dir, "names.tsv");
            File.WriteAllBytes(names, new byte[(int)SafeIo.MaxSmallFile + 10]);
            Check(NameCache.LoadFile(names).Count == 0 && !File.Exists(names), "oversized names file is quarantined");

            // A broken profile cache is kept aside.
            File.WriteAllText(IntuneCache.PathFor(dir, "t1"), "{ not json");
            Check(IntuneCache.Load(dir, "t1", null) == null && !File.Exists(IntuneCache.PathFor(dir, "t1")), "broken profile cache quarantined");

            // A broken snapshot in the history is kept aside and the next one is used.
            History h = new History(Path.Combine(dir, "History"));
            Directory.CreateDirectory(h.Folder);
            File.WriteAllText(Path.Combine(h.Folder, "20261101-100000.json.gz"), "not gzip");
            HistoryEntry he;
            Check(h.NewestBefore(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), out he) == null && Directory.GetFiles(h.Folder, "*.broken-*").Length == 1, "broken history file kept aside");

            Check(SafeIo.CsvCell("=cmd()", ",") == "'=cmd()" && SafeIo.CsvCell("+1", ",") == "'+1" && SafeIo.CsvCell("-1", ",") == "'-1" && SafeIo.CsvCell("@SUM(A1)", ",") == "'@SUM(A1)", "formula cells");
            Check(SafeIo.CsvCell("\tx", ",") == "'\tx" && SafeIo.CsvCell("\rx", ",").StartsWith("\"'"), "tab and CR cells");
            Check(SafeIo.CsvCell("a;b", ";") == "\"a;b\"" && SafeIo.CsvCell("plain", ",") == "plain", "quoting");

            Snapshot s = new Snapshot();
            PolicySetting p = new PolicySetting();
            p.Layer = Layers.Mdm; p.Scope = "Device"; p.Area = "Update"; p.Name = "X"; p.Value = "=HYPERLINK(\"http://x\")"; p.FriendlyName = "+evil";
            s.Settings.Add(p);
            string csv = Path.Combine(dir, "a.csv");
            Report.Csv(s, csv, ",");
            string text = File.ReadAllText(csv);
            Check(text.Contains("'=HYPERLINK") && text.Contains("'+evil") && !text.Contains(",=HYPERLINK") && !text.Contains(",+evil"), "CSV export cannot start a formula");

            string snapFile = Path.Combine(dir, "s.json");
            s.Save(snapFile);
            Check(Snapshot.Load(snapFile).Settings.Count == 1 && Directory.GetFiles(dir, "s.json*").Length == 1, "snapshot saved atomically and loaded");
            File.WriteAllText(snapFile, "{\"Tool\":\"PolicyVice\",\"Settings\":[{");
            threw = false;
            try { Snapshot.Load(snapFile); } catch (Exception) { threw = true; }
            Check(threw, "a broken snapshot throws a normal exception (the caller shows it)");
        }

        // ---------------------------------------------------------------- history noise

        static PolicySetting Set(string area, string name, string value, string source)
        {
            PolicySetting p = new PolicySetting();
            p.Layer = Layers.Registry; p.Scope = "Device"; p.Area = area; p.Name = name; p.Value = value; p.Source = source;
            return p;
        }

        static Snapshot Snap(DateTime t, string version, bool rsop, params PolicySetting[] settings)
        {
            Snapshot s = new Snapshot();
            s.Computer = "CONTOSO-LT0417"; s.ToolVersion = version; s.TakenUtc = t; s.RsopAvailable = rsop;
            s.Settings.AddRange(settings);
            return s;
        }

        static void HistoryNoise()
        {
            DateTime t0 = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
            // Unknown to Unmanaged: what Resultant Set of Policy could see, not a change of the device.
            Snapshot a = Snap(t0, "2.1.0", false, Set("Microsoft\\X", "tWhiteList", "1", Sources.Unknown));
            Snapshot b = Snap(t0.AddHours(1), "2.1.0", true, Set("Microsoft\\X", "tWhiteList", "1", Sources.Unmanaged));
            Check(Differ.Compare(a, b, true).Count == 0, "Unknown to Unmanaged is not listed");
            // Unmanaged to a classified owner (a rule was added), and an upgrade between two versions.
            Check(Differ.Compare(b, Snap(t0.AddDays(1), "2.1.0", true, Set("Microsoft\\X", "tWhiteList", "1", Sources.OfficeCloud)), true).Count == 0, "Unmanaged to a classified owner is not listed");
            Check(Differ.Compare(Snap(t0, "2.0.0", true, Set("A", "B", "1", Sources.Intune)), Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.GroupPolicy)), true).Count == 0, "no source changes across versions");
            // A real hand-over between managers.
            List<Change> c = Differ.Compare(Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.Intune)), Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.GroupPolicy)), true);
            Check(c.Count == 1 && c[0].Kind == Differ.SourceChanged, "Intune to Group Policy is listed");
            // A manager lost it and it is Unmanaged: listed only when both reads saw Group Policy.
            Check(Differ.Compare(Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.GroupPolicy)), Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.Unmanaged)), true).Count == 1, "Group Policy to Unmanaged is listed");
            Check(Differ.Compare(Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.GroupPolicy)), Snap(t0, "2.1.0", false, Set("A", "B", "1", Sources.Unmanaged)), true).Count == 0, "not listed when one read had no Group Policy");
            // A value change always counts.
            Check(Differ.Compare(a, Snap(t0, "2.1.0", false, Set("Microsoft\\X", "tWhiteList", "2", Sources.Unknown)), true).Count == 1, "value change listed");

            // Names and profiles applied after sign-in are not changes.
            Snapshot c1 = Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.Intune));
            Snapshot c2 = Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.Intune));
            c2.Settings[0].Profiles.Add(new ProfileRef());
            c2.IntuneProfiles.Add(new IntuneProfile());
            c2.Intune.Add(Item(ImeKinds.Win32App, "aaaaaaaa-0000-4000-8000-000000000001"));
            Check(Differ.Compare(c1, c2, true).Count == 0, "profiles and names are not changes");

            // The baseline is the last session, not a read of this run.
            string dir = TempDir("hist");
            History h = new History(Path.Combine(dir, "History"));
            Snapshot old = Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.Intune));
            Check(h.SaveIfChanged(old, t0) != null, "first read saved");
            Snapshot nowRead = Snap(t0.AddDays(1), "2.1.0", true, Set("A", "B", "2", Sources.Intune));
            DateTime sessionStart = t0.AddDays(1).AddMinutes(-5);
            DateTime keep = History.SessionStartUtc;
            History.SessionStartUtc = sessionStart;
            Check(h.SaveIfChanged(nowRead, t0.AddDays(1)) != null, "this run's read saved");
            Snapshot third = Snap(t0.AddDays(1).AddMinutes(10), "2.1.0", true, Set("A", "B", "2", Sources.Intune));
            HistorySummary sum = h.SinceLast(third);
            Check(sum.HasPrevious && sum.SinceUtc == t0 && sum.Changed == 1, "compared with the session before this one: " + sum.Text);
            History.SessionStartUtc = t0.AddDays(2);
            HistorySummary sum2 = h.SinceLast(third);
            Check(sum2.HasPrevious && sum2.Total == 0, "a later start compares with the newest earlier read");
            History.SessionStartUtc = keep;

            // Complete reads only.
            Snapshot partial = Snap(t0.AddDays(3), "2.1.0", true, Set("A", "B", "9", Sources.Intune));
            partial.Notes.Add("Enrollments could not be read: access denied");
            Check(!History.IsComplete(partial) && h.SaveIfChanged(partial, t0.AddDays(3)) == null, "a read with a failed step is not saved");
            Snapshot cut = Snap(t0.AddDays(3), "2.1.0", true, Set("A", "B", "9", Sources.Intune));
            cut.Notes.Add("Only the first 20000 policy values were read.");
            Check(!History.IsComplete(cut), "a cut read is not saved");
            Check(!History.IsComplete(Snap(t0, "2.1.0", true)) && History.IsComplete(Snap(t0, "2.1.0", true, Set("A", "B", "1", Sources.Intune))), "empty is incomplete");

            // Names of values.
            Check(Txt.SplitCamel("tWhiteList") == "White List", "tWhiteList: " + Txt.SplitCamel("tWhiteList"));
            Check(Txt.SplitCamel("fDenyTSConnections") == "Deny TS Connections", "fDenyTSConnections: " + Txt.SplitCamel("fDenyTSConnections"));
            Check(Txt.SplitCamel("szServerName") == "Server Name" && Txt.SplitCamel("dwTimeout") == "Timeout" && Txt.SplitCamel("bEnabled") == "Enabled", "other type prefixes");
            Check(Txt.SplitCamel("iPhone") == "i Phone" || Txt.SplitCamel("iPhone") == "i Phone".Replace(" ", " "), "other lower-case starts are not cut");
            Check(Txt.SplitCamel("AllowTelemetry") == "Allow Telemetry" && Txt.SplitCamel("Tab") == "Tab" && Txt.SplitCamel("fa") == "fa" && Txt.SplitCamel("tcp") == "tcp" && Txt.SplitCamel("nameServer") == "name Server", "ordinary names unchanged");
        }

        // ---------------------------------------------------------------- owners

        static FakeRegistry BaseReg()
        {
            FakeRegistry r = new FakeRegistry();
            string en = @"HKLM\SOFTWARE\Microsoft\Enrollments\" + Intune;
            r.Set(en, "ProviderID", "REG_SZ", "MS DM Server");
            r.Set(en, "UPN", "REG_SZ", "anna@contoso.com");
            r.Set(en, "EnrollmentType", "REG_DWORD", "6");
            return r;
        }

        static void Mdm(FakeRegistry r, string area, string name, string value)
        {
            r.Set(Pm + @"\current\device\" + area, name, "REG_DWORD", value);
            r.Set(Pm + @"\current\device\" + area, name + "_WinningProvider", "REG_SZ", Intune);
            r.Set(Pm + @"\providers\" + Intune + @"\default\Device\" + area, name, "REG_DWORD", value);
        }

        static Snapshot Read(FakeRegistry r)
        {
            CollectOptions o = new CollectOptions();
            o.CurrentUserSid = UserSid;
            o.NowUtc = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
            return Collector.Collect(r, new FakeRsop(), null, new AdmxCatalog(), o);
        }

        static void OwnerRules()
        {
            FakeRegistry r = BaseReg();
            Mdm(r, "BitLocker", "EncryptionMethodByDriveType", "7");
            Mdm(r, "System", "AllowTelemetry", "3");
            // Defender copy of MDM settings, onboarding, BitLocker copy, MDM mirror values.
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\Policy Manager", "AllowRealtimeMonitoring", "REG_DWORD", "1");
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows Advanced Threat Protection", "OnboardingInfo", "REG_SZ", "{}");
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\FVE", "UseTPM", "REG_DWORD", "2");
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry_PolicyManager", "REG_DWORD", "3");
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "LastUpdate", "REG_SZ", "9C8D7E6F-0000-4000-8000-0000000000AA");
            // Office.
            r.Set(@"HKCU\SOFTWARE\Policies\Microsoft\Cloud\Office\16.0\common\copilot", "enable", "REG_DWORD", "1");
            r.Set(@"HKCU\SOFTWARE\Policies\Microsoft\11111111-2222-4333-8444-555555555555_ADAL\Cloud\Office\16.0\common\loop", "enable", "REG_DWORD", "1");
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\office\16.0\common\officeupdate", "updatebranch", "REG_SZ", "MonthlyEnterprise");
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\cloud\office\16.0\Common\officesvcmanager", "TenantAssociationKey", "REG_SZ", "x");
            // Hints only.
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Edge", "HomepageLocation", "REG_SZ", "https://www.contoso.com");
            r.Set(@"HKLM\SOFTWARE\Policies\Adobe\Acrobat Reader\DC\FeatureLockDown", "cDefaultLaunchURLPerms", "REG_DWORD", "1");
            r.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Unexplained", "Leftover", "REG_DWORD", "1");
            // UAC.
            string cv = @"HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
            r.Set(cv, "EnableLUA", "REG_DWORD", "1");
            r.Set(cv, "ConsentPromptBehaviorAdmin", "REG_DWORD", "0");
            r.Set(cv, "SomethingElse", "REG_DWORD", "1");
            FakeRsop gp = new FakeRsop();
            CollectOptions o = new CollectOptions();
            o.CurrentUserSid = UserSid;
            Snapshot s = Collector.Collect(r, gp, null, new AdmxCatalog(), o);

            PolicySetting x = Find(s, Layers.Registry, @"Microsoft\Windows Defender\Policy Manager", "AllowRealtimeMonitoring");
            Check(x != null && x.Source == Sources.MdmCsp && x.Findings.Count == 0, "Defender Policy Manager is MDM: " + (x == null ? "missing" : x.Source));
            x = Find(s, Layers.Registry, @"Microsoft\Windows Advanced Threat Protection", "OnboardingInfo");
            Check(x != null && x.Source == Sources.DefenderEndpoint && x.Findings.Count == 0, "Defender for Endpoint onboarding");
            x = Find(s, Layers.Registry, @"Microsoft\FVE", "UseTPM");
            Check(x != null && x.Source == Sources.MdmCsp && x.Findings.Count == 0, "BitLocker copy with a BitLocker MDM setting");
            x = Find(s, Layers.Registry, @"Microsoft\Windows\DataCollection", "AllowTelemetry_PolicyManager");
            Check(x != null && x.Source == Sources.Intune && x.Findings.Count == 0, "_PolicyManager mirror belongs to the MDM setting: " + (x == null ? "missing" : x.Source));
            x = Find(s, Layers.Registry, @"Microsoft\Windows\DataCollection", "LastUpdate");
            Check(x != null && x.Source == Sources.Intune, "LastUpdate next to the mirror");
            x = Find(s, Layers.Registry, @"Microsoft\Cloud\Office\16.0\common\copilot", "enable");
            Check(x != null && x.Scope == "User" && x.Source == Sources.OfficeCloud && x.Findings.Count == 0, "Office cloud policy");
            x = Find(s, Layers.Registry, @"Microsoft\11111111-2222-4333-8444-555555555555_ADAL\Cloud\Office\16.0\common\loop", "enable");
            Check(x != null && x.Source == Sources.OfficeCloud, "Office cloud policy with the _ADAL key");
            x = Find(s, Layers.Registry, @"Microsoft\office\16.0\common\officeupdate", "updatebranch");
            Check(x != null && x.Source == Sources.Office365 && x.Findings.Count == 0, "Microsoft 365 Apps update policy");
            x = Find(s, Layers.Registry, @"Microsoft\cloud\office\16.0\Common\officesvcmanager", "TenantAssociationKey");
            Check(x != null && x.Source == Sources.OfficeCloud, "Office service manager key");
            x = Find(s, Layers.Registry, "Microsoft\\Edge", "HomepageLocation");
            Check(x != null && x.Source == Sources.Unmanaged && x.Findings.Count == 1 && x.Findings[0].Message.Contains("Maybe: Microsoft Edge"), "Edge stays Unmanaged with a hint");
            x = Find(s, Layers.Registry, @"Adobe\Acrobat Reader\DC\FeatureLockDown", "cDefaultLaunchURLPerms");
            Check(x != null && x.Source == Sources.Unmanaged && x.Findings[0].Message.Contains("Adobe"), "Adobe stays Unmanaged with a hint");
            x = Find(s, Layers.Registry, @"Microsoft\Unexplained", "Leftover");
            Check(x != null && x.Source == Sources.Unmanaged && !x.Findings[0].Message.Contains("Maybe"), "unexplained stays plain Unmanaged");
            x = Find(s, Layers.Registry, @"Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
            Check(x != null && x.Source == Sources.WindowsDefault && x.Findings.Count == 0, "UAC default");
            x = Find(s, Layers.Registry, @"Microsoft\Windows\CurrentVersion\Policies\System", "ConsentPromptBehaviorAdmin");
            Check(x != null && x.Source == Sources.Unknown, "a changed UAC value is not called a default");
            x = Find(s, Layers.Registry, @"Microsoft\Windows\CurrentVersion\Policies\System", "SomethingElse");
            Check(x != null && x.Source == Sources.Unknown, "other values there stay Unknown");

            // BitLocker values without a BitLocker MDM setting are a hint, not an owner.
            FakeRegistry r2 = BaseReg();
            r2.Set(@"HKLM\SOFTWARE\Policies\Microsoft\FVE", "UseTPM", "REG_DWORD", "2");
            r2.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry_PolicyManager", "REG_DWORD", "3");
            Snapshot s2 = Collector.Collect(r2, new FakeRsop(), null, new AdmxCatalog(), new CollectOptions());
            x = Find(s2, Layers.Registry, @"Microsoft\FVE", "UseTPM");
            Check(x != null && x.Source == Sources.Unmanaged && x.Findings[0].Message.Contains("Maybe"), "BitLocker without MDM is a hint");
            x = Find(s2, Layers.Registry, @"Microsoft\Windows\DataCollection", "AllowTelemetry_PolicyManager");
            Check(x != null && x.Source == Sources.Unmanaged, "a mirror without its MDM setting is Unmanaged");

            // The MDM mirror of a setting that has no value under current (only _ProviderSet).
            FakeRegistry r3 = BaseReg();
            r3.Set(Pm + @"\current\device\Privacy", "DisableAdvertisingId_ProviderSet", "REG_DWORD", "1");
            r3.Set(Pm + @"\current\device\Privacy", "DisableAdvertisingId_WinningProvider", "REG_SZ", Intune);
            r3.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", "REG_DWORD", "65535");
            Snapshot s3 = Collector.Collect(r3, new FakeRsop(), null, new AdmxCatalog(), new CollectOptions());
            x = Find(s3, Layers.Registry, @"Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy");
            Check(x != null && x.Source == Sources.Intune && x.Findings.Count == 0, "65535 is the MDM mirror of DisableAdvertisingId");
            r3 = BaseReg();
            r3.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", "REG_DWORD", "65535");
            x = Find(Collector.Collect(r3, new FakeRsop(), null, new AdmxCatalog(), new CollectOptions()), Layers.Registry, @"Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy");
            Check(x != null && x.Source == Sources.Unmanaged, "65535 without the MDM setting is Unmanaged");

            // Configuration Manager.
            FakeRegistry r4 = BaseReg();
            r4.Set(@"HKLM\SOFTWARE\Microsoft\CCM\CcmEval", "LastEvalTime", "REG_SZ", "x");
            r4.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "WUServer", "REG_SZ", "http://sup.contoso.com:8530");
            r4.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "UseWUServer", "REG_DWORD", "1");
            r4.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "SomethingNew", "REG_DWORD", "1");
            Snapshot s4 = Collector.Collect(r4, new FakeRsop(), null, new AdmxCatalog(), new CollectOptions());
            x = Find(s4, Layers.Registry, @"Microsoft\Windows\WindowsUpdate", "WUServer");
            Check(x != null && x.Source == Sources.ConfigMgr && x.Findings.Count == 0, "WUServer with the Configuration Manager client");
            x = Find(s4, Layers.Registry, @"Microsoft\Windows\WindowsUpdate\AU", "UseWUServer");
            Check(x != null && x.Source == Sources.ConfigMgr, "UseWUServer with the client");
            x = Find(s4, Layers.Registry, @"Microsoft\Windows\WindowsUpdate", "SomethingNew");
            Check(x != null && x.Source == Sources.Unmanaged && x.Findings[0].Message.Contains("Maybe"), "another Windows Update value is a hint only");
            FakeRegistry r5 = BaseReg();
            r5.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate", "WUServer", "REG_SZ", "http://wsus.contoso.com");
            x = Find(Collector.Collect(r5, new FakeRsop(), null, new AdmxCatalog(), new CollectOptions()), Layers.Registry, @"Microsoft\Windows\WindowsUpdate", "WUServer");
            Check(x != null && x.Source == Sources.Unmanaged, "WUServer without the client stays Unmanaged");

            // A GPO still wins over a classification.
            FakeRegistry r6 = BaseReg();
            r6.Set(@"HKLM\SOFTWARE\Policies\Microsoft\Windows Defender\Policy Manager", "AllowRealtimeMonitoring", "REG_DWORD", "1");
            FakeRsop g6 = new FakeRsop();
            g6.Add(@"Software\Policies\Microsoft\Windows Defender\Policy Manager", "AllowRealtimeMonitoring", "1", "Baseline", 1);
            x = Find(Collector.Collect(r6, g6, null, new AdmxCatalog(), new CollectOptions()), Layers.Registry, @"Microsoft\Windows Defender\Policy Manager", "AllowRealtimeMonitoring");
            Check(x != null && x.Source == Sources.GroupPolicy, "Group Policy still wins");

            // A value left by a removed ingested ADMX setting.
            AdmxCatalog admx = new AdmxCatalog();
            admx.Load("ChromeContoso", "<policyDefinitions><policies><policy name=\"RestoreOnStartupURLs\" class=\"Machine\" displayName=\"URLs to open on startup\" key=\"Software\\Policies\\Google\\Chrome\\RestoreOnStartupURLs\" valueName=\"x\"/></policies></policyDefinitions>", null, true);
            FakeRegistry r7 = BaseReg();
            r7.Set(@"HKLM\SOFTWARE\Policies\Google\Chrome\RestoreOnStartupURLs", "x", "REG_SZ", "https://www.contoso.com");
            Snapshot s7 = Collector.Collect(r7, new FakeRsop(), null, admx, new CollectOptions());
            x = Find(s7, Layers.Registry, @"Google\Chrome\RestoreOnStartupURLs", "x");
            Check(x != null && x.Source == Sources.Unmanaged && x.Findings.Count == 1 && x.Findings[0].Message.Contains("left by an Intune"), "removed ingested ADMX setting: " + (x == null || x.Findings.Count == 0 ? "none" : x.Findings[0].Message));
            AdmxCatalog admx2 = new AdmxCatalog();
            admx2.Load("ChromeContoso", "<policyDefinitions><policies><policy name=\"RestoreOnStartupURLs\" class=\"Machine\" displayName=\"URLs\" key=\"Software\\Policies\\Google\\Chrome\\RestoreOnStartupURLs\" valueName=\"x\"/></policies></policyDefinitions>", null, false);
            x = Find(Collector.Collect(r7, new FakeRsop(), null, admx2, new CollectOptions()), Layers.Registry, @"Google\Chrome\RestoreOnStartupURLs", "x");
            Check(x != null && x.Findings.Count == 1 && x.Findings[0].Message.Contains("Maybe: Defined by the ADMX file"), "a normal ADMX file gives a hint only");
        }

        // ---------------------------------------------------------------- orphans

        static void OrphanRules()
        {
            FakeRegistry r = BaseReg();
            // Update type 32 enrollment, internal enrollments, co-management.
            string upd = @"HKLM\SOFTWARE\Microsoft\Enrollments\" + Other;
            r.Set(upd, "EnrollmentType", "REG_DWORD", "32");
            string cm = @"HKLM\SOFTWARE\Microsoft\Enrollments\" + Gone;
            r.Set(cm, "ProviderID", "REG_SZ", "WMI_Bridge_SCCM_Server");
            r.Set(cm, "EnrollmentType", "REG_DWORD", "12");
            string internalKey = @"HKLM\SOFTWARE\Microsoft\Enrollments\AAAAAAAA-0000-4000-8000-000000000001";
            r.Set(internalKey, "EnrollmentType", "REG_DWORD", "1");
            r.Set(@"HKLM\SOFTWARE\Microsoft\Enrollments\Context", "Foo", "REG_SZ", "x");
            // Intune values.
            Mdm(r, "Update", "ConfigureDeadlineForFeatureUpdates", "7");
            // A value that the type 32 enrollment owns, with its own copy under providers.
            r.Set(Pm + @"\current\device\Update", "AllowRebootlessUpdates", "REG_DWORD", "1");
            r.Set(Pm + @"\current\device\Update", "AllowRebootlessUpdates_WinningProvider", "REG_SZ", Other);
            r.Set(Pm + @"\providers\" + Other + @"\default\Device\Update", "AllowRebootlessUpdates", "REG_DWORD", "1");
            // Winner is an enrollment that is here, but its copy under providers is missing: not left behind.
            r.Set(Pm + @"\current\device\Update", "DeferFeatureUpdatesPeriodInDays", "REG_DWORD", "30");
            r.Set(Pm + @"\current\device\Update", "DeferFeatureUpdatesPeriodInDays_WinningProvider", "REG_SZ", Intune);
            // Winner is a removed enrollment.
            r.Set(Pm + @"\current\device\Browser", "AllowSmartScreen", "REG_DWORD", "1");
            r.Set(Pm + @"\current\device\Browser", "AllowSmartScreen_WinningProvider", "REG_SZ", "11111111-0000-4000-8000-000000000099");
            // No provider at all, retired Windows Information Protection.
            r.Set(Pm + @"\current\device\DataProtection", "RevokeOnUnenroll", "REG_DWORD", "1");
            // _LastWrite and the documented default after a profile was removed.
            r.Set(Pm + @"\current\device\Update", "ActiveHoursStart", "REG_DWORD", "8");
            r.Set(Pm + @"\current\device\Update", "ActiveHoursStart_LastWrite", "REG_DWORD", "1");
            r.Set(Pm + @"\current\device\Update", "ActiveHoursEnd", "REG_DWORD", "20");
            r.Set(Pm + @"\current\device\Update", "ActiveHoursEnd_LastWrite", "REG_DWORD", "1");
            Snapshot s = Collector.Collect(r, new FakeRsop(), null, new AdmxCatalog(), new CollectOptions());

            Check(s.Enrollments.Count == 3 && s.InternalEnrollments.Count == 1, "internal enrollments are kept apart: " + s.Enrollments.Count + "/" + s.InternalEnrollments.Count);
            Check(s.Enrollments.Exists(delegate (Enrollment e) { return e.Id == Other && e.ProviderName == "Windows Update deployment service" && !e.Internal; }), "type 32 enrollment is named and counted");
            Check(Names.ProviderLabel(s, "AAAAAAAA-0000-4000-8000-000000000001") == "Windows internal enrollment (type 1)", "internal enrollment named: " + Names.ProviderLabel(s, "AAAAAAAA-0000-4000-8000-000000000001"));

            PolicySetting p = Find(s, Layers.Mdm, "Update", "AllowRebootlessUpdates");
            Check(p != null && p.Source == Sources.OtherMdm && (p.SourceDetail ?? "").Contains("Windows Update deployment service") && p.Findings.Count == 0, "type 32 owns it: " + (p == null ? "null" : p.Source + "/" + p.SourceDetail + "/" + p.Findings.Count + Msg(p)));
            p = Find(s, Layers.Mdm, "Update", "DeferFeatureUpdatesPeriodInDays");
            Check(p != null && p.Source == Sources.Intune && !p.Has(FindingKinds.Orphan) && (p.SourceDetail ?? "").Contains("providers"), "winner still enrolled is not an orphan: " + (p == null ? "" : p.SourceDetail));
            p = Find(s, Layers.Mdm, "Browser", "AllowSmartScreen");
            Check(p != null && p.Has(FindingKinds.Orphan) && p.Findings[0].Message.Contains("removed enrollment 11111111"), "removed winner is an orphan with its name: " + (p == null || p.Findings.Count == 0 ? "" : p.Findings[0].Message));
            check_no_guid(p);
            p = Find(s, Layers.Mdm, "DataProtection", "RevokeOnUnenroll");
            Check(p != null && p.Has(FindingKinds.Orphan) && p.Findings[0].Message.Contains("Windows Information Protection was retired"), "WIP orphan has the retired note");
            p = Find(s, Layers.Mdm, "Update", "ActiveHoursStart");
            Check(p != null && !p.Has(FindingKinds.Orphan) && (p.SourceDetail ?? "").Contains("documented default"), "left at the default is a hint, not an orphan: " + (p == null ? "" : p.SourceDetail));
            p = Find(s, Layers.Mdm, "Update", "ActiveHoursEnd");
            Check(p != null && p.Has(FindingKinds.Orphan), "a value that differs from the default is still an orphan");
        }

        static string Msg(PolicySetting p) { return p == null || p.Findings.Count == 0 ? "" : p.Findings[0].Message; }

        static void check_no_guid(PolicySetting p)
        {
            Check(p != null && !Names.IsGuid(p.Source ?? ""), "source is not a bare GUID");
        }

        // ---------------------------------------------------------------- reports

        static void Reports()
        {
            Snapshot s = new Snapshot();
            s.Computer = "CONTOSO-LT0417";
            s.OsVersion = "Windows 11 25H2";
            s.ToolVersion = "2.1.0";
            s.TakenUtc = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
            PolicySetting p = new PolicySetting();
            p.Layer = Layers.Mdm; p.Scope = "Device"; p.Area = "Update"; p.Name = "X"; p.FriendlyName = "<script>alert(1)</script>";
            p.Add(FindingKinds.Conflict, "Also set by GPO 3A1B2C3D-0000-4000-8000-000000000001 for anna@contoso.com see https://tenant.contoso.com/x");
            s.Settings.Add(p);
            ImeItem failed = Item(ImeKinds.Win32App, "dddddddd-0000-4000-8000-000000000001");
            failed.Failed = true; failed.Status = "Install failed"; failed.ErrorCode = "0x80070005"; failed.Deleted = true;
            s.Intune.Add(failed);
            IntuneProfile bad = new IntuneProfile();
            bad.Name = "Windows - Defender \"baseline\""; bad.Kind = "Settings catalog"; bad.State = ProfileStates.Error; bad.StateText = "Error";
            s.IntuneProfiles.Add(bad);

            string html = DeviceReport.Html(s);
            Check(html.Contains("Content-Security-Policy") && html.Contains("default-src 'none'") && !html.Contains("<script"), "device report: no script and a CSP");
            Check(html.Contains("&lt;script&gt;alert(1)&lt;/script&gt;"), "device report: escaped");
            Check(!html.Contains("3A1B2C3D") && !html.Contains("anna@contoso.com") && !html.Contains("tenant.contoso.com"), "device report: IDs, mail and links masked");
            Check(html.Contains("Deleted in Intune (dddddddd)") && html.Contains("Windows - Defender &quot;baseline&quot;"), "device report: names and escaped quotes");
            Check(html.Contains("1 conflict, 1 failed app or script, 1 Intune profile with a problem need attention."), "device report: the answer first: " + DeviceReport.Answer(s));
            Check(DeviceReport.Answer(new Snapshot()) == "Nothing needs attention on this device.", "device report: nothing to see");
            Check(html.IndexOf("class=\"answer\"") < html.IndexOf("class=\"figs\"") && html.IndexOf("class=\"figs\"") < html.IndexOf("<h2>Findings"), "device report: order");
            Check(Report.Html(s).Contains("Content-Security-Policy") && Report.Html(s).Contains("Deleted in Intune (dddddddd)"), "report: CSP and one name function");
            Check(Ticket.ForDevice(s).Contains("Deleted in Intune (dddddddd)"), "ticket: same name");

            string args = DeviceReport.PdfArguments(Path.Combine(Path.GetTempPath(), "r.html"), Path.Combine(Path.GetTempPath(), "r.pdf"));
            Check(args.StartsWith("--headless") && args.Contains("--print-to-pdf=\"") && args.Contains("file://") && args.Contains("--no-pdf-header-footer"), "Edge arguments: " + args);
            Check(DeviceReport.FindEdge(delegate (string x) { return false; }) == null, "no Edge");
            string edge = null;
            try { edge = DeviceReport.FindEdge(delegate (string x) { return x.EndsWith("msedge.exe", StringComparison.OrdinalIgnoreCase); }); } catch (Exception) { }
            Check(edge == null || edge.EndsWith("msedge.exe"), "Edge path shape");
        }

        // ---------------------------------------------------------------- changelog, timing, updater

        static void Misc()
        {
            string md = "# Changelog\n\n## PolicyVice 2.1.0\n\n1 December 2026.\n\n- First [link](https://x.example) item\n  goes on here\n- Second `item`\n  - nested one\n\n## PolicyVice 2.0.0\n\n25 November 2026.\n\n- Old item\n";
            List<ChangelogSection> l = Changelog.Parse(md, "2.1.0");
            Check(l.Count == 2 && l[0].Version == "2.1.0" && l[0].Current && !l[1].Current && l[1].Version == "2.0.0", "changelog sections");
            Check(l[0].Date == "1 December 2026." && l[0].Items[0] == "First link item goes on here" && l[0].Items[1] == "Second item" && l[0].Items[2].Trim() == "nested one", "changelog items");
            Check(Changelog.UpTo(l, "2.0.0").Count == 1 && Changelog.UpTo(l, "9.9.9").Count == 2, "changelog up to a version");
            string text = Changelog.Text(l, 5);
            Check(text.Contains("PolicyVice 2.1.0 (this version)") && text.Contains("- First link item goes on here"), "changelog text");
            string embedded = Changelog.Embedded();
            Check(embedded != null && Changelog.Parse(embedded, null).Count >= 2, "CHANGELOG.md is built in");

            string dir = TempDir("timing");
            StartTiming.FilePath = Path.Combine(dir, "PolicyVice-start.txt");
            StartTiming.Begin();
            StartTiming.Mark("Window created");
            string t = File.ReadAllText(StartTiming.FilePath);
            Check(t.Contains("Window created") && t.Contains("Before PolicyVice's own code ran") && t.Contains(" ms  Main"), "timing file");
            StartTiming.On = false;

            UpdateInfo r = new UpdateInfo();
            r.Latest = "9.0.0"; r.Newer = true;
            Check(Updater.StillPublishing(r) && !r.Newer && r.Publishing && r.Error.Contains("being published"), "a release without files is not offered");
            UpdateInfo ok = new UpdateInfo();
            ok.Latest = "9.0.0"; ok.Newer = true; ok.SumsUrl = "https://github.com/Baldissera88/PolicyVice/releases/download/v9.0.0/SHA256SUMS.txt";
            Check(!Updater.StillPublishing(ok) && ok.Newer, "a release with its files is offered");
        }
    }
}
