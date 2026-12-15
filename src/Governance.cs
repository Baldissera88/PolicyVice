namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;
    using Microsoft.Win32;

    // Rules an administrator can set for everyone, as values under HKLM\SOFTWARE\Policies\PolicyVice.
    // The values are described in policy\PolicyVice.admx.
    public static class Governance
    {
        public const string Key = @"SOFTWARE\Policies\PolicyVice";
        public const string DisableUpdateCheck = "DisableUpdateCheck";
        public const string DisableUpdateInstall = "DisableUpdateInstall";
        public const string DisableSignIn = "DisableSignIn";
        public const string StaySignedIn = "StaySignedIn";
        public const string ClientId = "ClientId";
        public const string DisableHistory = "DisableHistory";
        public const string SignInMethod = "SignInMethod";
        public const string DisableUsageData = "DisableUsageData";
        public const string Layout = "Layout";

        // Reads a policy value of this PC as the registry holds it, or null when it is not set. Replaced in the tests.
        public static Func<string, object> Read = ReadValue;

        static object ReadValue(string name)
        {
            try
            {
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(Key))
                    return k == null ? null : k.GetValue(name);
            }
            catch (Exception) { return null; }
        }

        // The value as a number, or null when it is not set or not a number.
        public static long? Number(string name)
        {
            object v;
            try { v = Read(name); }
            catch (Exception) { return null; }
            if (v == null) return null;
            long n;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            return long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? (long?)n : null;
        }

        // True when the value is a DWORD that is not 0.
        public static bool Flag(string name)
        {
            long? n = Number(name);
            return n.HasValue && n.Value != 0;
        }

        public static bool UpdateCheckOff { get { return Flag(DisableUpdateCheck); } }
        public static bool UpdateInstallOff { get { return UpdateCheckOff || Flag(DisableUpdateInstall); } }
        public static bool SignInOff { get { return Flag(DisableSignIn); } }
        public static bool HistoryOff { get { return Flag(DisableHistory); } }
        // True when the policy turns usage data off for everyone. No policy turns it on.
        public static bool UsageDataOff { get { return Flag(DisableUsageData); } }

        // Classic or New when the policy Layout says so, or null. It fixes the layout and takes the place of every switch.
        public static string PolicyLayout
        {
            get
            {
                object v;
                try { v = Read(Layout); }
                catch (Exception) { return null; }
                string s = Convert.ToString(v, CultureInfo.InvariantCulture);
                if (string.Equals(s, "Classic", StringComparison.OrdinalIgnoreCase)) return "Classic";
                if (string.Equals(s, "New", StringComparison.OrdinalIgnoreCase)) return "New";
                return null;
            }
        }

        // True when the policy forbids keeping the sign-in on the PC: StaySignedIn is set to 0.
        public static bool StayForbidden
        {
            get
            {
                long? n = Number(StaySignedIn);
                return n.HasValue && n.Value == 0;
            }
        }

        // Browser or DeviceCode when the policy SignInMethod says so, or null. It takes the place of the choice in Settings.
        public static string PolicyMethod
        {
            get
            {
                object v;
                try { v = Read(SignInMethod); }
                catch (Exception) { return null; }
                return SignInMethods.Normalize(v as string);
            }
        }

        // True when SignInMethod is set to something other than Browser or DeviceCode, so it is ignored.
        public static bool MethodInvalid
        {
            get
            {
                object v;
                try { v = Read(SignInMethod); }
                catch (Exception) { return false; }
                return v != null && Convert.ToString(v, CultureInfo.InvariantCulture).Trim().Length > 0 && PolicyMethod == null;
            }
        }

        static readonly Regex Guid = new Regex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", RegexOptions.CultureInvariant);

        // The client ID the policy gives, or null when it is not set or is not an ID. Overrides Settings.
        public static string PolicyClientId
        {
            get
            {
                object v;
                try { v = Read(ClientId); }
                catch (Exception) { return null; }
                string s = (v as string ?? "").Trim().Trim('{', '}');
                return Guid.IsMatch(s) ? s.ToLowerInvariant() : null;
            }
        }

        // True when ClientId is set to something that is not an ID, so it is ignored.
        public static bool ClientIdInvalid
        {
            get
            {
                object v;
                try { v = Read(ClientId); }
                catch (Exception) { return false; }
                return v != null && Convert.ToString(v, CultureInfo.InvariantCulture).Trim().Length > 0 && PolicyClientId == null;
            }
        }

        // One line for each value that is set, in words, for Settings to show.
        public static List<string> Active()
        {
            List<string> l = new List<string>();
            if (Flag(DisableUpdateCheck)) l.Add("The update check is turned off (" + DisableUpdateCheck + ").");
            else if (Flag(DisableUpdateInstall)) l.Add("Installing updates from PolicyVice is turned off (" + DisableUpdateInstall + ").");
            if (SignInOff) l.Add("Sign-in with Entra ID is turned off (" + DisableSignIn + ").");
            if (StayForbidden) l.Add("The sign-in is not kept on this PC (" + StaySignedIn + " is 0).");
            if (PolicyClientId != null) l.Add("The sign-in uses the app (client) ID " + PolicyClientId + " (" + ClientId + ").");
            else if (ClientIdInvalid) l.Add(ClientId + " is set but is not an ID, so it is ignored.");
            if (PolicyMethod != null) l.Add("The sign-in uses " + (PolicyMethod == SignInMethods.Browser ? "the browser" : "a code") + " (" + SignInMethod + ").");
            else if (MethodInvalid) l.Add(SignInMethod + " is set but is not Browser or DeviceCode, so it is ignored.");
            if (HistoryOff) l.Add("History of reads is turned off (" + DisableHistory + ").");
            if (UsageDataOff) l.Add("Usage data is turned off (" + DisableUsageData + ").");
            if (PolicyLayout != null) l.Add("The layout is fixed to " + PolicyLayout + " (" + Layout + ").");
            return l;
        }
    }
}
