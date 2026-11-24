namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // Puts what was read from Intune on a snapshot, and takes it off again. No window is needed.
    public static class IntuneState
    {
        // Removes the Set twice findings, so they can be worked out again without doubling.
        public static void RemoveSetTwice(Snapshot snap)
        {
            if (snap == null) return;
            foreach (PolicySetting s in snap.Settings)
                if (s.Findings != null) s.Findings.RemoveAll(delegate (Finding f) { return f.Kind == FindingKinds.SetTwice; });
        }

        // A read from Intune: the device, the profiles, the profile of each setting and the Set twice findings.
        public static void Apply(Snapshot snap, IntuneResult res)
        {
            if (snap == null || res == null) return;
            RemoveSetTwice(snap);
            IntuneReader.Apply(snap, res);
            ProfileMatcher.AddSetTwiceFindings(snap);
        }

        // The saved read of this tenant, as it was.
        public static bool Apply(Snapshot snap, IntuneCache cache)
        {
            if (snap == null || cache == null) return false;
            RemoveSetTwice(snap);
            bool ok = IntuneCache.Apply(snap, cache);
            ProfileMatcher.AddSetTwiceFindings(snap);
            return ok;
        }

        public static void Clear(Snapshot snap)
        {
            if (snap == null) return;
            RemoveSetTwice(snap);
            snap.IntuneProfiles = new List<IntuneProfile>();
            snap.IntuneDevice = null;
            snap.IntuneReadUtc = DateTime.MinValue;
            snap.IntuneProblems = new List<string>();
            foreach (PolicySetting s in snap.Settings) s.Profiles = new List<ProfileRef>();
        }

        public static bool Has(Snapshot snap)
        {
            return snap != null && ((snap.IntuneProfiles != null && snap.IntuneProfiles.Count > 0) || snap.IntuneDevice != null);
        }

        // The Device tab lines: the device as Windows knows it, then the device as Intune knows it.
        public static List<InfoItem> DeviceItems(Snapshot snap)
        {
            List<InfoItem> l = new List<InfoItem>();
            if (snap == null) return l;
            if (snap.Device != null && snap.Device.Items != null) l.AddRange(snap.Device.Items);
            if (snap.IntuneDevice != null) l.AddRange(snap.IntuneDevice.ToItems());
            return l;
        }

        // How old the Intune data on the snapshot is, in words, for the captions.
        public static string ReadText(Snapshot snap, bool signedIn, DateTime nowUtc)
        {
            if (snap == null || snap.IntuneReadUtc == DateTime.MinValue || snap.IntuneReadUtc.Year < 2000)
                return signedIn ? "Reading from Intune…" : "Not read from Intune.";
            double min = (nowUtc - snap.IntuneReadUtc.ToUniversalTime()).TotalMinutes;
            string when = min < 2 ? "just now" : snap.IntuneReadUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
            if (signedIn) return "Read from Intune " + when + ".";
            return "Saved read from Intune, " + when + ". Sign in to read again.";
        }
    }

    // What the Intune profiles tab and the Intune profile column show, and how they filter.
    public static class ProfileView
    {
        // The name of the profile that sets the setting, or "2 profiles: " and the names when more than one does. Empty when none.
        public static string Column(PolicySetting s)
        {
            if (s == null || s.Profiles == null || s.Profiles.Count == 0) return "";
            List<string> names = new List<string>();
            foreach (ProfileRef r in s.Profiles) if (!names.Contains(r.ProfileName ?? "")) names.Add(r.ProfileName ?? "");
            return names.Count == 1 ? names[0] : names.Count + " profiles: " + string.Join(", ", names.ToArray());
        }

        public static bool Uses(PolicySetting s, string profileId)
        {
            if (s == null || s.Profiles == null || string.IsNullOrEmpty(profileId)) return false;
            foreach (ProfileRef r in s.Profiles)
                if (string.Equals((r.ProfileId ?? "").Trim('{', '}'), profileId.Trim('{', '}'), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static List<PolicySetting> SettingsOf(Snapshot snap, string profileId)
        {
            List<PolicySetting> l = new List<PolicySetting>();
            if (snap == null) return l;
            foreach (PolicySetting s in snap.Settings) if (Uses(s, profileId)) l.Add(s);
            return l;
        }

        public static List<string> Kinds(List<IntuneProfile> all)
        {
            List<string> k = new List<string>();
            if (all != null) foreach (IntuneProfile p in all) if (!string.IsNullOrEmpty(p.Kind) && !k.Contains(p.Kind)) k.Add(p.Kind);
            k.Sort(StringComparer.OrdinalIgnoreCase);
            return k;
        }

        // The profiles that have the words in their name, kind or state, in the kind given, and only the ones with a problem when asked.
        // Error and conflict come first.
        public static List<IntuneProfile> Filter(List<IntuneProfile> all, string query, string kind, bool problemsOnly)
        {
            List<IntuneProfile> l = new List<IntuneProfile>();
            if (all == null) return l;
            string[] words = (query ?? "").Trim().ToLowerInvariant().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (IntuneProfile p in all)
            {
                if (p == null) continue;
                if (!string.IsNullOrEmpty(kind) && p.Kind != kind) continue;
                if (problemsOnly && !p.IsProblem) continue;
                string hay = ((p.Name ?? "") + " " + (p.Kind ?? "") + " " + (p.StateText ?? "") + " " + (p.User ?? "")).ToLowerInvariant();
                bool every = true;
                foreach (string w in words) if (hay.IndexOf(w, StringComparison.Ordinal) < 0) every = false;
                if (every) l.Add(p);
            }
            IntuneReport.SortForDisplay(l);
            return l;
        }

        public static string LastReport(IntuneProfile p)
        {
            if (p == null || p.LastReport == DateTime.MinValue || p.LastReport.Year < 2000) return "";
            return p.LastReport.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        public static int Problems(Snapshot snap)
        {
            int n = 0;
            if (snap != null && snap.IntuneProfiles != null) foreach (IntuneProfile p in snap.IntuneProfiles) if (p.IsProblem) n++;
            return n;
        }
    }
}
