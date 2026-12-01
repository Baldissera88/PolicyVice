namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Text.RegularExpressions;

    // Readable names for what Windows stores as SIDs, object IDs and codes.
    public static class Names
    {
        static readonly Regex RxGuid = new Regex(@"^\{?[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\}?$", RegexOptions.Compiled);
        static readonly Regex RxData = new Regex("<data\\s+id=\"([^\"]*)\"\\s+value=\"([^\"]*)\"\\s*/>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxVersion = new Regex(@"v\d+$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static bool IsGuid(string s)
        {
            return !string.IsNullOrEmpty(s) && RxGuid.IsMatch(s.Trim());
        }

        // The SID Windows gives a Microsoft Entra user: S-1-12-1 followed by the object ID as four numbers.
        public static string SidFromObjectId(string objectId)
        {
            if (!IsGuid(objectId)) return null;
            byte[] b = new Guid(objectId.Trim('{', '}')).ToByteArray();
            StringBuilder s = new StringBuilder("S-1-12-1");
            for (int i = 0; i < 16; i += 4) s.Append('-').Append(BitConverter.ToUInt32(b, i).ToString(CultureInfo.InvariantCulture));
            return s.ToString();
        }

        // User names by SID, from the enrollments, the Windows sign-in cache and the user profiles.
        public sealed class Users
        {
            readonly IRegSource reg;
            readonly Dictionary<string, string> known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public Users(IRegSource reg, Snapshot s)
            {
                this.reg = reg;
                if (reg == null) return;
                try
                {
                    foreach (string id in reg.SubKeys(Collector.Enrollments))
                    {
                        RegValue sid = reg.Get(Collector.Enrollments + "\\" + id, "SID");
                        RegValue upn = reg.Get(Collector.Enrollments + "\\" + id, "UPN");
                        if (sid != null && upn != null && !string.IsNullOrEmpty(sid.Data) && !string.IsNullOrEmpty(upn.Data)) known[sid.Data] = upn.Data;
                    }
                }
                catch (Exception) { }
            }

            public string Name(string sid)
            {
                if (string.IsNullOrEmpty(sid) || reg == null) return null;
                string n;
                if (known.TryGetValue(sid, out n)) return n;
                n = null;
                try
                {
                    RegValue v = reg.Get(@"HKLM\SOFTWARE\Microsoft\IdentityStore\Cache\" + sid + @"\IdentityCache\" + sid, "UserName");
                    if (v != null && !string.IsNullOrEmpty(v.Data)) n = v.Data;
                    if (n == null)
                    {
                        RegValue p = reg.Get(@"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid, "ProfileImagePath");
                        if (p != null && !string.IsNullOrEmpty(p.Data)) n = p.Data.TrimEnd('\\').Substring(p.Data.TrimEnd('\\').LastIndexOf('\\') + 1);
                    }
                }
                catch (Exception) { }
                known[sid] = n;
                return n;
            }

            // A user object ID from the Intune Management Extension, as a name when the user has signed in here.
            public string NameForObjectId(string objectId)
            {
                return Name(SidFromObjectId(objectId));
            }
        }

        // A name for a provider GUID of PolicyManager (the enrollment ID) or an enrollment ID anywhere it is shown:
        // "Intune (anna@contoso.com)", "AirWatchMDM", or "removed enrollment 5c2e9a71" when this device has no such enrollment.
        public static string ProviderLabel(Snapshot s, string guid)
        {
            if (string.IsNullOrEmpty(guid)) return "unknown provider";
            Enrollment e = s == null ? null : s.FindAnyEnrollment(guid);
            string id = guid.Trim('{', '}');
            if (e == null) return "removed enrollment " + IdKey.Short(id);
            string who = string.IsNullOrEmpty(e.Upn) ? "" : " (" + e.Upn + ")";
            return e.ProviderName + who;
        }

        // A registry path with its GUIDs named and what the key is for, for the "access denied" list and details:
        // "HKLM\...\Enrollments\<id>" becomes "... Enrollments\Intune (anna@contoso.com)".
        public static string PathLabel(Snapshot s, string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            string shown = RxGuidInPath.Replace(path, delegate (Match m)
            {
                string label = ProviderLabel(s, m.Value);
                return s != null && s.FindAnyEnrollment(m.Value) != null ? label : m.Value;
            });
            string what = KeyPurpose(path);
            return what == null ? shown : shown + " (" + what + ")";
        }

        // Text with every enrollment GUID in it replaced by the enrollment's name (grid cells, change details).
        // A GUID that is not an enrollment on this device is left as it is: it may be a tenant or app ID.
        public static string Named(Snapshot s, string text)
        {
            if (string.IsNullOrEmpty(text) || s == null) return text;
            return RxGuidInPath.Replace(text, delegate (Match m)
            {
                return s.FindAnyEnrollment(m.Value) != null ? ProviderLabel(s, m.Value) : m.Value;
            });
        }

        static readonly Regex RxGuidInPath = new Regex(@"\{?[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}?", RegexOptions.Compiled);

        // What a key that PolicyVice reads is for.
        public static string KeyPurpose(string path)
        {
            if (path == null) return null;
            string p = path.ToLowerInvariant();
            if (p.Contains(@"\intunemanagementextension")) return "Intune Management Extension: state of apps and scripts";
            if (p.Contains(@"\policymanager\providers")) return "settings that one MDM provider sent";
            if (p.Contains(@"\policymanager\admxinstalled")) return "ingested ADMX files";
            if (p.Contains(@"\policymanager")) return "MDM policy results";
            if (p.Contains(@"\enrollments")) return "MDM enrollments";
            if (p.Contains(@"\software\policies") || p.Contains(@"\currentversion\policies")) return "policy values";
            if (p.Contains(@"\identitystore")) return "Windows sign-in cache";
            return null;
        }

        // A readable MDM area: ADMX_TerminalServer becomes "Terminal Server (ADMX)",
        // office16v2~Policy~L_MicrosoftOfficeSystem~L_SecuritySettings becomes "Office 16: Microsoft Office System > Security Settings".
        public static string Area(string area)
        {
            if (string.IsNullOrEmpty(area)) return area;
            if (area.StartsWith("ADMX_", StringComparison.OrdinalIgnoreCase)) return Txt.SplitCamel(area.Substring(5)) + " (ADMX)";
            int i = area.IndexOf("~Policy~", StringComparison.OrdinalIgnoreCase);
            if (i > 0)
            {
                string app = App(area.Substring(0, i));
                List<string> parts = new List<string>();
                foreach (string p in area.Substring(i + 8).Split('~'))
                {
                    if (p.Length == 0) continue;
                    string q = p.StartsWith("L_", StringComparison.Ordinal) ? p.Substring(2) : p;
                    parts.Add(Txt.SplitCamel(q));
                }
                return app + (parts.Count > 0 ? ": " + string.Join(" > ", parts.ToArray()) : "");
            }
            return Txt.SplitCamel(area);
        }

        static string App(string app)
        {
            string a = RxVersion.Replace(app, "");
            switch (a.ToLowerInvariant())
            {
                case "onedrivengsc": return "OneDrive";
                case "office16": return "Office 16";
                case "msedge":
                case "microsoftedge": return "Microsoft Edge";
                case "chromeintune": return "Google Chrome";
                default: return Txt.SplitCamel(a);
            }
        }

        // An ADMX-backed value in words: "<enabled/><data id="KFMSilentOptInBox" value="x"/>" becomes "Enabled, KFM Silent Opt In Box: x".
        public static string AdmxValue(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            string t = value.TrimStart();
            bool on = t.StartsWith("<enabled", StringComparison.OrdinalIgnoreCase);
            if (!on && !t.StartsWith("<disabled", StringComparison.OrdinalIgnoreCase)) return null;
            StringBuilder b = new StringBuilder(on ? "Enabled" : "Disabled");
            foreach (Match m in RxData.Matches(value))
            {
                string v = WebUtility.HtmlDecode(m.Groups[2].Value).Replace("\uF000", ", ").Trim(',', ' ');
                b.Append(", ").Append(Txt.SplitCamel(m.Groups[1].Value)).Append(": ").Append(v);
            }
            return b.ToString();
        }
    }

    // The one form of an Intune object ID: the GUID inside the text, in lower case. The Intune Management Extension writes
    // IDs as app_revision, {app}, in capitals, or with a hash behind them; Graph and the saved names use the plain GUID.
    public static class IdKey
    {
        static readonly Regex RxInside = new Regex("[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}", RegexOptions.Compiled);

        // The first GUID in the text, lower case, or null when there is none.
        public static string Normalize(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            Match m = RxInside.Match(id);
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        // The first eight characters, enough to tell two IDs apart on screen and in a ticket.
        public static string Short(string id)
        {
            string k = Normalize(id) ?? (id ?? "").Trim('{', '}');
            return k.Length <= 8 ? k : k.Substring(0, 8);
        }
    }

    // Names of Intune apps, scripts and remediations from Microsoft Graph, kept per tenant so they show offline.
    // An ID that Intune says does not exist any more (404) is kept too, as "#deleted yyyy-MM-dd", so it is not asked again at
    // every start. The deleted mark is looked at again after DeletedKeepDays, because an ID can only come back by a restore.
    public static class NameCache
    {
        public const string DeletedPrefix = "#deleted";
        public const int DeletedKeepDays = 30;

        public static string Folder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PolicyVice"); }
        }

        static string FileFor(string tenant)
        {
            string t = string.IsNullOrEmpty(tenant) ? "default" : Regex.Replace(tenant, "[^0-9A-Za-z-]", "");
            return Path.Combine(Folder, "IntuneNames-" + t + ".tsv");
        }

        public static bool IsDeleted(string value)
        {
            return value != null && value.StartsWith(DeletedPrefix, StringComparison.Ordinal);
        }

        public static string DeletedMark(DateTime nowUtc)
        {
            return DeletedPrefix + " " + nowUtc.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        // When the ID was found deleted, or null when the mark has no date.
        public static DateTime? DeletedOn(string value)
        {
            if (!IsDeleted(value)) return null;
            DateTime d;
            string t = value.Substring(DeletedPrefix.Length).Trim();
            return DateTime.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out d) ? (DateTime?)d : null;
        }

        // The number of real names, without the deleted marks.
        public static int Count(Dictionary<string, string> names)
        {
            int n = 0;
            if (names != null) foreach (string v in names.Values) if (!IsDeleted(v)) n++;
            return n;
        }

        public static Dictionary<string, string> Load(string tenant)
        {
            return LoadFile(FileFor(tenant));
        }

        // Never throws. A file that is too large or cannot be read is kept aside, and the names start empty.
        public static Dictionary<string, string> LoadFile(string path)
        {
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(path)) return d;
                string text;
                try { text = Encoding.UTF8.GetString(SafeIo.ReadLimited(path, SafeIo.MaxSmallFile)); }
                catch (InvalidDataException) { SafeIo.Quarantine(path); return d; }
                foreach (string raw in text.Split('\n'))
                {
                    string line = raw.TrimEnd('\r');
                    int tab = line.IndexOf('\t');
                    if (tab <= 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    string key = IdKey.Normalize(line.Substring(0, tab)) ?? line.Substring(0, tab);
                    d[key] = line.Substring(tab + 1);
                }
            }
            catch (Exception) { }
            return d;
        }

        public static DateTime? Updated(string tenant)
        {
            try
            {
                string p = FileFor(tenant);
                return File.Exists(p) ? (DateTime?)File.GetLastWriteTime(p) : null;
            }
            catch (Exception) { return null; }
        }

        public static void Save(string tenant, Dictionary<string, string> names)
        {
            SaveFile(FileFor(tenant), names);
        }

        public static void SaveFile(string path, Dictionary<string, string> names)
        {
            StringBuilder b = new StringBuilder("# Names of Intune apps, scripts and remediations, from Microsoft Graph\r\n");
            foreach (KeyValuePair<string, string> kv in names)
            {
                string key = IdKey.Normalize(kv.Key) ?? (kv.Key ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
                if (key.Length == 0) continue;
                b.Append(key).Append('\t').Append((kv.Value ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')).Append("\r\n");
            }
            SafeIo.WriteAtomic(path, b.ToString(), new UTF8Encoding(false));
        }

        public static void Delete(string tenant)
        {
            try { File.Delete(FileFor(tenant)); } catch (Exception) { }
        }

        // Fills in names from the cache. Graph names replace names from the logs, which can be out of date. An ID that is marked
        // deleted gets Deleted = true. Returns how many items got a name.
        public static int Apply(List<ImeItem> items, Dictionary<string, string> names)
        {
            if (items == null || names == null || names.Count == 0) return 0;
            int n = 0;
            foreach (ImeItem it in items)
            {
                if (it == null) continue;
                string id = IdKey.Normalize(it.Id);
                if (id == null) continue;
                string name;
                if (!names.TryGetValue(id, out name) || string.IsNullOrEmpty(name)) continue;
                if (IsDeleted(name))
                {
                    it.Deleted = true;
                    continue;
                }
                it.Name = name;
                it.Deleted = false;
                n++;
            }
            return n;
        }

        // The items that still have no name and are not known to be deleted, one per ID, for a lookup one by one.
        public static List<ImeItem> Unresolved(List<ImeItem> items, Dictionary<string, string> names, DateTime nowUtc)
        {
            List<ImeItem> list = new List<ImeItem>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (items == null) return list;
            foreach (ImeItem it in items)
            {
                if (it == null || it.Kind == ImeKinds.Agent) continue;
                string id = IdKey.Normalize(it.Id);
                if (id == null || !seen.Add(id)) continue;
                string v;
                if (names != null && names.TryGetValue(id, out v))
                {
                    if (!IsDeleted(v)) continue;
                    DateTime? on = DeletedOn(v);
                    if (on.HasValue && (nowUtc.ToUniversalTime() - on.Value).TotalDays <= DeletedKeepDays) continue;
                }
                list.Add(it);
            }
            return list;
        }
    }
}
