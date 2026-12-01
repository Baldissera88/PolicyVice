namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Threading;

    sealed class FakeEndpoint : ITokenEndpoint
    {
        public readonly List<string> Calls = new List<string>();
        public readonly Queue<string> Answers = new Queue<string>();

        public Dictionary<string, object> Post(string url, string form)
        {
            Calls.Add(url + " " + form);
            return ImeJson.Parse(Answers.Dequeue()) as Dictionary<string, object>;
        }
    }

    sealed class FakeProtector : ISecretProtector
    {
        public byte[] Protect(byte[] d) { byte[] r = (byte[])d.Clone(); for (int i = 0; i < r.Length; i++) r[i] ^= 0x5A; return r; }
        public byte[] Unprotect(byte[] d) { return Protect(d); }
    }

    sealed class FakeGraph : IGraphApi
    {
        public readonly List<string> Calls = new List<string>();
        public readonly Dictionary<string, GraphReply> Replies = new Dictionary<string, GraphReply>();
        public string LastBody;

        public GraphReply Reply(string pathStart, int status, string json)
        {
            GraphReply r = new GraphReply();
            r.Status = status;
            r.Json = ImeJson.Parse(json) as Dictionary<string, object>;
            Replies[pathStart] = r;
            return r;
        }

        GraphReply Find(string path)
        {
            GraphReply best = null;
            string bestKey = "";
            foreach (KeyValuePair<string, GraphReply> kv in Replies)
                if (path.StartsWith(kv.Key, StringComparison.Ordinal) && kv.Key.Length > bestKey.Length) { best = kv.Value; bestKey = kv.Key; }
            if (best != null) return best;
            GraphReply nf = new GraphReply();
            nf.Status = 404;
            nf.Json = new Dictionary<string, object>();
            return nf;
        }

        public GraphReply Get(string p) { Calls.Add("GET " + p); return Find(p); }
        public GraphReply Post(string p, string body) { Calls.Add("POST " + p); LastBody = body; return Find(p); }
    }

    public static class IntuneTests
    {
        const string Dev = "7c1d3e20-5a44-4d0b-9a7e-0b9c2f6a1d11";
        const string Tenant = "0f9e8d7c-6b5a-4938-8271-a0b1c2d3e4f5";

        static void Check(bool ok, string what)
        {
            T.Check(ok, "intune: " + what);
        }

        public static string Fixture(string name)
        {
            foreach (string dir in new string[] { "tests/fixtures", "fixtures", "../tests/fixtures", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fixtures") })
                if (File.Exists(Path.Combine(dir, name))) return File.ReadAllText(Path.Combine(dir, name), Encoding.UTF8);
            throw new FileNotFoundException(name);
        }

        static string Jwt(string json)
        {
            string p = Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
            return "eyJhbGciOiJub25lIn0." + p + ".sig";
        }

        static string TokenAnswer(string access, string refresh, string upn)
        {
            string id = Jwt("{\"preferred_username\":\"" + upn + "\",\"name\":\"Anna Contoso\",\"tid\":\"" + Tenant + "\",\"oid\":\"9a1b2c3d-4e5f-6071-8293-a4b5c6d7e8f9\",\"exp\":2000000000}");
            return "{\"access_token\":\"" + access + "\",\"refresh_token\":\"" + refresh + "\",\"expires_in\":3599,\"id_token\":\"" + id + "\"}";
        }

        static string Temp(string name)
        {
            string d = Path.Combine(Path.GetTempPath(), "policyvice-" + name + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(d);
            return d;
        }

        static PolicySetting Mdm(string area, string name, string scope)
        {
            PolicySetting s = new PolicySetting();
            s.Layer = Layers.Mdm;
            s.Scope = scope;
            s.Area = area;
            s.Name = name;
            s.Value = "1";
            s.Source = Sources.Intune;
            s.CspUri = (scope == "User" ? "./User" : "./Device") + "/Vendor/MSFT/Policy/Config/" + area + "/" + name;
            return s;
        }

        public static void Run()
        {
            Account();
            Report();
            Matching();
            Reader();
            Device();
            Cache();
            Compat();
        }

        static void Account()
        {
            Check(SignInConfig.ResolveClientId(null, null) == SignInConfig.DefaultClientId, "default client ID");
            Check(SignInConfig.ResolveClientId("not a guid", "AAAAAAAA-0000-4000-8000-000000000001") == "aaaaaaaa-0000-4000-8000-000000000001", "settings client ID");
            Check(SignInConfig.ResolveClientId("BBBBBBBB-0000-4000-8000-000000000002", "AAAAAAAA-0000-4000-8000-000000000001") == "bbbbbbbb-0000-4000-8000-000000000002", "policy client ID wins");
            Check(SignInConfig.Scopes.StartsWith("openid profile offline_access ") && SignInConfig.Scopes.Contains("https://graph.microsoft.com/DeviceManagementManagedDevices.Read.All") && SignInConfig.Scopes.Contains("DeviceManagementScripts.Read.All"), "scopes");
            Check(SignInConfig.Authority(Tenant) == "https://login.microsoftonline.com/" + Tenant + "/oauth2/v2.0/", "tenant authority");
            Check(SignInConfig.Authority("contoso.com").Contains("/organizations/"), "unknown tenant uses organizations");
            Check(SignInConfig.Explain("invalid_grant", "AADSTS65001: The user has not consented").Contains("consent"), "consent message");
            Check(SignInConfig.Explain("x", "something else") == null, "unknown error has no text");

            TokenClaims c = TokenClaims.Parse(Jwt("{\"upn\":\"bo@contoso.com\",\"name\":\"Bo\",\"tid\":\"" + Tenant + "\",\"exp\":2000000000}"));
            Check(c.Upn == "bo@contoso.com" && c.Name == "Bo" && c.TenantId == Tenant && c.ExpiresUtc.HasValue && c.ExpiresUtc.Value.Year == 2033, "claims");
            Check(TokenClaims.Parse("garbage").Upn == null && TokenClaims.Parse(null).Upn == null, "bad token gives empty claims");

            string dir = Temp("account");
            AccountStore store = new AccountStore(dir, new FakeProtector());
            FakeEndpoint ep = new FakeEndpoint();
            Account a = new Account(ep, store, null, Tenant);
            ep.Answers.Enqueue("{\"device_code\":\"DC\",\"user_code\":\"ABCD1234\",\"verification_uri\":\"https://microsoft.com/devicelogin\",\"expires_in\":900,\"interval\":5,\"message\":\"m\"}");
            DeviceCode code = a.Start();
            Check(code.UserCode == "ABCD1234" && code.Interval == 5 && ep.Calls[0].Contains("/" + Tenant + "/oauth2/v2.0/devicecode") && ep.Calls[0].Contains("scope=openid"), "device code request: " + ep.Calls[0]);
            ep.Answers.Enqueue("{\"error\":\"authorization_pending\"}");
            ep.Answers.Enqueue("{\"error\":\"slow_down\"}");
            ep.Answers.Enqueue(TokenAnswer("AT1", "RT1", "anna@contoso.com"));
            List<int> waits = new List<int>();
            a.Wait(code, null, delegate (int s) { waits.Add(s); return false; });
            Check(a.SignedIn && a.Upn == "anna@contoso.com" && a.DisplayName == "Anna Contoso" && a.TenantId == Tenant, "signed in after device code");
            Check(waits.Count == 3 && waits[2] == 10, "slow_down adds five seconds");
            Check(a.AccessToken() == "AT1", "token is kept");
            Check(a.ExpiresUtc > DateTime.UtcNow.AddMinutes(50), "expiry");
            Check(!store.Exists(Tenant), "nothing saved by default");

            a.SetStaySignedIn(true);
            string upn;
            Check(store.Exists(Tenant) && store.Load(Tenant, a.ClientId, out upn) == "RT1" && upn == "anna@contoso.com", "stay signed in saves the refresh token");
            Check(!File.ReadAllText(store.PathFor(Tenant)).Contains("RT1"), "saved file is not plain text");
            Check(Path.GetFileName(store.PathFor(Tenant)) == "account-" + Tenant + ".bin", "file name");
            Check(store.Load(Tenant, "cccccccc-0000-4000-8000-000000000003", out upn) == null, "saved sign-in of another app is not used");

            // Silent sign-in at the next start.
            FakeEndpoint ep2 = new FakeEndpoint();
            Account b = new Account(ep2, store, null, Tenant);
            ep2.Answers.Enqueue(TokenAnswer("AT2", "RT2", "anna@contoso.com"));
            Check(b.TrySilent(Tenant) && b.AccessToken() == "AT2" && b.StaySignedIn && b.Upn == "anna@contoso.com", "silent sign-in");
            Check(ep2.Calls[0].Contains("grant_type=refresh_token") && ep2.Calls[0].Contains("refresh_token=RT1"), "silent sign-in uses the saved token");
            Check(store.Load(Tenant, b.ClientId, out upn) == "RT2", "the new refresh token is saved");

            // A refusal removes the file, a network error does not.
            FakeEndpoint ep3 = new FakeEndpoint();
            Account c3 = new Account(ep3, store, null, Tenant);
            ep3.Answers.Enqueue("{\"error\":\"invalid_grant\",\"error_description\":\"AADSTS70008\"}");
            Check(!c3.TrySilent(Tenant) && !store.Exists(Tenant) && !c3.SignedIn, "refused refresh token is dropped");

            store.Save(Tenant, SignInConfig.DefaultClientId, "anna@contoso.com", "RT3");
            Account d = new Account(new ThrowingEndpoint(), store, null, Tenant);
            Check(!d.TrySilent(Tenant) && store.Exists(Tenant), "network error keeps the saved token");

            // Renewal when the token is about to expire.
            FakeEndpoint ep4 = new FakeEndpoint();
            Account e = new Account(ep4, store, null, Tenant);
            ep4.Answers.Enqueue(TokenAnswer("AT-short", "RT4", "anna@contoso.com").Replace("3599", "60"));
            ep4.Answers.Enqueue(TokenAnswer("AT-new", "RT5", "anna@contoso.com"));
            Check(e.TrySilent(Tenant), "silent for renewal test");
            Check(e.AccessToken() == "AT-new" && ep4.Calls.Count == 2 && ep4.Calls[1].Contains("refresh_token=RT4"), "token renewed when near expiry");

            // Sign out removes everything.
            e.SignOut();
            Check(!e.SignedIn && !store.Exists(Tenant), "sign out removes the saved file");
            bool threw = false;
            try { e.AccessToken(); } catch (GraphException) { threw = true; }
            Check(threw, "no token after sign out");

            // Declined and expired codes.
            FakeEndpoint ep5 = new FakeEndpoint();
            Account f = new Account(ep5, store, null, Tenant);
            ep5.Answers.Enqueue("{\"error\":\"authorization_declined\"}");
            threw = false;
            try { f.Wait(code, null, delegate (int s) { return false; }); } catch (GraphException ex) { threw = ex.Message.Contains("declined"); }
            Check(threw, "declined");
            ep5.Answers.Enqueue("{\"error\":\"invalid_grant\",\"error_description\":\"AADSTS65001: no consent\"}");
            threw = false;
            try { f.Wait(code, null, delegate (int s) { return false; }); } catch (GraphException ex) { threw = ex.Message.Contains("consent"); }
            Check(threw, "consent error explained");
            Directory.Delete(dir, true);
        }

        sealed class ThrowingEndpoint : ITokenEndpoint
        {
            public Dictionary<string, object> Post(string url, string form) { throw new GraphException("offline"); }
        }

        static void Report()
        {
            string body = IntuneReport.Body(Dev, 50, 50);
            Dictionary<string, object> b = ImeJson.Parse(body) as Dictionary<string, object>;
            Check(b != null && ((List<object>)b["select"]).Count == 9 && ImeJson.Long(b["skip"]) == 50 && ImeJson.Long(b["top"]) == 50, "report body shape: " + body);
            string filter = (string)b["filter"];
            Check(filter.EndsWith("and (IntuneDeviceId eq '" + Dev + "')") && filter.StartsWith("((PolicyBaseTypeName eq 'Microsoft.Management.Services.Api.DeviceConfiguration') or"), "report filter: " + filter);
            Check(IntuneReport.Body("x' or 1 eq 1", 0, 50) == null, "no filter from a device ID that is not a GUID");

            ReportPage p = IntuneReport.Parse(Fixture("report-device.json"));
            Check(p.Total == 8 && p.Rows.Count == 8, "rows: " + p.Rows.Count);
            ReportRow r = p.Rows[0];
            Check(r.PolicyName == "Windows - Defender baseline" && r.Status == 2 && r.PolicyId == "11111111-aaaa-4bbb-8ccc-000000000001" && r.LastModifiedUtc.Year == 2026 && r.UnifiedPolicyType == "Settings catalog", "first row");
            Check(p.Rows[7].LastModifiedUtc == DateTime.MinValue && p.Rows[7].Status == 1, "row without time");
            Check(IntuneReport.Parse("{}").Rows.Count == 0 && IntuneReport.Parse("not json").Rows.Count == 0 && IntuneReport.Parse(Fixture("report-empty.json")).Rows.Count == 0, "empty and bad answers");
            // A different column order and a short row still parse.
            ReportPage q = IntuneReport.Parse("{\"TotalRowCount\":1,\"Schema\":[{\"Column\":\"PolicyName\"},{\"Column\":\"PolicyId\"},{\"Column\":\"PolicyStatus\"}],\"Values\":[[\"A\",\"22222222-aaaa-4bbb-8ccc-000000000001\",5],[\"B\"],\"junk\"]}");
            Check(q.Rows.Count == 1 && q.Rows[0].PolicyName == "A" && q.Rows[0].Status == 5, "columns by name");

            List<IntuneProfile> list = IntuneReport.ToProfiles(p.Rows);
            Check(list.Count == 7, "one profile per policy: " + list.Count);
            IntuneProfile custom = null;
            foreach (IntuneProfile x in list) if (x.Name == "Windows - Custom Contoso") custom = x;
            Check(custom != null && custom.State == ProfileStates.Error && custom.StateText == "Error" && custom.User == "anna@contoso.com" && custom.Kind == ProfileKinds.Custom, "worst state wins, custom by unified type");
            Dictionary<string, string> kinds = new Dictionary<string, string>();
            foreach (IntuneProfile x in list) kinds[x.Name] = x.Kind;
            Check(kinds["Windows - Defender baseline"] == ProfileKinds.SettingsCatalog && kinds["Windows - Update ring Broad"] == ProfileKinds.Template && kinds["Windows - Edge administrative template"] == ProfileKinds.AdministrativeTemplate && kinds["Windows - Antivirus"] == ProfileKinds.EndpointSecurity, "kinds");
            IntuneReport.SortForDisplay(list);
            Check(list[0].State == ProfileStates.Error && list[1].State == ProfileStates.Conflict && list[list.Count - 1].State == ProfileStates.NotApplicable, "errors and conflicts first");
            Check(ProfileStates.Text(2) == "Succeeded" && ProfileStates.Text(5) == "Error" && ProfileStates.Text(6) == "Conflict" && ProfileStates.Text(1) == "Not applicable" && ProfileStates.Text(9) == "Status 9" && ProfileStates.Text(0) == "Status 0", "status text, unknown codes as numbers");

            Check(IntuneReport.KindOf("DeviceManagementConfigurationPolicy", null) == ProfileKinds.SettingsCatalog && IntuneReport.KindOf("Microsoft.Management.Services.Api.DeviceManagementConfigurationPolicy", null) == ProfileKinds.SettingsCatalog, "kind with and without namespace");

            List<IntuneProfile> withStates = new List<IntuneProfile>(IntuneReport.ToProfiles(p.Rows));
            int added = IntuneReport.MergeStates(withStates, ImeJson.Parse(Fixture("device-config-states.json")) as Dictionary<string, object>);
            Check(added == 2 && withStates.Count == 9, "template states merged by name, not twice: " + added);
            IntuneProfile conflict = withStates[withStates.Count - 2];
            Check(conflict.Name == "Windows - Device restrictions" && conflict.State == ProfileStates.Conflict && conflict.User == "anna@contoso.com", "template state conflict");
        }

        static void Matching()
        {
            string s;
            Check(ProfileMatcher.CatalogKey("device_vendor_msft_policy_config_defender_allowrealtimemonitoring", out s) == "defender_allowrealtimemonitoring" && s == "device", "device catalog key");
            Check(ProfileMatcher.CatalogKey("USER_vendor_msft_policy_config_Start_HideRecentJumplists", out s) == "start_hiderecentjumplists" && s == "user", "user catalog key, any case");
            Check(ProfileMatcher.CatalogKey("device_vendor_msft_policy_config_onedrivengscv2~policy~onedrivengsc_kfmoptinwithwizard", out s) == "onedrivengscv2~policy~onedrivengsc_kfmoptinwithwizard", "ingested ADMX key");
            Check(ProfileMatcher.CatalogKey("vendor_msft_defender_configuration_tamperprotection", out s) == null, "not a Policy CSP setting");
            string us;
            Check(ProfileMatcher.UriKey("./Device/Vendor/MSFT/Policy/Config/System/AllowTelemetry", out us) == "policy/config/system/allowtelemetry" && us == "device", "OMA-URI device form");
            Check(ProfileMatcher.UriKey("./User/Vendor/MSFT/Policy/Config/Browser/HomePages", out us) == "policy/config/browser/homepages" && us == "user", "OMA-URI user form");
            Check(ProfileMatcher.UriKey("./Vendor/MSFT/Policy/Config/System/AllowTelemetry/", out us) == "policy/config/system/allowtelemetry" && us == null, "OMA-URI vendor form");
            Check(ProfileMatcher.UriKey("Policy/Config/System/AllowTelemetry", out us) == "policy/config/system/allowtelemetry", "OMA-URI short form");

            Snapshot snap = new Snapshot();
            snap.Settings.Add(Mdm("Defender", "AllowRealtimeMonitoring", "Device"));
            snap.Settings.Add(Mdm("Defender", "CloudBlockLevel", "Device"));
            snap.Settings.Add(Mdm("Defender", "UserDemo", "Device"));
            snap.Settings.Add(Mdm("Defender", "UserDemo", "User"));
            snap.Settings.Add(Mdm("System", "AllowTelemetry", "Device"));
            snap.Settings.Add(Mdm("Browser", "HomePages", "User"));
            snap.Settings.Add(Mdm("Browser", "HomePages", "Device"));
            snap.Settings.Add(Mdm("OneDriveNGSCv2~Policy~OneDriveNGSC", "KFMOptInWithWizard", "Device"));
            PolicySetting gp = Mdm("ADMX_MSEdge", "SignIn", "Device");
            gp.GroupPolicyName = "Allow users to sign in to Edge";
            snap.Settings.Add(gp);
            PolicySetting reg = Mdm("Defender", "AllowRealtimeMonitoring", "Device");
            reg.Layer = Layers.Registry;
            snap.Settings.Add(reg);

            string ctx = "11111111-aaaa-4bbb-8ccc-0000000000";
            List<IntuneProfile> profiles = IntuneReport.ToProfiles(IntuneReport.Parse(Fixture("report-device.json")).Rows);
            List<ProfileDefinition> defs = new List<ProfileDefinition>();
            ProfileDefinition d1 = new ProfileDefinition(); d1.Id = ctx + "01"; d1.Name = "Windows - Defender baseline"; d1.Settings = ProfileParser.CatalogSettings(ImeJson.Parse(Fixture("settings-defender.json")) as Dictionary<string, object>);
            ProfileDefinition d2 = new ProfileDefinition(); d2.Id = ctx + "02"; d2.Name = "Windows - OneDrive"; d2.Settings = ProfileParser.CatalogSettings(ImeJson.Parse(Fixture("settings-onedrive.json")) as Dictionary<string, object>);
            ProfileDefinition d4 = new ProfileDefinition(); d4.Id = ctx + "04"; d4.Name = "Windows - Custom Contoso";
            string nm;
            Check(ProfileParser.DeviceConfiguration(ImeJson.Parse(Fixture("deviceconfig-custom.json")) as Dictionary<string, object>, d4.Settings, out nm) == ProfileKinds.Custom && d4.Settings.Count == 3 && nm == "Windows - Custom Contoso", "custom profile OMA-URIs");
            Check(d4.Settings[0].Value == "1" && d4.Settings[2].Value == null, "encrypted OMA value is not compared");
            ProfileDefinition d5 = new ProfileDefinition(); d5.Id = ctx + "05"; d5.Name = "Windows - Edge administrative template"; d5.Settings = ProfileParser.AdminTemplateSettings(ImeJson.Parse(Fixture("admx-definitionvalues.json")) as Dictionary<string, object>);
            ProfileDefinition d3 = new ProfileDefinition(); d3.Id = ctx + "03"; d3.Name = "Windows - Update ring Broad";
            string ringName;
            Check(ProfileParser.DeviceConfiguration(ImeJson.Parse(Fixture("deviceconfig-ring.json")) as Dictionary<string, object>, d3.Settings, out ringName) == ProfileKinds.Template && d3.Settings.Count == 0, "template profile has no settings");
            defs.Add(d1); defs.Add(d2); defs.Add(d3); defs.Add(d4); defs.Add(d5);

            List<ProfileSetting> cat = d1.Settings;
            Check(cat.Count == 6 && cat[0].Value == "1" && cat[1].Value == "2" && cat[2].Value == "2" && cat[3].Value == null, "top-level settings only, with values: " + cat.Count);
            Check(d5.Settings.Count == 2 && d5.Settings[0].Scope == "Device" && d5.Settings[0].Value == "Enabled" && d5.Settings[1].Scope == "User" && d5.Settings[1].Value == "Disabled", "administrative template settings");

            int matched = ProfileMatcher.Apply(snap, profiles, defs);
            PolicySetting rt = snap.Settings[0];
            Check(rt.Profiles.Count == 3, "realtime monitoring set by three profiles: " + rt.Profiles.Count);
            Check(rt.Profiles[0].ProfileName == "Windows - Defender baseline" && rt.Profiles[0].Value == "1" && rt.Profiles[0].Kind == ProfileKinds.SettingsCatalog && rt.Profiles[0].StateText == "Succeeded", "profile ref");
            Check(ProfileMatcher.SetTwice(rt) && ProfileMatcher.ValuesDiffer(rt), "set twice, values differ (1 in the baseline, 0 in the OneDrive profile)");
            Check(snap.Settings[1].Profiles.Count == 1 && snap.Settings[1].Profiles[0].Value == "2", "child setting is not a setting of its own");
            Check(snap.Settings[2].Profiles.Count == 0, "user catalog ID does not match a device setting");
            Check(snap.Settings[3].Profiles.Count == 1, "user catalog ID matches the user setting");
            Check(snap.Settings[4].Profiles.Count == 1 && snap.Settings[4].Profiles[0].ProfileName == "Windows - Custom Contoso" && snap.Settings[4].Profiles[0].State == ProfileStates.Error, "OMA-URI match with the profile state");
            Check(snap.Settings[5].Profiles.Count == 1 && snap.Settings[6].Profiles.Count == 0, "./User/ OMA-URI only matches the user setting");
            Check(snap.Settings[7].Profiles.Count == 1 && snap.Settings[7].Profiles[0].ProfileName == "Windows - OneDrive", "ingested ADMX match");
            Check(snap.Settings[8].Profiles.Count == 1 && snap.Settings[8].Profiles[0].Kind == ProfileKinds.AdministrativeTemplate && snap.Settings[8].Profiles[0].Value == "Enabled", "administrative template matches the Group Policy name");
            Check(snap.Settings[9].Profiles.Count == 0, "registry settings are not matched");
            Check(matched == 7, "settings matched: " + matched);
            IntuneProfile def = null;
            foreach (IntuneProfile p in profiles) if (p.Id == d1.Id) def = p;
            Check(def.MatchedSettings == 3, "matched count on the profile: " + def.MatchedSettings);

            int n = ProfileMatcher.AddSetTwiceFindings(snap);
            Check(n == 1 && rt.Has(FindingKinds.SetTwice) && rt.Findings[rt.Findings.Count - 1].Message.Contains("different values") && snap.Count(FindingKinds.Conflict) == 0, "set twice finding");

            // A profile that is not applicable sets nothing.
            foreach (IntuneProfile p in profiles) if (p.Id == d4.Id) p.State = ProfileStates.NotApplicable;
            ProfileMatcher.Apply(snap, profiles, defs);
            Check(snap.Settings[4].Profiles.Count == 0 && snap.Settings[0].Profiles.Count == 2, "not applicable profiles are left out, and Apply starts clean");
        }

        static void Reader()
        {
            FakeGraph g = new FakeGraph();
            g.Reply("/beta/deviceManagement/managedDevices/" + Dev + "?", 200, Fixture("manageddevice.json"));
            g.Reply("/beta/deviceManagement/reports/getConfigurationPoliciesReportForDevice", 200, Fixture("report-device.json"));
            g.Reply("/beta/deviceManagement/managedDevices/" + Dev + "/deviceConfigurationStates", 200, Fixture("device-config-states.json"));
            g.Reply("/beta/deviceManagement/configurationPolicies?", 200, Fixture("config-policies.json"));
            g.Reply("/beta/deviceManagement/configurationPolicies/11111111-aaaa-4bbb-8ccc-000000000001/settings", 200, Fixture("settings-defender.json"));
            g.Reply("/beta/deviceManagement/configurationPolicies/11111111-aaaa-4bbb-8ccc-000000000002/settings", 200, Fixture("settings-onedrive.json"));
            g.Reply("/beta/deviceManagement/deviceConfigurations/11111111-aaaa-4bbb-8ccc-000000000004", 200, Fixture("deviceconfig-custom.json"));
            g.Reply("/beta/deviceManagement/deviceConfigurations/11111111-aaaa-4bbb-8ccc-000000000003", 200, Fixture("deviceconfig-ring.json"));
            g.Reply("/beta/deviceManagement/groupPolicyConfigurations/11111111-aaaa-4bbb-8ccc-000000000005/definitionValues", 200, Fixture("admx-definitionvalues.json"));
            IntuneResult res = IntuneReader.Read(g, Dev, "5d0a6f3e-9b2c-4f1a-a8d4-0c6e7b9f2a33", null);
            Check(res.Problems.Count == 0, "no problems: " + string.Join("; ", res.Problems.ToArray()));
            Check(res.Device != null && res.Device.DeviceName == "CONTOSO-LT0417" && res.Device.ComplianceState == "inGracePeriod", "device read");
            Check(res.Profiles.Count == 9 && res.Profiles[0].State == ProfileStates.Error, "profiles from report and template states");
            Check(g.LastBody.Contains("\"skip\":0") && g.LastBody.Contains(Dev), "report body has the device");
            Check(res.Definitions.Count >= 5, "definitions: " + res.Definitions.Count);
            int reportCalls = 0;
            foreach (string c in g.Calls) if (c.StartsWith("POST")) reportCalls++;
            Check(reportCalls == 1, "one report page when the total is reached: " + reportCalls);
            Check(!string.Join(" ", g.Calls.ToArray()).Contains("/000000000007/settings"), "no settings read for a profile that does not apply");

            Snapshot snap = new Snapshot();
            snap.Settings.Add(Mdm("Defender", "AllowRealtimeMonitoring", "Device"));
            IntuneReader.Apply(snap, res);
            Check(snap.IntuneDevice != null && snap.IntuneProfiles.Count == 9 && snap.Settings[0].Profiles.Count >= 1 && snap.IntuneReadUtc != DateTime.MinValue, "applied to the snapshot");

            // Device found by the Entra ID when the Intune ID is unknown.
            FakeGraph g2 = new FakeGraph();
            g2.Reply("/beta/deviceManagement/managedDevices?$filter=azureADDeviceId%20eq%20'5d0a6f3e-9b2c-4f1a-a8d4-0c6e7b9f2a33'", 200, Fixture("manageddevices-list.json"));
            g2.Reply("/beta/deviceManagement/reports/", 200, Fixture("report-empty.json"));
            IntuneResult r2 = IntuneReader.Read(g2, null, "5d0a6f3e-9b2c-4f1a-a8d4-0c6e7b9f2a33", null);
            Check(r2.Device != null && r2.Device.Id == Dev && r2.Profiles.Count == 0, "device found by Entra device ID");

            // Not found.
            IntuneResult r3 = IntuneReader.Read(new FakeGraph(), Dev, "5d0a6f3e-9b2c-4f1a-a8d4-0c6e7b9f2a33", null);
            Check(r3.Device == null && r3.Problems.Count == 1 && r3.Problems[0].Contains("not found"), "device not found");

            // Access denied on the report: the problem is reported and the rest is read.
            FakeGraph g4 = new FakeGraph();
            g4.Reply("/beta/deviceManagement/managedDevices/" + Dev + "?", 200, Fixture("manageddevice.json"));
            g4.Reply("/beta/deviceManagement/reports/", 403, Fixture("error-403.json"));
            g4.Reply("/beta/deviceManagement/managedDevices/" + Dev + "/deviceConfigurationStates", 200, Fixture("device-config-states.json"));
            IntuneResult r4 = IntuneReader.Read(g4, Dev, null, null);
            Check(r4.Device != null && r4.Problems.Count == 1 && r4.Problems[0].Contains("Access denied") && r4.Problems[0].Contains("DeviceManagementConfiguration.Read.All") && r4.Profiles.Count == 3, "report denied: " + string.Join("; ", r4.Problems.ToArray()));

            // Cancel.
            ManualResetEvent stop = new ManualResetEvent(true);
            bool cancelled = false;
            try { IntuneReader.Read(g, Dev, null, stop); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancel");

            // Paging: a full first page asks for the next one.
            FakeGraph g5 = new FakeGraph();
            g5.Reply("/beta/deviceManagement/managedDevices/" + Dev + "?", 200, Fixture("manageddevice.json"));
            StringBuilder vals = new StringBuilder();
            for (int i = 0; i < 50; i++) vals.Append(i > 0 ? "," : "").Append("[\"" + Dev + "\",\"DeviceManagementConfigurationPolicy\",\"33333333-aaaa-4bbb-8ccc-0000000000" + i.ToString("00") + "\",2,\"\",\"u\",\"2026-11-20T08:00:00\",\"P" + i + "\",\"t\"]");
            g5.Reply("/beta/deviceManagement/reports/", 200, "{\"TotalRowCount\":0,\"Schema\":[{\"Column\":\"IntuneDeviceId\"},{\"Column\":\"PolicyBaseTypeName\"},{\"Column\":\"PolicyId\"},{\"Column\":\"PolicyStatus\"},{\"Column\":\"UPN\"},{\"Column\":\"UserId\"},{\"Column\":\"PspdpuLastModifiedTimeUtc\"},{\"Column\":\"PolicyName\"},{\"Column\":\"UnifiedPolicyType\"}],\"Values\":[" + vals + "]}");
            IntuneResult r5 = IntuneReader.Read(g5, Dev, null, null);
            int posts = 0;
            foreach (string c in g5.Calls) if (c.StartsWith("POST")) posts++;
            Check(posts > 1 && r5.Profiles.Count == 50, "paging continues on a full page: " + posts + " posts, " + r5.Profiles.Count + " profiles");
        }

        static void Device()
        {
            IntuneDeviceInfo i = IntuneDeviceInfo.FromJson(ImeJson.Parse(Fixture("manageddevice.json")) as Dictionary<string, object>);
            Check(i != null && i.DeviceName == "CONTOSO-LT0417" && i.PrimaryUser == "anna@contoso.com" && i.OsVersion == "10.0.26100.2314" && i.EnrolledUtc.Year == 2025 && i.LastSyncUtc.Hour == 6, "managed device fields");
            Check(i.ComplianceText == "In grace period" && i.OwnershipText == "Company" && i.AgentText.StartsWith("Co-managed"), "texts");
            List<InfoItem> items = i.ToItems();
            bool hasUser = false;
            foreach (InfoItem x in items) if (x.Label == "Primary user" && x.Value == "Anna Contoso (anna@contoso.com)") hasUser = true;
            Check(hasUser && items.Count >= 8, "device tab lines");
            Check(IntuneDeviceInfo.ByIdUrl("nonsense") == null && IntuneDeviceInfo.ByEntraIdUrl("a' or 'b") == null, "IDs are checked");
            Check(IntuneDeviceInfo.ByEntraIdUrl("5D0A6F3E-9B2C-4F1A-A8D4-0C6E7B9F2A33").Contains("azureADDeviceId%20eq%20'5D0A6F3E"), "filter on azureADDeviceId");
            Check(IntuneDeviceInfo.FromJson(ImeJson.Parse("{}") as Dictionary<string, object>) == null && IntuneDeviceInfo.FromList(ImeJson.Parse("{\"value\":[]}") as Dictionary<string, object>) == null, "no device");
            Check(IntuneDeviceInfo.Date("0001-01-01T00:00:00Z") == DateTime.MinValue && IntuneDeviceInfo.Date(null) == DateTime.MinValue, "never is MinValue");
        }

        static void Cache()
        {
            string dir = Temp("cache");
            IntuneResult r = new IntuneResult();
            r.Device = IntuneDeviceInfo.FromJson(ImeJson.Parse(Fixture("manageddevice.json")) as Dictionary<string, object>);
            r.Profiles = IntuneReport.ToProfiles(IntuneReport.Parse(Fixture("report-device.json")).Rows);
            ProfileDefinition d = new ProfileDefinition();
            d.Id = r.Profiles[0].Id;
            d.Name = r.Profiles[0].Name;
            d.Settings = ProfileParser.CatalogSettings(ImeJson.Parse(Fixture("settings-defender.json")) as Dictionary<string, object>);
            r.Definitions.Add(d);
            r.ReadUtc = new DateTime(2026, 11, 24, 7, 0, 0, DateTimeKind.Utc);
            IntuneCache.Save(dir, Tenant, r);
            Check(File.Exists(IntuneCache.PathFor(dir, Tenant)), "cache file");
            IntuneCache c = IntuneCache.Load(dir, Tenant, Dev);
            Check(c != null && c.Profiles.Count == 7 && c.Definitions.Count == 1 && c.Definitions[0].Settings.Count == 6 && c.ReadUtc.Year == 2026 && c.Device.DeviceName == "CONTOSO-LT0417", "cache round trip");
            Check(IntuneCache.Load(dir, Tenant, "99999999-0000-4000-8000-000000000001") == null, "cache of another device is not used");
            Check(IntuneCache.Load(dir, "other-tenant", Dev) == null, "cache of another tenant");
            Snapshot snap = new Snapshot();
            snap.Settings.Add(Mdm("Defender", "AllowRealtimeMonitoring", "Device"));
            Check(IntuneCache.Apply(snap, c) && snap.Settings[0].Profiles.Count == 1 && snap.IntuneReadUtc == c.ReadUtc && snap.IntuneProfiles.Count == 7, "cache applied to a snapshot");
            File.WriteAllText(IntuneCache.PathFor(dir, Tenant), "{ broken");
            Check(IntuneCache.Load(dir, Tenant, Dev) == null, "broken cache file");
            Directory.Delete(dir, true);
        }

        // An old snapshot has none of the new fields and must still load. New fields survive a save and load.
        static void Compat()
        {
            string dir = Temp("compat");
            string old = Path.Combine(dir, "old.json");
            File.WriteAllText(old, "{\"Tool\":\"PolicyVice\",\"ToolVersion\":\"0.3.2\",\"Computer\":\"CONTOSO-LT0417\",\"Settings\":[{\"Layer\":\"MDM\",\"Scope\":\"Device\",\"Area\":\"Defender\",\"Name\":\"AllowRealtimeMonitoring\",\"Value\":\"1\",\"Source\":\"Intune\"}]}");
            Snapshot s = Snapshot.Load(old);
            Check(s.Settings.Count == 1 && s.Settings[0].Profiles != null && s.Settings[0].Profiles.Count == 0 && s.IntuneProfiles != null && s.IntuneProfiles.Count == 0 && s.IntuneDevice == null && s.IntuneProblems != null, "old snapshot loads with empty new fields");
            s.Settings[0].Profiles.Add(new ProfileRef { ProfileId = "p1", ProfileName = "Windows - Defender baseline", Kind = ProfileKinds.SettingsCatalog, State = 2, StateText = "Succeeded", Value = "1" });
            IntuneProfile p = new IntuneProfile();
            p.Id = "p1"; p.Name = "Windows - Defender baseline"; p.Kind = ProfileKinds.SettingsCatalog; p.State = 2; p.StateText = "Succeeded"; p.LastReport = new DateTime(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc);
            s.IntuneProfiles.Add(p);
            s.IntuneDevice = IntuneDeviceInfo.FromJson(ImeJson.Parse(Fixture("manageddevice.json")) as Dictionary<string, object>);
            s.IntuneReadUtc = new DateTime(2026, 11, 24, 7, 0, 0, DateTimeKind.Utc);
            string path = Path.Combine(dir, "new.json");
            s.Save(path);
            Snapshot back = Snapshot.Load(path);
            Check(back.Settings[0].Profiles.Count == 1 && back.Settings[0].Profiles[0].ProfileName == "Windows - Defender baseline" && back.IntuneProfiles.Count == 1 && back.IntuneProfiles[0].LastReport.Year == 2026 && back.IntuneDevice.DeviceName == "CONTOSO-LT0417" && back.IntuneReadUtc.Year == 2026, "new fields round trip");
            Directory.Delete(dir, true);
        }
    }
}
