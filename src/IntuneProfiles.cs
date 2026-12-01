namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;
    using System.Threading;

    public static class ProfileKinds
    {
        public const string SettingsCatalog = "Settings catalog";
        public const string EndpointSecurity = "Endpoint security";
        public const string Template = "Template";
        public const string Custom = "Custom";
        public const string AdministrativeTemplate = "Administrative template";
    }

    // PolicyStatus of the Intune device configuration report. Only the codes that two sources agree on have a name;
    // any other code is shown as a number. See docs/research/intune-profiles.md.
    public static class ProfileStates
    {
        public const int NotApplicable = 1;
        public const int Succeeded = 2;
        public const int Error = 5;
        public const int Conflict = 6;
        // Used for a profile that came from a text state of deviceConfigurationStates and has no code.
        public const int Unknown = -1;
        public const int Pending = -2;

        public static string Text(int code)
        {
            switch (code)
            {
                case NotApplicable: return "Not applicable";
                case Succeeded: return "Succeeded";
                case Error: return "Error";
                case Conflict: return "Conflict";
                case Pending: return "Pending";
                case Unknown: return "Unknown";
                default: return "Status " + code.ToString(CultureInfo.InvariantCulture);
            }
        }

        // The state text of deviceConfigurationState (complianceStatus): compliant, nonCompliant, error, conflict, notApplicable...
        public static int FromText(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "compliant": return Succeeded;
                case "notapplicable": return NotApplicable;
                case "error": return Error;
                case "conflict": return Conflict;
                case "pending": return Pending;
                default: return Unknown;
            }
        }

        // Error and Conflict are the ones to look at first.
        public static int Rank(int code)
        {
            if (code == Error) return 0;
            if (code == Conflict) return 1;
            if (code == Pending || code == Unknown) return 3;
            if (code == Succeeded) return 4;
            if (code == NotApplicable) return 5;
            return 2;
        }
    }

    [DataContract]
    public sealed class IntuneProfile
    {
        [DataMember] public string Id;
        [DataMember] public string Name;
        [DataMember] public string Kind;
        [DataMember] public int State;
        [DataMember] public string StateText;
        // When Intune last had a report from the device for this profile, UTC. MinValue when not known.
        [DataMember] public DateTime LastReport;
        // The user the profile was applied for, when it is a user profile.
        [DataMember] public string User;
        // The base type of the report row, such as DeviceManagementConfigurationPolicy. Kept to find the right API.
        [DataMember] public string BaseType;
        // How many settings of this device PolicyVice matched to this profile. Set by ProfileMatcher.
        [DataMember] public int MatchedSettings;

        public bool IsProblem
        {
            get { return State == ProfileStates.Error || State == ProfileStates.Conflict; }
        }
    }

    // One Intune profile that sets one local setting.
    [DataContract]
    public sealed class ProfileRef
    {
        [DataMember] public string ProfileId;
        [DataMember] public string ProfileName;
        [DataMember] public string Kind;
        [DataMember] public int State;
        [DataMember] public string StateText;
        // The setting as the profile names it: a settings catalog ID, an OMA-URI or an administrative template policy name.
        [DataMember] public string SettingId;
        // The value the profile gives it, as text, or null when it cannot be told.
        [DataMember] public string Value;
    }

    // A setting inside an Intune profile, as the profile names it.
    [DataContract]
    public sealed class ProfileSetting
    {
        public const string Catalog = "catalog";
        public const string Oma = "oma";
        public const string Admx = "admx";

        [DataMember] public string Type;
        [DataMember] public string Id;
        [DataMember] public string Value;
        // Administrative templates: Device or User.
        [DataMember] public string Scope;
    }

    // What a profile sets. Cached per tenant so matching and names work without signing in.
    [DataContract]
    public sealed class ProfileDefinition
    {
        [DataMember] public string Id;
        [DataMember] public string Name;
        [DataMember] public string Kind;
        [DataMember] public List<ProfileSetting> Settings = new List<ProfileSetting>();
    }

    public sealed class ReportRow
    {
        public string IntuneDeviceId;
        public string BaseType;
        public string PolicyId;
        public string PolicyName;
        public int Status = -1;
        public string Upn;
        public string UserId;
        public string UnifiedPolicyType;
        public DateTime LastModifiedUtc = DateTime.MinValue;
    }

    public sealed class ReportPage
    {
        public int Total;
        public List<ReportRow> Rows = new List<ReportRow>();
    }

    // The Intune report API: POST /beta/deviceManagement/reports/getConfigurationPoliciesReportForDevice.
    public static class IntuneReport
    {
        public const string Path = "/beta/deviceManagement/reports/getConfigurationPoliciesReportForDevice";
        public const int PageSize = 50;

        public static readonly string[] Columns =
        {
            "IntuneDeviceId", "PolicyBaseTypeName", "PolicyId", "PolicyStatus", "UPN", "UserId", "PspdpuLastModifiedTimeUtc", "PolicyName", "UnifiedPolicyType"
        };

        public static readonly string[] BaseTypes =
        {
            "Microsoft.Management.Services.Api.DeviceConfiguration",
            "DeviceManagementConfigurationPolicy",
            "DeviceConfigurationAdmxPolicy",
            "Microsoft.Management.Services.Api.DeviceManagementIntent"
        };

        // The request body for one page. Null when the device ID is not a GUID, so nothing else can get into the filter.
        public static string Body(string intuneDeviceId, int skip, int top)
        {
            if (!Names.IsGuid(intuneDeviceId)) return null;
            StringBuilder f = new StringBuilder("(");
            for (int i = 0; i < BaseTypes.Length; i++)
            {
                if (i > 0) f.Append(" or ");
                f.Append("(PolicyBaseTypeName eq '").Append(BaseTypes[i]).Append("')");
            }
            f.Append(") and (IntuneDeviceId eq '").Append(intuneDeviceId.Trim().Trim('{', '}')).Append("')");
            StringBuilder b = new StringBuilder("{\"select\":[");
            for (int i = 0; i < Columns.Length; i++)
            {
                if (i > 0) b.Append(',');
                b.Append(Jsn.Quote(Columns[i]));
            }
            b.Append("],\"filter\":").Append(Jsn.Quote(f.ToString()));
            b.Append(",\"skip\":").Append(skip.ToString(CultureInfo.InvariantCulture));
            b.Append(",\"top\":").Append(top.ToString(CultureInfo.InvariantCulture));
            b.Append(",\"orderBy\":[\"PolicyName\"]}");
            return b.ToString();
        }

        // Reads the Schema/Values shape: Schema lists the columns, Values holds one array per row in that order.
        // Never throws. A row that is not an array is skipped, and columns that are missing stay empty.
        public static ReportPage Parse(string json)
        {
            return Parse(ImeJson.Parse(json) as Dictionary<string, object>);
        }

        public static ReportPage Parse(Dictionary<string, object> d)
        {
            ReportPage page = new ReportPage();
            if (d == null) return page;
            long? total = ImeJson.Long(ImeJson.Get(d, "TotalRowCount"));
            if (total.HasValue) page.Total = (int)Math.Min(total.Value, int.MaxValue);
            Dictionary<string, int> col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<object> schema = ImeJson.Get(d, "Schema") as List<object>;
            if (schema != null)
            {
                for (int i = 0; i < schema.Count; i++)
                {
                    Dictionary<string, object> c = schema[i] as Dictionary<string, object>;
                    string name = c == null ? null : IntuneDeviceInfo.S(c, "Column");
                    if (name != null && !col.ContainsKey(name)) col[name] = i;
                }
            }
            List<object> values = ImeJson.Get(d, "Values") as List<object>;
            if (values == null) return page;
            foreach (object o in values)
            {
                List<object> row = o as List<object>;
                if (row == null) continue;
                ReportRow r = new ReportRow();
                r.IntuneDeviceId = Cell(row, col, "IntuneDeviceId");
                r.BaseType = Cell(row, col, "PolicyBaseTypeName");
                r.PolicyId = Cell(row, col, "PolicyId");
                r.PolicyName = Cell(row, col, "PolicyName");
                r.Upn = Cell(row, col, "UPN");
                r.UserId = Cell(row, col, "UserId");
                r.UnifiedPolicyType = Cell(row, col, "UnifiedPolicyType");
                string st = Cell(row, col, "PolicyStatus");
                int code;
                if (st != null && int.TryParse(st, NumberStyles.Integer, CultureInfo.InvariantCulture, out code)) r.Status = code;
                r.LastModifiedUtc = IntuneDeviceInfo.Date(Cell(row, col, "PspdpuLastModifiedTimeUtc"));
                if (string.IsNullOrEmpty(r.PolicyId)) continue;
                page.Rows.Add(r);
            }
            return page;
        }

        static string Cell(List<object> row, Dictionary<string, int> col, string name)
        {
            int i;
            if (!col.TryGetValue(name, out i) || i >= row.Count || row[i] == null) return null;
            object v = row[i];
            string s = v is double ? ((double)v).ToString("0.#########", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture);
            return string.IsNullOrEmpty(s) ? null : s;
        }

        // The kind from the base type of the row, and for template profiles from the unified type. The base type decides;
        // "Custom" in the unified type separates custom OMA-URI profiles from templates when the profile itself is not read.
        // The base type without its namespace.
        public static string ShortType(string baseType)
        {
            string t = baseType ?? "";
            int dot = t.LastIndexOf('.');
            return dot >= 0 ? t.Substring(dot + 1) : t;
        }

        public static string KindOf(string baseType, string unifiedType)
        {
            string t = ShortType(baseType);
            if (string.Equals(t, "DeviceManagementIntent", StringComparison.OrdinalIgnoreCase)) return ProfileKinds.EndpointSecurity;
            if (string.Equals(t, "DeviceConfigurationAdmxPolicy", StringComparison.OrdinalIgnoreCase)) return ProfileKinds.AdministrativeTemplate;
            if (string.Equals(t, "DeviceManagementConfigurationPolicy", StringComparison.OrdinalIgnoreCase)) return ProfileKinds.SettingsCatalog;
            if (unifiedType != null && unifiedType.IndexOf("custom", StringComparison.OrdinalIgnoreCase) >= 0) return ProfileKinds.Custom;
            return ProfileKinds.Template;
        }

        // One profile per policy: the row with the worst state wins, so an error on one user's row is not hidden by a success on another.
        public static List<IntuneProfile> ToProfiles(List<ReportRow> rows)
        {
            Dictionary<string, IntuneProfile> by = new Dictionary<string, IntuneProfile>(StringComparer.OrdinalIgnoreCase);
            List<IntuneProfile> list = new List<IntuneProfile>();
            foreach (ReportRow r in rows)
            {
                IntuneProfile p;
                int state = r.Status;
                if (by.TryGetValue(r.PolicyId, out p))
                {
                    if (r.LastModifiedUtc > p.LastReport) p.LastReport = r.LastModifiedUtc;
                    if (ProfileStates.Rank(state) < ProfileStates.Rank(p.State))
                    {
                        p.State = state;
                        p.StateText = ProfileStates.Text(state);
                        if (!string.IsNullOrEmpty(r.Upn)) p.User = r.Upn;
                    }
                    continue;
                }
                p = new IntuneProfile();
                p.Id = r.PolicyId.Trim('{', '}');
                p.Name = string.IsNullOrEmpty(r.PolicyName) ? "Unnamed profile (" + IdKey.Short(p.Id) + ")" : r.PolicyName;
                p.BaseType = r.BaseType;
                p.Kind = KindOf(r.BaseType, r.UnifiedPolicyType);
                p.State = state;
                p.StateText = ProfileStates.Text(state);
                p.LastReport = r.LastModifiedUtc;
                p.User = r.Upn;
                by[r.PolicyId] = p;
                list.Add(p);
            }
            return list;
        }

        // Error and conflict first, then by name.
        public static void SortForDisplay(List<IntuneProfile> list)
        {
            list.Sort(delegate (IntuneProfile a, IntuneProfile b)
            {
                int c = ProfileStates.Rank(a.State).CompareTo(ProfileStates.Rank(b.State));
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        // GET /beta/deviceManagement/managedDevices/{id}/deviceConfigurationStates for profiles the report does not list.
        // Profiles are added by name, because the state's own ID is not the profile ID in every case.
        public static int MergeStates(List<IntuneProfile> profiles, Dictionary<string, object> answer)
        {
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return 0;
            int added = 0;
            foreach (object o in v)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                string name = IntuneDeviceInfo.S(d, "displayName");
                if (name == null) continue;
                IntuneProfile have = null;
                foreach (IntuneProfile p in profiles) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { have = p; break; }
                if (have != null) continue;
                IntuneProfile n = new IntuneProfile();
                n.Id = IntuneDeviceInfo.S(d, "id");
                n.Name = name;
                n.Kind = ProfileKinds.Template;
                n.State = ProfileStates.FromText(IntuneDeviceInfo.S(d, "state"));
                n.StateText = ProfileStates.Text(n.State);
                n.User = IntuneDeviceInfo.S(d, "userPrincipalName");
                n.BaseType = "deviceConfigurationState";
                n.LastReport = DateTime.MinValue;
                profiles.Add(n);
                added++;
            }
            return added;
        }
    }

    // Parsers for what a profile sets.
    public static class ProfileParser
    {
        // GET /beta/deviceManagement/configurationPolicies/{id}/settings. The settings of the policy only; the children of a
        // choice or group setting are values of their parent and not settings of their own.
        public static List<ProfileSetting> CatalogSettings(Dictionary<string, object> answer)
        {
            List<ProfileSetting> l = new List<ProfileSetting>();
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return l;
            foreach (object o in v)
            {
                Dictionary<string, object> inst = ImeJson.Get(o as Dictionary<string, object>, "settingInstance") as Dictionary<string, object>;
                string id = IntuneDeviceInfo.S(inst, "settingDefinitionId");
                if (id == null) continue;
                ProfileSetting s = new ProfileSetting();
                s.Type = ProfileSetting.Catalog;
                s.Id = id;
                s.Value = CatalogValue(id, inst);
                l.Add(s);
            }
            return l;
        }

        static string CatalogValue(string id, Dictionary<string, object> inst)
        {
            Dictionary<string, object> choice = ImeJson.Get(inst, "choiceSettingValue") as Dictionary<string, object>;
            if (choice != null)
            {
                string v = IntuneDeviceInfo.S(choice, "value");
                if (v != null && v.StartsWith(id + "_", StringComparison.OrdinalIgnoreCase)) v = v.Substring(id.Length + 1);
                return v;
            }
            Dictionary<string, object> simple = ImeJson.Get(inst, "simpleSettingValue") as Dictionary<string, object>;
            if (simple != null) return IntuneDeviceInfo.S(simple, "value");
            return null;
        }

        // The ID answer of GET /beta/deviceManagement/configurationPolicies?$select=id,name,templateReference:
        // the kind for each ID. Security baselines and the endpoint security families are Endpoint security.
        public static Dictionary<string, string> CatalogKinds(Dictionary<string, object> answer, Dictionary<string, string> names)
        {
            Dictionary<string, string> kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return kinds;
            foreach (object o in v)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                string id = IntuneDeviceInfo.S(d, "id");
                if (id == null) continue;
                Dictionary<string, object> t = ImeJson.Get(d, "templateReference") as Dictionary<string, object>;
                string family = IntuneDeviceInfo.S(t, "templateFamily");
                kinds[id] = family != null && (family.StartsWith("endpointSecurity", StringComparison.OrdinalIgnoreCase) || string.Equals(family, "baseline", StringComparison.OrdinalIgnoreCase))
                    ? ProfileKinds.EndpointSecurity : ProfileKinds.SettingsCatalog;
                string name = IntuneDeviceInfo.S(d, "name");
                if (names != null && name != null) names[id] = name;
            }
            return kinds;
        }

        // GET /beta/deviceManagement/deviceConfigurations/{id}. A custom profile (windows10CustomConfiguration) lists omaSettings.
        // Returns the kind and fills the OMA-URIs. Any other type is a template profile with no settings PolicyVice can match.
        public static string DeviceConfiguration(Dictionary<string, object> d, List<ProfileSetting> settings, out string name)
        {
            name = IntuneDeviceInfo.S(d, "displayName");
            string type = IntuneDeviceInfo.S(d, "@odata.type") ?? "";
            List<object> oma = ImeJson.Get(d, "omaSettings") as List<object>;
            if (oma == null && type.IndexOf("Custom", StringComparison.OrdinalIgnoreCase) < 0) return ProfileKinds.Template;
            if (oma != null)
            {
                foreach (object o in oma)
                {
                    Dictionary<string, object> s = o as Dictionary<string, object>;
                    string uri = IntuneDeviceInfo.S(s, "omaUri");
                    if (uri == null) continue;
                    ProfileSetting ps = new ProfileSetting();
                    ps.Type = ProfileSetting.Oma;
                    ps.Id = uri;
                    // Encrypted values are not returned in clear. Leave them out of the comparison.
                    bool enc = ImeJson.Get(s, "isEncrypted") is bool && (bool)ImeJson.Get(s, "isEncrypted");
                    ps.Value = enc ? null : IntuneDeviceInfo.S(s, "value");
                    settings.Add(ps);
                }
            }
            return ProfileKinds.Custom;
        }

        // GET /beta/deviceManagement/groupPolicyConfigurations/{id}/definitionValues?$expand=definition.
        public static List<ProfileSetting> AdminTemplateSettings(Dictionary<string, object> answer)
        {
            List<ProfileSetting> l = new List<ProfileSetting>();
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return l;
            foreach (object o in v)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                Dictionary<string, object> def = ImeJson.Get(d, "definition") as Dictionary<string, object>;
                string name = IntuneDeviceInfo.S(def, "displayName");
                if (name == null) continue;
                ProfileSetting s = new ProfileSetting();
                s.Type = ProfileSetting.Admx;
                s.Id = name;
                string cls = IntuneDeviceInfo.S(def, "classType");
                s.Scope = string.Equals(cls, "user", StringComparison.OrdinalIgnoreCase) ? "User" : string.Equals(cls, "machine", StringComparison.OrdinalIgnoreCase) ? "Device" : null;
                object en = ImeJson.Get(d, "enabled");
                s.Value = en is bool ? ((bool)en ? "Enabled" : "Disabled") : null;
                l.Add(s);
            }
            return l;
        }

        // The @odata.nextLink of an answer, or null.
        public static string Next(Dictionary<string, object> answer)
        {
            return IntuneDeviceInfo.S(answer, "@odata.nextLink");
        }
    }

    // Matches what the profiles set to the settings read on this device.
    public static class ProfileMatcher
    {
        const string DevicePrefix = "device_vendor_msft_policy_config_";
        const string UserPrefix = "user_vendor_msft_policy_config_";
        const string PlainPrefix = "vendor_msft_policy_config_";

        // The part of a settings catalog ID after "..._policy_config_", lower case, and the scope: "device", "user" or null.
        // Null for an ID that is not a Policy CSP setting (such as a Defender or firewall CSP).
        public static string CatalogKey(string settingDefinitionId, out string scope)
        {
            scope = null;
            if (string.IsNullOrEmpty(settingDefinitionId)) return null;
            string id = settingDefinitionId.Trim().ToLowerInvariant();
            if (id.StartsWith(DevicePrefix, StringComparison.Ordinal)) { scope = "device"; return id.Substring(DevicePrefix.Length); }
            if (id.StartsWith(UserPrefix, StringComparison.Ordinal)) { scope = "user"; return id.Substring(UserPrefix.Length); }
            if (id.StartsWith(PlainPrefix, StringComparison.Ordinal)) return id.Substring(PlainPrefix.Length);
            return null;
        }

        // The key of a local MDM setting: lower-case area + "_" + name.
        public static string LocalKey(PolicySetting s)
        {
            if (s == null || string.IsNullOrEmpty(s.Area) || string.IsNullOrEmpty(s.Name)) return null;
            return (s.Area + "_" + s.Name).ToLowerInvariant();
        }

        public static string LocalScope(PolicySetting s)
        {
            if (s == null || string.IsNullOrEmpty(s.Scope)) return null;
            return s.Scope.StartsWith("U", StringComparison.OrdinalIgnoreCase) ? "user" : "device";
        }

        // A CSP URI without scope and vendor: "policy/config/area/name", lower case. The scope is "device", "user" or null.
        // Accepts ./Device/Vendor/MSFT/..., ./User/Vendor/MSFT/..., ./Vendor/MSFT/..., Vendor/MSFT/... and Policy/Config/...
        public static string UriKey(string uri, out string scope)
        {
            scope = null;
            if (string.IsNullOrEmpty(uri)) return null;
            string u = uri.Trim().Replace('\\', '/').ToLowerInvariant();
            while (u.StartsWith("./", StringComparison.Ordinal)) u = u.Substring(2);
            u = u.TrimStart('/');
            if (u.StartsWith("device/", StringComparison.Ordinal)) { scope = "device"; u = u.Substring(7); }
            else if (u.StartsWith("user/", StringComparison.Ordinal)) { scope = "user"; u = u.Substring(5); }
            if (u.StartsWith("vendor/msft/", StringComparison.Ordinal)) u = u.Substring(12);
            while (u.IndexOf("//", StringComparison.Ordinal) >= 0) u = u.Replace("//", "/");
            return u.TrimEnd('/');
        }

        static bool ScopeFits(string profileScope, string localScope)
        {
            return profileScope == null || localScope == null || profileScope == localScope;
        }

        sealed class Hit
        {
            public IntuneProfile Profile;
            public ProfileSetting Setting;
            public string Scope;
        }

        // Sets PolicySetting.Profiles on each local setting and IntuneProfile.MatchedSettings. Profiles that are not applicable
        // to the device set nothing. Profiles without a definition (template profiles) match nothing. Returns the settings matched.
        public static int Apply(Snapshot snap, List<IntuneProfile> profiles, List<ProfileDefinition> definitions)
        {
            if (snap == null) return 0;
            foreach (PolicySetting s in snap.Settings) s.Profiles = new List<ProfileRef>();
            if (profiles == null || definitions == null) return 0;
            foreach (IntuneProfile p in profiles) p.MatchedSettings = 0;

            Dictionary<string, ProfileDefinition> defs = new Dictionary<string, ProfileDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (ProfileDefinition d in definitions) if (d != null && d.Id != null) defs[d.Id.Trim('{', '}')] = d;

            Dictionary<string, List<Hit>> byKey = new Dictionary<string, List<Hit>>();
            foreach (IntuneProfile p in profiles)
            {
                ProfileDefinition d;
                if (p.State == ProfileStates.NotApplicable || p.Id == null || !defs.TryGetValue(p.Id.Trim('{', '}'), out d)) continue;
                foreach (ProfileSetting ps in d.Settings)
                {
                    string scope = null, key = null;
                    if (ps.Type == ProfileSetting.Catalog) key = Prefix("c:", CatalogKey(ps.Id, out scope));
                    else if (ps.Type == ProfileSetting.Oma) key = Prefix("c:", UriKeyToCatalog(ps.Id, out scope));
                    else if (ps.Type == ProfileSetting.Admx) { key = Prefix("g:", ps.Id == null ? null : ps.Id.Trim().ToLowerInvariant()); scope = ps.Scope == null ? null : ps.Scope.ToLowerInvariant(); }
                    if (key == null) continue;
                    List<Hit> l;
                    if (!byKey.TryGetValue(key, out l)) { l = new List<Hit>(); byKey[key] = l; }
                    Hit h = new Hit();
                    h.Profile = p;
                    h.Setting = ps;
                    h.Scope = scope;
                    l.Add(h);
                }
            }

            int matched = 0;
            foreach (PolicySetting s in snap.Settings)
            {
                if (s.Layer != Layers.Mdm) continue;
                string ls = LocalScope(s);
                List<string> keys = new List<string>();
                string lk = LocalKey(s);
                if (lk != null) keys.Add("c:" + lk);
                string us;
                string uk = UriKey(s.CspUri, out us);
                if (uk != null) keys.Add("c:" + UriKeyToCatalogFromKey(uk));
                if (!string.IsNullOrEmpty(s.GroupPolicyName)) keys.Add("g:" + s.GroupPolicyName.Trim().ToLowerInvariant());
                Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (string k in keys)
                {
                    List<Hit> hits;
                    if (!byKey.TryGetValue(k, out hits)) continue;
                    foreach (Hit h in hits)
                    {
                        if (!ScopeFits(h.Scope, ls)) continue;
                        if (seen.ContainsKey(h.Profile.Id + "|" + h.Setting.Id)) continue;
                        seen[h.Profile.Id + "|" + h.Setting.Id] = true;
                        ProfileRef r = new ProfileRef();
                        r.ProfileId = h.Profile.Id;
                        r.ProfileName = h.Profile.Name;
                        r.Kind = h.Profile.Kind;
                        r.State = h.Profile.State;
                        r.StateText = h.Profile.StateText;
                        r.SettingId = h.Setting.Id;
                        r.Value = h.Setting.Value;
                        s.Profiles.Add(r);
                        h.Profile.MatchedSettings++;
                    }
                }
                if (s.Profiles.Count > 0) matched++;
            }
            return matched;
        }

        static string Prefix(string p, string key)
        {
            return key == null ? null : p + key;
        }

        // Policy CSP OMA-URIs and catalog IDs meet at "area_name": policy/config/Area/Name becomes area_name.
        // An ADMX-ingested URI, Policy/Config/OneDriveNGSCv2~Policy~OneDriveNGSC/KFMOptIn, becomes onedrivengscv2~policy~onedrivengsc_kfmoptin.
        // Any other CSP keeps its path, so it can only match a local setting with the same CSP URI.
        static string UriKeyToCatalog(string uri, out string scope)
        {
            string k = UriKey(uri, out scope);
            return k == null ? null : UriKeyToCatalogFromKey(k);
        }

        static string UriKeyToCatalogFromKey(string k)
        {
            const string pc = "policy/config/";
            if (k.StartsWith(pc, StringComparison.Ordinal))
            {
                string rest = k.Substring(pc.Length);
                int slash = rest.IndexOf('/');
                if (slash > 0 && rest.IndexOf('/', slash + 1) < 0) return rest.Substring(0, slash) + "_" + rest.Substring(slash + 1);
            }
            return k;
        }

        // True when two or more different profiles set the setting.
        public static bool SetTwice(PolicySetting s)
        {
            return DistinctProfiles(s) > 1;
        }

        public static int DistinctProfiles(PolicySetting s)
        {
            if (s == null || s.Profiles == null) return 0;
            Dictionary<string, bool> ids = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (ProfileRef r in s.Profiles) ids[r.ProfileId ?? r.ProfileName ?? ""] = true;
            return ids.Count;
        }

        // True when the profiles that set the setting give values that can be compared and are not the same.
        // Values the profile does not give are not compared.
        public static bool ValuesDiffer(PolicySetting s)
        {
            if (s == null || s.Profiles == null) return false;
            string first = null;
            foreach (ProfileRef r in s.Profiles)
            {
                if (string.IsNullOrEmpty(r.Value)) continue;
                string v = r.Value.Trim();
                if (first == null) first = v;
                else if (!string.Equals(first, v, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // Adds the finding "Set twice" to each setting that two profiles set. Returns how many.
        public static int AddSetTwiceFindings(Snapshot snap)
        {
            int n = 0;
            if (snap == null) return 0;
            foreach (PolicySetting s in snap.Settings)
            {
                if (!SetTwice(s)) continue;
                List<string> names = new List<string>();
                foreach (ProfileRef r in s.Profiles) if (!names.Contains(r.ProfileName)) names.Add(r.ProfileName);
                s.Add(FindingKinds.SetTwice, (ValuesDiffer(s) ? "Set by " + names.Count + " Intune profiles with different values: " : "Set by " + names.Count + " Intune profiles: ") + string.Join(", ", names.ToArray()) + ".");
                n++;
            }
            return n;
        }
    }

    // The answer of one Graph call.
    public sealed class GraphReply
    {
        public int Status;
        public Dictionary<string, object> Json;
    }

    // The calls the Intune reader needs. GraphIntune.cs implements it over HTTP, tests with a fake. A path starts with /beta/.
    public interface IGraphApi
    {
        GraphReply Get(string pathOrUrl);
        GraphReply Post(string path, string jsonBody);
    }

    public sealed class IntuneResult
    {
        public IntuneDeviceInfo Device;
        public List<IntuneProfile> Profiles = new List<IntuneProfile>();
        public List<ProfileDefinition> Definitions = new List<ProfileDefinition>();
        // Plain sentences for what could not be read, for the status bar.
        public List<string> Problems = new List<string>();
        // The technical text behind each problem (status, error code), for a Details link.
        public List<string> Details = new List<string>();
        public DateTime ReadUtc;
    }

    // Reads the Intune device and its profiles through IGraphApi. A part that fails is reported in Problems and the rest is still read.
    public static class IntuneReader
    {
        const int MaxPages = 40;
        // A short pause between the calls of a loop over many profiles. Tests set it to 0.
        public static int PauseMs = 150;

        static void Pause(WaitHandle cancel)
        {
            if (PauseMs <= 0) return;
            if (cancel != null) { if (cancel.WaitOne(PauseMs)) throw new OperationCanceledException(); }
            else Thread.Sleep(PauseMs);
        }

        // Adds the sentence of an error to the problems once, and its technical text to the details.
        static void Problem(IntuneResult res, Exception ex)
        {
            string text = GraphErrors.Sentence(ex);
            if (!res.Problems.Contains(text)) res.Problems.Add(text);
            GraphException ge = ex as GraphException;
            res.Details.Add(ge != null && ge.Technical != null ? ge.Technical : ex.Message);
        }

        public static IntuneResult Read(IGraphApi api, string intuneDeviceId, string entraDeviceId, WaitHandle cancel)
        {
            IntuneResult res = new IntuneResult();
            res.ReadUtc = DateTime.UtcNow;
            res.Device = FindDevice(api, intuneDeviceId, entraDeviceId, res.Problems);
            string id = res.Device != null ? res.Device.Id : null;
            if (id == null)
            {
                if (res.Problems.Count == 0) res.Problems.Add("This device was not found in Intune.");
                return res;
            }
            Pause(cancel);

            // The report is what the Intune portal shows for the device.
            List<ReportRow> rows = new List<ReportRow>();
            try
            {
                int skip = 0;
                for (int page = 0; page < MaxPages; page++)
                {
                    Check(cancel);
                    if (page > 0) Pause(cancel);
                    GraphReply r = api.Post(IntuneReport.Path, IntuneReport.Body(id, skip, IntuneReport.PageSize));
                    Fail(r, "the profiles of this device", "DeviceManagementConfiguration.Read.All");
                    ReportPage p = IntuneReport.Parse(r.Json);
                    rows.AddRange(p.Rows);
                    skip += IntuneReport.PageSize;
                    if (p.Rows.Count == 0 || (p.Total > 0 && rows.Count >= p.Total) || (p.Total == 0 && p.Rows.Count < IntuneReport.PageSize)) break;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Problem(res, ex); }
            res.Profiles = IntuneReport.ToProfiles(rows);

            try
            {
                string url = "/beta/deviceManagement/managedDevices/" + id + "/deviceConfigurationStates";
                for (int page = 0; page < MaxPages && url != null; page++)
                {
                    Check(cancel);
                    GraphReply r = api.Get(url);
                    Fail(r, "the profile states", "DeviceManagementManagedDevices.Read.All");
                    IntuneReport.MergeStates(res.Profiles, r.Json);
                    url = ProfileParser.Next(r.Json);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { Problem(res, ex); }

            Dictionary<string, string> kinds = null;
            foreach (IntuneProfile p in res.Profiles)
            {
                if (IntuneReport.ShortType(p.BaseType) != "DeviceManagementConfigurationPolicy") continue;
                try
                {
                    kinds = Kinds(api, cancel);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Problem(res, ex); kinds = new Dictionary<string, string>(); }
                break;
            }

            int skipped = 0;
            bool busy = false;
            bool firstCall = true;
            foreach (IntuneProfile p in res.Profiles)
            {
                Check(cancel);
                if (p.State == ProfileStates.NotApplicable) continue;
                // When Intune says it is busy, the next calls would be refused too: stop and say so once.
                if (busy) { skipped++; continue; }
                if (!firstCall) Pause(cancel);
                firstCall = false;
                try
                {
                    ProfileDefinition d = Definition(api, p, kinds, cancel);
                    if (d != null) res.Definitions.Add(d);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    GraphException ge = ex as GraphException;
                    if (ge != null && ge.Throttled) { busy = true; skipped++; }
                    Problem(res, new GraphException(GraphErrors.Sentence(ex), ge == null ? 0 : ge.Status, ge == null ? null : ge.Technical));
                }
            }
            if (busy && skipped > 0)
                res.Problems.Add(skipped + (skipped == 1 ? " profile was" : " profiles were") + " not read, so some settings may not show their Intune profile. Try again in a minute.");
            IntuneReport.SortForDisplay(res.Profiles);
            return res;
        }

        static IntuneDeviceInfo FindDevice(IGraphApi api, string intuneId, string entraId, List<string> problems)
        {
            string url = IntuneDeviceInfo.ByIdUrl(intuneId);
            if (url != null)
            {
                GraphReply r = api.Get(url);
                if (r.Status == 200)
                {
                    IntuneDeviceInfo d = IntuneDeviceInfo.FromJson(r.Json);
                    if (d != null) return d;
                }
                else if (r.Status != 404)
                {
                    try { Fail(r, "the Intune device", "DeviceManagementManagedDevices.Read.All"); }
                    catch (GraphException ex) { problems.Add(ex.Message); return null; }
                }
            }
            url = IntuneDeviceInfo.ByEntraIdUrl(entraId);
            if (url == null) return null;
            GraphReply r2 = api.Get(url);
            try { Fail(r2, "the Intune device", "DeviceManagementManagedDevices.Read.All"); }
            catch (GraphException ex) { problems.Add(ex.Message); return null; }
            return IntuneDeviceInfo.FromList(r2.Json);
        }

        static Dictionary<string, string> Kinds(IGraphApi api, WaitHandle cancel)
        {
            Dictionary<string, string> kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string url = "/beta/deviceManagement/configurationPolicies?$select=id,name,templateReference";
            for (int page = 0; page < MaxPages && url != null; page++)
            {
                Check(cancel);
                GraphReply r = api.Get(url);
                Fail(r, "the settings catalog policies", "DeviceManagementConfiguration.Read.All");
                foreach (KeyValuePair<string, string> kv in ProfileParser.CatalogKinds(r.Json, null)) kinds[kv.Key] = kv.Value;
                url = ProfileParser.Next(r.Json);
            }
            return kinds;
        }

        static ProfileDefinition Definition(IGraphApi api, IntuneProfile p, Dictionary<string, string> kinds, WaitHandle cancel)
        {
            ProfileDefinition d = new ProfileDefinition();
            d.Id = p.Id;
            d.Name = p.Name;
            d.Kind = p.Kind;
            string url;
            if (!Names.IsGuid(p.Id)) return null;
            string bt = IntuneReport.ShortType(p.BaseType);
            if (bt == "DeviceManagementConfigurationPolicy")
            {
                string k;
                if (kinds != null && kinds.TryGetValue(p.Id, out k)) { d.Kind = k; p.Kind = k; }
                url = "/beta/deviceManagement/configurationPolicies/" + p.Id + "/settings";
                for (int page = 0; page < MaxPages && url != null; page++)
                {
                    Check(cancel);
                    GraphReply r = api.Get(url);
                    Fail(r, "the settings of " + p.Name, "DeviceManagementConfiguration.Read.All");
                    d.Settings.AddRange(ProfileParser.CatalogSettings(r.Json));
                    url = ProfileParser.Next(r.Json);
                }
                return d;
            }
            if (bt == "DeviceConfigurationAdmxPolicy")
            {
                url = "/beta/deviceManagement/groupPolicyConfigurations/" + p.Id + "/definitionValues?$expand=definition";
                for (int page = 0; page < MaxPages && url != null; page++)
                {
                    Check(cancel);
                    GraphReply r = api.Get(url);
                    Fail(r, "the settings of " + p.Name, "DeviceManagementConfiguration.Read.All");
                    d.Settings.AddRange(ProfileParser.AdminTemplateSettings(r.Json));
                    url = ProfileParser.Next(r.Json);
                }
                return d;
            }
            if (bt == "DeviceConfiguration")
            {
                GraphReply r = api.Get("/beta/deviceManagement/deviceConfigurations/" + p.Id);
                Fail(r, "the profile " + p.Name, "DeviceManagementConfiguration.Read.All");
                string name;
                string kind = ProfileParser.DeviceConfiguration(r.Json, d.Settings, out name);
                d.Kind = kind;
                p.Kind = kind;
                return d;
            }
            // Endpoint security intents: the settings come from templates, which PolicyVice does not match.
            return d;
        }

        static void Check(WaitHandle cancel)
        {
            if (cancel != null && cancel.WaitOne(0)) throw new OperationCanceledException();
        }

        // Turns a failed answer into a message that says what to do.
        public static void Fail(GraphReply r, string what, string permission)
        {
            if (r == null) throw new GraphException("No answer for " + what + ".");
            if (r.Status >= 200 && r.Status < 300) return;
            Dictionary<string, object> e = ImeJson.Get(r.Json, "error") as Dictionary<string, object>;
            string msg = IntuneDeviceInfo.S(e, "message");
            string tech = "HTTP " + r.Status + " for " + what + (string.IsNullOrEmpty(IntuneDeviceInfo.S(e, "code")) ? "" : ", " + IntuneDeviceInfo.S(e, "code")) + (string.IsNullOrEmpty(msg) ? "" : ": " + Txt.Short(msg, 300));
            throw new GraphException(GraphErrors.Explain(r.Status, msg, what, permission), r.Status, tech);
        }

        // Puts the result on the snapshot: device, profiles, and the profile of each matched setting.
        public static void Apply(Snapshot snap, IntuneResult res)
        {
            if (snap == null || res == null) return;
            snap.IntuneDevice = res.Device;
            snap.IntuneProfiles = res.Profiles ?? new List<IntuneProfile>();
            snap.IntuneReadUtc = res.ReadUtc;
            snap.IntuneProblems = res.Problems ?? new List<string>();
            ProfileMatcher.Apply(snap, snap.IntuneProfiles, res.Definitions);
        }
    }

    // The last Intune read for a device, kept per tenant, so names and profiles show next time without signing in.
    [DataContract]
    public sealed class IntuneCache
    {
        [DataMember] public string Tenant;
        [DataMember] public string IntuneDeviceId;
        [DataMember] public DateTime ReadUtc;
        [DataMember] public IntuneDeviceInfo Device;
        [DataMember] public List<IntuneProfile> Profiles = new List<IntuneProfile>();
        [DataMember] public List<ProfileDefinition> Definitions = new List<ProfileDefinition>();

        public static string PathFor(string folder, string tenant)
        {
            string t = string.IsNullOrEmpty(tenant) ? "default" : System.Text.RegularExpressions.Regex.Replace(tenant, "[^0-9A-Za-z-]", "");
            return System.IO.Path.Combine(folder, "IntuneProfiles-" + t + ".json");
        }

        public static void Save(string folder, string tenant, IntuneResult res)
        {
            if (res == null || res.Device == null) return;
            IntuneCache c = new IntuneCache();
            c.Tenant = tenant;
            c.IntuneDeviceId = res.Device.Id;
            c.ReadUtc = res.ReadUtc;
            c.Device = res.Device;
            c.Profiles = res.Profiles;
            c.Definitions = res.Definitions;
            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(IntuneCache), Json.Settings());
            using (MemoryStream ms = new MemoryStream())
            {
                ser.WriteObject(ms, c);
                SafeIo.WriteAtomic(PathFor(folder, tenant), ms.ToArray());
            }
        }

        // The saved read when it is for this device, or null.
        public static IntuneCache Load(string folder, string tenant, string intuneDeviceId)
        {
            try
            {
                string p = PathFor(folder, tenant);
                if (!File.Exists(p)) return null;
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(IntuneCache), Json.Settings());
                IntuneCache c;
                try
                {
                    using (MemoryStream fs = new MemoryStream(SafeIo.ReadLimited(p, SafeIo.MaxSmallFile * 4))) c = ser.ReadObject(fs) as IntuneCache;
                }
                catch (Exception)
                {
                    // A file that cannot be read is kept aside, so the next save does not overwrite what may be mended.
                    SafeIo.Quarantine(p);
                    return null;
                }
                {
                    if (c == null) return null;
                    if (!string.IsNullOrEmpty(intuneDeviceId) && !string.Equals((c.IntuneDeviceId ?? "").Trim('{', '}'), intuneDeviceId.Trim('{', '}'), StringComparison.OrdinalIgnoreCase)) return null;
                    if (c.Profiles == null) c.Profiles = new List<IntuneProfile>();
                    if (c.Definitions == null) c.Definitions = new List<ProfileDefinition>();
                    return c;
                }
            }
            catch (Exception) { return null; }
        }

        public static void Delete(string folder, string tenant)
        {
            try { File.Delete(PathFor(folder, tenant)); } catch (Exception) { }
        }

        // Puts the saved read on a snapshot, for use when not signed in. IntuneReadUtc says how old it is.
        public static bool Apply(Snapshot snap, IntuneCache c)
        {
            if (snap == null || c == null) return false;
            IntuneResult r = new IntuneResult();
            r.Device = c.Device;
            r.Profiles = c.Profiles;
            r.Definitions = c.Definitions;
            r.ReadUtc = c.ReadUtc;
            IntuneReader.Apply(snap, r);
            return true;
        }
    }

    // Small JSON writing for request bodies.
    public static class Jsn
    {
        public static string Quote(string s)
        {
            StringBuilder b = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"') b.Append("\\\"");
                else if (c == '\\') b.Append("\\\\");
                else if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }
    }
}
