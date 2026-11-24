namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // Plain text for a mail or a ticket. Short, no tables, no tenant or device IDs.
    public static class Ticket
    {
        const string NL = "\r\n";
        const int MaxErrors = 5;
        const int MaxList = 25;

        // One setting: what it is, what it is set to, who sets it, and what went wrong.
        public static string ForSetting(Snapshot snap, PolicySetting s)
        {
            if (s == null) return "";
            StringBuilder b = new StringBuilder();
            Line(b, "Setting", s.DisplayName);
            if (!string.IsNullOrEmpty(s.AreaName) && s.AreaName != s.DisplayName) Line(b, "Area", s.AreaName);
            Line(b, "Layer", s.Layer == Layers.Registry ? "Registry" : "MDM" + (string.IsNullOrEmpty(s.Scope) ? "" : " (" + s.Scope.ToLowerInvariant() + ")"));
            Line(b, "Value", s.DisplayValue);
            Line(b, "Source", string.IsNullOrEmpty(s.SourceDetail) ? s.Source : s.Source + ", " + s.SourceDetail);
            Line(b, "CSP URI", s.CspUri);
            Line(b, "Registry", s.RegistryPath);
            if (!string.IsNullOrEmpty(s.GroupPolicyName))
                Line(b, "Group Policy", string.IsNullOrEmpty(s.GroupPolicyPath) ? s.GroupPolicyName : s.GroupPolicyName + " (" + s.GroupPolicyPath + ")");
            if (s.Profiles != null && s.Profiles.Count > 0)
            {
                b.Append("Intune profiles:").Append(NL);
                foreach (ProfileRef r in s.Profiles)
                    b.Append("  - ").Append(r.ProfileName).Append(" (").Append(r.Kind).Append(", ").Append(r.StateText ?? ProfileStates.Text(r.State)).Append(")").Append(string.IsNullOrEmpty(r.Value) ? "" : ", value " + r.Value).Append(NL);
            }
            if (s.Contributions != null && s.Contributions.Count > 1)
            {
                b.Append("Set by:").Append(NL);
                foreach (Contribution c in s.Contributions)
                    b.Append("  - ").Append(c.Source).Append(string.IsNullOrEmpty(c.Detail) ? "" : " (" + c.Detail + ")").Append(": ").Append(c.Value).Append(c.Wins ? " (wins)" : "").Append(NL);
            }
            if (s.Findings != null && s.Findings.Count > 0)
            {
                b.Append("Findings:").Append(NL);
                foreach (Finding f in s.Findings) b.Append("  - ").Append(f.Kind).Append(": ").Append(f.Message).Append(NL);
            }
            if (snap != null)
            {
                List<MdmError> errors = ErrorsFor(snap, s);
                if (errors.Count > 0)
                {
                    b.Append("Recent errors:").Append(NL);
                    for (int i = 0; i < errors.Count && i < MaxErrors; i++)
                        b.Append("  - ").Append(errors[i].Time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(" ").Append(errors[i].Result).Append(string.IsNullOrEmpty(errors[i].Message) ? "" : " " + Txt.Short(errors[i].Message, 160)).Append(NL);
                    if (errors.Count > MaxErrors) b.Append("  (").Append(errors.Count - MaxErrors).Append(" more)").Append(NL);
                }
                Footer(b, snap);
            }
            return b.ToString().TrimEnd();
        }

        // The MDM events for a setting, newest first.
        public static List<MdmError> ErrorsFor(Snapshot snap, PolicySetting s)
        {
            List<MdmError> l = new List<MdmError>();
            if (snap == null || snap.Errors == null || s == null) return l;
            foreach (MdmError e in snap.Errors)
            {
                bool hit = !string.IsNullOrEmpty(e.CspUri) && !string.IsNullOrEmpty(s.CspUri) && string.Equals(e.CspUri.Trim(), s.CspUri.Trim(), StringComparison.OrdinalIgnoreCase);
                if (!hit && !string.IsNullOrEmpty(e.Area) && !string.IsNullOrEmpty(e.Name))
                    hit = string.Equals(e.Area, s.Area, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Name, s.Name, StringComparison.OrdinalIgnoreCase);
                if (hit) l.Add(e);
            }
            l.Sort(delegate (MdmError a, MdmError b) { return b.Time.CompareTo(a.Time); });
            return l;
        }

        // The whole device: who and what it is, how many findings, the findings and the failed apps and scripts.
        public static string ForDevice(Snapshot snap)
        {
            if (snap == null) return "";
            StringBuilder b = new StringBuilder();
            Line(b, "Device", snap.Computer);
            Line(b, "User", snap.UserName);
            Line(b, "Windows", snap.Device == null ? snap.OsVersion : snap.Device.Get("Windows") ?? snap.OsVersion);
            Line(b, "Join type", snap.Device == null ? null : snap.Device.Get("Join type"));
            Line(b, "Last Intune sync", snap.Device == null ? null : snap.Device.Get("Last successful sync"));
            if (snap.IntuneDevice != null)
            {
                Line(b, "Compliance (Intune)", snap.IntuneDevice.ComplianceText);
                if (snap.IntuneDevice.LastSyncUtc != DateTime.MinValue) Line(b, "Last check-in (Intune)", snap.IntuneDevice.LastSyncUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                Line(b, "Primary user", snap.IntuneDevice.PrimaryUser);
            }
            b.Append(NL);
            b.Append("Settings: ").Append(snap.Settings.Count).Append(" (").Append(snap.CountSource(Sources.Intune)).Append(" Intune, ").Append(snap.CountSource(Sources.GroupPolicy)).Append(" Group Policy)").Append(NL);
            b.Append("Findings: ").Append(snap.Count(FindingKinds.Conflict)).Append(" conflicts, ").Append(snap.Count(FindingKinds.Error)).Append(" errors, ").Append(snap.Count(FindingKinds.Orphan)).Append(" orphans, ").Append(snap.Count(FindingKinds.Unmanaged)).Append(" unmanaged").Append(NL);

            List<string> findings = new List<string>();
            foreach (PolicySetting s in snap.Settings)
                foreach (Finding f in s.Findings)
                    if (f.Kind == FindingKinds.Conflict || f.Kind == FindingKinds.Error || f.Kind == FindingKinds.Orphan || f.Kind == FindingKinds.SetTwice)
                        findings.Add(f.Kind + ": " + s.DisplayName + " - " + Txt.Short(f.Message, 160));
            List(b, "Findings", findings);

            List<string> failed = new List<string>();
            foreach (ImeItem it in snap.Intune)
                if (it.Failed) failed.Add(it.Kind + ": " + it.DisplayName + (string.IsNullOrEmpty(it.ErrorCode) ? "" : " (" + it.ErrorCode + ")"));
            List(b, "Failed apps and scripts", failed);

            List<string> profiles = new List<string>();
            foreach (IntuneProfile p in snap.IntuneProfiles)
                if (p.IsProblem) profiles.Add(p.Name + " (" + p.Kind + ", " + p.StateText + ")");
            List(b, "Intune profiles with problems", profiles);

            Footer(b, snap);
            return b.ToString().TrimEnd();
        }

        static void List(StringBuilder b, string title, List<string> lines)
        {
            if (lines.Count == 0) return;
            b.Append(NL).Append(title).Append(" (").Append(lines.Count).Append("):").Append(NL);
            for (int i = 0; i < lines.Count && i < MaxList; i++) b.Append("  - ").Append(lines[i]).Append(NL);
            if (lines.Count > MaxList) b.Append("  (").Append(lines.Count - MaxList).Append(" more)").Append(NL);
        }

        static void Footer(StringBuilder b, Snapshot snap)
        {
            b.Append(NL).Append("Read ").Append(snap.TakenUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(" with PolicyVice").Append(string.IsNullOrEmpty(snap.ToolVersion) ? "" : " " + snap.ToolVersion).Append(snap.Elevated ? "" : " (not as administrator)").Append(NL);
        }

        static void Line(StringBuilder b, string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            b.Append(label).Append(": ").Append(value).Append(NL);
        }
    }
}
