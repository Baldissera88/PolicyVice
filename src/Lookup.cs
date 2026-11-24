namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    // Look up a setting in the built-in Policy CSP catalog: what it is, its values, its Group Policy counterpart and whether this device has it.
    public static class Lookup
    {
        public const int MaxResults = 50;

        // The labelled lines for one catalog entry. Empty values are left out.
        public static List<KeyValuePair<string, string>> Fields(CspEntry e)
        {
            List<KeyValuePair<string, string>> l = new List<KeyValuePair<string, string>>();
            if (e == null) return l;
            Add(l, "Name", e.Area + "/" + e.Name);
            Add(l, "Friendly name", e.FriendlyName);
            Add(l, "Scope", e.Scope);
            Add(l, "CSP URI", Uris(e));
            Add(l, "Format", e.Format);
            Add(l, "Default", e.Default);
            Add(l, "Range", e.Range);
            if (e.ValueOrder != null && e.ValueOrder.Count > 0)
            {
                StringBuilder v = new StringBuilder();
                foreach (string k in e.ValueOrder)
                {
                    string m;
                    e.Values.TryGetValue(k, out m);
                    if (v.Length > 0) v.Append('\n');
                    v.Append(k);
                    if (!string.IsNullOrEmpty(m)) v.Append("  ").Append(m.Trim());
                }
                Add(l, "Values", v.ToString());
            }
            Add(l, "Group Policy", string.IsNullOrEmpty(e.GpPath) ? null : e.GpPath + (string.IsNullOrEmpty(e.GpLocation) ? "" : " (" + e.GpLocation + ")"));
            Add(l, "Group Policy element", e.GpElement);
            Add(l, "ADMX policy", string.IsNullOrEmpty(e.AdmxPolicy) ? null : string.IsNullOrEmpty(e.AdmxFile) ? e.AdmxPolicy : e.AdmxFile + ": " + e.AdmxPolicy);
            Add(l, "Registry", string.IsNullOrEmpty(e.GpKey) ? null : e.GpKey + (string.IsNullOrEmpty(e.GpValueName) ? "" : "\\" + e.GpValueName));
            Add(l, "Description", e.Description == null ? null : e.Description.Trim());
            return l;
        }

        static void Add(List<KeyValuePair<string, string>> l, string label, string value)
        {
            if (!string.IsNullOrEmpty(value)) l.Add(new KeyValuePair<string, string>(label, value));
        }

        // The full URI for each scope the setting has.
        public static string Uris(CspEntry e)
        {
            if (e == null) return null;
            List<string> l = new List<string>();
            if (e.AppliesTo("Device")) l.Add("./Device/Vendor/MSFT/" + e.Uri);
            if (e.AppliesTo("User")) l.Add("./User/Vendor/MSFT/" + e.Uri);
            if (l.Count == 0) l.Add("./Vendor/MSFT/" + e.Uri);
            return string.Join("\n", l.ToArray());
        }

        // The settings of this device that are this catalog entry: one for the device and one for each user that has it.
        public static List<PolicySetting> OnDevice(Snapshot snap, CspEntry e)
        {
            List<PolicySetting> l = new List<PolicySetting>();
            if (snap == null || e == null) return l;
            foreach (PolicySetting s in snap.Settings)
                if (s.Layer == Layers.Mdm && string.Equals(s.Area, e.Area, StringComparison.OrdinalIgnoreCase) && string.Equals(s.Name, e.Name, StringComparison.OrdinalIgnoreCase)) l.Add(s);
            return l;
        }

        // One sentence: whether this device has the setting, and its value and source.
        public static string OnDeviceText(Snapshot snap, CspEntry e)
        {
            if (snap == null) return "This device has not been read yet.";
            List<PolicySetting> l = OnDevice(snap, e);
            if (l.Count == 0) return "Not set on this device by MDM.";
            StringBuilder b = new StringBuilder("Set on this device: ");
            for (int i = 0; i < l.Count; i++)
            {
                if (i > 0) b.Append("; ");
                b.Append(l[i].DisplayValue).Append(", source ").Append(l[i].Source);
                if (l.Count > 1 && !string.IsNullOrEmpty(l[i].Scope)) b.Append(", ").Append(l[i].Scope.ToLowerInvariant());
            }
            return b.ToString() + ".";
        }

        // Plain text for one entry, for the command line and for Copy.
        public static string Text(CspEntry e, Snapshot snap)
        {
            if (e == null) return "";
            StringBuilder b = new StringBuilder();
            foreach (KeyValuePair<string, string> f in Fields(e))
            {
                if (f.Value.IndexOf('\n') >= 0) b.Append(f.Key).Append(":\r\n  ").Append(f.Value.Replace("\n", "\r\n  ")).Append("\r\n");
                else b.Append(f.Key).Append(": ").Append(f.Value).Append("\r\n");
            }
            if (snap != null) b.Append("On this device: ").Append(OnDeviceText(snap, e)).Append("\r\n");
            return b.ToString().TrimEnd();
        }

        // What /explain writes: the best match in full, then the names of the next ones. Null when nothing matches.
        public static string Explain(CspCatalog catalog, string query, Snapshot snap)
        {
            if (catalog == null || string.IsNullOrWhiteSpace(query)) return null;
            List<CspEntry> hits = catalog.Search(query, 10);
            if (hits.Count == 0) return null;
            StringBuilder b = new StringBuilder(Text(hits[0], snap));
            if (hits.Count > 1)
            {
                b.Append("\r\n\r\nOther matches:\r\n");
                for (int i = 1; i < hits.Count; i++) b.Append("  ").Append(hits[i].Area).Append('/').Append(hits[i].Name).Append("\r\n");
            }
            return b.ToString().TrimEnd();
        }
    }
}
