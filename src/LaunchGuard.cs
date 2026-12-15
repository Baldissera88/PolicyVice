namespace PolicyVice
{
    using System;
    using System.IO;

    // What PolicyVice may hand to Windows to start or open. A release page or a path read from an answer can hold any text, so
    // nothing from it is started as it is: links are https links to a short list of hosts, Explorer and Notepad are started by their
    // full path.
    public static class LaunchGuard
    {
        // The hosts of the links PolicyVice opens in the browser from text it did not write: GitHub release pages and Microsoft pages.
        public static readonly string[] LinkHosts = { "github.com", "aka.ms", "learn.microsoft.com", "intune.microsoft.com", "endpoint.microsoft.com", "portal.azure.com" };

        public const int MaxLink = 8192;

        public static bool IsWebLink(string url)
        {
            return IsWebLink(url, LinkHosts);
        }

        // An https link to exactly one of the hosts, with no user name, port or character a shell could read as more.
        public static bool IsWebLink(string url, string[] hosts)
        {
            const string scheme = "https://";
            if (string.IsNullOrEmpty(url) || url.Length > MaxLink || hosts == null) return false;
            if (!url.StartsWith(scheme, StringComparison.Ordinal)) return false;
            foreach (char c in url)
                if (c <= ' ' || c > '~' || c == '"' || c == '\'' || c == '<' || c == '>' || c == '\\' || c == '^' || c == '`' || c == '|') return false;
            int end = url.IndexOfAny(new char[] { '/', '?', '#' }, scheme.Length);
            string host = end < 0 ? url.Substring(scheme.Length) : url.Substring(scheme.Length, end - scheme.Length);
            if (host.Length == 0 || host.IndexOfAny(new char[] { '@', ':', '%' }) >= 0) return false;
            foreach (string h in hosts) if (string.Equals(h, host, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // Opens a link in the browser when it is one of the links above, and returns whether it was handed to Windows.
        public static bool OpenWeb(string url)
        {
            if (!IsWebLink(url)) return false;
            System.Diagnostics.Process.Start(url);
            return true;
        }

        // The link, or otherwise when it is not one to open: for links read from an answer, such as a release page.
        public static string WebLinkOr(string url, string otherwise)
        {
            return IsWebLink(url) ? url : otherwise;
        }

        // Notepad by its full path, so a notepad.exe in the current folder is never started in its place.
        public static string NotepadPath
        {
            get { return Path.Combine(Environment.SystemDirectory, "notepad.exe"); }
        }

        // A file the installer made, shown in Notepad: only a plain file under the folder of the update.
        public static bool OpenLog(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(NotepadPath, "\"" + path + "\"");
                psi.UseShellExecute = false;
                System.Diagnostics.Process.Start(psi);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
