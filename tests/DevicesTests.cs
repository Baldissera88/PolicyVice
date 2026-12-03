namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;

    // A Graph that answers by path and body, for the device reads.
    sealed class DevFake : IGraphApi
    {
        public readonly List<string> Calls = new List<string>();
        public readonly List<string> Bodies = new List<string>();
        public Func<string, string, string, GraphReply> Handler;

        public static GraphReply Ok(string json)
        {
            GraphReply r = new GraphReply();
            r.Status = 200;
            r.Json = ImeJson.Parse(json) as Dictionary<string, object>;
            return r;
        }

        public static GraphReply Fail(int status, string json)
        {
            GraphReply r = new GraphReply();
            r.Status = status;
            r.Json = ImeJson.Parse(json) as Dictionary<string, object>;
            return r;
        }

        public GraphReply Get(string p)
        {
            Calls.Add("GET " + p);
            Bodies.Add(null);
            return Handler("GET", p, null) ?? Fail(404, "{}");
        }

        public GraphReply Post(string p, string body)
        {
            Calls.Add("POST " + p);
            Bodies.Add(body);
            return Handler("POST", p, body) ?? Fail(404, "{}");
        }

        public int Count(string startsWith)
        {
            int n = 0;
            foreach (string c in Calls) if (c.Contains(startsWith)) n++;
            return n;
        }
    }

    public static class DevicesTests
    {
        const string Dev = "7c1d3e20-5a44-4d0b-9a7e-0b9c2f6a1d11";
        const string Tenant = "0f9e8d7c-6b5a-4938-8271-a0b1c2d3e4f5";

        static void Check(bool ok, string what)
        {
            T.Check(ok, "devices: " + what);
        }

        static string F(string name)
        {
            return IntuneTests.Fixture("devices/" + name);
        }

        public static void Run()
        {
            int pause = IntuneReader.PauseMs;
            IntuneReader.PauseMs = 0;
            try
            {
                ListParsing();
                ListReading();
                ListCache();
                Requests();
                OneDevice();
                PartsFail();
                Groups();
                SnapshotRoundTrip();
            }
            finally { IntuneReader.PauseMs = pause; }
        }

        static void ListParsing()
        {
            string next;
            List<DeviceRow> rows = DeviceList.ParsePage(ImeJson.Parse(F("list-page1.json")) as Dictionary<string, object>, out next);
            Check(rows.Count == 3 && next != null && next.Contains("skiptoken=PAGE2"), "page 1 parsed and next link kept");
            DeviceRow a = rows[0];
            Check(a.DeviceName == "CONTOSO-PC042" && a.OperatingSystem == "Windows" && a.UserPrincipalName == "anna@contoso.com" && a.SerialNumber == "CB14-0042" && a.IsEncrypted == true && a.JoinType == "hybridAzureADJoined" && a.LastSyncUtc.Hour == 6, "row fields");
            Check(a.JoinText == "Hybrid Entra joined" && rows[1].JoinText == "Entra joined" && a.ComplianceText == "Not compliant", "join and compliance text");
            Check(rows[2].LastSyncUtc == DateTime.MinValue && rows[2].UserPrincipalName == null && rows[2].IsEncrypted == null, "never and missing values");
            Check(a.ListProblems == 1 && rows[1].ListProblems == 0 && rows[2].ComplianceRank == 1, "problems in the list");
            List<DeviceRow> p2 = DeviceList.ParsePage(ImeJson.Parse(F("list-page2.json")) as Dictionary<string, object>, out next);
            Check(p2.Count == 2 && next == null && !p2[0].IsWindows && p2[0].OperatingSystem == "Android", "page 2: rows without a GUID are skipped, other systems kept");
            Check(DeviceList.ParsePage(null, out next).Count == 0 && next == null, "no answer");

            List<DeviceRow> all = new List<DeviceRow>(rows);
            all.AddRange(p2);
            DeviceList.SortForList(all);
            Check(all[0].DeviceName == "CONTOSO-PC007" && all[2].DeviceName == "CONTOSO-PC100" && all[3].DeviceName == "ANDROID-ANNA" && all[4].DeviceName == "CONTOSO-MAC01", "Windows first, then the others, by name");
            DeviceList.SortProblemsFirst(all);
            Check(all[0].ComplianceRank == 0 && all[1].ComplianceRank == 0 && all[2].DeviceName == "CONTOSO-PC100", "problems first: " + all[0].DeviceName + " " + all[1].DeviceName + " " + all[2].DeviceName);

            Check(DeviceList.Filter(all, "pc042").Count == 1, "search by name");
            Check(DeviceList.Filter(all, "anna").Count == 2, "search by user finds both devices of the user");
            Check(DeviceList.Filter(all, "CB14-0100").Count == 1, "search by serial number");
            Check(DeviceList.Filter(all, "anna android").Count == 1 && DeviceList.Filter(all, "anna carl").Count == 0, "every word has to match: " + DeviceList.Filter(all, "anna android").Count);
            Check(DeviceList.Filter(all, "").Count == 5 && DeviceList.Filter(null, "x").Count == 0, "empty search shows all");
        }

        static void ListReading()
        {
            DevFake g = new DevFake();
            g.Handler = delegate (string m, string p, string body)
            {
                if (p.Contains("skiptoken=PAGE2")) return DevFake.Ok(F("list-page2.json"));
                if (p.StartsWith("/beta/deviceManagement/managedDevices?")) return DevFake.Ok(F("list-page1.json"));
                return null;
            };
            List<int> seen = new List<int>();
            DeviceListResult r = DeviceListReader.ReadAll(g, delegate (int n) { seen.Add(n); }, null);
            Check(r.Devices.Count == 5 && !r.Truncated && r.Problems.Count == 0 && g.Calls.Count == 2, "all pages read");
            Check(seen.Count == 2 && seen[0] == 3 && seen[1] == 5, "progress after each page");
            Check(g.Calls[0].Contains("$select=id,deviceName,operatingSystem") && g.Calls[0].Contains("joinType") && g.Calls[0].Contains("isEncrypted") && g.Calls[0].Contains("$top=1000"), "first call asks for the columns");
            Check(r.Devices[0].DeviceName == "CONTOSO-PC007" && r.Devices[4].DeviceName == "CONTOSO-MAC01", "sorted Windows first");

            // The second page fails: the first page is kept and the sentence says so.
            DevFake g2 = new DevFake();
            g2.Handler = delegate (string m, string p, string body)
            {
                if (p.Contains("skiptoken=PAGE2")) return DevFake.Fail(503, "{}");
                return DevFake.Ok(F("list-page1.json"));
            };
            DeviceListResult r2 = DeviceListReader.ReadAll(g2, null, null);
            Check(r2.Devices.Count == 3 && r2.Truncated && r2.Problems.Count == 1 && r2.Problems[0].Contains("3 devices read so far") && r2.Problems[0].Contains("not answering"), "a failing page keeps the first: " + string.Join("|", r2.Problems.ToArray()));

            // The first page is refused.
            DevFake g3 = new DevFake();
            g3.Handler = delegate (string m, string p, string body) { return DevFake.Fail(403, IntuneTests.Fixture("error-403.json")); };
            DeviceListResult r3 = DeviceListReader.ReadAll(g3, null, null);
            Check(r3.Devices.Count == 0 && r3.Problems.Count == 1 && r3.Problems[0].Contains("DeviceManagementManagedDevices.Read.All"), "403 names the permission");

            // Cancel.
            ManualResetEvent stop = new ManualResetEvent(true);
            bool cancelled = false;
            try { DeviceListReader.ReadAll(g, null, stop); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancel stops the read");

            // Server-side prefix search.
            Check(DeviceList.PrefixUrl("CONTOSO-PC0").Contains("$filter=startswith(deviceName,'CONTOSO-PC0')") && DeviceList.PrefixUrl("CONTOSO-PC0").Contains("$select="), "prefix url");
            Check(DeviceList.PrefixUrl("x') or ('1' eq '1") == null && DeviceList.PrefixUrl("a b") == null && DeviceList.PrefixUrl("") == null && DeviceList.PrefixUrl(new string('a', 65)) == null, "a prefix cannot change the filter");
            Check(DeviceList.UseServerSearch(5000, false, "CONTOSO") && DeviceList.UseServerSearch(10, true, "CONTOSO") && !DeviceList.UseServerSearch(2999, false, "CONTOSO") && !DeviceList.UseServerSearch(5000, false, "ab") && !DeviceList.UseServerSearch(5000, false, "a b c"), "when a name search asks Intune");
            DevFake g4 = new DevFake();
            g4.Handler = delegate (string m, string p, string body) { return DevFake.Ok(F("list-page2.json")); };
            DeviceListResult r4 = DeviceListReader.SearchPrefix(g4, "CONTOSO", null, null);
            Check(r4.Prefix == "CONTOSO" && r4.Devices.Count == 2 && g4.Calls[0].Contains("startswith(deviceName,'CONTOSO')"), "prefix search result");
            DeviceListResult r5 = DeviceListReader.SearchPrefix(g4, "bad'name", null, null);
            Check(r5.Devices.Count == 0 && r5.Problems.Count == 1 && g4.Calls.Count == 1, "bad prefix makes no call");
        }

        static string Temp(string name)
        {
            string d = Path.Combine(Path.GetTempPath(), "policyvice-" + name + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return d;
        }

        static void ListCache()
        {
            string dir = Temp("devcache");
            DevFake g = new DevFake();
            g.Handler = delegate (string m, string p, string body) { return p.Contains("PAGE2") ? DevFake.Ok(F("list-page2.json")) : DevFake.Ok(F("list-page1.json")); };
            DeviceListResult r = DeviceListReader.ReadAll(g, null, null);
            DeviceListCache.Save(dir, Tenant, r);
            Check(File.Exists(DeviceListCache.PathFor(dir, Tenant)), "list cache file");
            DeviceListCache c = DeviceListCache.Load(dir, Tenant);
            Check(c != null && c.Devices.Count == 5 && c.ReadUtc.Year >= 2026 && c.Devices[0].SerialNumber != null && !c.Truncated, "list cache round trip");
            Check(DeviceListCache.Load(dir, "other-tenant") == null, "cache of another tenant");
            DeviceListResult search = DeviceListReader.SearchPrefix(g, "CONTOSO", null, null);
            DeviceListCache.Save(dir, "searchtenant", search);
            Check(!File.Exists(DeviceListCache.PathFor(dir, "searchtenant")), "a search is not saved as the list");
            DeviceListCache.Save(dir, "emptytenant", new DeviceListResult());
            Check(!File.Exists(DeviceListCache.PathFor(dir, "emptytenant")), "an empty list is not saved");
            File.WriteAllText(DeviceListCache.PathFor(dir, Tenant), "{ broken");
            Check(DeviceListCache.Load(dir, Tenant) == null, "broken list cache");
            DeviceListCache.Delete(dir, Tenant);
            Directory.Delete(dir, true);
        }

        static void Requests()
        {
            Check(DeviceRequests.FactsUrl("nonsense") == null && DeviceRequests.HardwareUrl("a' or 'b") == null && DeviceRequests.ComplianceUrl(null) == null, "device IDs are checked");
            Check(DeviceRequests.FactsUrl(Dev.ToUpperInvariant()).StartsWith("/beta/deviceManagement/managedDevices/" + Dev + "?$select=") && DeviceRequests.FactsUrl(Dev).Contains("serialNumber"), "facts url");
            Check(DeviceRequests.HardwareUrl("{" + Dev + "}").EndsWith("?$select=hardwareInformation"), "hardware url");
            Check(DeviceRequests.AppsUrl("9a1b2c3d-4e5f-4071-8293-a4b5c6d7e8f9", Dev) == "/beta/users('9a1b2c3d-4e5f-4071-8293-a4b5c6d7e8f9')/mobileAppIntentAndStates('" + Dev + "')" && DeviceRequests.AppsUrl(null, Dev) == null, "apps url");
            Check(DeviceRequests.RemediationsUrl(Dev) == "/beta/deviceManagement/managedDevices('" + Dev + "')/deviceHealthScriptStates", "remediations url");
            Check(DeviceRequests.GroupsUrl("5d0a6f3e-9b2c-4f1a-a8d4-0c6e7b9f2a33").StartsWith("/v1.0/devices(deviceId='5d0a6f3e-9b2c-4f1a-a8d4-0c6e7b9f2a33')/memberOf") && DeviceRequests.GroupsUrl("x") == null, "groups url");
            string body = DeviceRequests.SettingsBody("aaaaaaaa-1111-4222-8333-000000000002", Dev, "9a1b2c3d-4e5f-4071-8293-a4b5c6d7e8f9", 50, 50);
            Check(body.Contains("\"filter\":\"(PolicyId eq 'aaaaaaaa-1111-4222-8333-000000000002') and (DeviceId eq '" + Dev + "') and (UserId eq '9a1b2c3d") && body.Contains("\"skip\":50") && body.Contains("\"SettingStatus\"") && body.Contains("\"search\":\"\""), "settings report body: " + body);
            Check(!DeviceRequests.SettingsBody("aaaaaaaa-1111-4222-8333-000000000002", Dev, "00000000-0000-0000-0000-000000000000", 0, 50).Contains("UserId") && !DeviceRequests.SettingsBody("aaaaaaaa-1111-4222-8333-000000000002", Dev, null, 0, 50).Contains("UserId"), "no user in the filter without a user");
            Check(DeviceRequests.SettingsBody("x' or '1", Dev, null, 0, 50) == null && DeviceRequests.AppBody("x", Dev) == null, "bodies refuse bad IDs");
            Check(DeviceRequests.AppBody("eeeeeeee-1111-4222-8333-000000000002", Dev).Contains("(ApplicationId eq 'eeeeeeee-1111-4222-8333-000000000002') and (DeviceId eq '" + Dev + "')"), "app report body");

            string e1 = DeviceRequests.ErrorText("0x87D1041C", null);
            Check(e1 != null && e1.StartsWith("0x87D1041C: ") && e1.Contains("not detected"), "error meaning from the IME table: " + e1);
            Check(DeviceRequests.ErrorText("-2016345060", null).StartsWith("0x87D1041C"), "a signed error code is shown as hex");
            Check(DeviceRequests.ErrorText("0", null) == null && DeviceRequests.ErrorText(null, null) == null && DeviceRequests.ErrorText("", "") == null, "no error");
            Check(DeviceRequests.ErrorText("12345678901234", "Something broke").Contains("Something broke") && DeviceRequests.ErrorText(null, "Access denied") == "Access denied", "a description is used when the code has no meaning");

            ReportTable t = ReportTable.Parse(ImeJson.Parse("{\"TotalRowCount\":2,\"Schema\":[{\"Column\":\"A\"},{\"Column\":\"B\"}],\"Values\":[[\"x\",3],[\"y\"],\"bad\",[null,2.5]]}") as Dictionary<string, object>);
            Check(t.Total == 2 && t.Rows.Count == 3 && ReportTable.Get(t.Rows[0], "b") == "3" && ReportTable.Get(t.Rows[1], "B") == null && ReportTable.Get(t.Rows[2], "B") == "2.5", "report table is read by column name and tolerates short rows");
            Check(ReportTable.Parse(null).Rows.Count == 0 && ReportTable.Parse(new Dictionary<string, object>()).Rows.Count == 0, "no table");

            List<SettingResult> sr = DeviceRequests.SettingsFromReport(ReportTable.Parse(ImeJson.Parse(F("settings-report-error.json")) as Dictionary<string, object>));
            Check(sr.Count == 2 && sr[0].State == "error" && sr[0].ErrorText != null, "settings of the report, text: " + (sr.Count > 0 ? sr[0].ErrorText : "none"));
            Check(sr.Count == 2 && sr[0].State == "error" && sr[0].StateText == "Error" && sr[0].ErrorText.StartsWith("0x87D1041C") && sr[1].Name.EndsWith("(Device)"), "settings of the report: only the ones in error or conflict");

            List<SettingResult> ss = DeviceRequests.SettingStates(ImeJson.Get(ImeJson.Parse(F("config-state-conflict.json")) as Dictionary<string, object>, "settingStates") as List<object>, "aaaaaaaa-1111-4222-8333-000000000003", "Windows - Device restrictions");
            Check(ss.Count == 1 && ss[0].Name == "Allow camera" && ss[0].State == "conflict" && ss[0].OtherProfiles.Count == 1 && ss[0].OtherProfiles[0] == "Windows - Kiosk lockdown", "conflict names the other profile and not the own one");
            Check(DeviceRequests.SettingStates(null, null, null).Count == 0, "no setting states");

            Check(ComplianceStates.Text("nonCompliant") == "Not compliant" && ComplianceStates.Text("notAssigned") == "Not assigned" && ComplianceStates.Text("somethingNew") == "Something New" && ComplianceStates.Text(null) == "Unknown", "compliance texts");
            Check(ComplianceStates.Rank("error") < ComplianceStates.Rank("conflict") && ComplianceStates.Rank("conflict") < ComplianceStates.Rank("nonCompliant") && ComplianceStates.Rank("nonCompliant") < ComplianceStates.Rank("compliant"), "compliance order");
            Check(DeviceAppState.StateText("uninstallFailed") == "Uninstall failed" && DeviceAppState.Rank("failed") < DeviceAppState.Rank("installed") && DeviceAppState.StateText("weird") == "Weird", "app state texts and order");
        }

        static GraphReply Route(string m, string p, string body)
        {
            string app = "eeeeeeee-1111-4222-8333-000000000002";
            if (p.StartsWith("/beta/deviceManagement/managedDevices/" + Dev + "?$select=hardwareInformation")) return DevFake.Ok(F("hardware.json"));
            if (p.StartsWith("/beta/deviceManagement/managedDevices/" + Dev + "?")) return DevFake.Ok(F("device.json"));
            if (p == IntuneReport.Path) return DevFake.Ok(F("report-profiles.json"));
            if (p == "/beta/deviceManagement/managedDevices/" + Dev + "/deviceConfigurationStates") return DevFake.Ok(F("config-states.json"));
            if (p.StartsWith("/beta/deviceManagement/managedDevices/" + Dev + "/deviceConfigurationStates/bbbbbbbb-1111-4222-8333-000000000003?$expand=settingStates")) return DevFake.Ok(F("config-state-conflict.json"));
            if (p.StartsWith("/beta/deviceManagement/managedDevices/" + Dev + "/deviceConfigurationStates/bbbbbbbb-1111-4222-8333-000000000010?$expand=settingStates")) return DevFake.Ok("{\"id\":\"bbbbbbbb-1111-4222-8333-000000000010\",\"settingStates\":[]}");
            if (p == DeviceRequests.SettingsReportPath)
            {
                if (body.Contains("aaaaaaaa-1111-4222-8333-000000000002")) return DevFake.Ok(F("settings-report-error.json"));
                if (body.Contains("aaaaaaaa-1111-4222-8333-000000000003")) return DevFake.Ok(F("settings-report-conflict.json"));
                return DevFake.Ok("{\"TotalRowCount\":0,\"Schema\":[],\"Values\":[]}");
            }
            if (p == "/beta/deviceManagement/managedDevices/" + Dev + "/deviceCompliancePolicyStates") return DevFake.Ok(F("compliance-states.json"));
            if (p == "/beta/deviceManagement/managedDevices/" + Dev + "/deviceCompliancePolicyStates/dddddddd-1111-4222-8333-000000000001/settingStates") return DevFake.Ok(F("compliance-settings.json"));
            if (p.StartsWith("/beta/users('9a1b2c3d-4e5f-4071-8293-a4b5c6d7e8f9')/mobileAppIntentAndStates('" + Dev + "')")) return DevFake.Ok(F("app-intent.json"));
            if (p == DeviceRequests.AppReportPath)
            {
                if (body.Contains(app)) return DevFake.Ok(F("app-report-failed.json"));
                return DevFake.Ok("{\"TotalRowCount\":0,\"Schema\":[],\"Values\":[]}");
            }
            if (p.StartsWith("/beta/deviceManagement/managedDevices('" + Dev + "')/deviceHealthScriptStates")) return DevFake.Ok(F("remediations.json"));
            if (p.StartsWith("/v1.0/devices(deviceId=")) return DevFake.Ok(F("groups.json"));
            return null;
        }

        static void OneDevice()
        {
            DevFake g = new DevFake();
            g.Handler = Route;
            DeviceReadOptions o = new DeviceReadOptions();
            o.Groups = true;
            o.Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            o.Names["ffffffff-1111-4222-8333-000000000002"] = "Restart Print Spooler";
            List<string> steps = new List<string>();
            RemoteIntuneDevice d = RemoteIntuneReader.Read(g, Dev.ToUpperInvariant(), o, delegate (string s) { steps.Add(s); }, null);

            Check(d.IntuneDeviceId == Dev && d.DeviceName == "CONTOSO-PC042" && d.Facts.SerialNumber == "CB14-0042" && d.Facts.IsEncrypted == true && d.Facts.TotalStorage == 512110190592 && d.Facts.UserId != null, "facts");
            Check(d.Hardware != null && d.Hardware.TpmSpecificationVersion == "2.0" && d.Hardware.OsEdition == "Enterprise" && d.Hardware.BiosVersion == "1.14.0" && d.Hardware.VirtualizationBasedSecurity == "Running" && d.Hardware.CredentialGuard == "Not configured", "hardware: " + (d.Hardware == null ? "null" : d.Hardware.CredentialGuard));
            Check(steps.Count >= 7 && steps[0] == "Facts" && steps.Contains("Profiles") && steps.Contains("Compliance") && steps.Contains("Apps") && steps.Contains("Remediations") && steps.Contains("Groups"), "progress steps: " + string.Join(",", steps.ToArray()));
            Check(d.Parts.Count == 7 && d.WasRead("Facts") && d.WasRead("Profiles") && d.WasRead("Apps") && !d.WasRead("Scripts") && d.ScriptsNote != null && d.Problems.Count == 0, "parts: " + d.Parts.Count + " problems " + string.Join("|", d.Problems.ToArray()));

            // Profiles: the report rows, plus the template profile that only the states list has, problems first.
            Check(d.Profiles.Count == 6, "profiles: " + d.Profiles.Count);
            Check(d.Profiles[0].State == ProfileStates.Error && d.Profiles[1].State == ProfileStates.Error && d.Profiles[2].State == ProfileStates.Conflict && d.Profiles[3].State == ProfileStates.Succeeded && d.Profiles[4].State == ProfileStates.Succeeded && d.Profiles[5].State == ProfileStates.NotApplicable, "profiles sorted error, conflict, succeeded, not applicable");
            DeviceProfileState onedrive = null, restrictions = null, wifi = null;
            foreach (DeviceProfileState p in d.Profiles)
            {
                if (p.Name == "Windows - OneDrive settings") onedrive = p;
                if (p.Name == "Windows - Device restrictions") restrictions = p;
                if (p.Name == "Windows - Wi-Fi Contoso") wifi = p;
            }
            Check(onedrive != null && onedrive.Settings.Count == 2 && onedrive.Settings[0].State == "error" && onedrive.UserId != null && onedrive.User == "anna@contoso.com" && onedrive.Kind == ProfileKinds.SettingsCatalog, "OneDrive profile settings in error");
            Check(onedrive.Settings[0].ErrorText != null && onedrive.Settings[0].ErrorText.Contains("0x"), "setting error text: " + onedrive.Settings[0].ErrorText);
            Check(restrictions != null && restrictions.StateId == "bbbbbbbb-1111-4222-8333-000000000003" && restrictions.Settings.Count == 1 && restrictions.Settings[0].Name.StartsWith("Device restrictions > Allow camera") && restrictions.Settings[0].OtherProfiles.Count == 1 && restrictions.Settings[0].OtherProfiles[0] == "Windows - Kiosk lockdown", "conflict: setting merged with the other profile");
            Check(wifi != null && wifi.State == ProfileStates.Error && wifi.Kind == ProfileKinds.Template && wifi.SettingsNote != null, "template profile from the states list, with a note when no setting is listed");
            bool noUserFilter = true;
            for (int i = 0; i < g.Calls.Count; i++)
                if (g.Calls[i].Contains(DeviceRequests.SettingsReportPath) && g.Bodies[i].Contains("aaaaaaaa-1111-4222-8333-000000000003") && g.Bodies[i].Contains("UserId")) noUserFilter = false;
            Check(noUserFilter, "a profile of the device is asked without a user");
            Check(g.Count("deviceConfigurationStates/bbbbbbbb-1111-4222-8333-000000000003") == 1, "the setting states of the conflict profile are read once");

            // Compliance.
            Check(d.Compliance.Count == 4 && d.Compliance[0].State == "error" && d.Compliance[1].State == "nonCompliant" && d.Compliance[2].State == "compliant", "compliance sorted, error first");
            Check(d.Compliance[0].Settings.Count == 1 && d.Compliance[0].Settings[0].ErrorText.StartsWith("0x80070005"), "inline setting states are used: " + d.Compliance[0].Settings.Count);
            Check(d.Compliance[1].Settings.Count == 2 && d.Compliance[1].Settings[0].State == "error" && d.Compliance[1].Settings[1].State == "nonCompliant" && d.Compliance[1].Settings[1].CurrentValue == "High", "settings that are not met, error first");
            Check(g.Count("/dddddddd-1111-4222-8333-000000000004/settingStates") == 0 && g.Count("/dddddddd-1111-4222-8333-000000000002/settingStates") == 0, "no setting call for a policy that is fine or already has its settings");
            Check(d.Compliance[1].Platform == "windows10AndLater" && d.Compliance[1].SettingCount == 6 && d.Compliance[1].Version == 3, "compliance policy fields");

            // Apps.
            Check(d.Apps.Count == 5 && d.Apps[0].IsProblem && d.Apps[1].IsProblem && d.Apps[2].InstallState == "pendingInstall" && d.Apps[4].InstallState == "installed", "apps sorted, failed first");
            DeviceAppState vpn = null;
            foreach (DeviceAppState a in d.Apps) if (a.Name == "Contoso VPN Client") vpn = a;
            Check(vpn != null && vpn.InstallStateText == "Failed" && vpn.Version == "5.1.2" && vpn.ErrorText != null && vpn.ErrorText.StartsWith("0x87D1041C: ") && vpn.Detail == "See Install Error Code" && vpn.LastChange.Year == 2026, "failed app gets its error code from the report: " + (vpn == null ? "null" : vpn.ErrorText + "/" + vpn.Detail));
            Check(g.Count(DeviceRequests.AppReportPath) == 2, "the report is asked once for each failed app");

            // Remediations: name from Intune, then from the saved names, then the ID.
            Check(d.Remediations.Count == 4 && d.Remediations[0].Detection == "scriptError" && d.Remediations[1].Remediation == "remediationFailed" && d.Remediations[1].Name == "Restart Print Spooler" && d.Remediations[3].Remediation == "skipped" || d.Remediations[3].Remediation == "success", "remediations sorted");
            RemediationState bit = d.Remediations[0];
            Check(bit.Name == "Check BitLocker" && bit.DetectionText == "Script error" && bit.PreError.Contains("not recognized") && bit.IsProblem, "remediation script error");
            RemediationState fixedOne = null, quiet = null;
            foreach (RemediationState r in d.Remediations) { if (r.Name == "Clean temp files") fixedOne = r; if (r.Name == "Fix stale DNS cache") quiet = r; }
            Check(fixedOne != null && !fixedOne.IsProblem && fixedOne.RemediationText == "Fixed" && fixedOne.PostOutput == "0 GB" && quiet != null && !quiet.IsProblem && quiet.NextRun.Day == 25 && quiet.LastRun.Day == 24, "an issue that was fixed is not a problem");

            // Groups.
            Check(d.GroupsRead && d.Groups.Count == 3 && d.Groups[0].Name == "All Autopilot devices" && d.Groups[0].Dynamic && d.GroupsNote != null && d.GroupsNote.Contains("1 group could not be named"), "groups: " + d.Groups.Count + " " + d.GroupsNote);

            // The answer and the counts.
            Check(d.ProfileErrors == 2 && d.ProfileConflicts == 1 && d.ComplianceProblems == 2 && d.AppProblems == 2 && d.RemediationProblems == 2 && d.ProblemCount == 9, "counts " + d.ProblemCount);
            Check(d.AnswerLine() == "2 profiles with errors, 1 profile in conflict, 2 compliance policies not met, 2 apps failed, 2 remediations with problems", "answer line: " + d.AnswerLine());

            string ticket = d.ToTicketText();
            Check(ticket.Contains("CONTOSO-PC042") && ticket.Contains("Windows - OneDrive settings") && ticket.Contains("also set by Windows - Kiosk lockdown") && ticket.Contains("Contoso VPN Client") && ticket.Contains("from Intune (Graph)"), "ticket text");
            Check(!ticket.Contains(Dev) && !System.Text.RegularExpressions.Regex.IsMatch(ticket, "[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}", System.Text.RegularExpressions.RegexOptions.IgnoreCase), "the ticket has no IDs");

            // A device without problems.
            RemoteIntuneDevice calm = new RemoteIntuneDevice();
            calm.Facts = d.Facts;
            calm.Parts.Add(new ReadPart { Name = "Profiles", Read = true });
            Check(calm.AnswerLine() == "No problems found in Intune", "calm answer: " + calm.AnswerLine());
            calm.Parts.Add(new ReadPart { Name = "Apps", Read = false, Note = "x" });
            Check(calm.AnswerLine() == "No problems in what was read. Not read: apps", "answer with a missing part: " + calm.AnswerLine());
            Check(new RemoteIntuneDevice().AnswerLine() == "This device could not be read from Intune", "no device answer");
            Check(RemoteIntuneReader.Read(g, "nonsense", null, null, null).Problems.Count == 1 && g.Count("nonsense") == 0, "a bad device ID makes no call");
        }

        static void PartsFail()
        {
            // The device is not in Intune: only the first call is made.
            DevFake g = new DevFake();
            g.Handler = delegate (string m, string p, string body) { return DevFake.Fail(404, "{\"error\":{\"code\":\"ResourceNotFound\",\"message\":\"gone\"}}"); };
            RemoteIntuneDevice d = RemoteIntuneReader.Read(g, Dev, null, null, null);
            Check(d.Facts == null && g.Calls.Count == 1 && d.Problems.Count == 1 && d.AnswerLine() == "This device could not be read from Intune", "device not found stops the read: " + string.Join("|", d.Problems.ToArray()));

            // The apps are refused: everything else is still read, and the answer says what was not read.
            DevFake g2 = new DevFake();
            g2.Handler = delegate (string m, string p, string body)
            {
                if (p.Contains("mobileAppIntentAndStates")) return DevFake.Fail(403, IntuneTests.Fixture("error-403.json"));
                return Route(m, p, body);
            };
            RemoteIntuneDevice d2 = RemoteIntuneReader.Read(g2, Dev, null, null, null);
            Check(d2.Part("Apps") != null && !d2.Part("Apps").Read && d2.Part("Apps").Note.Contains("Access denied") && d2.WasRead("Compliance") && d2.WasRead("Remediations") && d2.Apps.Count == 0, "one part fails alone");
            Check(d2.Problems.Count == 1 && d2.AnswerLine().EndsWith("Not read: apps"), "answer says what was not read: " + d2.AnswerLine());
            Check(d2.GroupsRead == false && d2.GroupsNote == "Groups were not asked for.", "groups only when asked");

            // Busy: the rest is skipped and says so once.
            DevFake g3 = new DevFake();
            g3.Handler = delegate (string m, string p, string body)
            {
                if (p.Contains("deviceCompliancePolicyStates")) return DevFake.Fail(429, "{}");
                return Route(m, p, body);
            };
            RemoteIntuneDevice d3 = RemoteIntuneReader.Read(g3, Dev, null, null, null);
            Check(!d3.WasRead("Compliance") && !d3.WasRead("Apps") && !d3.WasRead("Remediations") && d3.WasRead("Profiles") && g3.Count("mobileAppIntentAndStates") == 0 && d3.Part("Apps").Note.Contains("busy"), "after a busy answer the later parts are not asked");
            Check(d3.Problems.Count == 2 && d3.Problems[0].Contains("busy"), "busy problems: " + string.Join("|", d3.Problems.ToArray()));

            // No primary user: the app list needs one.
            DevFake g4 = new DevFake();
            g4.Handler = delegate (string m, string p, string body)
            {
                if (p.StartsWith("/beta/deviceManagement/managedDevices/" + Dev + "?$select=id")) return DevFake.Ok(F("device.json").Replace("\"userId\": \"9a1b2c3d-4e5f-4071-8293-a4b5c6d7e8f9\",", ""));
                return Route(m, p, body);
            };
            RemoteIntuneDevice d4 = RemoteIntuneReader.Read(g4, Dev, null, null, null);
            Check(!d4.WasRead("Apps") && d4.Part("Apps").Note.Contains("no primary user") && g4.Count("mobileAppIntentAndStates") == 0, "device without a user: " + d4.Part("Apps").Note);

            // The error codes of failed apps cannot be read: the apps stay, one sentence says so, and only one call is made.
            DevFake g5 = new DevFake();
            g5.Handler = delegate (string m, string p, string body)
            {
                if (p == DeviceRequests.AppReportPath) return DevFake.Fail(400, "{\"error\":{\"code\":\"UnknownError\",\"message\":\"x\"}}");
                return Route(m, p, body);
            };
            RemoteIntuneDevice d5 = RemoteIntuneReader.Read(g5, Dev, null, null, null);
            Check(d5.Apps.Count == 5 && d5.WasRead("Apps") && g5.Count(DeviceRequests.AppReportPath) == 1 && d5.Problems.Count == 1 && d5.Problems[0].StartsWith("The error codes of failed apps could not be read"), "failed error-code report is tolerated: " + string.Join("|", d5.Problems.ToArray()));

            // The settings report of a profile fails: the profile stays, with a sentence.
            DevFake g6 = new DevFake();
            g6.Handler = delegate (string m, string p, string body)
            {
                if (p == DeviceRequests.SettingsReportPath) return DevFake.Fail(400, "{}");
                return Route(m, p, body);
            };
            RemoteIntuneDevice d6 = RemoteIntuneReader.Read(g6, Dev, null, null, null);
            DeviceProfileState od = null;
            foreach (DeviceProfileState p in d6.Profiles) if (p.Name == "Windows - OneDrive settings") od = p;
            Check(d6.Profiles.Count == 6 && od != null && od.Settings.Count == 0 && od.SettingsNote != null && d6.WasRead("Profiles"), "settings report failure keeps the profile");

            // Cancel.
            ManualResetEvent stop = new ManualResetEvent(true);
            bool cancelled = false;
            DevFake g7 = new DevFake();
            g7.Handler = Route;
            try { RemoteIntuneReader.Read(g7, Dev, null, null, stop); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled && g7.Calls.Count == 0, "cancel before the first call");

            // Many profiles with problems: only the first MaxProblemProfiles are read.
            StringBuilder vals = new StringBuilder();
            for (int i = 0; i < 14; i++)
                vals.Append(i > 0 ? "," : "").Append("[\"" + Dev + "\",\"DeviceManagementConfigurationPolicy\",\"33333333-aaaa-4bbb-8ccc-0000000000" + i.ToString("00") + "\",5,\"\",\"\",\"2026-11-20T08:00:00\",\"P" + i.ToString("00") + "\",\"t\"]");
            string big = "{\"TotalRowCount\":14,\"Schema\":[{\"Column\":\"IntuneDeviceId\"},{\"Column\":\"PolicyBaseTypeName\"},{\"Column\":\"PolicyId\"},{\"Column\":\"PolicyStatus\"},{\"Column\":\"UPN\"},{\"Column\":\"UserId\"},{\"Column\":\"PspdpuLastModifiedTimeUtc\"},{\"Column\":\"PolicyName\"},{\"Column\":\"UnifiedPolicyType\"}],\"Values\":[" + vals + "]}";
            DevFake g8 = new DevFake();
            g8.Handler = delegate (string m, string p, string body)
            {
                if (p == IntuneReport.Path) return DevFake.Ok(big);
                return Route(m, p, body);
            };
            RemoteIntuneDevice d8 = RemoteIntuneReader.Read(g8, Dev, null, null, null);
            int notRead = 0;
            foreach (DeviceProfileState p in d8.Profiles) if (p.SettingsNote != null && p.SettingsNote.Contains("only the first 10")) notRead++;
            Check(d8.Profiles.Count == 17 && g8.Count(DeviceRequests.SettingsReportPath) == 10 && notRead == 6, "the settings of at most 10 profiles are read: " + g8.Count(DeviceRequests.SettingsReportPath) + " calls, " + notRead + " not read");
        }

        static void Groups()
        {
            DevFake g = new DevFake();
            g.Handler = delegate (string m, string p, string body)
            {
                if (p.StartsWith("/v1.0/devices(")) return DevFake.Fail(403, IntuneTests.Fixture("error-403.json"));
                return Route(m, p, body);
            };
            DeviceReadOptions o = new DeviceReadOptions();
            o.Groups = true;
            RemoteIntuneDevice d = RemoteIntuneReader.Read(g, Dev, o, null, null);
            Check(!d.GroupsRead && d.Groups.Count == 0 && d.GroupsNote.Contains("GroupMember.Read.All") && d.Problems.Count == 0 && d.Facts != null, "groups without consent are skipped quietly");
            Check(DeviceRequests.GroupPermissions.Length == 2 && DeviceRequests.GroupPermissions[0] == "Device.Read.All", "optional group permissions are named");
        }

        static void SnapshotRoundTrip()
        {
            DevFake g = new DevFake();
            g.Handler = Route;
            DeviceReadOptions o = new DeviceReadOptions();
            o.Groups = true;
            RemoteIntuneDevice d = RemoteIntuneReader.Read(g, Dev, o, null, null);
            Snapshot s = d.ToSnapshot();
            Check(s.Computer == "CONTOSO-PC042" && s.SourceKind == SnapshotSources.KindGraph && s.SourceText == "CONTOSO-PC042 from Intune (Graph)" && SnapshotSources.Describe(s) == s.SourceText, "snapshot source description");
            Check(s.IntuneProfiles.Count == 6 && s.IntuneProfiles[0].State == ProfileStates.Error && s.IntuneDevice != null && s.IntuneReadUtc == d.ReadUtc && s.UserName == "anna@contoso.com", "existing Intune fields are filled");
            Check(s.Device.Get("Intune device ID") == Dev && s.Device.Get("Serial number") == "CB14-0042" && s.Device.Get("TPM specification") == "2.0" && s.Device.Get("Join type") == "Hybrid Entra joined" && s.Device.Get("Storage").EndsWith("GB"), "device lines");
            string dir = Temp("devsnap");
            string path = Path.Combine(dir, "d.json");
            s.Save(path);
            Snapshot back = Snapshot.Load(path);
            Check(back.IntuneRemote != null && back.IntuneRemote.Profiles.Count == 6 && back.IntuneRemote.Compliance.Count == 4 && back.IntuneRemote.Apps.Count == 5 && back.IntuneRemote.Remediations.Count == 4 && back.IntuneRemote.Groups.Count == 3, "remote device survives a save and load");
            Check(back.IntuneRemote.Profiles[0].Settings.Count == 2 && back.IntuneRemote.Apps[0].ErrorText != null && back.IntuneRemote.Facts.TotalStorage > 0 && back.IntuneRemote.Hardware.TpmSpecificationVersion == "2.0" && back.IntuneRemote.AnswerLine() == d.AnswerLine(), "details survive");
            Check(back.SourceText == s.SourceText && back.SourceKind == "graph", "source survives");

            // An old snapshot has none of it; a partial file gets empty lists.
            string old = Path.Combine(dir, "old.json");
            File.WriteAllText(old, "{\"Tool\":\"PolicyVice\",\"ToolVersion\":\"2.2.0\",\"Computer\":\"CONTOSO-LT0417\"}");
            Snapshot o2 = Snapshot.Load(old);
            Check(o2.IntuneRemote == null && o2.SourceText == null && SnapshotSources.Describe(o2) == null, "old snapshot has no source and no remote device");
            string partial = Path.Combine(dir, "partial.json");
            File.WriteAllText(partial, "{\"Tool\":\"PolicyVice\",\"Computer\":\"X\",\"IntuneRemote\":{\"IntuneDeviceId\":\"" + Dev + "\"}}");
            Snapshot p2 = Snapshot.Load(partial);
            Check(p2.IntuneRemote != null && p2.IntuneRemote.Profiles != null && p2.IntuneRemote.Parts != null && p2.IntuneRemote.AnswerLine() == "This device could not be read from Intune", "a partial remote device is normalised");
            Check(SnapshotSources.ThisPc == "This PC" && SnapshotSources.OverNetwork("CONTOSO-PC042") == "CONTOSO-PC042 over the network" && SnapshotSources.FromGraph(null) == "Device from Intune (Graph)", "source texts");
            Directory.Delete(dir, true);
        }
    }
}
