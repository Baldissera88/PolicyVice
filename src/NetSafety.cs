namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // Rules for the network calls that carry a token, kept apart from the HTTP code so they can be tested.
    public static class NetSafety
    {
        public const string GraphHost = "graph.microsoft.com";
        public const string LoginHost = "login.microsoftonline.com";

        // A token or a refresh token is only sent to Microsoft Graph and the Microsoft sign-in service, over HTTPS on the
        // default port, without a user name in the address.
        public static bool IsTokenUrl(string url)
        {
            Uri u = Parse(url);
            if (u == null) return false;
            return string.Equals(u.Host, GraphHost, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Host, LoginHost, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsGraphUrl(string url)
        {
            Uri u = Parse(url);
            return u != null && string.Equals(u.Host, GraphHost, StringComparison.OrdinalIgnoreCase);
        }

        static Uri Parse(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return null;
            if (u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort || !string.IsNullOrEmpty(u.UserInfo)) return null;
            return u;
        }
    }

    // When to try a throttled or busy Microsoft Graph call again.
    public static class Retry
    {
        // Longest time one call may wait in all, over its retries.
        public const int BudgetSeconds = 60;
        public const int MaxAttempts = 5;

        public static bool IsRetryable(int status)
        {
            return status == 429 || status == 503 || status == 502 || status == 504;
        }

        // The Retry-After header: a number of seconds, or an HTTP date. Null when it is missing or makes no sense.
        public static TimeSpan? ParseRetryAfter(string header, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(header)) return null;
            string h = header.Trim();
            int sec;
            if (int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out sec))
                return sec > 86400 ? (TimeSpan?)null : TimeSpan.FromSeconds(sec);
            DateTime when;
            if (DateTime.TryParse(h, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when))
            {
                TimeSpan d = when - nowUtc.ToUniversalTime();
                if (d < TimeSpan.Zero) d = TimeSpan.Zero;
                return d.TotalSeconds > 86400 ? (TimeSpan?)null : d;
            }
            return null;
        }

        // How long to wait before attempt number attempt+1 (attempt counts from 0), or null when to give up: the wait the service
        // asks for would not fit in what is left of the budget. Without Retry-After it doubles from 2 seconds. A little random
        // time is added so many devices do not come back at the same second.
        public static TimeSpan? Delay(int attempt, TimeSpan? retryAfter, TimeSpan spent, Random rng)
        {
            if (attempt >= MaxAttempts - 1) return null;
            double baseSec = retryAfter.HasValue ? Math.Max(retryAfter.Value.TotalSeconds, 1) : Math.Min(2 * Math.Pow(2, attempt), 16);
            double jitter = (rng ?? new Random()).NextDouble() * Math.Min(1.0 + baseSec * 0.1, 3.0);
            double total = baseSec + jitter;
            if (spent.TotalSeconds + total > BudgetSeconds) return null;
            return TimeSpan.FromSeconds(total);
        }
    }

    // What went wrong with a Microsoft Graph call, in one short plain sentence. Never the raw answer of the service.
    public static class GraphErrors
    {
        // what: "the template profile states", permission: "DeviceManagementConfiguration.Read.All" (or null).
        public static string Explain(int status, string serviceMessage, string what, string permission)
        {
            what = string.IsNullOrEmpty(what) ? "the data" : what;
            switch (status)
            {
                case 429:
                    return "Intune is busy (too many requests), so " + what + " could not be read. Try again in a minute.";
                case 502:
                case 503:
                case 504:
                    return "Intune is not answering right now (HTTP " + status.ToString(CultureInfo.InvariantCulture) + "), so " + what + " could not be read. Try again in a minute.";
                case 401:
                    return "The sign-in has expired. Sign in again.";
                case 403:
                    return "Access denied to " + what + ". The account needs a role that can read Intune" + (string.IsNullOrEmpty(permission) ? "." : " and consent to " + permission + ".");
                case 404:
                    return Capital(what) + " was not found.";
            }
            if (status >= 300 && status < 400)
                return "Microsoft Graph sent PolicyVice to another address, which it does not follow, so " + what + " could not be read.";
            string msg = Plain(serviceMessage, 120);
            return "Could not read " + what + " (HTTP " + status.ToString(CultureInfo.InvariantCulture) + (msg == null ? "" : ": " + msg) + ").";
        }

        // The message of the service when it is plain text. JSON, HTML and long texts are dropped.
        public static string Plain(string s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            string t = s.Replace("\r", " ").Replace("\n", " ").Trim();
            if (t.Length == 0 || t[0] == '{' || t[0] == '[' || t[0] == '<') return null;
            if (t.IndexOf("\"_version\"", StringComparison.Ordinal) >= 0 || t.IndexOf("\":", StringComparison.Ordinal) >= 0) return null;
            return t.Length <= max ? t : t.Substring(0, Math.Max(0, max - 1)).TrimEnd() + "…";
        }

        // The text for the status bar: the sentence of a GraphException, or a short one for any other exception. Never JSON.
        public static string Sentence(Exception ex)
        {
            if (ex == null) return "Something went wrong.";
            string m = Plain(ex.Message, 200);
            if (m == null) return "Intune could not be read.";
            return m;
        }

        // Joins problem sentences for the status bar: "Not read: a b". Each problem already ends with a full stop.
        public static string Join(IList<string> problems, int maxLength)
        {
            if (problems == null || problems.Count == 0) return "";
            StringBuilder b = new StringBuilder();
            foreach (string p in problems)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (b.Length > 0) b.Append(' ');
                b.Append(p.TrimEnd());
            }
            string s = b.ToString();
            return s.Length <= maxLength ? s : s.Substring(0, maxLength - 1).TrimEnd() + "…";
        }

        static string Capital(string s)
        {
            return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }
    }
}
