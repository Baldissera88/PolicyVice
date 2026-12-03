namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;

    // All Intune devices and Intune's view of one device, read from Microsoft Graph. Read-only. The HTTP is in GraphDevices.cs, everything
    // else is here so it can be tested. What was checked against which source is in docs/research/intune-devices.md.

    // Where a snapshot came from. Shown as "This PC", "CONTOSO-PC042 from Intune (Graph)" or "CONTOSO-PC042 over the network".
    public static class SnapshotSources
    {
        public const string KindLocal = "local";
        public const string KindGraph = "graph";
        public const string KindNetwork = "network";

        public static string ThisPc { get { return "This PC"; } }

        public static string FromGraph(string name)
        {
            return (string.IsNullOrEmpty(name) ? "Device" : name) + " from Intune (Graph)";
        }

        public static string OverNetwork(string name)
        {
            return (string.IsNullOrEmpty(name) ? "PC" : name) + " over the network";
        }

        // The description of a snapshot, or null for a file written before this field existed.
        public static string Describe(Snapshot s)
        {
            return s == null || string.IsNullOrEmpty(s.SourceText) ? null : s.SourceText;
        }
    }

    // One row of the device list.
    [DataContract]
    public sealed class DeviceRow
    {
        [DataMember] public string Id;
        [DataMember] public string DeviceName;
        [DataMember] public string OperatingSystem;
        [DataMember] public string OsVersion;
        [DataMember] public string ComplianceState;
        [DataMember] public DateTime LastSyncUtc;
        [DataMember] public string UserPrincipalName;
        [DataMember] public string UserDisplayName;
        // The Entra object ID of the primary user. Needed for the per-device app list.
        [DataMember] public string UserId;
        [DataMember] public string ManagementAgent;
        [DataMember] public string Ownership;
        [DataMember] public DateTime EnrolledUtc;
        [DataMember] public string Model;
        [DataMember] public string Manufacturer;
        [DataMember] public string SerialNumber;
        [DataMember] public string EntraDeviceId;
        // unknown, azureADJoined, azureADRegistered, hybridAzureADJoined.
        [DataMember] public string JoinType;
        [DataMember] public string EnrollmentType;
        [DataMember] public bool? IsEncrypted;
        // Bytes, 0 when not read. Only set by the one-device read.
        [DataMember] public long TotalStorage;
        [DataMember] public long FreeStorage;
        [DataMember] public string RegistrationState;
        [DataMember] public bool? AutopilotEnrolled;

        public bool IsWindows
        {
            get { return (OperatingSystem ?? "").StartsWith("Windows", StringComparison.OrdinalIgnoreCase); }
        }

        public static DeviceRow FromJson(Dictionary<string, object> d)
        {
            // Every Intune device ID is a GUID, and the ID goes into URLs.
            if (d == null || !Names.IsGuid(IntuneDeviceInfo.S(d, "id"))) return null;
            DeviceRow r = new DeviceRow();
            r.Id = IntuneDeviceInfo.S(d, "id");
            r.DeviceName = IntuneDeviceInfo.S(d, "deviceName");
            r.OperatingSystem = IntuneDeviceInfo.S(d, "operatingSystem");
            r.OsVersion = IntuneDeviceInfo.S(d, "osVersion");
            r.ComplianceState = IntuneDeviceInfo.S(d, "complianceState");
            r.LastSyncUtc = IntuneDeviceInfo.Date(IntuneDeviceInfo.S(d, "lastSyncDateTime"));
            r.UserPrincipalName = IntuneDeviceInfo.S(d, "userPrincipalName");
            r.UserDisplayName = IntuneDeviceInfo.S(d, "userDisplayName");
            r.UserId = IntuneDeviceInfo.S(d, "userId");
            r.ManagementAgent = IntuneDeviceInfo.S(d, "managementAgent");
            r.Ownership = IntuneDeviceInfo.S(d, "managedDeviceOwnerType");
            r.EnrolledUtc = IntuneDeviceInfo.Date(IntuneDeviceInfo.S(d, "enrolledDateTime"));
            r.Model = IntuneDeviceInfo.S(d, "model");
            r.Manufacturer = IntuneDeviceInfo.S(d, "manufacturer");
            r.SerialNumber = IntuneDeviceInfo.S(d, "serialNumber");
            r.EntraDeviceId = IntuneDeviceInfo.S(d, "azureADDeviceId");
            r.JoinType = IntuneDeviceInfo.S(d, "joinType");
            r.EnrollmentType = IntuneDeviceInfo.S(d, "deviceEnrollmentType");
            r.IsEncrypted = Bool(d, "isEncrypted");
            r.AutopilotEnrolled = Bool(d, "autopilotEnrolled");
            r.RegistrationState = IntuneDeviceInfo.S(d, "deviceRegistrationState");
            long? t = ImeJson.Long(ImeJson.Get(d, "totalStorageSpaceInBytes"));
            long? f = ImeJson.Long(ImeJson.Get(d, "freeStorageSpaceInBytes"));
            r.TotalStorage = t.HasValue && t.Value > 0 ? t.Value : 0;
            r.FreeStorage = f.HasValue && f.Value > 0 ? f.Value : 0;
            return r;
        }

        static bool? Bool(Dictionary<string, object> d, string key)
        {
            object v = ImeJson.Get(d, key);
            return v is bool ? (bool?)(bool)v : null;
        }

        // The same texts as the Device tab uses for this device.
        public IntuneDeviceInfo ToInfo()
        {
            IntuneDeviceInfo i = new IntuneDeviceInfo();
            i.Id = Id;
            i.DeviceName = DeviceName;
            i.ComplianceState = ComplianceState;
            i.LastSyncUtc = LastSyncUtc;
            i.PrimaryUser = UserPrincipalName;
            i.PrimaryUserName = UserDisplayName;
            i.ManagementAgent = ManagementAgent;
            i.Ownership = Ownership;
            i.EnrolledUtc = EnrolledUtc;
            i.OsVersion = OsVersion;
            i.OperatingSystem = OperatingSystem;
            i.Manufacturer = Manufacturer;
            i.Model = Model;
            i.EntraDeviceId = EntraDeviceId;
            return i;
        }

        public string ComplianceText { get { return ToInfo().ComplianceText; } }

        public string JoinText
        {
            get
            {
                switch ((JoinType ?? "").ToLowerInvariant())
                {
                    case "azureadjoined": return "Entra joined";
                    case "hybridazureadjoined": return "Hybrid Entra joined";
                    case "azureadregistered": return "Entra registered";
                    case "unknown":
                    case "": return null;
                    default: return Txt.SplitCamel(JoinType);
                }
            }
        }

        // 0 not compliant, error or conflict, 1 grace period, 2 unknown, 3 compliant. For the problems-first sort of the list.
        public int ComplianceRank
        {
            get
            {
                switch ((ComplianceState ?? "").ToLowerInvariant())
                {
                    case "noncompliant":
                    case "error":
                    case "conflict": return 0;
                    case "ingraceperiod": return 1;
                    case "compliant":
                    case "configmanager": return 3;
                    default: return 2;
                }
            }
        }

        // What the list alone can say about problems: one when Intune calls the device not compliant, in error or in conflict.
        public int ListProblems { get { return ComplianceRank == 0 ? 1 : 0; } }
    }

    public sealed class DeviceListResult
    {
        public List<DeviceRow> Devices = new List<DeviceRow>();
        public List<string> Problems = new List<string>();
        // True when the read stopped early (a page failed or there are more than DeviceList.MaxDevices devices).
        public bool Truncated;
        public DateTime ReadUtc;
        // Set when this is the answer of a server-side name search.
        public string Prefix;
    }

    public static class DeviceList
    {
        public const string Select = "id,deviceName,operatingSystem,osVersion,complianceState,lastSyncDateTime,userPrincipalName,userDisplayName,managementAgent,managedDeviceOwnerType,enrolledDateTime,model,manufacturer,serialNumber,azureADDeviceId,joinType,deviceEnrollmentType,isEncrypted";
        public const int PageSize = 1000;
        public const int MaxPages = 60;
        public const int MaxDevices = 50000;
        // From this many devices on (or when the list was cut short) a name search asks Intune with a prefix filter instead of
        // filtering the saved list, so the list does not need to be read in full again for each search.
        public const int LargeTenant = 3000;
        public const int MinPrefix = 3;

        public static string AllUrl()
        {
            return "/beta/deviceManagement/managedDevices?$select=" + Select + "&$top=" + PageSize.ToString(CultureInfo.InvariantCulture);
        }

        // Only letters, digits and a few name characters go into the filter, so a search text cannot change it.
        public static string CleanPrefix(string text)
        {
            if (text == null) return null;
            string t = text.Trim();
            if (t.Length < 1 || t.Length > 64) return null;
            foreach (char c in t) if (!(char.IsLetterOrDigit(c) && c < 128) && c != '-' && c != '_' && c != '.') return null;
            return t;
        }

        public static string PrefixUrl(string prefix)
        {
            string p = CleanPrefix(prefix);
            if (p == null) return null;
            return "/beta/deviceManagement/managedDevices?$filter=startswith(deviceName,'" + p + "')&$select=" + Select + "&$top=" + PageSize.ToString(CultureInfo.InvariantCulture);
        }

        public static bool UseServerSearch(int knownDevices, bool truncated, string query)
        {
            string p = CleanPrefix(query);
            return p != null && p.Length >= MinPrefix && (truncated || knownDevices >= LargeTenant);
        }

        public static List<DeviceRow> ParsePage(Dictionary<string, object> answer, out string next)
        {
            List<DeviceRow> l = new List<DeviceRow>();
            next = ProfileParser.Next(answer);
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return l;
            foreach (object o in v)
            {
                DeviceRow r = DeviceRow.FromJson(o as Dictionary<string, object>);
                if (r != null) l.Add(r);
            }
            return l;
        }

        // Windows first, then the other systems, each by name.
        public static void SortForList(List<DeviceRow> list)
        {
            list.Sort(delegate (DeviceRow a, DeviceRow b)
            {
                int c = (a.IsWindows ? 0 : 1).CompareTo(b.IsWindows ? 0 : 1);
                if (c != 0) return c;
                c = string.Compare(a.DeviceName, b.DeviceName, StringComparison.OrdinalIgnoreCase);
                return c != 0 ? c : string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            });
        }

        // Problems first (not compliant, then grace period), then Windows first, then by name.
        public static void SortProblemsFirst(List<DeviceRow> list)
        {
            list.Sort(delegate (DeviceRow a, DeviceRow b)
            {
                int c = a.ComplianceRank.CompareTo(b.ComplianceRank);
                if (c != 0) return c;
                c = (a.IsWindows ? 0 : 1).CompareTo(b.IsWindows ? 0 : 1);
                if (c != 0) return c;
                return string.Compare(a.DeviceName, b.DeviceName, StringComparison.OrdinalIgnoreCase);
            });
        }

        // The search of the list: every word has to be in the name, the user (name or UPN), the serial number, the model or the OS.
        public static List<DeviceRow> Filter(List<DeviceRow> list, string query)
        {
            List<DeviceRow> r = new List<DeviceRow>();
            if (list == null) return r;
            string[] words = (query ?? "").Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (DeviceRow d in list)
            {
                bool all = true;
                foreach (string w in words)
                {
                    if (!Has(d.DeviceName, w) && !Has(d.UserPrincipalName, w) && !Has(d.UserDisplayName, w) && !Has(d.SerialNumber, w) && !Has(d.Model, w) && !Has(d.OperatingSystem, w))
                    { all = false; break; }
                }
                if (all) r.Add(d);
            }
            return r;
        }

        static bool Has(string s, string w)
        {
            return s != null && s.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    // Reads the list through IGraphApi: all pages, every OS kept.
    public static class DeviceListReader
    {
        public static DeviceListResult ReadAll(IGraphApi api, Action<int> progress, WaitHandle cancel)
        {
            return Read(api, DeviceList.AllUrl(), null, progress, cancel);
        }

        // The devices whose name starts with the text, asked of Intune. The answer is not the whole list and must not replace the saved one.
        public static DeviceListResult SearchPrefix(IGraphApi api, string prefix, Action<int> progress, WaitHandle cancel)
        {
            string url = DeviceList.PrefixUrl(prefix);
            if (url == null)
            {
                DeviceListResult r = new DeviceListResult();
                r.ReadUtc = DateTime.UtcNow;
                r.Problems.Add("Search for a name with letters, digits, dot, dash or underscore only.");
                return r;
            }
            return Read(api, url, DeviceList.CleanPrefix(prefix), progress, cancel);
        }

        static DeviceListResult Read(IGraphApi api, string url, string prefix, Action<int> progress, WaitHandle cancel)
        {
            DeviceListResult res = new DeviceListResult();
            res.ReadUtc = DateTime.UtcNow;
            res.Prefix = prefix;
            try
            {
                for (int page = 0; page < DeviceList.MaxPages && url != null; page++)
                {
                    if (cancel != null && cancel.WaitOne(0)) throw new OperationCanceledException();
                    GraphReply r = api.Get(url);
                    IntuneReader.Fail(r, prefix == null ? "the Intune device list" : "the Intune devices named " + prefix + "...", "DeviceManagementManagedDevices.Read.All");
                    string next;
                    res.Devices.AddRange(DeviceList.ParsePage(r.Json, out next));
                    if (progress != null) progress(res.Devices.Count);
                    url = next;
                    if (res.Devices.Count >= DeviceList.MaxDevices && url != null) { res.Truncated = true; break; }
                }
                if (url != null && !res.Truncated) res.Truncated = true;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                string text = GraphErrors.Sentence(ex);
                if (res.Devices.Count > 0) text += " The list shows the " + res.Devices.Count + " devices read so far.";
                res.Problems.Add(text);
                res.Truncated = true;
            }
            if (res.Truncated && res.Problems.Count == 0)
                res.Problems.Add("Intune has more than " + res.Devices.Count + " devices. The list shows the first " + res.Devices.Count + ". Search by the start of a device name to find the others.");
            DeviceList.SortForList(res.Devices);
            return res;
        }
    }

    // The saved device list of one tenant, so the Devices tab shows at once and says when it was read.
    [DataContract]
    public sealed class DeviceListCache
    {
        [DataMember] public string Tenant;
        [DataMember] public DateTime ReadUtc;
        [DataMember] public bool Truncated;
        [DataMember] public List<DeviceRow> Devices = new List<DeviceRow>();

        public static string PathFor(string folder, string tenant)
        {
            string t = string.IsNullOrEmpty(tenant) ? "default" : Regex.Replace(tenant, "[^0-9A-Za-z-]", "");
            return System.IO.Path.Combine(folder, "IntuneDevices-" + t + ".json");
        }

        public static void Save(string folder, string tenant, DeviceListResult res)
        {
            if (res == null || res.Devices.Count == 0 || res.Prefix != null) return;
            DeviceListCache c = new DeviceListCache();
            c.Tenant = tenant;
            c.ReadUtc = res.ReadUtc;
            c.Truncated = res.Truncated;
            c.Devices = res.Devices;
            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DeviceListCache), Json.Settings());
            using (MemoryStream ms = new MemoryStream())
            {
                ser.WriteObject(ms, c);
                SafeIo.WriteAtomic(PathFor(folder, tenant), ms.ToArray());
            }
        }

        // Never throws. A file that cannot be read is kept aside and gives null.
        public static DeviceListCache Load(string folder, string tenant)
        {
            try
            {
                string p = PathFor(folder, tenant);
                if (!File.Exists(p)) return null;
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(DeviceListCache), Json.Settings());
                DeviceListCache c;
                try
                {
                    using (MemoryStream ms = new MemoryStream(SafeIo.ReadLimited(p, SafeIo.MaxSnapshotFile))) c = ser.ReadObject(ms) as DeviceListCache;
                }
                catch (Exception)
                {
                    SafeIo.Quarantine(p);
                    return null;
                }
                if (c == null) return null;
                if (c.Devices == null) c.Devices = new List<DeviceRow>();
                return c;
            }
            catch (Exception) { return null; }
        }

        public static void Delete(string folder, string tenant)
        {
            try { File.Delete(PathFor(folder, tenant)); } catch (Exception) { }
        }
    }

    // Hardware facts from managedDevice.hardwareInformation (only on a read of one device).
    [DataContract]
    public sealed class HardwareFacts
    {
        [DataMember] public string OsEdition;
        [DataMember] public string TpmVersion;
        [DataMember] public string TpmSpecificationVersion;
        [DataMember] public string TpmManufacturer;
        [DataMember] public string BiosVersion;
        [DataMember] public string IpAddress;
        [DataMember] public string WifiMac;
        [DataMember] public string VirtualizationBasedSecurity;
        [DataMember] public string CredentialGuard;

        public bool IsEmpty
        {
            get { return OsEdition == null && TpmVersion == null && TpmSpecificationVersion == null && TpmManufacturer == null && BiosVersion == null && IpAddress == null && WifiMac == null && VirtualizationBasedSecurity == null && CredentialGuard == null; }
        }

        public static HardwareFacts FromJson(Dictionary<string, object> answer)
        {
            Dictionary<string, object> h = ImeJson.Get(answer, "hardwareInformation") as Dictionary<string, object>;
            if (h == null) return null;
            HardwareFacts f = new HardwareFacts();
            f.OsEdition = IntuneDeviceInfo.S(h, "operatingSystemEdition");
            f.TpmVersion = IntuneDeviceInfo.S(h, "tpmVersion");
            f.TpmSpecificationVersion = IntuneDeviceInfo.S(h, "tpmSpecificationVersion");
            f.TpmManufacturer = IntuneDeviceInfo.S(h, "tpmManufacturer");
            f.BiosVersion = IntuneDeviceInfo.S(h, "systemManagementBIOSVersion");
            f.IpAddress = IntuneDeviceInfo.S(h, "ipAddressV4");
            f.WifiMac = IntuneDeviceInfo.S(h, "wifiMac");
            f.VirtualizationBasedSecurity = Nice(IntuneDeviceInfo.S(h, "deviceGuardVirtualizationBasedSecurityState"));
            f.CredentialGuard = Nice(IntuneDeviceInfo.S(h, "deviceGuardLocalSystemAuthorityCredentialGuardState"));
            return f;
        }

        static string Nice(string s)
        {
            return string.IsNullOrEmpty(s) ? null : char.ToUpperInvariant(s[0]) + Txt.SplitCamel(s).Substring(1).ToLowerInvariant();
        }

        public List<InfoItem> ToItems()
        {
            const string G = "Hardware (Intune)";
            List<InfoItem> l = new List<InfoItem>();
            Add(l, G, "Windows edition", OsEdition);
            Add(l, G, "TPM version", TpmVersion);
            Add(l, G, "TPM specification", TpmSpecificationVersion);
            Add(l, G, "TPM manufacturer", TpmManufacturer);
            Add(l, G, "BIOS version", BiosVersion);
            Add(l, G, "IP address", IpAddress);
            Add(l, G, "Virtualization-based security", VirtualizationBasedSecurity);
            Add(l, G, "Credential Guard", CredentialGuard);
            return l;
        }

        static void Add(List<InfoItem> l, string g, string label, string value)
        {
            if (!string.IsNullOrEmpty(value)) l.Add(new InfoItem(g, label, value));
        }
    }

    // How Intune words the state of a setting or a compliance policy (complianceStatus), in the order to show it.
    public static class ComplianceStates
    {
        internal static string Cap(string s)
        {
            return string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        public static string Text(string state)
        {
            switch ((state ?? "").ToLowerInvariant())
            {
                case "compliant": return "Compliant";
                case "noncompliant": return "Not compliant";
                case "error": return "Error";
                case "conflict": return "Conflict";
                case "remediated": return "Remediated";
                case "notapplicable": return "Not applicable";
                case "notassigned": return "Not assigned";
                case "unknown":
                case "": return "Unknown";
                default: return ComplianceStates.Cap(Txt.SplitCamel(state));
            }
        }

        public static bool IsProblem(string state)
        {
            string s = (state ?? "").ToLowerInvariant();
            return s == "error" || s == "conflict" || s == "noncompliant";
        }

        public static int Rank(string state)
        {
            switch ((state ?? "").ToLowerInvariant())
            {
                case "error": return 0;
                case "conflict": return 1;
                case "noncompliant": return 2;
                case "unknown":
                case "": return 4;
                case "remediated": return 5;
                case "compliant": return 6;
                case "notapplicable":
                case "notassigned": return 7;
                default: return 3;
            }
        }

        // The word for a SettingStatus or PolicyStatus number of an Intune report (the same codes as ProfileStates).
        public static string FromReportCode(int code)
        {
            switch (code)
            {
                case ProfileStates.NotApplicable: return "notApplicable";
                case ProfileStates.Succeeded: return "compliant";
                case ProfileStates.Error: return "error";
                case ProfileStates.Conflict: return "conflict";
                default: return "unknown";
            }
        }
    }

    // One setting of a profile or compliance policy on this device that is in error, in conflict or not compliant.
    [DataContract]
    public sealed class SettingResult
    {
        [DataMember] public string Name;
        [DataMember] public string Id;
        // A complianceStatus word: error, conflict, nonCompliant, ...
        [DataMember] public string State;
        [DataMember] public string StateText;
        // "0x87D1041C: meaning" or the description Intune gives. Null when there is none.
        [DataMember] public string ErrorText;
        [DataMember] public string CurrentValue;
        // The other profiles that set the same setting, for a conflict.
        [DataMember] public List<string> OtherProfiles = new List<string>();

        public bool IsProblem { get { return ComplianceStates.IsProblem(State); } }
    }

    [DataContract]
    public sealed class DeviceProfileState
    {
        [DataMember] public string Id;
        [DataMember] public string Name;
        [DataMember] public string Kind;
        [DataMember] public int State;
        [DataMember] public string StateText;
        [DataMember] public DateTime LastReport;
        [DataMember] public string User;
        [DataMember] public string UserId;
        [DataMember] public string BaseType;
        // The ID of the deviceConfigurationState of this profile, when the device has one.
        [DataMember] public string StateId;
        [DataMember] public List<SettingResult> Settings = new List<SettingResult>();
        // One plain sentence when the settings of a profile in error or conflict could not be read, or null.
        [DataMember] public string SettingsNote;

        public bool IsProblem { get { return State == ProfileStates.Error || State == ProfileStates.Conflict; } }

        public IntuneProfile ToProfile()
        {
            IntuneProfile p = new IntuneProfile();
            p.Id = Id;
            p.Name = Name;
            p.Kind = Kind;
            p.State = State;
            p.StateText = StateText;
            p.LastReport = LastReport;
            p.User = User;
            p.BaseType = BaseType;
            return p;
        }
    }

    [DataContract]
    public sealed class CompliancePolicyState
    {
        [DataMember] public string Id;
        [DataMember] public string Name;
        [DataMember] public string State;
        [DataMember] public string StateText;
        [DataMember] public string Platform;
        [DataMember] public int SettingCount;
        [DataMember] public int Version;
        [DataMember] public string User;
        [DataMember] public List<SettingResult> Settings = new List<SettingResult>();
        [DataMember] public string SettingsNote;

        public bool IsProblem { get { return ComplianceStates.IsProblem(State); } }
    }

    [DataContract]
    public sealed class DeviceAppState
    {
        [DataMember] public string AppId;
        [DataMember] public string Name;
        [DataMember] public string Version;
        // required, available, uninstall ... (mobileAppIntent), as Intune writes it.
        [DataMember] public string Intent;
        // installed, failed, notInstalled, uninstallFailed, pendingInstall, unknown, notApplicable.
        [DataMember] public string InstallState;
        [DataMember] public string InstallStateText;
        [DataMember] public string Detail;
        [DataMember] public string ErrorText;
        [DataMember] public DateTime LastChange;

        public bool IsProblem
        {
            get { string s = (InstallState ?? "").ToLowerInvariant(); return s == "failed" || s == "uninstallfailed"; }
        }

        public static string StateText(string state)
        {
            switch ((state ?? "").ToLowerInvariant())
            {
                case "installed": return "Installed";
                case "failed": return "Failed";
                case "notinstalled": return "Not installed";
                case "uninstallfailed": return "Uninstall failed";
                case "pendinginstall": return "Pending install";
                case "notapplicable": return "Not applicable";
                case "unknown":
                case "": return "Unknown";
                default: return ComplianceStates.Cap(Txt.SplitCamel(state));
            }
        }

        public static int Rank(string state)
        {
            switch ((state ?? "").ToLowerInvariant())
            {
                case "failed":
                case "uninstallfailed": return 0;
                case "pendinginstall": return 1;
                case "notinstalled": return 2;
                case "unknown":
                case "": return 3;
                case "installed": return 4;
                case "notapplicable": return 5;
                default: return 3;
            }
        }
    }

    [DataContract]
    public sealed class RemediationState
    {
        [DataMember] public string PolicyId;
        [DataMember] public string Name;
        // runState of the detection: unknown, success, fail, scriptError, pending, notApplicable.
        [DataMember] public string Detection;
        [DataMember] public string DetectionText;
        // unknown, skipped, success, remediationFailed, scriptError.
        [DataMember] public string Remediation;
        [DataMember] public string RemediationText;
        [DataMember] public string PreOutput;
        [DataMember] public string PreError;
        [DataMember] public string RemediationError;
        [DataMember] public string PostOutput;
        [DataMember] public string PostError;
        [DataMember] public DateTime LastRun;
        [DataMember] public DateTime NextRun;

        public bool IsProblem { get { return Rank < 3; } }

        // 0 a script failed, 1 the remediation failed, 2 an issue was found and is not fixed, 3 pending or unknown, 4 fine.
        public int Rank
        {
            get
            {
                string d = (Detection ?? "").ToLowerInvariant();
                string r = (Remediation ?? "").ToLowerInvariant();
                if (d == "scripterror" || r == "scripterror") return 0;
                if (r == "remediationfailed") return 1;
                if (d == "fail" && r != "success") return 2;
                if (d == "pending" || d == "unknown" || d == "") return 3;
                return 4;
            }
        }

        public static string DetectionWord(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "success": return "No issue found";
                case "fail": return "Issue found";
                case "scripterror": return "Script error";
                case "pending": return "Pending";
                case "notapplicable": return "Not applicable";
                case "unknown":
                case "": return "Unknown";
                default: return ComplianceStates.Cap(Txt.SplitCamel(s));
            }
        }

        public static string RemediationWord(string s)
        {
            switch ((s ?? "").ToLowerInvariant())
            {
                case "success": return "Fixed";
                case "skipped": return "Not run";
                case "remediationfailed": return "Fix failed";
                case "scripterror": return "Script error";
                case "unknown":
                case "": return "Unknown";
                default: return ComplianceStates.Cap(Txt.SplitCamel(s));
            }
        }
    }

    [DataContract]
    public sealed class DeviceGroup
    {
        [DataMember] public string Id;
        [DataMember] public string Name;
        [DataMember] public bool Dynamic;
    }

    // One part of the read of a device and whether it was read.
    [DataContract]
    public sealed class ReadPart
    {
        [DataMember] public string Name;
        [DataMember] public bool Read;
        // A plain sentence for what went wrong or what was left out, or null.
        [DataMember] public string Note;
    }

    public static class DeviceParts
    {
        public const string Facts = "Facts";
        public const string Hardware = "Hardware";
        public const string Profiles = "Profiles";
        public const string Compliance = "Compliance";
        public const string Apps = "Apps";
        public const string Remediations = "Remediations";
        public const string Scripts = "Scripts";
        public const string Groups = "Groups";
    }

    // Intune's view of one device. Saved in a snapshot (Snapshot.IntuneRemote) so it can be exported and opened like a local one.
    [DataContract]
    public sealed class RemoteIntuneDevice
    {
        [DataMember] public string IntuneDeviceId;
        [DataMember] public DeviceRow Facts;
        [DataMember] public HardwareFacts Hardware;
        [DataMember] public List<DeviceProfileState> Profiles = new List<DeviceProfileState>();
        [DataMember] public List<CompliancePolicyState> Compliance = new List<CompliancePolicyState>();
        [DataMember] public List<DeviceAppState> Apps = new List<DeviceAppState>();
        [DataMember] public List<RemediationState> Remediations = new List<RemediationState>();
        // Platform scripts are not read per device (see docs/research/intune-devices.md). This says so.
        [DataMember] public string ScriptsNote;
        [DataMember] public List<DeviceGroup> Groups = new List<DeviceGroup>();
        [DataMember] public bool GroupsRead;
        // Why the groups were not read, or how many names were hidden. Null when read in full.
        [DataMember] public string GroupsNote;
        [DataMember] public List<ReadPart> Parts = new List<ReadPart>();
        // Plain sentences for what could not be read, and the technical text behind them.
        [DataMember] public List<string> Problems = new List<string>();
        [DataMember] public List<string> Details = new List<string>();
        [DataMember] public DateTime ReadUtc;

        public string DeviceName { get { return Facts == null ? null : Facts.DeviceName; } }

        // Old files and partial reads have null lists.
        public void Normalize()
        {
            if (Profiles == null) Profiles = new List<DeviceProfileState>();
            if (Compliance == null) Compliance = new List<CompliancePolicyState>();
            if (Apps == null) Apps = new List<DeviceAppState>();
            if (Remediations == null) Remediations = new List<RemediationState>();
            if (Groups == null) Groups = new List<DeviceGroup>();
            if (Parts == null) Parts = new List<ReadPart>();
            if (Problems == null) Problems = new List<string>();
            if (Details == null) Details = new List<string>();
            foreach (DeviceProfileState p in Profiles) if (p.Settings == null) p.Settings = new List<SettingResult>();
            foreach (CompliancePolicyState c in Compliance) if (c.Settings == null) c.Settings = new List<SettingResult>();
        }

        public ReadPart Part(string name)
        {
            foreach (ReadPart p in Parts) if (p.Name == name) return p;
            return null;
        }

        public bool WasRead(string name)
        {
            ReadPart p = Part(name);
            return p != null && p.Read;
        }

        public int ProfileErrors { get { int n = 0; foreach (DeviceProfileState p in Profiles) if (p.State == ProfileStates.Error) n++; return n; } }
        public int ProfileConflicts { get { int n = 0; foreach (DeviceProfileState p in Profiles) if (p.State == ProfileStates.Conflict) n++; return n; } }
        public int ComplianceProblems { get { int n = 0; foreach (CompliancePolicyState c in Compliance) if (c.IsProblem) n++; return n; } }
        public int AppProblems { get { int n = 0; foreach (DeviceAppState a in Apps) if (a.IsProblem) n++; return n; } }
        public int RemediationProblems { get { int n = 0; foreach (RemediationState r in Remediations) if (r.IsProblem) n++; return n; } }

        public int ProblemCount
        {
            get { return ProfileErrors + ProfileConflicts + ComplianceProblems + AppProblems + RemediationProblems; }
        }

        // Problems first inside each list, then by name.
        public void SortProblemsFirst()
        {
            Profiles.Sort(delegate (DeviceProfileState a, DeviceProfileState b)
            {
                int c = ProfileStates.Rank(a.State).CompareTo(ProfileStates.Rank(b.State));
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            Compliance.Sort(delegate (CompliancePolicyState a, CompliancePolicyState b)
            {
                int c = ComplianceStates.Rank(a.State).CompareTo(ComplianceStates.Rank(b.State));
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            Apps.Sort(delegate (DeviceAppState a, DeviceAppState b)
            {
                int c = DeviceAppState.Rank(a.InstallState).CompareTo(DeviceAppState.Rank(b.InstallState));
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            Remediations.Sort(delegate (RemediationState a, RemediationState b)
            {
                int c = a.Rank.CompareTo(b.Rank);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            foreach (DeviceProfileState p in Profiles) SortSettings(p.Settings);
            foreach (CompliancePolicyState c in Compliance) SortSettings(c.Settings);
            Groups.Sort(delegate (DeviceGroup a, DeviceGroup b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
        }

        static void SortSettings(List<SettingResult> l)
        {
            l.Sort(delegate (SettingResult a, SettingResult b)
            {
                int c = ComplianceStates.Rank(a.State).CompareTo(ComplianceStates.Rank(b.State));
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
        }

        // The short answer, like the Overview: "2 profiles with errors, 1 app failed".
        public string AnswerLine()
        {
            List<string> bits = new List<string>();
            Count(bits, ProfileErrors, "profile with errors", "profiles with errors");
            Count(bits, ProfileConflicts, "profile in conflict", "profiles in conflict");
            Count(bits, ComplianceProblems, "compliance policy not met", "compliance policies not met");
            Count(bits, AppProblems, "app failed", "apps failed");
            Count(bits, RemediationProblems, "remediation with a problem", "remediations with problems");
            List<string> missed = new List<string>();
            foreach (ReadPart p in Parts)
                if (!p.Read && p.Name != DeviceParts.Hardware && p.Name != DeviceParts.Scripts && p.Name != DeviceParts.Groups) missed.Add(p.Name.ToLowerInvariant());
            string line;
            if (bits.Count > 0) line = Join(bits);
            else if (Facts == null) line = "This device could not be read from Intune";
            else if (missed.Count > 0) line = "No problems in what was read";
            else line = "No problems found in Intune";
            if (missed.Count > 0 && Facts != null) line += ". Not read: " + string.Join(", ", missed.ToArray());
            return line;
        }

        static void Count(List<string> bits, int n, string one, string many)
        {
            if (n > 0) bits.Add(n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many));
        }

        static string Join(List<string> bits)
        {
            return string.Join(", ", bits.ToArray());
        }

        // A snapshot with this device in it, so the existing views, export and compare work. IDs of the device are kept in the
        // device lines (Device tab) and not in any text for a ticket.
        public Snapshot ToSnapshot()
        {
            Normalize();
            Snapshot s = new Snapshot();
            s.ToolVersion = AppInfo.Version;
            s.Computer = DeviceName;
            s.UserName = Facts == null ? null : Facts.UserPrincipalName;
            s.OsVersion = Facts == null ? null : Facts.OsVersion;
            s.TakenUtc = ReadUtc;
            s.SourceKind = SnapshotSources.KindGraph;
            s.SourceText = SnapshotSources.FromGraph(DeviceName);
            s.IntuneRemote = this;
            s.IntuneReadUtc = ReadUtc;
            s.IntuneProblems = new List<string>(Problems);
            if (Facts != null) s.IntuneDevice = Facts.ToInfo();
            foreach (DeviceProfileState p in Profiles) s.IntuneProfiles.Add(p.ToProfile());
            if (s.IntuneDevice != null) s.Device.Items.AddRange(s.IntuneDevice.ToItems());
            if (Hardware != null) s.Device.Items.AddRange(Hardware.ToItems());
            if (Facts != null)
            {
                const string G = "Intune (Graph)";
                if (!string.IsNullOrEmpty(Facts.SerialNumber)) s.Device.Add(G, "Serial number", Facts.SerialNumber);
                if (Facts.IsEncrypted.HasValue) s.Device.Add(G, "Encrypted", Facts.IsEncrypted.Value ? "Yes" : "No");
                s.Device.Add(G, "Join type", Facts.JoinText);
                if (Facts.TotalStorage > 0) s.Device.Add(G, "Storage", Gb(Facts.FreeStorage) + " free of " + Gb(Facts.TotalStorage));
                if (!string.IsNullOrEmpty(Facts.EntraDeviceId)) s.Device.Add(G, "Device ID", Facts.EntraDeviceId);
            }
            return s;
        }

        static string Gb(long bytes)
        {
            return (bytes / 1073741824.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
        }

        // Plain text for a mail or a ticket. No device, tenant or object IDs.
        public string ToTicketText()
        {
            const string NL = "\r\n";
            StringBuilder b = new StringBuilder();
            b.Append("Device: ").Append(DeviceName).Append(NL);
            b.Append("Source: ").Append(SnapshotSources.FromGraph(DeviceName)).Append(NL);
            if (ReadUtc != DateTime.MinValue) b.Append("Read: ").Append(ReadUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(NL);
            b.Append("Answer: ").Append(AnswerLine()).Append(NL);
            if (Facts != null)
            {
                Line(b, "User", Facts.UserPrincipalName);
                Line(b, "Compliance", Facts.ComplianceText);
                if (Facts.LastSyncUtc != DateTime.MinValue) Line(b, "Last check-in", Facts.LastSyncUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                Line(b, "OS", ((Facts.OperatingSystem ?? "") + " " + (Facts.OsVersion ?? "")).Trim());
                Line(b, "Hardware", ((Facts.Manufacturer ?? "") + " " + (Facts.Model ?? "")).Trim());
            }
            bool any = false;
            foreach (DeviceProfileState p in Profiles)
            {
                if (!p.IsProblem) continue;
                if (!any) { b.Append(NL).Append("Profiles with a problem:").Append(NL); any = true; }
                b.Append("  - ").Append(p.Name).Append(" (").Append(p.StateText).Append(")").Append(NL);
                foreach (SettingResult st in p.Settings)
                    if (st.IsProblem) b.Append("      ").Append(st.Name).Append(": ").Append(st.StateText).Append(string.IsNullOrEmpty(st.ErrorText) ? "" : ", " + st.ErrorText).Append(st.OtherProfiles.Count > 0 ? ", also set by " + string.Join(", ", st.OtherProfiles.ToArray()) : "").Append(NL);
            }
            any = false;
            foreach (CompliancePolicyState c in Compliance)
            {
                if (!c.IsProblem) continue;
                if (!any) { b.Append(NL).Append("Compliance policies not met:").Append(NL); any = true; }
                b.Append("  - ").Append(c.Name).Append(" (").Append(c.StateText).Append(")").Append(NL);
                foreach (SettingResult st in c.Settings)
                    if (st.IsProblem) b.Append("      ").Append(st.Name).Append(": ").Append(st.StateText).Append(string.IsNullOrEmpty(st.ErrorText) ? "" : ", " + st.ErrorText).Append(NL);
            }
            any = false;
            foreach (DeviceAppState a in Apps)
            {
                if (!a.IsProblem) continue;
                if (!any) { b.Append(NL).Append("Apps with a problem:").Append(NL); any = true; }
                b.Append("  - ").Append(a.Name).Append(string.IsNullOrEmpty(a.Version) ? "" : " " + a.Version).Append(" (").Append(a.InstallStateText).Append(string.IsNullOrEmpty(a.ErrorText) ? "" : ", " + a.ErrorText).Append(")").Append(NL);
            }
            any = false;
            foreach (RemediationState r in Remediations)
            {
                if (!r.IsProblem) continue;
                if (!any) { b.Append(NL).Append("Remediations with a problem:").Append(NL); any = true; }
                b.Append("  - ").Append(r.Name).Append(" (").Append(r.DetectionText).Append(", ").Append(r.RemediationText).Append(")").Append(NL);
            }
            if (Problems.Count > 0)
            {
                b.Append(NL).Append("Not read:").Append(NL);
                foreach (string p in Problems) b.Append("  - ").Append(p).Append(NL);
            }
            return b.ToString();
        }

        static void Line(StringBuilder b, string label, string value)
        {
            if (!string.IsNullOrEmpty(value)) b.Append(label).Append(": ").Append(value).Append("\r\n");
        }
    }

    // A table of an Intune report (Schema and Values), read by column name.
    public sealed class ReportTable
    {
        public int Total;
        public List<Dictionary<string, string>> Rows = new List<Dictionary<string, string>>();

        public static ReportTable Parse(Dictionary<string, object> d)
        {
            ReportTable t = new ReportTable();
            if (d == null) return t;
            long? total = ImeJson.Long(ImeJson.Get(d, "TotalRowCount"));
            if (total.HasValue) t.Total = (int)Math.Min(total.Value, int.MaxValue);
            List<string> cols = new List<string>();
            List<object> schema = ImeJson.Get(d, "Schema") as List<object>;
            if (schema != null)
                foreach (object o in schema) cols.Add(IntuneDeviceInfo.S(o as Dictionary<string, object>, "Column"));
            List<object> values = ImeJson.Get(d, "Values") as List<object>;
            if (values == null) return t;
            foreach (object o in values)
            {
                List<object> row = o as List<object>;
                if (row == null) continue;
                Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < row.Count && i < cols.Count; i++)
                {
                    if (cols[i] == null || row[i] == null || r.ContainsKey(cols[i])) continue;
                    object v = row[i];
                    string s = v is double ? ((double)v).ToString("0.#########", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrEmpty(s)) r[cols[i]] = s;
                }
                t.Rows.Add(r);
            }
            return t;
        }

        public static string Get(Dictionary<string, string> row, string col)
        {
            string v;
            return row != null && row.TryGetValue(col, out v) ? v : null;
        }
    }

    // Request bodies and parsers for the one-device read. Only GUIDs go into a URL or a filter.
    public static class DeviceRequests
    {
        public const string SettingsReportPath = "/beta/deviceManagement/reports/getConfigurationSettingsReport";
        public const string AppReportPath = "/v1.0/deviceManagement/reports/microsoft.graph.retrieveDeviceAppInstallationStatusReport";
        public const int ReportPageSize = 50;

        // Optional permissions for the Entra groups of a device. They are not part of the normal sign-in: without them the groups show as
        // "not read". Delegated and read-only. GroupMember.Read.All is needed for the group names, and the account needs an Entra role
        // that can read devices (for example Directory Readers).
        public static readonly string[] GroupPermissions = { "Device.Read.All", "GroupMember.Read.All" };

        public const string FactsSelect = IntuneDeviceInfo.Select + ",userId,serialNumber,isEncrypted,joinType,deviceEnrollmentType,deviceRegistrationState,autopilotEnrolled,totalStorageSpaceInBytes,freeStorageSpaceInBytes";

        static string Id(string id)
        {
            return Names.IsGuid(id) ? id.Trim().Trim('{', '}').ToLowerInvariant() : null;
        }

        public static string FactsUrl(string intuneId)
        {
            string i = Id(intuneId);
            return i == null ? null : "/beta/deviceManagement/managedDevices/" + i + "?$select=" + FactsSelect;
        }

        public static string HardwareUrl(string intuneId)
        {
            string i = Id(intuneId);
            return i == null ? null : "/beta/deviceManagement/managedDevices/" + i + "?$select=hardwareInformation";
        }

        public static string ConfigStatesUrl(string intuneId)
        {
            string i = Id(intuneId);
            return i == null ? null : "/beta/deviceManagement/managedDevices/" + i + "/deviceConfigurationStates";
        }

        public static string ConfigStateUrl(string intuneId, string stateId)
        {
            string i = Id(intuneId);
            string s = Id(stateId);
            return i == null || s == null ? null : "/beta/deviceManagement/managedDevices/" + i + "/deviceConfigurationStates/" + s + "?$expand=settingStates";
        }

        public static string ComplianceUrl(string intuneId)
        {
            string i = Id(intuneId);
            return i == null ? null : "/beta/deviceManagement/managedDevices/" + i + "/deviceCompliancePolicyStates";
        }

        public static string ComplianceSettingsUrl(string intuneId, string stateId)
        {
            string i = Id(intuneId);
            string s = Id(stateId);
            return i == null || s == null ? null : "/beta/deviceManagement/managedDevices/" + i + "/deviceCompliancePolicyStates/" + s + "/settingStates";
        }

        public static string AppsUrl(string userId, string intuneId)
        {
            string u = Id(userId);
            string i = Id(intuneId);
            return u == null || i == null ? null : "/beta/users('" + u + "')/mobileAppIntentAndStates('" + i + "')";
        }

        public static string RemediationsUrl(string intuneId)
        {
            string i = Id(intuneId);
            return i == null ? null : "/beta/deviceManagement/managedDevices('" + i + "')/deviceHealthScriptStates";
        }

        public static string GroupsUrl(string entraDeviceId)
        {
            string e = Id(entraDeviceId);
            return e == null ? null : "/v1.0/devices(deviceId='" + e + "')/memberOf?$select=id,displayName,groupTypes";
        }

        // POST body of getConfigurationSettingsReport for one profile on one device. userId is added to the filter only when it is a GUID.
        public static string SettingsBody(string policyId, string intuneId, string userId, int skip, int top)
        {
            string p = Id(policyId);
            string d = Id(intuneId);
            if (p == null || d == null) return null;
            string u = Id(userId);
            if (u == "00000000-0000-0000-0000-000000000000") u = null;
            StringBuilder f = new StringBuilder("(PolicyId eq '" + p + "') and (DeviceId eq '" + d + "')");
            if (u != null) f.Append(" and (UserId eq '").Append(u).Append("')");
            return "{\"select\":[\"SettingName\",\"SettingStatus\",\"ErrorCode\",\"SettingId\",\"SettingInstanceId\"],\"filter\":" + Jsn.Quote(f.ToString())
                + ",\"skip\":" + skip.ToString(CultureInfo.InvariantCulture) + ",\"top\":" + top.ToString(CultureInfo.InvariantCulture) + ",\"search\":\"\"}";
        }

        // POST body of the app install status report for one app on one device.
        public static string AppBody(string appId, string intuneId)
        {
            string a = Id(appId);
            string d = Id(intuneId);
            if (a == null || d == null) return null;
            return "{\"select\":[\"DeviceName\",\"UserPrincipalName\",\"AppVersion\",\"InstallState\",\"InstallStateDetail\",\"LastModifiedDateTime\",\"DeviceId\",\"ErrorCode\",\"ApplicationId\",\"HexErrorCode\"],\"skip\":0,\"top\":"
                + ReportPageSize.ToString(CultureInfo.InvariantCulture) + ",\"filter\":" + Jsn.Quote("(ApplicationId eq '" + a + "') and (DeviceId eq '" + d + "')") + ",\"orderBy\":[]}";
        }

        // The text for an error code that may come as a number, a hex text or a description.
        public static string ErrorText(string code, string description)
        {
            long? v = code == null ? null : ImeCodes.Parse(code);
            string text = v.HasValue && v.Value != 0 ? ImeCodes.Format(v.Value) : null;
            if (!string.IsNullOrEmpty(description) && (text == null || text.IndexOf(": ", StringComparison.Ordinal) < 0))
                text = text == null ? Txt.Short(description, 240) : text + ": " + Txt.Short(description, 240);
            return text;
        }

        // The state of one setting or policy from a complianceStatus word, tolerating case.
        static string Word(string s)
        {
            return string.IsNullOrEmpty(s) ? "unknown" : char.ToLowerInvariant(s[0]) + s.Substring(1);
        }

        // "settingStates" of a deviceConfigurationState or a deviceCompliancePolicyState (an inline list or the answer list of the
        // settingStates call). Only the settings that are in error, in conflict or not compliant are kept.
        public static List<SettingResult> SettingStates(List<object> items, string ownProfileId, string ownProfileName)
        {
            List<SettingResult> l = new List<SettingResult>();
            if (items == null) return l;
            foreach (object o in items)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                string state = Word(IntuneDeviceInfo.S(d, "state"));
                if (!ComplianceStates.IsProblem(state)) continue;
                SettingResult s = new SettingResult();
                s.Id = IntuneDeviceInfo.S(d, "setting");
                s.Name = IntuneDeviceInfo.S(d, "settingName") ?? IntuneDeviceInfo.S(d, "instanceDisplayName") ?? s.Id;
                s.State = state;
                s.StateText = ComplianceStates.Text(state);
                s.CurrentValue = IntuneDeviceInfo.S(d, "currentValue");
                s.ErrorText = ErrorText(IntuneDeviceInfo.S(d, "errorCode"), IntuneDeviceInfo.S(d, "errorDescription"));
                List<object> sources = ImeJson.Get(d, "sources") as List<object>;
                if (sources != null)
                {
                    foreach (object so in sources)
                    {
                        Dictionary<string, object> sd = so as Dictionary<string, object>;
                        string name = IntuneDeviceInfo.S(sd, "displayName");
                        string id = IntuneDeviceInfo.S(sd, "id");
                        if (name == null) continue;
                        bool own = (id != null && ownProfileId != null && string.Equals(id.Trim('{', '}'), ownProfileId.Trim('{', '}'), StringComparison.OrdinalIgnoreCase))
                            || (ownProfileName != null && string.Equals(name, ownProfileName, StringComparison.OrdinalIgnoreCase));
                        if (!own && !s.OtherProfiles.Contains(name)) s.OtherProfiles.Add(name);
                    }
                }
                if (s.Name != null) l.Add(s);
            }
            return l;
        }

        // The rows of getConfigurationSettingsReport: SettingName, SettingStatus (1 not applicable, 2 succeeded, 5 error, 6 conflict), ErrorCode.
        public static List<SettingResult> SettingsFromReport(ReportTable t)
        {
            List<SettingResult> l = new List<SettingResult>();
            foreach (Dictionary<string, string> row in t.Rows)
            {
                string name = ReportTable.Get(row, "SettingName");
                if (name == null) continue;
                int code;
                string st = ReportTable.Get(row, "SettingStatus");
                string state = st != null && int.TryParse(st, NumberStyles.Integer, CultureInfo.InvariantCulture, out code) ? ComplianceStates.FromReportCode(code) : "unknown";
                if (!ComplianceStates.IsProblem(state)) continue;
                SettingResult s = new SettingResult();
                s.Name = name;
                s.Id = ReportTable.Get(row, "SettingId");
                s.State = state;
                s.StateText = ComplianceStates.Text(state);
                s.ErrorText = ErrorText(ReportTable.Get(row, "ErrorCode"), null);
                l.Add(s);
            }
            return l;
        }

        public static List<CompliancePolicyState> CompliancePolicies(Dictionary<string, object> answer)
        {
            List<CompliancePolicyState> l = new List<CompliancePolicyState>();
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return l;
            foreach (object o in v)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                string name = IntuneDeviceInfo.S(d, "displayName");
                if (d == null || name == null) continue;
                CompliancePolicyState c = new CompliancePolicyState();
                c.Id = IntuneDeviceInfo.S(d, "id");
                c.Name = name;
                c.State = Word(IntuneDeviceInfo.S(d, "state"));
                c.StateText = ComplianceStates.Text(c.State);
                c.Platform = IntuneDeviceInfo.S(d, "platformType");
                long? sc = ImeJson.Long(ImeJson.Get(d, "settingCount"));
                c.SettingCount = sc.HasValue ? (int)Math.Max(0, Math.Min(sc.Value, int.MaxValue)) : 0;
                long? ver = ImeJson.Long(ImeJson.Get(d, "version"));
                c.Version = ver.HasValue ? (int)Math.Max(0, Math.Min(ver.Value, int.MaxValue)) : 0;
                c.User = IntuneDeviceInfo.S(d, "userPrincipalName");
                c.Settings = SettingStates(ImeJson.Get(d, "settingStates") as List<object>, null, null);
                l.Add(c);
            }
            return l;
        }

        // The answer of managedDevices('{id}')/deviceHealthScriptStates. A script name that Intune does not give is looked up in names.
        public static List<RemediationState> Remediations(Dictionary<string, object> answer, Dictionary<string, string> names)
        {
            List<RemediationState> l = new List<RemediationState>();
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return l;
            foreach (object o in v)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                if (d == null) continue;
                RemediationState r = new RemediationState();
                r.PolicyId = IntuneDeviceInfo.S(d, "policyId");
                r.Name = IntuneDeviceInfo.S(d, "policyName");
                if (r.Name == null && names != null)
                {
                    string key = IdKey.Normalize(r.PolicyId);
                    string n;
                    if (key != null && names.TryGetValue(key, out n) && !NameCache.IsDeleted(n)) r.Name = n;
                }
                if (r.Name == null) r.Name = r.PolicyId == null ? "Unnamed remediation" : "Remediation " + IdKey.Short(r.PolicyId);
                r.Detection = Word(IntuneDeviceInfo.S(d, "detectionState"));
                r.DetectionText = RemediationState.DetectionWord(r.Detection);
                r.Remediation = Word(IntuneDeviceInfo.S(d, "remediationState"));
                r.RemediationText = RemediationState.RemediationWord(r.Remediation);
                r.PreOutput = Out(d, "preRemediationDetectionScriptOutput");
                r.PreError = Out(d, "preRemediationDetectionScriptError");
                r.RemediationError = Out(d, "remediationScriptError");
                r.PostOutput = Out(d, "postRemediationDetectionScriptOutput");
                r.PostError = Out(d, "postRemediationDetectionScriptError");
                r.LastRun = IntuneDeviceInfo.Date(IntuneDeviceInfo.S(d, "lastStateUpdateDateTime"));
                r.NextRun = IntuneDeviceInfo.Date(IntuneDeviceInfo.S(d, "expectedStateUpdateDateTime"));
                l.Add(r);
            }
            return l;
        }

        // Script output can be long. It is shortened, never JSON-parsed.
        static string Out(Dictionary<string, object> d, string key)
        {
            string s = IntuneDeviceInfo.S(d, key);
            return s == null ? null : Txt.Short(s.Trim(), 1000);
        }

        // The answer of users('{id}')/mobileAppIntentAndStates('{device}'): one object, or a list of them.
        public static List<DeviceAppState> Apps(Dictionary<string, object> answer)
        {
            List<DeviceAppState> l = new List<DeviceAppState>();
            if (answer == null) return l;
            List<Dictionary<string, object>> holders = new List<Dictionary<string, object>>();
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v != null) { foreach (object o in v) { Dictionary<string, object> h = o as Dictionary<string, object>; if (h != null) holders.Add(h); } }
            else holders.Add(answer);
            foreach (Dictionary<string, object> h in holders)
            {
                List<object> apps = ImeJson.Get(h, "mobileAppList") as List<object>;
                if (apps == null) continue;
                foreach (object o in apps)
                {
                    Dictionary<string, object> d = o as Dictionary<string, object>;
                    if (d == null) continue;
                    string id = IntuneDeviceInfo.S(d, "applicationId");
                    string name = IntuneDeviceInfo.S(d, "displayName");
                    if (id == null && name == null) continue;
                    DeviceAppState a = new DeviceAppState();
                    a.AppId = id;
                    a.Name = name ?? "App " + IdKey.Short(id);
                    a.Version = IntuneDeviceInfo.S(d, "displayVersion");
                    a.Intent = IntuneDeviceInfo.S(d, "mobileAppIntent");
                    a.InstallState = Word(IntuneDeviceInfo.S(d, "installState"));
                    a.InstallStateText = DeviceAppState.StateText(a.InstallState);
                    l.Add(a);
                }
            }
            return l;
        }

        // Adds the error code, detail and time of one app from a row of the install status report.
        public static bool ApplyAppReport(DeviceAppState a, ReportTable t)
        {
            if (a == null || t == null || t.Rows.Count == 0) return false;
            Dictionary<string, string> row = t.Rows[0];
            string hex = ReportTable.Get(row, "HexErrorCode");
            string code = ReportTable.Get(row, "ErrorCode");
            a.ErrorText = ErrorText(hex ?? code, null) ?? ErrorText(code, null);
            string detail = ReportTable.Get(row, "InstallStateDetail");
            if (detail != null && detail != "0") a.Detail = Txt.SplitCamel(detail);
            DateTime when = IntuneDeviceInfo.Date(ReportTable.Get(row, "LastModifiedDateTime"));
            if (when != DateTime.MinValue) a.LastChange = when;
            return true;
        }

        // The groups of memberOf: only groups. A group without a name (the app may not read group names) is kept by its ID.
        public static void Groups(Dictionary<string, object> answer, List<DeviceGroup> into, ref int unnamed)
        {
            List<object> v = ImeJson.Get(answer, "value") as List<object>;
            if (v == null) return;
            foreach (object o in v)
            {
                Dictionary<string, object> d = o as Dictionary<string, object>;
                string type = IntuneDeviceInfo.S(d, "@odata.type");
                if (d == null || (type != null && type.IndexOf("group", StringComparison.OrdinalIgnoreCase) < 0)) continue;
                DeviceGroup g = new DeviceGroup();
                g.Id = IntuneDeviceInfo.S(d, "id");
                g.Name = IntuneDeviceInfo.S(d, "displayName");
                if (g.Name == null) { unnamed++; g.Name = "Group " + IdKey.Short(g.Id); }
                List<object> types = ImeJson.Get(d, "groupTypes") as List<object>;
                if (types != null) foreach (object t in types) if (string.Equals(Convert.ToString(t, CultureInfo.InvariantCulture), "DynamicMembership", StringComparison.OrdinalIgnoreCase)) g.Dynamic = true;
                into.Add(g);
            }
        }
    }

    public sealed class DeviceReadOptions
    {
        // Read the Entra groups of the device. Skipped quietly when the permission is missing.
        public bool Groups;
        // IDs of apps, scripts and remediations with names (NameCache), for a remediation without a policy name.
        public Dictionary<string, string> Names;
        // At most this many profiles in error or conflict get their settings read, and this many failed apps their error code.
        public int MaxProblemProfiles = 10;
        public int MaxFailedApps = 15;
        public int MaxCompliancePolicySettings = 10;
    }

    // Reads one device through IGraphApi. Each part is read in turn and may fail alone: it is then reported as one plain sentence.
    public static class RemoteIntuneReader
    {
        const int MaxPages = 40;

        sealed class Run
        {
            public RemoteIntuneDevice Dev;
            public IGraphApi Api;
            public WaitHandle Cancel;
            public Action<string> Progress;
            public bool Busy;
        }

        public static RemoteIntuneDevice Read(IGraphApi api, string intuneDeviceId, DeviceReadOptions options, Action<string> progress, WaitHandle cancel)
        {
            DeviceReadOptions o = options ?? new DeviceReadOptions();
            Run run = new Run();
            run.Api = api;
            run.Cancel = cancel;
            run.Progress = progress;
            run.Dev = new RemoteIntuneDevice();
            run.Dev.ReadUtc = DateTime.UtcNow;
            run.Dev.IntuneDeviceId = Names.IsGuid(intuneDeviceId) ? intuneDeviceId.Trim().Trim('{', '}').ToLowerInvariant() : null;
            RemoteIntuneDevice dev = run.Dev;
            if (dev.IntuneDeviceId == null)
            {
                dev.Problems.Add("This is not an Intune device ID.");
                dev.Details.Add("Invalid device ID.");
                return dev;
            }
            string id = dev.IntuneDeviceId;

            Part(run, DeviceParts.Facts, delegate ()
            {
                GraphReply r = api.Get(DeviceRequests.FactsUrl(id));
                IntuneReader.Fail(r, "the Intune device", "DeviceManagementManagedDevices.Read.All");
                dev.Facts = DeviceRow.FromJson(r.Json);
                if (dev.Facts == null) throw new GraphException("This device was not found in Intune.");
            });
            if (dev.Facts == null)
            {
                // Without the device nothing else can be read.
                if (dev.Problems.Count == 0) dev.Problems.Add("This device was not found in Intune.");
                return dev;
            }

            Part(run, DeviceParts.Hardware, delegate ()
            {
                GraphReply r = api.Get(DeviceRequests.HardwareUrl(id));
                IntuneReader.Fail(r, "the hardware of this device", "DeviceManagementManagedDevices.Read.All");
                HardwareFacts h = HardwareFacts.FromJson(r.Json);
                dev.Hardware = h != null && !h.IsEmpty ? h : null;
            });

            Part(run, DeviceParts.Profiles, delegate () { ReadProfiles(run, id, o); });
            Part(run, DeviceParts.Compliance, delegate () { ReadCompliance(run, id, o); });
            Part(run, DeviceParts.Apps, delegate () { ReadApps(run, id, o); });
            Part(run, DeviceParts.Remediations, delegate ()
            {
                string url = DeviceRequests.RemediationsUrl(id);
                for (int page = 0; page < MaxPages && url != null; page++)
                {
                    Check(cancel);
                    GraphReply r = api.Get(url);
                    IntuneReader.Fail(r, "the remediations of this device", "DeviceManagementManagedDevices.Read.All");
                    dev.Remediations.AddRange(DeviceRequests.Remediations(r.Json, o.Names));
                    url = ProfileParser.Next(r.Json);
                }
            });

            // Platform scripts have no per-device list in Graph: Intune lists the run states of each script. One call for each script
            // would be too much for a quick look, so they are left out.
            dev.ScriptsNote = "Platform scripts are not shown per device: Intune lists their results for each script, not for each device.";
            dev.Parts.Add(new ReadPart { Name = DeviceParts.Scripts, Read = false, Note = dev.ScriptsNote });

            if (o.Groups) ReadGroups(run, dev.Facts.EntraDeviceId);
            else dev.GroupsNote = "Groups were not asked for.";

            dev.SortProblemsFirst();
            return dev;
        }

        static void Check(WaitHandle cancel)
        {
            if (cancel != null && cancel.WaitOne(0)) throw new OperationCanceledException();
        }

        static void Pause(WaitHandle cancel)
        {
            if (IntuneReader.PauseMs <= 0) return;
            if (cancel != null) { if (cancel.WaitOne(IntuneReader.PauseMs)) throw new OperationCanceledException(); }
            else Thread.Sleep(IntuneReader.PauseMs);
        }

        static void AddProblem(RemoteIntuneDevice dev, Exception ex)
        {
            string text = GraphErrors.Sentence(ex);
            if (!dev.Problems.Contains(text)) dev.Problems.Add(text);
            GraphException ge = ex as GraphException;
            dev.Details.Add(ge != null && ge.Technical != null ? ge.Technical : ex.Message);
        }

        static void Part(Run run, string name, Action body)
        {
            if (run.Progress != null) run.Progress(name);
            Check(run.Cancel);
            ReadPart part = new ReadPart();
            part.Name = name;
            run.Dev.Parts.Add(part);
            if (run.Busy)
            {
                part.Note = "Not read because Intune is busy. Try again in a minute.";
                if (!run.Dev.Problems.Contains(part.Note)) run.Dev.Problems.Add(part.Note);
                return;
            }
            try
            {
                body();
                part.Read = true;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                GraphException ge = ex as GraphException;
                if (ge != null && ge.Throttled) run.Busy = true;
                part.Note = GraphErrors.Sentence(ex);
                AddProblem(run.Dev, ex);
            }
            Pause(run.Cancel);
        }

        // Profiles: the report the Intune portal uses, the states of template profiles, then the settings in error or conflict.
        static void ReadProfiles(Run run, string id, DeviceReadOptions o)
        {
            RemoteIntuneDevice dev = run.Dev;
            IGraphApi api = run.Api;
            List<ReportRow> rows = new List<ReportRow>();
            Exception reportFailure = null;
            try
            {
                int skip = 0;
                for (int page = 0; page < MaxPages; page++)
                {
                    Check(run.Cancel);
                    if (page > 0) Pause(run.Cancel);
                    GraphReply r = api.Post(IntuneReport.Path, IntuneReport.Body(id, skip, IntuneReport.PageSize));
                    IntuneReader.Fail(r, "the profiles of this device", "DeviceManagementConfiguration.Read.All");
                    ReportPage p = IntuneReport.Parse(r.Json);
                    rows.AddRange(p.Rows);
                    skip += IntuneReport.PageSize;
                    if (p.Rows.Count == 0 || (p.Total > 0 && rows.Count >= p.Total) || (p.Total == 0 && p.Rows.Count < IntuneReport.PageSize)) break;
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { reportFailure = ex; }
            List<IntuneProfile> profiles = IntuneReport.ToProfiles(rows);
            Dictionary<string, string> userIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (ReportRow r in rows)
                if (!string.IsNullOrEmpty(r.UserId) && !string.IsNullOrEmpty(r.PolicyId) && IdKey.Normalize(r.UserId) != "00000000-0000-0000-0000-000000000000" && !userIds.ContainsKey(r.PolicyId.Trim('{', '}')))
                    userIds[r.PolicyId.Trim('{', '}')] = r.UserId;

            // Template profiles come from the states of the device. The state of a profile also gives the ID to ask for its settings.
            Dictionary<string, Dictionary<string, object>> states = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
            Exception statesFailure = null;
            try
            {
                string url = DeviceRequests.ConfigStatesUrl(id);
                for (int page = 0; page < MaxPages && url != null; page++)
                {
                    Check(run.Cancel);
                    GraphReply r = api.Get(url);
                    IntuneReader.Fail(r, "the profile states", "DeviceManagementManagedDevices.Read.All");
                    IntuneReport.MergeStates(profiles, r.Json);
                    List<object> v = ImeJson.Get(r.Json, "value") as List<object>;
                    if (v != null)
                        foreach (object so in v)
                        {
                            Dictionary<string, object> sd = so as Dictionary<string, object>;
                            string n = IntuneDeviceInfo.S(sd, "displayName");
                            if (n != null && !states.ContainsKey(n)) states[n] = sd;
                        }
                    url = ProfileParser.Next(r.Json);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { statesFailure = ex; }

            foreach (IntuneProfile p in profiles)
            {
                DeviceProfileState s = new DeviceProfileState();
                s.Id = p.Id;
                s.Name = p.Name;
                s.Kind = p.Kind;
                s.State = p.State;
                s.StateText = p.StateText;
                s.LastReport = p.LastReport;
                s.User = p.User;
                s.BaseType = p.BaseType;
                string uid;
                if (p.Id != null && userIds.TryGetValue(p.Id, out uid)) s.UserId = uid;
                Dictionary<string, object> st;
                if (p.Name != null && states.TryGetValue(p.Name, out st)) s.StateId = IntuneDeviceInfo.S(st, "id");
                dev.Profiles.Add(s);
            }

            // The settings of the profiles in error or conflict, worst first, a limited number.
            List<DeviceProfileState> problems = new List<DeviceProfileState>();
            foreach (DeviceProfileState p in dev.Profiles) if (p.IsProblem) problems.Add(p);
            problems.Sort(delegate (DeviceProfileState a, DeviceProfileState b)
            {
                int c = ProfileStates.Rank(a.State).CompareTo(ProfileStates.Rank(b.State));
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            int done = 0;
            bool busy = false;
            foreach (DeviceProfileState p in problems)
            {
                if (done >= o.MaxProblemProfiles) { p.SettingsNote = "The settings of this profile were not read (only the first " + o.MaxProblemProfiles + " profiles with problems are read)."; continue; }
                if (busy) { p.SettingsNote = "The settings of this profile were not read because Intune is busy."; continue; }
                done++;
                Pause(run.Cancel);
                try { ReadProfileSettings(run, id, p, states); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    GraphException ge = ex as GraphException;
                    if (ge != null && ge.Throttled) busy = true;
                    p.SettingsNote = GraphErrors.Sentence(ex);
                    AddProblem(dev, ex);
                }
            }

            if (reportFailure != null) throw reportFailure;
            if (statesFailure != null) throw statesFailure;
        }

        static void ReadProfileSettings(Run run, string id, DeviceProfileState p, Dictionary<string, Dictionary<string, object>> states)
        {
            IGraphApi api = run.Api;
            // The report gives the setting, its state and the error code.
            string body = DeviceRequests.SettingsBody(p.Id, id, p.UserId, 0, DeviceRequests.ReportPageSize);
            Exception reportFailure = null;
            if (body != null)
            {
                try
                {
                    int skip = 0;
                    int total = 0;
                    for (int page = 0; page < MaxPages; page++)
                    {
                        Check(run.Cancel);
                        if (page > 0) Pause(run.Cancel);
                        GraphReply r = api.Post(DeviceRequests.SettingsReportPath, DeviceRequests.SettingsBody(p.Id, id, p.UserId, skip, DeviceRequests.ReportPageSize));
                        IntuneReader.Fail(r, "the settings of " + p.Name, "DeviceManagementConfiguration.Read.All");
                        ReportTable t = ReportTable.Parse(r.Json);
                        p.Settings.AddRange(DeviceRequests.SettingsFromReport(t));
                        total += t.Rows.Count;
                        skip += DeviceRequests.ReportPageSize;
                        if (t.Rows.Count == 0 || (t.Total > 0 && total >= t.Total) || (t.Total == 0 && t.Rows.Count < DeviceRequests.ReportPageSize)) break;
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { reportFailure = ex; }
            }

            // The state of the profile on the device names the other profile of a conflict.
            if (p.StateId != null)
            {
                try
                {
                    Dictionary<string, object> st = null;
                    Dictionary<string, object> listed;
                    if (p.Name != null && states.TryGetValue(p.Name, out listed) && ImeJson.Get(listed, "settingStates") is List<object>) st = listed;
                    if (st == null)
                    {
                        string url = DeviceRequests.ConfigStateUrl(id, p.StateId);
                        if (url != null)
                        {
                            Pause(run.Cancel);
                            GraphReply r = api.Get(url);
                            IntuneReader.Fail(r, "the setting states of " + p.Name, "DeviceManagementManagedDevices.Read.All");
                            st = r.Json;
                        }
                    }
                    List<SettingResult> fromState = DeviceRequests.SettingStates(st == null ? null : ImeJson.Get(st, "settingStates") as List<object>, p.Id, p.Name);
                    MergeSettings(p.Settings, fromState);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    // The report is the main source. The state only adds the other profile of a conflict.
                    if (p.Settings.Count == 0 && reportFailure == null) reportFailure = ex;
                }
            }

            if (reportFailure != null && p.Settings.Count == 0) throw reportFailure;
            if (p.Settings.Count == 0) p.SettingsNote = "Intune did not list a setting in error or conflict for this profile.";
        }

        // Settings of the report and of the state are the same settings when the name is the same. The state adds the other profiles.
        static void MergeSettings(List<SettingResult> into, List<SettingResult> more)
        {
            foreach (SettingResult m in more)
            {
                SettingResult have = null;
                foreach (SettingResult s in into)
                    if (SameSetting(s, m)) { have = s; break; }
                if (have == null) { into.Add(m); continue; }
                foreach (string other in m.OtherProfiles) if (!have.OtherProfiles.Contains(other)) have.OtherProfiles.Add(other);
                if (string.IsNullOrEmpty(have.ErrorText)) have.ErrorText = m.ErrorText;
                if (string.IsNullOrEmpty(have.CurrentValue)) have.CurrentValue = m.CurrentValue;
            }
        }

        static bool SameSetting(SettingResult a, SettingResult b)
        {
            return string.Equals(Norm(a.Name), Norm(b.Name), StringComparison.OrdinalIgnoreCase);
        }

        // The report writes "Area > Name (Device)", the state "Name". Compare the last part without the scope.
        static string Norm(string name)
        {
            if (name == null) return "";
            string n = name;
            int gt = n.LastIndexOf(" > ", StringComparison.Ordinal);
            if (gt >= 0) n = n.Substring(gt + 3);
            n = n.Trim();
            if (n.EndsWith("(Device)", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 8).Trim();
            else if (n.EndsWith("(User)", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 6).Trim();
            return n;
        }

        static void ReadCompliance(Run run, string id, DeviceReadOptions o)
        {
            RemoteIntuneDevice dev = run.Dev;
            string url = DeviceRequests.ComplianceUrl(id);
            for (int page = 0; page < MaxPages && url != null; page++)
            {
                Check(run.Cancel);
                GraphReply r = run.Api.Get(url);
                IntuneReader.Fail(r, "the compliance policies of this device", "DeviceManagementManagedDevices.Read.All");
                dev.Compliance.AddRange(DeviceRequests.CompliancePolicies(r.Json));
                url = ProfileParser.Next(r.Json);
            }
            int asked = 0;
            bool failed = false;
            foreach (CompliancePolicyState c in dev.Compliance)
            {
                if (!c.IsProblem || c.Settings.Count > 0) continue;
                if (failed || asked >= o.MaxCompliancePolicySettings) { c.SettingsNote = "The settings of this policy were not read."; continue; }
                string su = DeviceRequests.ComplianceSettingsUrl(id, c.Id);
                if (su == null) continue;
                asked++;
                Pause(run.Cancel);
                try
                {
                    string next = su;
                    for (int page = 0; page < MaxPages && next != null; page++)
                    {
                        Check(run.Cancel);
                        GraphReply r = run.Api.Get(next);
                        IntuneReader.Fail(r, "the settings of " + c.Name, "DeviceManagementManagedDevices.Read.All");
                        c.Settings.AddRange(DeviceRequests.SettingStates(ImeJson.Get(r.Json, "value") as List<object>, null, null));
                        next = ProfileParser.Next(r.Json);
                    }
                    if (c.Settings.Count == 0) c.SettingsNote = "Intune did not list a setting that is not met for this policy.";
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    // The list of policies was read; only the detail failed. Say it once and stop asking.
                    failed = true;
                    c.SettingsNote = GraphErrors.Sentence(ex);
                    AddProblem(dev, ex);
                }
            }
        }

        static void ReadApps(Run run, string id, DeviceReadOptions o)
        {
            RemoteIntuneDevice dev = run.Dev;
            string userId = dev.Facts == null ? null : dev.Facts.UserId;
            string url = DeviceRequests.AppsUrl(userId, id);
            if (url == null) throw new GraphException("This device has no primary user in Intune, so its apps cannot be listed here.");
            GraphReply r = run.Api.Get(url);
            IntuneReader.Fail(r, "the apps of this device", "DeviceManagementManagedDevices.Read.All");
            dev.Apps.AddRange(DeviceRequests.Apps(r.Json));

            // The error code of a failed app: the install status report of the app, asked for this device. Best effort.
            int asked = 0;
            foreach (DeviceAppState a in dev.Apps)
            {
                if (!a.IsProblem || a.AppId == null) continue;
                if (asked >= o.MaxFailedApps) break;
                string body = DeviceRequests.AppBody(a.AppId, id);
                if (body == null) continue;
                asked++;
                Pause(run.Cancel);
                try
                {
                    GraphReply rr = run.Api.Post(DeviceRequests.AppReportPath, body);
                    IntuneReader.Fail(rr, "the error code of " + a.Name, "DeviceManagementApps.Read.All");
                    DeviceRequests.ApplyAppReport(a, ReportTable.Parse(rr.Json));
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    // If one call fails the others will too: stop, and say it once.
                    AddProblem(dev, new GraphException("The error codes of failed apps could not be read. " + GraphErrors.Sentence(ex), 0, ex.Message));
                    break;
                }
            }
        }

        // Groups of the device in Entra. Never a problem: without the permission it says so and goes on.
        static void ReadGroups(Run run, string entraDeviceId)
        {
            RemoteIntuneDevice dev = run.Dev;
            if (run.Progress != null) run.Progress(DeviceParts.Groups);
            Check(run.Cancel);
            string url = DeviceRequests.GroupsUrl(entraDeviceId);
            if (url == null) { dev.GroupsNote = "Groups were not read: the device has no Entra device ID in Intune."; return; }
            int unnamed = 0;
            try
            {
                for (int page = 0; page < MaxPages && url != null; page++)
                {
                    Check(run.Cancel);
                    GraphReply r = run.Api.Get(url);
                    if (r.Status == 403 || r.Status == 401)
                    {
                        dev.Groups.Clear();
                        dev.GroupsRead = false;
                        dev.GroupsNote = "Groups not read: the sign-in has no permission for them. They need Device.Read.All and GroupMember.Read.All, and an Entra role such as Directory Readers.";
                        return;
                    }
                    IntuneReader.Fail(r, "the groups of this device", "Device.Read.All");
                    DeviceRequests.Groups(r.Json, dev.Groups, ref unnamed);
                    url = ProfileParser.Next(r.Json);
                }
                dev.GroupsRead = true;
                if (unnamed > 0) dev.GroupsNote = unnamed + (unnamed == 1 ? " group" : " groups") + " could not be named. Reading group names needs GroupMember.Read.All.";
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                dev.GroupsRead = false;
                dev.GroupsNote = "Groups not read. " + GraphErrors.Sentence(ex);
            }
        }
    }
}
