namespace PolicyVice
{
    using System;

    // Which layout the window uses: classic (the default) or new. The names below are saved and set by policy, so they do not change.
    public static class LayoutChoice
    {
        public const string Classic = "classic", New = "new";
        // The Prefs name of the saved choice and the policy value under HKLM\SOFTWARE\Policies\PolicyVice.
        public const string PrefKey = "Layout";
        public const string PolicyValue = "Layout";

        // "classic" or "new", or null when the text is missing, empty or not known.
        public static string Norm(string s)
        {
            if (s == null) return null;
            s = s.Trim();
            if (string.Equals(s, Classic, StringComparison.OrdinalIgnoreCase)) return Classic;
            if (string.Equals(s, New, StringComparison.OrdinalIgnoreCase)) return New;
            return null;
        }

        // The policy value of this PC as "classic" or "new", or null when it is not set or not known.
        public static string FromPolicy()
        {
            try
            {
                object v = Governance.Read(PolicyValue);
                return v == null ? null : Norm(Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception) { return null; }
        }

        // Screenshots (--shot with --layout) win; then the policy; then --layout for this run; then the saved choice; else classic.
        public static string Resolve(string policy, string pref, string cli, bool shot)
        {
            string c = Norm(cli);
            if (shot && c != null) return c;
            string p = Norm(policy);
            if (p != null) return p;
            if (c != null) return c;
            return Norm(pref) ?? Classic;
        }

        // The layout to switch to after the saved choice changed (an import or a reset), or null when the window
        // already shows it. now: the layout shown; saved: the new saved value (null or not known is classic).
        public static string Picked(string now, string saved)
        {
            string want = Norm(saved) ?? Classic;
            return want == (Norm(now) ?? Classic) ? null : want;
        }

        // False when a policy fixes the layout: every switch is hidden then.
        public static bool CanSwitch(string policy)
        {
            return Norm(policy) == null;
        }
    }
}
