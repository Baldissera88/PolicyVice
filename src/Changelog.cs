namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // One version in CHANGELOG.md.
    public sealed class ChangelogSection
    {
        public string Version;
        public string Title;
        public string Date;
        public bool Current;
        public readonly List<string> Items = new List<string>();
    }

    // CHANGELOG.md as it is built into PolicyVice.exe, so Settings > Updates can show What's new without a network.
    public static class Changelog
    {
        public const string ResourceName = "CHANGELOG.md";
        const int MaxBytes = 2 * 1024 * 1024;

        static readonly Regex Link = new Regex(@"\[([^\]]*)\]\([^)]*\)", RegexOptions.Compiled);

        // The text of the built-in changelog, or null when this build has none.
        public static string Embedded()
        {
            try
            {
                using (Stream s = typeof(Changelog).Assembly.GetManifestResourceStream(ResourceName))
                {
                    if (s == null || s.Length > MaxBytes) return null;
                    using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
                }
            }
            catch (Exception) { return null; }
        }

        // The built-in changelog, parsed, newest first, with the running version marked.
        public static List<ChangelogSection> Sections()
        {
            return Parse(Embedded(), AppInfo.Version);
        }

        // Only the versions up to and including the given one, for a build that is older than the file.
        public static List<ChangelogSection> UpTo(List<ChangelogSection> all, string version)
        {
            List<ChangelogSection> l = new List<ChangelogSection>();
            bool started = false;
            foreach (ChangelogSection s in all)
            {
                if (s.Version == version) started = true;
                if (started) l.Add(s);
            }
            return started ? l : all;
        }

        // Removes the markdown marks that read badly as plain text.
        public static string Plain(string s)
        {
            if (s == null) return "";
            s = Link.Replace(s, "$1");
            return s.Replace("**", "").Replace("`", "").Trim();
        }

        // "## PolicyVice x.y.z" starts a version, "- " starts an item, indented lines go on with the item before them, and the first
        // other line is the date. Newest first, as the file has them.
        public static List<ChangelogSection> Parse(string markdown, string currentVersion)
        {
            List<ChangelogSection> l = new List<ChangelogSection>();
            if (string.IsNullOrEmpty(markdown)) return l;
            ChangelogSection cur = null;
            bool inItem = false;
            foreach (string raw in markdown.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    cur = new ChangelogSection();
                    string h = Plain(line.Substring(3));
                    cur.Title = h;
                    Match m = Regex.Match(h, @"(\d+(\.\d+)+)\s*$");
                    cur.Version = m.Success ? m.Groups[1].Value : h;
                    cur.Current = currentVersion != null && cur.Version == currentVersion;
                    l.Add(cur);
                    inItem = false;
                    continue;
                }
                if (cur == null || line.Length == 0) { inItem = false; continue; }
                if (line.StartsWith("#", StringComparison.Ordinal)) { inItem = false; continue; }
                if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
                {
                    cur.Items.Add(Plain(line.Substring(2)));
                    inItem = true;
                }
                else if (inItem && line.StartsWith("  ", StringComparison.Ordinal))
                {
                    string t = line.TrimStart();
                    if (t.StartsWith("- ", StringComparison.Ordinal)) cur.Items.Add("  " + Plain(t.Substring(2)));
                    else cur.Items[cur.Items.Count - 1] = cur.Items[cur.Items.Count - 1] + " " + Plain(line);
                }
                else if (cur.Date == null && cur.Items.Count == 0) cur.Date = Plain(line);
                else cur.Items.Add(Plain(line));
            }
            return l;
        }

        // Plain text of the sections for a text box.
        public static string Text(List<ChangelogSection> sections, int max)
        {
            StringBuilder b = new StringBuilder();
            int n = 0;
            foreach (ChangelogSection s in sections)
            {
                if (n++ >= max) break;
                if (b.Length > 0) b.Append("\r\n");
                b.Append(s.Title).Append(s.Current ? " (this version)" : "").Append(string.IsNullOrEmpty(s.Date) ? "" : " - " + s.Date).Append("\r\n");
                foreach (string i in s.Items) b.Append("  ").Append(i.StartsWith("  ", StringComparison.Ordinal) ? "  - " + i.Trim() : "- " + i).Append("\r\n");
            }
            return b.ToString();
        }
    }
}
