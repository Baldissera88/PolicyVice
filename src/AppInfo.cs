namespace PolicyVice
{
    using System;
    using System.Globalization;

    // Facts about this program that the non-window code needs too.
    public static class AppInfo
    {
        public const string Developer = "Daniel L. Baldissera";

        public static string Version
        {
            get
            {
                object[] a = typeof(AppInfo).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false);
                return a.Length > 0 ? ((System.Reflection.AssemblyInformationalVersionAttribute)a[0]).InformationalVersion : typeof(AppInfo).Assembly.GetName().Version.ToString();
            }
        }
    }

    // Times as the pages write them.
    public static class Times
    {
        public static string Local(DateTime? utc)
        {
            if (!utc.HasValue) return "";
            return utc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        // "5 min ago", "3 h ago", "2 days ago".
        public static string Ago(DateTime? utc, DateTime nowUtc)
        {
            if (!utc.HasValue) return "";
            TimeSpan d = nowUtc - utc.Value;
            if (d.TotalMinutes < 1) return "just now";
            if (d.TotalMinutes < 60) return ((int)d.TotalMinutes).ToString(CultureInfo.InvariantCulture) + " min ago";
            if (d.TotalHours < 24) return ((int)d.TotalHours).ToString(CultureInfo.InvariantCulture) + " h ago";
            int days = (int)d.TotalDays;
            return days.ToString(CultureInfo.InvariantCulture) + (days == 1 ? " day ago" : " days ago");
        }
    }
}
