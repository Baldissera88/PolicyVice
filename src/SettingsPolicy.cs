namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // One value under HKLM\SOFTWARE\Policies\PolicyVice that PolicyVice reads, and the setting it fixes.
    public sealed class PolicyDef
    {
        // The registry value, which is also the policy name in the ADMX.
        public string Name;
        // The ID of the setting in SettingsCatalog that the policy fixes.
        public string Setting;
        // REG_DWORD or REG_SZ, as the ADMX writes it.
        public string Kind;
        // The values the ADMX can write. Empty for a value that is free text, such as a client ID.
        public string[] Values;
        // The first version that reads it, such as 2.2.
        public string Since;
    }

    // A setting the administrators have fixed: the policy and the value PolicyVice uses, as Settings shows it.
    public sealed class PolicyLock
    {
        public PolicyDef Policy;
        public string Value;
    }

    // Every policy PolicyVice reads that fixes a setting, in one list, so Settings can show what is fixed and a test can
    // hold the ADMX to it. The values are read through Governance.Read, which the tests replace.
    public static class SettingsPolicy
    {
        public const string AdmxKey = @"Software\Policies\PolicyVice";

        public static readonly PolicyDef[] All =
        {
            Def(Governance.DisableUpdateCheck, "updatecheck", "REG_DWORD", "2.0", "1", "0"),
            Def(Governance.DisableUpdateInstall, "updateinstall", "REG_DWORD", "2.0", "1", "0"),
            Def(Governance.DisableSignIn, "account", "REG_DWORD", "2.0", "1", "0"),
            Def(Governance.StaySignedIn, "stayin", "REG_DWORD", "2.0", "1", "0"),
            Def(Governance.ClientId, "clientid", "REG_SZ", "2.0"),
            Def(Governance.SignInMethod, "signinmethod", "REG_SZ", "2.2", "Browser", "DeviceCode"),
            Def(Governance.DisableHistory, "history", "REG_DWORD", "2.0", "1", "0"),
            Def("DisableUsageData", "usagedata", "REG_DWORD", "3.0", "1", "0"),
            Def(LayoutChoice.PolicyValue, "layout", "REG_SZ", "3.0", "Classic", "New"),
        };

        static PolicyDef Def(string name, string setting, string kind, string since, params string[] values)
        {
            PolicyDef p = new PolicyDef();
            p.Name = name;
            p.Setting = setting;
            p.Kind = kind;
            p.Since = since;
            p.Values = values;
            return p;
        }

        public static PolicyDef Named(string name)
        {
            foreach (PolicyDef p in All) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public static PolicyDef For(string settingId)
        {
            foreach (PolicyDef p in All) if (p.Setting == settingId) return p;
            return null;
        }

        // The lock on a setting, or null when no policy fixes it. Each value is read the way the feature itself reads it
        // (the helpers of Governance), so Settings never says a setting is fixed when the feature would not follow it.
        public static PolicyLock Lock(string settingId)
        {
            PolicyDef p = For(settingId);
            if (p == null) return null;
            string value = null;
            try
            {
                switch (p.Setting)
                {
                    case "updatecheck":
                        if (Governance.UpdateCheckOff) value = "Off";
                        break;
                    case "updateinstall":
                        // Without the update check there is nothing to install, so that policy fixes this one too.
                        if (Governance.Flag(Governance.DisableUpdateInstall) || Governance.UpdateCheckOff) value = "Off";
                        break;
                    case "account":
                        if (Governance.SignInOff) value = "Off";
                        break;
                    case "stayin":
                        if (Governance.StayForbidden) value = "Off";
                        break;
                    case "clientid":
                        if (Governance.PolicyClientId != null) value = Governance.PolicyClientId;
                        break;
                    case "signinmethod":
                        string m = Governance.PolicyMethod;
                        if (m != null) value = m == SignInMethods.DeviceCode ? "A code" : "Browser";
                        break;
                    case "history":
                        if (Governance.HistoryOff) value = "Off";
                        break;
                    case "usagedata":
                        if (Governance.Flag(p.Name)) value = "Off";
                        break;
                    case "layout":
                        string lay = LayoutChoice.FromPolicy();
                        if (lay != null) value = lay == LayoutChoice.New ? "New" : "Classic";
                        break;
                }
            }
            catch (Exception) { value = null; }
            if (value == null) return null;
            PolicyLock l = new PolicyLock();
            l.Policy = p;
            l.Value = value;
            return l;
        }

        // Every setting that a policy fixes now.
        public static List<PolicyLock> Locks()
        {
            List<PolicyLock> l = new List<PolicyLock>();
            foreach (PolicyDef p in All)
            {
                PolicyLock k = Lock(p.Setting);
                if (k != null) l.Add(k);
            }
            return l;
        }

        // The line a locked setting shows before its description.
        public static string Text(PolicyLock l)
        {
            if (l == null) return null;
            return "Locked: your organization has set it to " + l.Value + " with the policy " + l.Policy.Name + ".";
        }
    }
}
