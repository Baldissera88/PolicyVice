namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Text.RegularExpressions;

    // A file of a GitHub release.
    public sealed class GitHubAsset
    {
        public string Name, Url;
        // In bytes, or 0 when GitHub did not say.
        public long Size;
    }

    // Reads GitHub releases and downloads their files, for the updater of PolicyVice and for the Vice tools it opens.
    public static class GitHubFiles
    {
        public const long MaxDownload = 256L * 1024 * 1024;
        static readonly Regex RxSize = new Regex("\"size\"\\s*:\\s*(\\d+)");

        // The download links in a reply of releases/latest for the named files. Only files of that repository's own
        // releases are taken. The size is the one GitHub gives in the same asset, before its link.
        public static Dictionary<string, GitHubAsset> Assets(string json, string repo, string[] names)
        {
            Dictionary<string, GitHubAsset> found = new Dictionary<string, GitHubAsset>(StringComparer.OrdinalIgnoreCase);
            json = json ?? "";
            StringBuilder alt = new StringBuilder();
            foreach (string n in names)
            {
                if (alt.Length > 0) alt.Append('|');
                alt.Append(Regex.Escape(n));
            }
            Regex rx = new Regex("\"browser_download_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(repo) + "/releases/download/[^\"/]+/(" + alt + "))\"", RegexOptions.IgnoreCase);
            int after = 0;
            string prefix = "https://github.com/" + repo + "/releases/download/";
            foreach (Match m in rx.Matches(json))
            {
                // The address as GitHub writes it: this repository in its own spelling and a plain tag (no "..", "\\", "%" or
                // spaces), so a changed answer cannot point an update at another path, even on github.com.
                string tagPart = m.Groups[1].Value.Substring(prefix.Length);
                tagPart = tagPart.Substring(0, tagPart.IndexOf('/'));
                if (!m.Groups[1].Value.StartsWith(prefix, StringComparison.Ordinal) || !RxTagPart.IsMatch(tagPart) || tagPart.IndexOf("..", StringComparison.Ordinal) >= 0)
                {
                    after = m.Index + m.Length;
                    continue;
                }
                GitHubAsset a = new GitHubAsset();
                a.Url = m.Groups[1].Value;
                a.Name = m.Groups[2].Value;
                foreach (string n in names) if (string.Equals(n, a.Name, StringComparison.OrdinalIgnoreCase)) a.Name = n;
                long size = 0;
                foreach (Match s in RxSize.Matches(json.Substring(after, m.Index - after)))
                    long.TryParse(s.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out size);
                a.Size = size;
                after = m.Index + m.Length;
                if (!found.ContainsKey(a.Name)) found[a.Name] = a;
            }
            return found;
        }

        static readonly Regex RxTagPart = new Regex("\\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\\z", RegexOptions.CultureInvariant);

        // The largest reply read as text: the release lists are far smaller.
        public const long MaxText = Updater.MaxText;
        public const int MaxRedirects = Updater.MaxRedirects;

        public static bool AllowedUrl(string url)
        {
            return Updater.AllowedUrl(url);
        }

        public static string NextUrl(string url, string location)
        {
            return Updater.NextUrl(url, location);
        }

        public static HttpWebRequest Request(string url, int timeout)
        {
            if (!AllowedUrl(url)) throw new WebException("PolicyVice downloads only over https from GitHub.");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "PolicyVice/" + AppInfo.Version;
            req.Timeout = timeout;
            req.ReadWriteTimeout = timeout;
            // Redirects are followed by Open, so that each address is checked before it is asked.
            req.AllowAutoRedirect = false;
            IWebProxy proxy = WebRequest.GetSystemWebProxy();
            if (proxy != null) proxy.Credentials = CredentialCache.DefaultNetworkCredentials;
            req.Proxy = proxy;
            return req;
        }

        // Asks url and follows at most MaxRedirects redirects, each to an allowed address only.
        static WebResponse Open(string url, int timeout, string accept)
        {
            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                HttpWebRequest req = Request(url, timeout);
                if (accept != null) req.Accept = accept;
                HttpWebResponse resp = (HttpWebResponse)req.GetResponse();
                int code = (int)resp.StatusCode;
                if (code < 300 || code > 399) return resp;
                string location = resp.Headers["Location"];
                resp.Close();
                url = NextUrl(url, location);
            }
            throw new WebException("GitHub sent too many redirects.");
        }

        public static string FetchText(string url)
        {
            using (WebResponse resp = Open(url, 10000, "application/vnd.github+json"))
            using (Stream s = resp.GetResponseStream())
                return ReadText(s, MaxText);
        }

        // Reads UTF-8 text up to max bytes; a longer reply is refused rather than held in memory.
        public static string ReadText(Stream s, long max)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buf = new byte[81920];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (ms.Length + n > max) throw new IOException("The reply from GitHub is larger than expected.");
                    ms.Write(buf, 0, n);
                }
                return new UTF8Encoding(false).GetString(ms.GetBuffer(), 0, (int)ms.Length);
            }
        }

        // Writes the file to a new path. progress gets the bytes so far and the whole size, or 0 when not known.
        // cancelled is asked between reads; the part file is removed when it says yes.
        public static void Download(string url, string path, Action<long, long> progress, Func<bool> cancelled)
        {
            bool ok = false;
            bool created = false;
            try
            {
                using (WebResponse resp = Open(url, 60000, null))
                using (Stream src = resp.GetResponseStream())
                {
                    if (resp.ContentLength > MaxDownload) throw new IOException("The download is larger than expected.");
                    using (FileStream dst = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        created = true;
                        long length = resp.ContentLength > 0 ? resp.ContentLength : 0;
                        byte[] buf = new byte[81920];
                        int n;
                        long total = 0;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0)
                        {
                            if (cancelled != null && cancelled()) throw new OperationCanceledException("The download was cancelled.");
                            dst.Write(buf, 0, n);
                            total += n;
                            if (total > MaxDownload) throw new IOException("The download is larger than expected.");
                            if (progress != null) progress(total, length);
                        }
                    }
                }
                ok = true;
            }
            finally
            {
                // Only a file this download made is removed, never one that was there before.
                if (!ok && created) try { File.Delete(path); } catch (Exception) { }
            }
        }
    }

    // What GitHub says about the latest release of LogVice.
    public sealed class ToolRelease
    {
        public string Version, Url, Error;
        public GitHubAsset Msi, Exe, Sums;
    }

    // How LogVice can be got here, decided before anything is downloaded.
    public enum ToolWay
    {
        // Install LogVice.msi: the user is an administrator on a PC that is not deploying.
        Install,
        // Keep LogVice.exe in PolicyVice's folder under %LOCALAPPDATA%.
        Keep,
        // A device that deploys: LogVice.exe in a temporary folder for this session only.
        Temp,
        // Windows PE: LogVice needs the full Windows.
        NeedsWindows,
        Blocked
    }

    // What decides the way. Filled from the same checks as the update gate.
    public sealed class ToolContext
    {
        public bool Window, Screenshot, WinPE, System, Oobe, TaskSequence, Policy, Admin;

        public static ToolContext From(UpdateContext u, bool admin)
        {
            ToolContext c = new ToolContext();
            if (u == null) return c;
            c.Window = u.Window;
            c.Screenshot = u.Screenshot;
            c.WinPE = u.WinPE;
            c.System = u.System;
            c.Oobe = u.Oobe;
            c.TaskSequence = u.TaskSequence;
            c.Policy = u.Policy;
            c.Admin = admin;
            return c;
        }

        public bool DeviceDeploys
        {
            get { return Oobe || TaskSequence; }
        }
    }

    // The web as LogViceGet uses it. Replaced in the tests.
    public interface IReleaseWeb
    {
        string Text(string url);
        // progress gets the bytes so far and the whole size, or 0. cancelled is asked while it downloads.
        void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled);
    }

    public sealed class GitHubReleaseWeb : IReleaseWeb
    {
        public string Text(string url)
        {
            return GitHubFiles.FetchText(url);
        }

        public void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled)
        {
            GitHubFiles.Download(url, path, progress, cancelled);
        }
    }

    public sealed class ToolException : Exception
    {
        public ToolException(string message) : base(message) { }
    }

    // Where LogVice ended up.
    public sealed class ToolResult
    {
        public string Exe;
        public ToolWay Way;
        public string Version;
    }

    // Gets one of the Vice tools from its GitHub releases when it is not on this PC, only after the user asked for it.
    // LogVice and TrackVice have the same kind of release: <Name>.exe, <Name>.msi and SHA256SUMS.txt.
    public sealed class ToolGet
    {
        public readonly string Name, Repo, ReleasesUrl, ApiUrl, MsiName, ExeName, PrefName;

        public static readonly ToolGet LogVice = new ToolGet("LogVice");
        public static readonly ToolGet TrackVice = new ToolGet("TrackVice");

        public ToolGet(string name)
        {
            Name = name;
            Repo = "Baldissera88/" + name;
            ReleasesUrl = "https://github.com/" + Repo + "/releases";
            ApiUrl = "https://api.github.com/repos/" + Repo + "/releases/latest";
            MsiName = name + ".msi";
            ExeName = name + ".exe";
            PrefName = name + "Path";
            rxUrl = new Regex("\"html_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(Repo) + "/releases/tag/[^\"]+)\"", RegexOptions.IgnoreCase);
            string n = name;
            InstalledExe = delegate
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), n + "\\" + n + ".exe");
            };
        }

        public static IReleaseWeb Web = new GitHubReleaseWeb();
        // Installs the MSI and returns the exit code of msiexec. Replaced in the tests.
        public static Func<string, int> RunMsi = InstallMsi;
        // Where the MSI puts the exe.
        public Func<string> InstalledExe;
        // A copy in a temporary folder, for this session only, on a device that deploys.
        public string SessionExe;

        // Says how the tool can be got here, and why not when it cannot.
        public ToolWay Way(ToolContext c, out string reason)
        {
            reason = null;
            if (c == null || !c.Window) { reason = "PolicyVice downloads " + Name + " only from its window."; return ToolWay.Blocked; }
            if (c.Screenshot) { reason = "No download while PolicyVice takes a screenshot."; return ToolWay.Blocked; }
            if (c.WinPE) { reason = Name + " needs the full Windows and does not run in Windows PE. " + (Name == "LogVice" ? "Open the logs after Windows is installed, or copy them to another PC." : "Open it after Windows is installed."); return ToolWay.NeedsWindows; }
            if (c.Policy) { reason = "Your organization has turned off downloads from GitHub with the policy value " + UpdateGate.PolicyValue + ". Find " + ExeName + ", or ask for it to be installed."; return ToolWay.Blocked; }
            if (c.DeviceDeploys) return ToolWay.Temp;
            if (c.System) { reason = "PolicyVice does not download " + Name + " while it runs as SYSTEM."; return ToolWay.Blocked; }
            return c.Admin ? ToolWay.Install : ToolWay.Keep;
        }

        // The question before anything is downloaded.
        public string Question(ToolRelease r)
        {
            string v = r != null && r.Version != null ? " " + r.Version : "";
            return Name + " is not on this PC. Download " + Name + v + " from GitHub?";
        }

        // What it opens, for the sentences below: LogVice opens the logs, TrackVice opens itself.
        string Opens
        {
            get { return Name == "LogVice" ? "opens the logs in it" : "opens it"; }
        }

        // What Download and open does, in one or two sentences.
        public string WhatHappens(ToolWay w, ToolRelease r, bool open)
        {
            string size = r != null ? SizeText(w == ToolWay.Install ? r.Msi : r.Exe) : null;
            string from = "PolicyVice downloads " + (w == ToolWay.Install ? MsiName : ExeName) + (size != null ? " (" + size + ")" : "") + " from github.com/" + Repo + " and checks it against the release's " + Updater.SumsName + ". ";
            switch (w)
            {
                case ToolWay.Install: return from + "Then it installs " + Name + " for everyone on this PC" + (open ? " and " + Opens + "." : ".");
                case ToolWay.Keep: return from + "Then it keeps " + ExeName + " in " + KeepFolder + (open ? " and " + Opens : "") + ". Nothing is installed.";
                case ToolWay.Temp: return from + "This device is deploying, so nothing is installed: " + ExeName + " is kept in a temporary folder until PolicyVice closes.";
                default: return null;
            }
        }

        public static string SizeText(GitHubAsset a)
        {
            if (a == null || a.Size <= 0) return null;
            return Bytes(a.Size);
        }

        public static string Bytes(long n)
        {
            if (n < 1024 * 1024) return Math.Max(1, (n + 1023) / 1024).ToString(CultureInfo.InvariantCulture) + " KB";
            return (n / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
        }

        // Asks GitHub for the latest release. Only the release information is read, nothing is downloaded.
        public ToolRelease Latest()
        {
            ToolRelease r = new ToolRelease();
            try { Parse(Web.Text(ApiUrl), r); }
            catch (WebException ex)
            {
                HttpWebResponse hr = ex.Response as HttpWebResponse;
                string limit = hr == null ? null : RateLimit((int)hr.StatusCode, hr.Headers["X-RateLimit-Remaining"], hr.Headers["Retry-After"], hr.Headers["X-RateLimit-Reset"]);
                r.Error = limit ?? (hr != null && hr.StatusCode == HttpStatusCode.NotFound ? Name + " has no release on GitHub yet." : "GitHub could not be reached.");
            }
            catch (Exception) { r.Error = "GitHub could not be reached."; }
            return r;
        }

        // GitHub answers 403 or 429 when the hourly limit of questions without a sign-in is used up, from this network
        // address. Then it says so, with the time it ends when GitHub gives it. Null for any other answer.
        public static string RateLimit(int status, string remaining, string retryAfter, string resetEpoch)
        {
            if (status != 403 && status != 429) return null;
            bool limited = (remaining != null && remaining.Trim() == "0") || !string.IsNullOrEmpty(retryAfter) || status == 429;
            if (!limited) return null;
            string when = "";
            long epoch;
            if (resetEpoch != null && long.TryParse(resetEpoch.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out epoch) && epoch > 0 && epoch < 32503680000L)
                when = " It ends at " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch).ToString("HH:mm", CultureInfo.InvariantCulture) + " UTC.";
            else
            {
                int seconds;
                if (retryAfter != null && int.TryParse(retryAfter.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out seconds) && seconds > 0)
                    when = " Try again in " + Math.Max(1, (seconds + 59) / 60) + " minutes.";
            }
            return "GitHub's rate limit for this network address is used up for now." + when;
        }

        static readonly Regex RxTag = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
        readonly Regex rxUrl;

        public void Parse(string json, ToolRelease r)
        {
            json = json ?? "";
            Match tag = RxTag.Match(json);
            if (!tag.Success) { r.Error = "GitHub returned no version of " + Name + "."; return; }
            r.Version = tag.Groups[1].Value.Trim().TrimStart('v', 'V');
            Match url = rxUrl.Match(json);
            r.Url = url.Success ? LaunchGuard.WebLinkOr(url.Groups[1].Value, ReleasesUrl) : ReleasesUrl;
            Dictionary<string, GitHubAsset> a = GitHubFiles.Assets(json, Repo, new string[] { MsiName, ExeName, Updater.SumsName });
            a.TryGetValue(MsiName, out r.Msi);
            a.TryGetValue(ExeName, out r.Exe);
            a.TryGetValue(Updater.SumsName, out r.Sums);
            if (r.Sums == null) r.Error = "The " + Name + " release has no " + Updater.SumsName + ", so its files cannot be checked.";
            else if (r.Exe == null && r.Msi == null) r.Error = "The " + Name + " release has no " + ExeName + " or " + MsiName + ".";
        }

        string keepFolder;

        // PolicyVice's own folder for the tool, under %LOCALAPPDATA%. Set in the tests.
        public string KeepFolder
        {
            set { keepFolder = value; }
            get
            {
                if (keepFolder != null) return keepFolder;
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
                return Path.Combine(Path.Combine(local, "PolicyVice"), Name);
            }
        }

        // A new folder for this session under the temporary folder. As SYSTEM in a task sequence that is C:\Windows\Temp,
        // where every user may add files to new folders, and the exe would then start as SYSTEM from it. So the folder
        // gets its own access list: only SYSTEM, the administrators and this user, nothing inherited.
        public string NewTempFolder()
        {
            string dir = Path.Combine(Path.GetTempPath(), "PolicyVice-" + Name + "-" + Guid.NewGuid().ToString("N"));
            CreatePrivateFolder(dir);
            return dir;
        }

        // The access list of such a folder, for the user with the SID given.
        public static string PrivateFolderSddl(string userSid)
        {
            string sddl = "D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";
            if (!string.IsNullOrEmpty(userSid) && userSid != "S-1-5-18" && System.Text.RegularExpressions.Regex.IsMatch(userSid, "^S-1-[0-9-]+$"))
                sddl += "(A;OICI;FA;;;" + userSid + ")";
            return sddl;
        }

        // Makes a new folder that nobody else made first, with the access list above on Windows.
        public static void CreatePrivateFolder(string dir)
        {
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("The folder " + dir + " is already there, so it was not used.");
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                Directory.CreateDirectory(dir);
                return;
            }
            string sid;
            using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent()) sid = id.User.Value;
            System.Security.AccessControl.DirectorySecurity ds = new System.Security.AccessControl.DirectorySecurity();
            ds.SetSecurityDescriptorSddlForm(PrivateFolderSddl(sid));
            Directory.CreateDirectory(dir, ds);
        }

        // Downloads, checks and puts the tool where the way says. work is an empty folder for the download.
        // Throws ToolException with a plain message when it stops; OperationCanceledException when cancelled.
        public ToolResult Get(ToolRelease r, ToolContext c, string work, ISettingStore prefs, Action<long, long> progress, Func<bool> cancelled)
        {
            string reason;
            ToolWay w = Way(c, out reason);
            if (w == ToolWay.Blocked || w == ToolWay.NeedsWindows) throw new ToolException(reason);
            if (r == null || r.Error != null) throw new ToolException(r == null ? "There is no " + Name + " release to download." : r.Error);
            // An administrator without an MSI in the release still gets the exe in the folder.
            if (w == ToolWay.Install && r.Msi == null) w = ToolWay.Keep;
            GitHubAsset asset = w == ToolWay.Install ? r.Msi : r.Exe;
            if (asset == null) throw new ToolException("The " + Name + " release has no " + (w == ToolWay.Install ? MsiName : ExeName) + ". Download it from " + (r.Url ?? ReleasesUrl) + ".");
            Directory.CreateDirectory(work);
            string sumsPath = Path.Combine(work, Updater.SumsName);
            string file = Path.Combine(work, asset.Name);
            Web.Save(r.Sums.Url, sumsPath, null, cancelled);
            string sums;
            try { sums = Updater.ReadSums(sumsPath); }
            catch (InvalidOperationException ex) { throw new ToolException(ex.Message); }
            if (Updater.ExpectedHash(sums, asset.Name) == null)
                throw new ToolException(Updater.SumsName + " in the " + Name + " release does not list " + asset.Name + ", so it cannot be checked. Nothing was installed.");
            Web.Save(asset.Url, file, progress, cancelled);
            if (!Updater.Matches(sums, asset.Name, file))
            {
                try { File.Delete(file); } catch (Exception) { }
                throw new ToolException("The downloaded " + asset.Name + " does not match its checksum in " + Updater.SumsName + ", so it was not used and nothing was installed. Try again later, or download " + Name + " from " + (r.Url ?? ReleasesUrl) + ".");
            }
            ToolResult res = new ToolResult();
            res.Way = w;
            res.Version = r.Version;
            switch (w)
            {
                case ToolWay.Install:
                    // Held open for reading while Windows asks for administrator rights and installs, so the MSI cannot be swapped.
                    int code;
                    using (FileStream held = Updater.OpenChecked(file, Updater.ExpectedHash(sums, asset.Name))) code = RunMsi(file);
                    if (code == 1223) throw new ToolException(Name + " was not installed, because administrator rights were not given.");
                    if (code == 1618) throw new ToolException("Another installation is running. Try again when it has finished.");
                    if (code != 0 && code != 3010 && code != 1641) throw new ToolException("The " + Name + " installation ended with code " + code + ".");
                    res.Exe = InstalledExe();
                    // The MSI registers the tool, so it is found without a saved path.
                    if (prefs != null) prefs.Set(PrefName, null);
                    break;
                case ToolWay.Keep:
                    Directory.CreateDirectory(KeepFolder);
                    string target = Path.Combine(KeepFolder, ExeName);
                    File.Copy(file, target, true);
                    res.Exe = target;
                    if (prefs != null) prefs.Set(PrefName, target);
                    break;
                default:
                    // The checked file stays where it is, in the temporary folder, and is not remembered after this session.
                    res.Exe = file;
                    SessionExe = file;
                    break;
            }
            return res;
        }

        static int InstallMsi(string file)
        {
            string log = Path.Combine(Path.GetDirectoryName(file), "install.log");
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "msiexec.exe"),
                "/i \"" + file + "\" /passive /norestart /l*v \"" + log + "\"");
            psi.UseShellExecute = true;
            psi.Verb = "runas";
            try
            {
                using (System.Diagnostics.Process p = System.Diagnostics.Process.Start(psi))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex) { return ex.NativeErrorCode == 1223 ? 1223 : 1603; }
        }

        // Removes the temporary copy when PolicyVice closes. The tool may still have it open, so this only tries.
        public void CleanUpSession()
        {
            string exe = SessionExe;
            if (exe == null) return;
            try { Directory.Delete(Path.GetDirectoryName(exe), true); } catch (Exception) { }
        }

        // The version of an exe, or null.
        public static string VersionOf(string exe)
        {
            try
            {
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return null;
                System.Diagnostics.FileVersionInfo v = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
                string s = v.ProductVersion ?? v.FileVersion;
                return string.IsNullOrEmpty(s) ? null : s.Trim();
            }
            catch (Exception) { return null; }
        }

        // Where the tool is on this PC, or null: the path the user chose, where its MSI registered it, beside PolicyVice,
        // Program Files, and the copies Download keeps. tests replace the registry and the file check.
        public string Find(string custom, bool admin, Func<string, string> installDir, Func<string, string> appPath, string beside, Func<string, bool> exists)
        {
            List<string> candidates = new List<string>();
            // The chosen path is stored per user. When PolicyVice runs as administrator it would start that program
            // as administrator, so only trust it then when it is in a folder that only administrators can change.
            if (!string.IsNullOrEmpty(custom) && (!admin || UnderProgramFiles(custom))) candidates.Add(custom);
            try
            {
                string dir = installDir == null ? null : installDir(Name);
                if (!string.IsNullOrEmpty(dir)) candidates.Add(Path.Combine(dir, ExeName));
                string exe = appPath == null ? null : appPath(ExeName);
                if (!string.IsNullOrEmpty(exe)) candidates.Add(exe.Trim('"'));
            }
            catch (Exception) { }
            // An administrator only uses a copy beside PolicyVice when PolicyVice itself is under Program Files, so a copy
            // in a folder a user can change is never started with admin rights.
            if (!string.IsNullOrEmpty(beside) && (!admin || UnderProgramFiles(beside))) candidates.Add(Path.Combine(beside, ExeName));
            candidates.Add(InstalledExe());
            if (!admin) candidates.Add(Path.Combine(KeepFolder, ExeName));
            if (SessionExe != null) candidates.Add(SessionExe);
            foreach (string c in candidates)
            {
                try { if (!string.IsNullOrEmpty(c) && exists(c)) return c; } catch (Exception) { }
            }
            return null;
        }

        public static bool UnderProgramFiles(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                foreach (Environment.SpecialFolder f in new Environment.SpecialFolder[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
                {
                    string root = Environment.GetFolderPath(f);
                    if (!string.IsNullOrEmpty(root) && full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception) { }
            return false;
        }
    }
}
