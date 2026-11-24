namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Runtime.Serialization;

    // Intune's view of this device, from GET /beta/deviceManagement/managedDevices. DateTime.MinValue means not known.
    [DataContract]
    public sealed class IntuneDeviceInfo
    {
        [DataMember] public string Id;
        [DataMember] public string DeviceName;
        [DataMember] public string ComplianceState;
        [DataMember] public DateTime LastSyncUtc;
        [DataMember] public string PrimaryUser;
        [DataMember] public string PrimaryUserName;
        [DataMember] public string ManagementAgent;
        [DataMember] public string Ownership;
        [DataMember] public DateTime EnrolledUtc;
        [DataMember] public string OsVersion;
        [DataMember] public string OperatingSystem;
        [DataMember] public string Manufacturer;
        [DataMember] public string Model;
        [DataMember] public string EntraDeviceId;

        public const string Select = "id,deviceName,complianceState,lastSyncDateTime,userPrincipalName,userDisplayName,managementAgent,managedDeviceOwnerType,enrolledDateTime,osVersion,operatingSystem,manufacturer,model,azureADDeviceId";

        // Valid IDs only go into a request, so an ID read from a snapshot cannot change the filter.
        public static string ByIdUrl(string intuneDeviceId)
        {
            if (!Names.IsGuid(intuneDeviceId)) return null;
            return "/beta/deviceManagement/managedDevices/" + intuneDeviceId.Trim().Trim('{', '}') + "?$select=" + Select;
        }

        public static string ByEntraIdUrl(string entraDeviceId)
        {
            if (!Names.IsGuid(entraDeviceId)) return null;
            return "/beta/deviceManagement/managedDevices?$filter=azureADDeviceId%20eq%20'" + entraDeviceId.Trim().Trim('{', '}') + "'&$select=" + Select;
        }

        public static IntuneDeviceInfo FromJson(Dictionary<string, object> d)
        {
            if (d == null || string.IsNullOrEmpty(S(d, "id"))) return null;
            IntuneDeviceInfo i = new IntuneDeviceInfo();
            i.Id = S(d, "id");
            i.DeviceName = S(d, "deviceName");
            i.ComplianceState = S(d, "complianceState");
            i.LastSyncUtc = Date(S(d, "lastSyncDateTime"));
            i.PrimaryUser = S(d, "userPrincipalName");
            i.PrimaryUserName = S(d, "userDisplayName");
            i.ManagementAgent = S(d, "managementAgent");
            i.Ownership = S(d, "managedDeviceOwnerType");
            i.EnrolledUtc = Date(S(d, "enrolledDateTime"));
            i.OsVersion = S(d, "osVersion");
            i.OperatingSystem = S(d, "operatingSystem");
            i.Manufacturer = S(d, "manufacturer");
            i.Model = S(d, "model");
            i.EntraDeviceId = S(d, "azureADDeviceId");
            return i;
        }

        // The first device of a list answer, or null.
        public static IntuneDeviceInfo FromList(Dictionary<string, object> d)
        {
            List<object> v = ImeJson.Get(d, "value") as List<object>;
            if (v == null) return null;
            foreach (object o in v)
            {
                IntuneDeviceInfo i = FromJson(o as Dictionary<string, object>);
                if (i != null) return i;
            }
            return null;
        }

        public static string S(Dictionary<string, object> d, string key)
        {
            object v = ImeJson.Get(d, key);
            if (v == null) return null;
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            return s.Length == 0 ? null : s;
        }

        public static DateTime Date(string s)
        {
            DateTime t;
            if (string.IsNullOrEmpty(s) || !DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out t)) return DateTime.MinValue;
            // Graph writes 0001-01-01 for "never".
            return t.Year <= 1601 ? DateTime.MinValue : t;
        }

        public string ComplianceText
        {
            get
            {
                switch ((ComplianceState ?? "").ToLowerInvariant())
                {
                    case "compliant": return "Compliant";
                    case "noncompliant": return "Not compliant";
                    case "ingraceperiod": return "In grace period";
                    case "conflict": return "Conflict";
                    case "error": return "Error";
                    case "configmanager": return "Managed by Configuration Manager";
                    case "unknown": return "Unknown";
                    default: return string.IsNullOrEmpty(ComplianceState) ? null : Txt.SplitCamel(ComplianceState);
                }
            }
        }

        public string OwnershipText
        {
            get
            {
                if (string.IsNullOrEmpty(Ownership)) return null;
                return char.ToUpperInvariant(Ownership[0]) + Ownership.Substring(1);
            }
        }

        public string AgentText
        {
            get
            {
                switch ((ManagementAgent ?? "").ToLowerInvariant())
                {
                    case "mdm": return "Intune (MDM)";
                    case "eas": return "Exchange ActiveSync";
                    case "easmdm": return "Exchange ActiveSync and MDM";
                    case "intuneclient": return "Intune client";
                    case "easintuneclient": return "Exchange ActiveSync and Intune client";
                    case "configurationmanagerclient": return "Configuration Manager client";
                    case "configurationmanagerclientmdm": return "Co-managed (Configuration Manager and Intune)";
                    case "configurationmanagerclientmdmeas": return "Co-managed (Configuration Manager, Intune and Exchange ActiveSync)";
                    case "unknown": return "Unknown";
                    case "jamf": return "Jamf";
                    case "googlecloudydevicepolicycontroller": return "Google";
                    case "microsoft365managedmdm": return "Microsoft 365 managed (MDM)";
                    case "msstorefordbusiness": return "Microsoft Store for Business";
                    default: return string.IsNullOrEmpty(ManagementAgent) ? null : Txt.SplitCamel(ManagementAgent);
                }
            }
        }

        // The lines for the Device tab, in the group "Intune (Graph)".
        public List<InfoItem> ToItems()
        {
            const string G = "Intune (Graph)";
            List<InfoItem> l = new List<InfoItem>();
            Add(l, G, "Device name in Intune", DeviceName);
            Add(l, G, "Compliance", ComplianceText);
            if (LastSyncUtc != DateTime.MinValue) Add(l, G, "Last check-in (Intune)", LastSyncUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            Add(l, G, "Primary user", string.IsNullOrEmpty(PrimaryUserName) ? PrimaryUser : string.IsNullOrEmpty(PrimaryUser) ? PrimaryUserName : PrimaryUserName + " (" + PrimaryUser + ")");
            Add(l, G, "Management agent", AgentText);
            Add(l, G, "Ownership", OwnershipText);
            if (EnrolledUtc != DateTime.MinValue) Add(l, G, "Enrolled", EnrolledUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            Add(l, G, "OS version (Intune)", string.IsNullOrEmpty(OsVersion) ? null : (string.IsNullOrEmpty(OperatingSystem) ? "" : OperatingSystem + " ") + OsVersion);
            Add(l, G, "Hardware", string.IsNullOrEmpty(Manufacturer) && string.IsNullOrEmpty(Model) ? null : ((Manufacturer ?? "") + " " + (Model ?? "")).Trim());
            Add(l, G, "Intune device ID", Id);
            return l;
        }

        static void Add(List<InfoItem> l, string g, string label, string value)
        {
            if (!string.IsNullOrEmpty(value)) l.Add(new InfoItem(g, label, value));
        }
    }
}
