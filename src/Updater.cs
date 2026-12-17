namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;
    using Microsoft.Win32;

    // What GitHub says about the latest release of PolicyVice.
    public sealed class UpdateInfo
    {
        public string Latest;
        public string Url;
        public bool Newer;
        public bool Prerelease;
        public string Error;
        public string MsiUrl;
        public string ExeUrl;
        public string SumsUrl;
        // The SHA-256 GitHub gives for a file of the release, in lower case, when it does. Used when the release has no SHA256SUMS.txt.
        public string MsiDigest, ExeDigest;
        public string Notes;
        // The release notes as markdown, without the verify block and the deployment table that the release workflow adds. Null when none.
        public string NotesMarkdown;
        public DateTime CheckedUtc;
        // The release is out but its files are not attached yet.
        public bool Publishing;
    }

    // Checks the GitHub releases of PolicyVice for a newer version, and can install it.
    // The check is on by default and can be turned off in Settings, or for everyone with the policy value DisableUpdateCheck.
    // Installing is off until it is turned on in Settings, and the policy value DisableUpdateInstall turns it off for everyone.
    public static class Updater
    {
        public const string Repo = "Baldissera88/PolicyVice";
        public const string ReleasesUrl = "https://github.com/" + Repo + "/releases";
        public const string ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
        public const string MsiName = "PolicyVice.msi";
        public const string ExeName = "PolicyVice.exe";
        public const string SumsName = "SHA256SUMS.txt";
        public const string PolicyKey = Governance.Key;
        public const string PolicyCheck = Governance.DisableUpdateCheck;
        public const string PolicyInstall = Governance.DisableUpdateInstall;
        public const string FolderPrefix = "PolicyVice-update-";

        // Where the settings are kept. Replaced in the tests.
        public static Func<string, string> GetPref = delegate (string name) { return Prefs.Get(name, null); };
        public static Action<string, string> SetPref = delegate (string name, string value) { Prefs.Set(name, value); };
        // Reads a policy value of this PC, 1 when it is on. Replaced in the tests.
        public static Func<string, bool> Policy = ReadPolicy;
        // Reads a URL as text. Replaced in the tests.
        public static Func<string, string> Fetch = FetchText;

        // Say why no check or download may happen now, or null. Set by the main window from UpdateGate; the command line never sets it.
        public static Func<string> Gate;
        public static Func<string> InstallGate;
        // True while something that must not be interrupted runs (Collect diagnostics). A check or an install waits.
        public static Func<bool> Hold;

        // The result of the last check in this run, or null.
        public static UpdateInfo Last;

        // The version an install was started for, kept until PolicyVice opens again.
        public const string ExpectedPref = "UpdateExpected";

        static string FromGate(Func<string> g)
        {
            try { return g == null ? null : g(); }
            catch (Exception) { return UpdateGate.NoWindow; }
        }

        // True while a Hold is on.
        public static bool OnHold
        {
            get
            {
                try { return Hold != null && Hold(); }
                catch (Exception) { return false; }
            }
        }

        public static string Current
        {
            get { return AppInfo.Version; }
        }

        static bool ReadPolicy(string name)
        {
            return Governance.Flag(name);
        }

        // True when the policy, not Settings, turns the update check or the install off.
        public static bool PolicyBlocksCheck { get { return Policy(PolicyCheck); } }
        public static bool PolicyBlocksInstall { get { return Policy(PolicyCheck) || Policy(PolicyInstall); } }

        // Null when PolicyVice may ask GitHub, otherwise why not.
        public static string CheckBlocked { get { return BlockedFor(false); } }

        // The same, for Check now on the version card, which may ask while the setting Check for updates is off.
        public static string BlockedFor(bool manual)
        {
            if (Policy(PolicyCheck)) return "Your organization has turned off the update check with the policy value " + PolicyCheck + ".";
            string gate = FromGate(Gate);
            if (gate != null) return gate;
            if (!manual && GetPref("UpdateCheck") == "0") return "The update check is turned off in Settings.";
            return null;
        }

        // Set by the main window: the answer of a check that Settings > Updates ran, and a change of the setting, for the version card.
        public static Action<UpdateInfo> Learned;
        public static Action SettingChanged;

        // Null when PolicyVice may install an update, otherwise why not.
        public static string InstallBlocked
        {
            get
            {
                if (Policy(PolicyCheck)) return "Your organization has turned off the update check with the policy value " + PolicyCheck + ".";
                if (Policy(PolicyInstall)) return "Your organization has turned off installing updates with the policy value " + PolicyInstall + ".";
                string gate = FromGate(InstallGate);
                if (gate != null) return gate;
                if (GetPref("UpdateInstall") != "1") return "Installing updates from PolicyVice is turned off in Settings.";
                return null;
            }
        }

        public static bool CheckOn
        {
            get { return GetPref("UpdateCheck") != "0"; }
            set { SetPref("UpdateCheck", value ? null : "0"); }
        }

        public static bool InstallOn
        {
            get { return GetPref("UpdateInstall") == "1"; }
            set { SetPref("UpdateInstall", value ? "1" : null); }
        }

        public static DateTime? LastChecked
        {
            get
            {
                long ticks;
                string s = GetPref("UpdateChecked");
                if (string.IsNullOrEmpty(s) || !long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) return null;
                try { return new DateTime(ticks, DateTimeKind.Utc); }
                catch (ArgumentException) { return null; }
            }
        }

        // PolicyVice asks GitHub at every start, right after the window is shown, however recent the last check was, and again
        // every RepeatHours while it stays open.
        public const int RepeatHours = 6;

        public static void CheckAsync(Action<UpdateInfo> done)
        {
            CheckAsync(false, done);
        }

        // manual: Check now on the card, which asks also while the setting is off. The policy and the quiet places still stop it.
        public static void CheckAsync(bool manual, Action<UpdateInfo> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo r = Check(manual);
                if (done != null) done(r);
            });
        }

        public static UpdateInfo Check()
        {
            return Check(false);
        }

        public static UpdateInfo Check(bool manual)
        {
            UpdateInfo r = new UpdateInfo();
            string blocked = BlockedFor(manual);
            if (blocked != null) { r.Error = blocked; return r; }
            try
            {
                Parse(Fetch(ApiUrl), Current, r);
                r.CheckedUtc = DateTime.UtcNow;
                if (StillPublishing(r)) { Last = r; return r; }
                SetPref("UpdateChecked", r.CheckedUtc.Ticks.ToString(CultureInfo.InvariantCulture));
                Last = r;
            }
            catch (WebException ex)
            {
                HttpWebResponse hr = ex.Response as HttpWebResponse;
                r.Error = hr != null && hr.StatusCode == HttpStatusCode.NotFound ? "No release has been published yet." : "GitHub could not be reached.";
            }
            catch (Exception) { r.Error = "GitHub could not be reached."; }
            return r;
        }

        // A new release whose files are not attached yet: GitHub Actions adds them a few minutes after the release is published.
        // It is not offered then, and the check is not counted, so the next start or the next timer asks again.
        public static bool StillPublishing(UpdateInfo r)
        {
            if (r == null || !r.Newer || r.SumsUrl != null || r.MsiDigest != null || r.ExeDigest != null) return false;
            r.Newer = false;
            r.Publishing = true;
            r.Error = "PolicyVice " + r.Latest + " is being published. Its files are added a few minutes after the release; check again then.";
            return true;
        }

        static readonly Regex RxTag = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
        static readonly Regex RxUrl = new Regex("\"html_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(Repo) + "/releases/tag/[^\"]+)\"", RegexOptions.IgnoreCase);
        static readonly Regex RxPre = new Regex("\"prerelease\"\\s*:\\s*true");
        static readonly Regex RxDraft = new Regex("\"draft\"\\s*:\\s*true");
        static readonly Regex RxDigest = new Regex("\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"");
        static readonly Regex RxBody = new Regex("\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");

        // Reads a reply of releases/latest. Only files of this repository's own releases are taken.
        public static void Parse(string json, string current, UpdateInfo r)
        {
            json = json ?? "";
            Match tag = RxTag.Match(json);
            if (!tag.Success) { r.Error = "GitHub returned no version."; return; }
            r.Latest = tag.Groups[1].Value.Trim().TrimStart('v', 'V');
            Match url = RxUrl.Match(json);
            r.Url = url.Success && LaunchGuard.IsWebLink(url.Groups[1].Value) ? url.Groups[1].Value : ReleasesUrl;
            r.Prerelease = RxPre.IsMatch(json) || RxDraft.IsMatch(json) || r.Latest.IndexOf('-') >= 0;
            r.Newer = !r.Prerelease && IsNewer(r.Latest, current);
            Regex files = new Regex("\"browser_download_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(Repo) + "/releases/download/[^\"/]+/(" + Regex.Escape(MsiName) + "|" + Regex.Escape(ExeName) + "|" + Regex.Escape(SumsName) + "))\"", RegexOptions.IgnoreCase);
            int after = 0;
            string prefix = "https://github.com/" + Repo + "/releases/download/";
            foreach (Match m in files.Matches(json))
            {
                string name = m.Groups[2].Value;
                // The address as GitHub writes it: this repository in its own spelling and a plain tag (no "..", "%" or spaces), so a changed
                // answer cannot point an update at another path, even on github.com.
                string tagPart = m.Groups[1].Value.Length > prefix.Length ? m.Groups[1].Value.Substring(prefix.Length) : "";
                int slash = tagPart.IndexOf('/');
                tagPart = slash > 0 ? tagPart.Substring(0, slash) : "";
                if (!m.Groups[1].Value.StartsWith(prefix, StringComparison.Ordinal) || !RxTagPart.IsMatch(tagPart) || tagPart.IndexOf("..", StringComparison.Ordinal) >= 0)
                {
                    after = m.Index + m.Length;
                    continue;
                }
                string digest = null;
                foreach (Match d in RxDigest.Matches(json.Substring(after, m.Index - after))) digest = d.Groups[1].Value.ToLowerInvariant();
                after = m.Index + m.Length;
                if (string.Equals(name, MsiName, StringComparison.OrdinalIgnoreCase) && r.MsiDigest == null) r.MsiDigest = digest;
                else if (string.Equals(name, ExeName, StringComparison.OrdinalIgnoreCase) && r.ExeDigest == null) r.ExeDigest = digest;
                if (string.Equals(name, MsiName, StringComparison.OrdinalIgnoreCase) && r.MsiUrl == null) r.MsiUrl = m.Groups[1].Value;
                else if (string.Equals(name, ExeName, StringComparison.OrdinalIgnoreCase) && r.ExeUrl == null) r.ExeUrl = m.Groups[1].Value;
                else if (string.Equals(name, SumsName, StringComparison.OrdinalIgnoreCase) && r.SumsUrl == null) r.SumsUrl = m.Groups[1].Value;
            }
            Match body = RxBody.Match(json);
            if (body.Success)
            {
                r.NotesMarkdown = ReleaseNotes.FromRelease(JsonString(body.Groups[1].Value));
                r.Notes = NotesText(r.NotesMarkdown);
            }
        }

        static readonly Regex RxTagPart = new Regex("\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z", RegexOptions.CultureInvariant);

        static bool TryVersion(string s, out int[] parts)
        {
            parts = new int[3];
            if (string.IsNullOrEmpty(s)) return false;
            string[] p = s.Trim().Split('.');
            if (p.Length < 3 || p.Length > 4) return false;
            for (int i = 0; i < 3; i++)
                if (!int.TryParse(p[i], NumberStyles.None, CultureInfo.InvariantCulture, out parts[i])) return false;
            return true;
        }

        public static bool IsNewer(string latest, string current)
        {
            int[] a, b;
            if (!TryVersion(latest, out a) || !TryVersion(current, out b)) return false;
            for (int i = 0; i < 3; i++)
                if (a[i] != b[i]) return a[i] > b[i];
            return false;
        }

        public static string JsonString(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char n = s[++i];
                int code;
                switch (n)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 < s.Length && int.TryParse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                        {
                            sb.Append((char)code);
                            i += 4;
                        }
                        else sb.Append(n);
                        break;
                    default: sb.Append(n); break;
                }
            }
            return sb.ToString();
        }

        // The release notes as plain lines.
        public static string NotesText(string md)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string raw in (md ?? "").Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("|")) continue;
                line = line.Replace("**", "").Replace("`", "");
                if (line.StartsWith("#")) line = line.TrimStart('#').Trim();
                if (line.StartsWith("- ") || line.StartsWith("* ")) line = "• " + line.Substring(2);
                if (line.Length == 0 && (sb.Length == 0 || sb.ToString().EndsWith("\n\n"))) continue;
                sb.Append(line).Append('\n');
            }
            return sb.ToString().Trim();
        }

        public const int MaxRedirects = 5;
        // The largest reply read as text: a release list is far smaller.
        public const long MaxText = 16L * 1024 * 1024;
        // SHA256SUMS.txt lists a few files in a few hundred bytes. A larger one is not read.
        public const long MaxSums = 64 * 1024;

        // Only https to GitHub's own hosts, on the default port and without a user name: the API, the release pages and the storage
        // the release files are redirected to.
        public static bool AllowedUrl(string url)
        {
            Uri u;
            // Some runtimes throw from TryCreate on odd text instead of saying no.
            try { if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return false; }
            catch (Exception) { return false; }
            if (u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort || !string.IsNullOrEmpty(u.UserInfo) || u.HostNameType != UriHostNameType.Dns) return false;
            string h = u.Host.ToLowerInvariant();
            return h == "github.com" || h == "api.github.com" || h.EndsWith(".githubusercontent.com", StringComparison.Ordinal);
        }

        // Where a redirect from url leads, checked like the first address. Throws when it leads anywhere else.
        public static string NextUrl(string url, string location)
        {
            if (string.IsNullOrEmpty(location)) throw new WebException("GitHub sent a redirect without an address.");
            Uri next;
            if (!Uri.TryCreate(new Uri(url), location.Trim(), out next)) throw new WebException("GitHub sent a redirect PolicyVice cannot read.");
            string s = next.AbsoluteUri;
            if (!AllowedUrl(s)) throw new WebException("A download from GitHub was sent to " + next.Scheme + "://" + next.Host + ", which PolicyVice does not trust, so it stopped.");
            return s;
        }

        static string FetchText(string url)
        {
            return GitHubFiles.FetchText(url);
        }

        static void Download(string url, string path, Action<int> progress)
        {
            int last = -1;
            GitHubFiles.Download(url, path, delegate (long done, long length)
            {
                if (progress == null || length <= 0) return;
                int pct = (int)Math.Min(100, done * 100 / length);
                if (pct != last) { last = pct; progress(pct); }
            }, null);
        }

        // SHA256SUMS.txt as text, refused when it is larger than MaxSums.
        public static string ReadSums(string path)
        {
            if (new FileInfo(path).Length > MaxSums) throw new InvalidOperationException(SumsName + " in the release is larger than expected, so nothing was installed.");
            return File.ReadAllText(path);
        }

        // The hash SHA256SUMS.txt gives for file, in lower case, or null. Lines are "<hash>  <file>" as sha256sum writes them.
        public static string ExpectedHash(string sums, string file)
        {
            foreach (string raw in (sums ?? "").Split('\n'))
            {
                string line = raw.Trim();
                int sp = line.IndexOf(' ');
                if (sp != 64 || !IsHex(line.Substring(0, 64))) continue;
                string name = line.Substring(sp).Trim().TrimStart('*');
                if (string.Equals(name, file, StringComparison.OrdinalIgnoreCase)) return line.Substring(0, 64).ToLowerInvariant();
            }
            return null;
        }

        static bool IsHex(string s)
        {
            foreach (char c in s)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            return true;
        }

        public static string FileHash(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder(64);
                foreach (byte b in h) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        // True when the file has the hash SHA256SUMS.txt gives for name.
        public static bool Matches(string sums, string name, string file)
        {
            string want = ExpectedHash(sums, name);
            return want != null && File.Exists(file) && FileHash(file) == want;
        }

        // A folder only this user can write: under %LOCALAPPDATA%, made new for each download.
        public static string UpdatesRoot
        {
            get
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
                return Path.Combine(Path.Combine(local, "PolicyVice"), "Updates");
            }
        }

        public static string NewWorkFolder(string root, string version)
        {
            string safe = Regex.Replace(version ?? "", "[^0-9A-Za-z.\\-]", "");
            string dir = Path.Combine(root, FolderPrefix + safe);
            if (Directory.Exists(dir))
            {
                try { Directory.Delete(dir, true); }
                catch (Exception) { dir = Path.Combine(root, FolderPrefix + safe + "-" + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)); }
            }
            Directory.CreateDirectory(dir);
            return dir;
        }

        // The version in a work folder's name, or null.
        public static string FolderVersion(string file)
        {
            string[] bits = (file ?? "").Split('\\', '/');
            string folder = bits.Length >= 2 ? bits[bits.Length - 2] : "";
            if (!folder.StartsWith(FolderPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            string v = folder.Substring(FolderPrefix.Length);
            int dash = v.IndexOf('-');
            return dash > 0 && v.Length - dash > 12 ? v.Substring(0, dash) : v;
        }

        // True when this copy was installed with the MSI, which writes InstallDir.
        public static bool IsInstalled(string exePath)
        {
            try
            {
                string dir;
                using (RegistryKey b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey k = b.OpenSubKey(@"SOFTWARE\PolicyVice"))
                    dir = k != null ? k.GetValue("InstallDir") as string : null;
                return SameFolder(dir, Path.GetDirectoryName(exePath));
            }
            catch (Exception) { return false; }
        }

        public static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            try { return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        // Why this release cannot be installed from PolicyVice, or null when it can.
        public static string WhyNotInstall(UpdateInfo r, bool installed)
        {
            if (r == null || !r.Newer) return "There is no newer version.";
            string blocked = InstallBlocked;
            if (blocked != null) return blocked;
            string name = installed ? MsiName : ExeName;
            if ((installed ? r.MsiUrl : r.ExeUrl) == null) return "This release has no " + name + ", so PolicyVice cannot install it.";
            if (r.SumsUrl == null && (installed ? r.MsiDigest : r.ExeDigest) == null) return "This release has no " + SumsName + ", and GitHub gives no checksum for " + name + ", so PolicyVice cannot check it before installing.";
            return null;
        }

        public static bool CanInstall(UpdateInfo r, bool installed)
        {
            return WhyNotInstall(r, installed) == null;
        }

        // Downloads SHA256SUMS.txt and the MSI or exe to a new folder and checks the hash. Returns the checked file.
        public static string Prepare(UpdateInfo r, bool installed, Action<int> progress)
        {
            string hash;
            return Prepare(r, installed, progress, out hash);
        }

        // The same, and gives the hash the file was checked against, for the helper to check it again before it installs.
        public static string Prepare(UpdateInfo r, bool installed, Action<int> progress, out string hash)
        {
            hash = null;
            string blocked = InstallBlocked;
            if (blocked != null) throw new InvalidOperationException(blocked);
            string url = installed ? r.MsiUrl : r.ExeUrl;
            string name = installed ? MsiName : ExeName;
            string why = WhyNotInstall(r, installed);
            if (why != null) throw new InvalidOperationException(why + " Download it from the release page.");
            string dir = NewWorkFolder(UpdatesRoot, r.Latest);
            string file = Path.Combine(dir, name);
            // SHA256SUMS.txt from the release first; the checksum GitHub gives for the file when the release has none.
            string want = null;
            if (r.SumsUrl != null)
            {
                string sumsPath = Path.Combine(dir, SumsName);
                Download(r.SumsUrl, sumsPath, null);
                want = ExpectedHash(ReadSums(sumsPath), name);
            }
            if (want == null) want = installed ? r.MsiDigest : r.ExeDigest;
            if (want == null) throw new InvalidOperationException(SumsName + " in the release does not list " + name + ". Download it from the release page.");
            Download(url, file, progress);
            if (!File.Exists(file) || FileHash(file) != want.ToLowerInvariant())
            {
                try { File.Delete(file); } catch (Exception) { }
                throw new InvalidOperationException("The downloaded " + name + " does not match its checksum, so it was not installed. Try again later, or download it from the release page.");
            }
            hash = want.ToLowerInvariant();
            return file;
        }

        // The arguments for the helper: --apply-update msi|exe "<file>" "<target>" <pid>.
        public static string HelperArgs(string file, string target, int pid)
        {
            return HelperArgs(file, null, target, pid);
        }

        // The same with the hash the file was checked against: --apply-update msi|exe:<sha256> "<file>" "<target>" <pid>.
        public static string HelperArgs(string file, string hash, string target, int pid)
        {
            bool msi = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            string kind = msi ? "msi" : "exe";
            if (hash != null && hash.Length == 64 && IsHex(hash)) kind += ":" + hash.ToLowerInvariant();
            return "--apply-update " + kind + " \"" + file + "\" \"" + target + "\" " + pid.ToString(CultureInfo.InvariantCulture);
        }

        // Opens the file so that it cannot be changed while it is used, after checking it still has the hash it was checked against when it
        // was downloaded. The folder is the user's, so anything running as the user could otherwise swap it before Windows asks for
        // administrator rights to install it.
        public static FileStream OpenChecked(string file, string hash)
        {
            if (hash == null || hash.Length != 64 || !IsHex(hash)) throw new InvalidOperationException("The update has no checksum to check it against, so it was not installed.");
            FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                string got;
                using (SHA256 h = SHA256.Create())
                {
                    StringBuilder sb = new StringBuilder(64);
                    foreach (byte b in h.ComputeHash(fs)) sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                    got = sb.ToString();
                }
                if (!string.Equals(got, hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The downloaded " + Path.GetFileName(file) + " was changed after it was checked, so it was not installed.");
                fs.Position = 0;
                return fs;
            }
            catch
            {
                fs.Dispose();
                throw;
            }
        }

        // After an install, at the next start: what to say when PolicyVice is still older than the version that was installed. Null when it
        // is that version or newer, or when no install was started. The usual cause is a release that holds the files of an older version:
        // the checksums match, so nothing else notices.
        public static string NotInstalled(string expected, string running)
        {
            if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(running)) return null;
            if (!IsNewer(expected, running)) return null;
            return "PolicyVice " + expected + " was installed, but this is still PolicyVice " + running + ".\r\n\r\n"
                + "Most likely the release " + expected + " on GitHub holds the files of an older version: PolicyVice.msi, PolicyVice.exe and SHA256SUMS.txt belong together, so the check of the download finds nothing wrong. "
                + "It can also be that the installer was stopped, or that this PolicyVice is not the installed one.";
        }

        // Starts a copy of this exe from the work folder as the helper. It closes PolicyVice, installs and starts PolicyVice again.
        // hash is the one Prepare checked the file against; the helper checks it again before it installs.
        public static void Launch(string file, string hash, string exePath)
        {
            bool msi = file.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            string dir = Path.GetDirectoryName(file);
            string helper = Path.Combine(dir, "PolicyVice-updater.exe");
            File.Copy(exePath, helper, true);
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(helper, HelperArgs(file, hash, exePath, System.Diagnostics.Process.GetCurrentProcess().Id));
            psi.UseShellExecute = false;
            psi.WorkingDirectory = dir;
            try
            {
                System.Diagnostics.Process.Start(psi);
            }
            catch (Exception)
            {
                if (!msi) throw;
                // Without the helper nothing holds the file while msiexec runs, so it is at least checked again first.
                using (FileStream held = OpenChecked(file, hash)) { }
                System.Diagnostics.ProcessStartInfo inst = new System.Diagnostics.ProcessStartInfo(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"),
                    "/i \"" + file + "\" /passive /norestart");
                inst.UseShellExecute = true;
                inst.Verb = "runas";
                System.Diagnostics.Process.Start(inst);
            }
        }

        // Removes work folders of earlier updates, but not the one this copy runs from, nor one just made.
        public static void CleanUp(string exePath)
        {
            try
            {
                string root = UpdatesRoot;
                if (!Directory.Exists(root)) return;
                string mine = Path.GetDirectoryName(exePath) ?? "";
                foreach (string d in Directory.GetDirectories(root, FolderPrefix + "*"))
                {
                    if (mine.StartsWith(d, StringComparison.OrdinalIgnoreCase)) continue;
                    if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d) < TimeSpan.FromMinutes(10)) continue;
                    try { Directory.Delete(d, true); } catch (Exception) { }
                }
            }
            catch (Exception) { }
        }
    }

    // What the helper window shows while it works.
    public interface IUpdateProgress
    {
        void Status(string text);
        void Problem(string text);
        void Finish();
    }

    // The helper started with --apply-update: waits for PolicyVice to close, installs the MSI or replaces the exe, and starts PolicyVice again.
    public sealed class UpdateJob
    {
        readonly bool msi;
        readonly string file, target, hash;
        readonly int pid;
        public readonly string Version;
        public int Result = 1;

        public UpdateJob(string[] args)
        {
            // "msi" or "exe", then ":" and the hash the file was checked against.
            string kind = args[1] ?? "";
            int colon = kind.IndexOf(':');
            if (colon >= 0) { hash = kind.Substring(colon + 1); kind = kind.Substring(0, colon); }
            msi = kind == "msi";
            file = args[2];
            target = args[3];
            int.TryParse(args[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid);
            Version = Updater.FolderVersion(file);
        }

        public static bool Is(string[] args)
        {
            if (args == null || args.Length < 5 || args[0] != "--apply-update") return false;
            string kind = args[1] ?? "";
            int colon = kind.IndexOf(':');
            if (colon >= 0) kind = kind.Substring(0, colon);
            return kind == "msi" || kind == "exe";
        }

        // The installer log of an MSI update, which the window offers when the install failed.
        public string LogPath
        {
            get { return Path.Combine(Path.GetDirectoryName(file), "install.log"); }
        }

        public string FilePath { get { return file; } }
        public bool IsMsi { get { return msi; } }

        // Waits for PolicyVice to close, then installs. Returns null when it worked, otherwise what went wrong. It can be called again
        // (Retry): PolicyVice is gone by then, so the wait is over at once.
        public string Install(IUpdateProgress ui)
        {
            string problem = null;
            try
            {
                ui.Status("Waiting for PolicyVice to close\u2026");
                System.Diagnostics.Process parent = null;
                try { parent = System.Diagnostics.Process.GetProcessById(pid); } catch (Exception) { }
                if (parent != null)
                    using (parent)
                    {
                        bool gone = false;
                        try { gone = parent.WaitForExit(15000); } catch (Exception) { gone = true; }
                        if (!gone)
                        {
                            ui.Status("PolicyVice is still open. Closing it\u2026");
                            CloseOrKill(parent);
                        }
                    }
                CloseOthers();
                if (msi)
                {
                    ui.Status("Installing PolicyVice" + (Version != null ? " " + Version : "") + ". Windows asks for administrator rights.");
                    problem = InstallMsi();
                }
                else
                {
                    ui.Status("Replacing PolicyVice.exe\u2026");
                    problem = ReplaceExe();
                }
            }
            catch (Exception ex) { problem = "The update stopped: " + ex.Message; }
            return problem;
        }

        // Starts PolicyVice again. Returns null, or what went wrong.
        public string Restart()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo(target);
                start.UseShellExecute = false;
                start.WorkingDirectory = Path.GetDirectoryName(target);
                System.Diagnostics.Process.Start(start);
                return null;
            }
            catch (Exception ex) { return "PolicyVice could not start again: " + ex.Message; }
        }

        public void Run(IUpdateProgress ui)
        {
            string problem = Install(ui);
            if (problem != null) ui.Problem(problem);
            ui.Status("Starting PolicyVice\u2026");
            string again = Restart();
            if (again != null) ui.Problem(again);
            Result = problem == null ? 0 : 1;
            ui.Finish();
        }

        // Other windows of the same PolicyVice.exe, which would keep the file in use.
        void CloseOthers()
        {
            string name = Path.GetFileNameWithoutExtension(target);
            string full = Path.GetFullPath(target);
            System.Diagnostics.Process[] all;
            try { all = System.Diagnostics.Process.GetProcessesByName(name); }
            catch (Exception) { return; }
            int self = System.Diagnostics.Process.GetCurrentProcess().Id;
            foreach (System.Diagnostics.Process p in all)
                using (p)
                {
                    if (p.Id == self) continue;
                    string path = null;
                    try { path = p.MainModule.FileName; } catch (Exception) { }
                    if (path == null || !string.Equals(Path.GetFullPath(path), full, StringComparison.OrdinalIgnoreCase)) continue;
                    CloseOrKill(p);
                }
        }

        static void CloseOrKill(System.Diagnostics.Process p)
        {
            try { if (p.HasExited) return; } catch (Exception) { return; }
            try { p.CloseMainWindow(); } catch (Exception) { }
            try { if (p.WaitForExit(8000)) return; } catch (Exception) { return; }
            try
            {
                p.Kill();
                p.WaitForExit(5000);
            }
            catch (Exception) { }
        }

        string InstallMsi()
        {
            string log = LogPath;
            try
            {
                System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"),
                    "/i \"" + file + "\" /passive /norestart /l*v \"" + log + "\"");
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                // Held open for reading only until msiexec has finished, so the checked MSI is the one installed.
                using (FileStream held = Updater.OpenChecked(file, hash))
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    p.WaitForExit();
                    int code = p.ExitCode;
                    if (code == 1618) return "Another installation is running. Try again when it has finished.";
                    if (code != 0 && code != 3010 && code != 1641)
                        return "The installation ended with code " + code + ". The installer log is " + log + ".";
                }
                return null;
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                return ex.NativeErrorCode == 1223 ? "The update was not installed, because administrator rights were not given." : "The installer could not start: " + ex.Message;
            }
        }

        string ReplaceExe()
        {
            Exception last = null;
            using (FileStream held = Updater.OpenChecked(file, hash))
            for (int i = 0; i < 20; i++)
            {
                try
                {
                    File.Copy(file, target, true);
                    return null;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(500);
                }
            }
            return "PolicyVice could not replace " + target + ": " + last.Message + "\r\n\r\nThe new version is in " + file + ". Copy it there yourself.";
        }
    }
}
