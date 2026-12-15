namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    public static class UpdaterTests
    {
        const string Release =
            "{\"tag_name\":\"v0.4.0\",\"draft\":false,\"prerelease\":false," +
            "\"html_url\":\"https://github.com/Baldissera88/PolicyVice/releases/tag/v0.4.0\"," +
            "\"assets\":[{\"size\":1,\"browser_download_url\":\"https://github.com/Baldissera88/PolicyVice/releases/download/v0.4.0/PolicyVice.msi\"}," +
            "{\"size\":2,\"browser_download_url\":\"https://github.com/Baldissera88/PolicyVice/releases/download/v0.4.0/PolicyVice.exe\"}," +
            "{\"size\":3,\"browser_download_url\":\"https://github.com/Baldissera88/PolicyVice/releases/download/v0.4.0/SHA256SUMS.txt\"}," +
            "{\"size\":4,\"browser_download_url\":\"https://github.com/evil/other/releases/download/v0.4.0/PolicyVice.exe\"}]," +
            "\"body\":\"## Notes\\r\\n\\r\\n- **One** thing\\r\\n- `Two` things\"}";

        public static void Run()
        {
            Dictionary<string, string> prefs = new Dictionary<string, string>();
            Updater.GetPref = delegate (string n) { string v; return prefs.TryGetValue(n, out v) ? v : null; };
            Updater.SetPref = delegate (string n, string v) { if (v == null) prefs.Remove(n); else prefs[n] = v; };
            bool pCheck = false, pInstall = false;
            Updater.Policy = delegate (string n) { return n == Updater.PolicyCheck ? pCheck : pInstall; };

            UpdateInfo r = new UpdateInfo();
            Updater.Parse(Release, "0.3.2", r);
            T.Equal("0.4.0", r.Latest, "latest version without v");
            T.Check(r.Newer, "0.4.0 is newer than 0.3.2");
            T.Check(r.MsiUrl != null && r.MsiUrl.EndsWith("v0.4.0/PolicyVice.msi"), "msi link");
            T.Check(r.ExeUrl != null && r.ExeUrl.Contains("Baldissera88/PolicyVice"), "exe link is from this repository only");
            T.Check(r.SumsUrl != null, "sums link");
            T.Equal("Notes\n\n\u2022 One thing\n\u2022 Two things", r.Notes, "notes as plain lines");

            UpdateInfo same = new UpdateInfo();
            Updater.Parse(Release, "0.4.0", same);
            T.Check(!same.Newer, "same version is not newer");
            T.Check(Updater.IsNewer("0.10.0", "0.9.9"), "numbers, not text");
            T.Check(!Updater.IsNewer("0.3.2", "0.4.0"), "older is not newer");
            T.Check(!Updater.IsNewer("junk", "0.4.0"), "junk is not newer");

            UpdateInfo pre = new UpdateInfo();
            Updater.Parse(Release.Replace("v0.4.0\",\"draft", "v0.5.0-beta\",\"draft"), "0.3.2", pre);
            T.Check(pre.Prerelease && !pre.Newer, "a pre-release is not offered");

            string a = new string('a', 64), b = new string('B', 64);
            string sums = a + "  PolicyVice.msi\n" + b + " *PolicyVice.exe\n";
            T.Equal(a, Updater.ExpectedHash(sums, "PolicyVice.msi"), "hash of the msi");
            T.Equal(new string('b', 64), Updater.ExpectedHash(sums, "PolicyVice.exe"), "hash of the exe, lower case, binary marker");
            T.Equal(null, Updater.ExpectedHash(sums, "Other.exe"), "no hash for a file not listed");

            string dir = Path.Combine(Path.GetTempPath(), "policyvice-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "PolicyVice.exe");
                File.WriteAllText(f, "hello");
                string hash = Updater.FileHash(f);
                T.Equal("2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824", hash, "SHA-256 of a file");
                T.Check(Updater.Matches(hash + "  PolicyVice.exe\n", "PolicyVice.exe", f), "a file with the listed hash matches");
                T.Check(!Updater.Matches(a + "  PolicyVice.exe\n", "PolicyVice.exe", f), "a file with another hash does not match");
                T.Equal("0.4.0", Updater.FolderVersion(Path.Combine(Path.Combine(dir, "PolicyVice-update-0.4.0"), "PolicyVice.msi")), "version from the work folder");
                string w = Updater.NewWorkFolder(dir, "0.4.0/../x");
                T.Check(Directory.Exists(w) && Path.GetDirectoryName(w) == dir, "work folder stays under the root");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            string args = Updater.HelperArgs(@"C:\u\PolicyVice-update-0.4.0\PolicyVice.msi", @"C:\Program Files\PolicyVice\PolicyVice.exe", 42);
            T.Equal("--apply-update msi \"C:\\u\\PolicyVice-update-0.4.0\\PolicyVice.msi\" \"C:\\Program Files\\PolicyVice\\PolicyVice.exe\" 42", args, "helper arguments");
            T.Check(UpdateJob.Is(new string[] { "--apply-update", "exe", "a", "b", "1" }), "helper arguments are recognised");
            T.Check(!UpdateJob.Is(new string[] { "/list" }), "other arguments are not");

            // The check.
            int fetched = 0;
            Updater.Fetch = delegate (string url) { fetched++; return Release; };
            UpdateInfo c = Updater.Check();
            T.Equal(1, fetched, "check asks GitHub");
            T.Check(c.Error == null && c.CheckedUtc != default(DateTime), "check has no error");
            T.Check(!Updater.DueAt(DateTime.UtcNow.AddSeconds(30)), "no second check within two minutes");
            T.Check(Updater.DueAt(DateTime.UtcNow.AddMinutes(5)), "a check at the next start is due");
            T.Equal(8, Updater.FirstCheckSeconds, "first check after 8 seconds");
            T.Equal(6, Updater.RepeatHours, "repeat every 6 hours");
            T.Check(Updater.DueAt(DateTime.UtcNow.AddHours(21)), "a check is due after 20 hours");

            Updater.CheckOn = false;
            fetched = 0;
            UpdateInfo off = Updater.Check();
            T.Check(fetched == 0 && off.Error != null, "turned off in Settings: GitHub is not asked");
            Updater.CheckOn = true;
            pCheck = true;
            off = Updater.Check();
            T.Check(fetched == 0 && off.Error != null && off.Error.Contains(Updater.PolicyCheck), "turned off by policy: GitHub is not asked");
            pCheck = false;

            Updater.Fetch = delegate (string url) { throw new System.Net.WebException("offline"); };
            T.Equal("GitHub could not be reached.", Updater.Check().Error, "offline says so");

            // Installing is off until it is turned on, and the policy turns it off for everyone.
            T.Check(Updater.InstallBlocked != null, "install is off by default");
            T.Check(!Updater.CanInstall(r, true), "cannot install while it is off");
            Updater.InstallOn = true;
            T.Check(Updater.InstallBlocked == null, "install can be turned on");
            T.Check(Updater.CanInstall(r, true) && Updater.CanInstall(r, false), "installable from the msi and the exe");
            pInstall = true;
            T.Check(Updater.InstallBlocked != null && Updater.InstallBlocked.Contains(Updater.PolicyInstall), "policy turns install off");
            T.Check(!Updater.CanInstall(r, true), "cannot install by policy");
            pInstall = false;
            UpdateInfo nosums = new UpdateInfo();
            Updater.Parse(Release.Replace("SHA256SUMS.txt", "Other.txt"), "0.3.2", nosums);
            T.Check(!Updater.CanInstall(nosums, true), "no checksum file, no automatic install");
            T.Check(Updater.WhyNotInstall(nosums, true).Contains("SHA256SUMS.txt"), "says why: no checksum");

            // GitHub gives a digest for each file, which is used when the release has no SHA256SUMS.txt.
            string h1 = new string('a', 64), h2 = new string('c', 64);
            string withDigest =
                "{\"tag_name\":\"v0.4.0\",\"assets\":[" +
                "{\"size\":1,\"digest\":\"sha256:" + h1 + "\",\"download_count\":0,\"browser_download_url\":\"https://github.com/Baldissera88/PolicyVice/releases/download/v0.4.0/PolicyVice.msi\"}," +
                "{\"size\":2,\"digest\":\"sha256:" + h2.ToUpperInvariant() + "\",\"download_count\":0,\"browser_download_url\":\"https://github.com/Baldissera88/PolicyVice/releases/download/v0.4.0/PolicyVice.exe\"}]}";
            UpdateInfo dg = new UpdateInfo();
            Updater.Parse(withDigest, "0.3.2", dg);
            T.Equal(h1, dg.MsiDigest, "digest of the msi");
            T.Equal(h2, dg.ExeDigest, "digest of the exe, lower case");
            T.Check(dg.SumsUrl == null && Updater.CanInstall(dg, true) && Updater.CanInstall(dg, false), "a digest is enough without SHA256SUMS.txt");
            UpdateInfo nomsi = new UpdateInfo();
            Updater.Parse(withDigest.Replace("PolicyVice.msi", "Other.msi"), "0.3.2", nomsi);
            T.Check(Updater.WhyNotInstall(nomsi, true).Contains("PolicyVice.msi"), "says why: no msi");
            T.Check(Updater.WhyNotInstall(same, true) == "There is no newer version.", "no newer version");
            pInstall = true;
            T.Check(Updater.WhyNotInstall(dg, true).Contains(Updater.PolicyInstall), "says why: policy");
            pInstall = false;
        }

        sealed class FakeReg : IRegSource
        {
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, string[]> Keys = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            public List<string> Denied { get { return new List<string>(); } }
            public string[] SubKeys(string path) { string[] k; return Keys.TryGetValue(path, out k) ? k : new string[0]; }
            public string[] ValueNames(string path) { return new string[0]; }
            public RegValue Get(string path, string name) { string v; return Values.TryGetValue(path + "|" + name, out v) ? new RegValue("REG_DWORD", v) : null; }
        }

        // The hardened download rules, the gate, the helper arguments with a hash, and the notes of a release.
        public static void RunHardening()
        {
            Dictionary<string, string> prefs = new Dictionary<string, string>();
            Updater.GetPref = delegate (string n) { string v; return prefs.TryGetValue(n, out v) ? v : null; };
            Updater.SetPref = delegate (string n, string v) { if (v == null) prefs.Remove(n); else prefs[n] = v; };
            Updater.Policy = delegate (string n) { return false; };
            Updater.Gate = null;
            Updater.InstallGate = null;
            Updater.Hold = null;

            // Only https to GitHub's own hosts.
            T.Check(Updater.AllowedUrl("https://github.com/Baldissera88/PolicyVice/releases/download/v3.0.0/PolicyVice.msi"), "github.com is allowed");
            T.Check(Updater.AllowedUrl("https://api.github.com/repos/Baldissera88/PolicyVice/releases/latest"), "api.github.com is allowed");
            T.Check(Updater.AllowedUrl("https://objects.githubusercontent.com/x/y"), "the storage host of a release file is allowed");
            T.Check(!Updater.AllowedUrl("http://github.com/x"), "http is refused");
            T.Check(!Updater.AllowedUrl("https://evil.example/github.com"), "another host is refused");
            T.Check(!Updater.AllowedUrl("https://github.com.evil.example/x"), "a host that only starts with github.com is refused");
            T.Check(!Updater.AllowedUrl("https://evilgithubusercontent.com/x"), "a host that only ends like the storage host is refused");
            T.Check(!Updater.AllowedUrl("https://user@github.com/x"), "a user name in the address is refused");
            T.Check(!Updater.AllowedUrl("https://github.com:8443/x"), "another port is refused");
            T.Check(!Updater.AllowedUrl("https://127.0.0.1/x"), "an IP address is refused");
            T.Check(!Updater.AllowedUrl(null) && !Updater.AllowedUrl("") && !Updater.AllowedUrl("not a url"), "no address, no download");

            // Redirects are checked one by one.
            string from = "https://github.com/Baldissera88/PolicyVice/releases/download/v3.0.0/PolicyVice.msi";
            T.Equal("https://objects.githubusercontent.com/a/b", Updater.NextUrl(from, "https://objects.githubusercontent.com/a/b"), "a redirect to the storage host is followed");
            T.Equal("https://github.com/other", Updater.NextUrl(from, "/other"), "a relative redirect stays on the host");
            bool threw = false;
            try { Updater.NextUrl(from, "https://evil.example/PolicyVice.msi"); } catch (System.Net.WebException) { threw = true; }
            T.Check(threw, "a redirect to another host stops the download");
            threw = false;
            try { Updater.NextUrl(from, "http://github.com/x"); } catch (System.Net.WebException) { threw = true; }
            T.Check(threw, "a redirect to http stops the download");
            threw = false;
            try { Updater.NextUrl(from, ""); } catch (System.Net.WebException) { threw = true; }
            T.Check(threw, "a redirect without an address stops the download");

            // A tag that is not a plain tag, or another spelling of the repository, is not taken.
            string odd = "{\"tag_name\":\"v3.0.0\",\"assets\":[" +
                "{\"browser_download_url\":\"https://github.com/Baldissera88/PolicyVice/releases/download/v%2e%2e/PolicyVice.exe\"}," +
                "{\"browser_download_url\":\"https://github.com/baldissera88/policyvice/releases/download/v3.0.0/PolicyVice.msi\"}," +
                "{\"browser_download_url\":\"https://github.com/Baldissera88/PolicyVice/releases/download/v3.0.0/SHA256SUMS.txt\"}]}";
            UpdateInfo o = new UpdateInfo();
            Updater.Parse(odd, "2.3.0", o);
            T.Check(o.ExeUrl == null && o.MsiUrl == null && o.SumsUrl != null, "only plain tags of this repository are taken");

            // A release page that is not a GitHub link is not opened.
            UpdateInfo bad = new UpdateInfo();
            Updater.Parse("{\"tag_name\":\"v3.0.0\",\"html_url\":\"https://github.com/Baldissera88/PolicyVice/releases/tag/v3.0.0\"}", "2.3.0", bad);
            T.Check(LaunchGuard.IsWebLink(bad.Url), "the release page is a web link");
            T.Check(!LaunchGuard.IsWebLink("file:///C:/Windows/System32/cmd.exe") && !LaunchGuard.IsWebLink("https://github.com/x y") && !LaunchGuard.IsWebLink("https://evil.example/") && !LaunchGuard.IsWebLink("https://github.com@evil.example/"), "other links are not web links");
            T.Equal(Updater.ReleasesUrl, LaunchGuard.WebLinkOr("javascript:alert(1)", Updater.ReleasesUrl), "a link that is not one falls back");

            // The release notes: markdown without the verify block and the deployment table.
            string body = "{\"tag_name\":\"v3.0.0\",\"body\":\"### Verify this download\\r\\n\\r\\n```\\r\\nabc  PolicyVice.msi\\r\\n```\\r\\n\\r\\n### What's new\\r\\n\\r\\n- **Item** one\\r\\n\\r\\n### Deployment\\r\\n\\r\\n| Product code | x |\"}";
            UpdateInfo notes = new UpdateInfo();
            Updater.Parse(body, "2.3.0", notes);
            T.Equal("- **Item** one", notes.NotesMarkdown, "notes without the verify block and the deployment table");
            T.Equal("\u2022 Item one", notes.Notes, "the same notes as plain text");

            // The helper arguments carry the hash, and the helper reads them back.
            string hash = new string('a', 64);
            string args = Updater.HelperArgs(@"C:\u\PolicyVice-update-3.0.0\PolicyVice.msi", hash, @"C:\Program Files\PolicyVice\PolicyVice.exe", 42);
            T.Equal("--apply-update msi:" + hash + " \"C:\\u\\PolicyVice-update-3.0.0\\PolicyVice.msi\" \"C:\\Program Files\\PolicyVice\\PolicyVice.exe\" 42", args, "helper arguments with a hash");
            string[] parts = new string[] { "--apply-update", "exe:" + hash, @"C:\u\PolicyVice-update-3.0.0\PolicyVice.exe", @"C:\p\PolicyVice.exe", "7" };
            T.Check(UpdateJob.Is(parts), "helper arguments with a hash are recognised");
            T.Check(!new UpdateJob(parts).IsMsi && new UpdateJob(parts).Version == "3.0.0", "the helper reads the kind and the version");
            T.Check(!UpdateJob.Is(new string[] { "--apply-update", "zip:" + hash, "a", "b", "1" }), "another kind is not a helper run");
            T.Check(!UpdateJob.Is(new string[] { "/snapshot", "a.json" }), "/snapshot is not a helper run");
            T.Check(Updater.HelperArgs(@"C:\a\PolicyVice.exe", hash.Substring(1), @"C:\t", 1).StartsWith("--apply-update exe \""), "a short hash is not passed on");

            // The file is checked again when the helper opens it.
            string dir = Path.Combine(Path.GetTempPath(), "policyvice-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string f = Path.Combine(dir, "PolicyVice.exe");
                File.WriteAllText(f, "hello");
                string good = Updater.FileHash(f);
                using (FileStream fs = Updater.OpenChecked(f, good)) T.Check(fs.Length == 5 && fs.Position == 0, "a checked file opens at its start");
                threw = false;
                try { Updater.OpenChecked(f, new string('0', 64)).Dispose(); } catch (InvalidOperationException) { threw = true; }
                T.Check(threw, "a file with another hash is not opened");
                threw = false;
                try { Updater.OpenChecked(f, null).Dispose(); } catch (InvalidOperationException) { threw = true; }
                T.Check(threw, "no hash, no install");
                File.WriteAllText(f, "changed");
                threw = false;
                try { Updater.OpenChecked(f, good).Dispose(); } catch (InvalidOperationException) { threw = true; }
                T.Check(threw, "a file that changed after the check is not opened");
                string big = Path.Combine(dir, "SHA256SUMS.txt");
                File.WriteAllBytes(big, new byte[(int)Updater.MaxSums + 1]);
                threw = false;
                try { Updater.ReadSums(big); } catch (InvalidOperationException) { threw = true; }
                T.Check(threw, "a SHA256SUMS.txt that is too large is not read");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            // After an install: still the old version.
            T.Check(Updater.NotInstalled("3.0.0", "2.3.0") != null && Updater.NotInstalled("3.0.0", "2.3.0").Contains("3.0.0") && Updater.NotInstalled("3.0.0", "2.3.0").Contains("2.3.0"), "an install that did not change the version is said");
            T.Check(Updater.NotInstalled("3.0.0", "3.0.0") == null && Updater.NotInstalled("3.0.0", "3.1.0") == null, "the version changed: nothing to say");
            T.Check(Updater.NotInstalled(null, "3.0.0") == null && Updater.NotInstalled("", "3.0.0") == null, "no install was started: nothing to say");

            // The gate: the window sets it, the command line never does.
            int fetched = 0;
            Updater.Fetch = delegate (string url) { fetched++; return "{\"tag_name\":\"v3.0.0\"}"; };
            Updater.Gate = delegate { return "No update check in this test."; };
            T.Equal("No update check in this test.", Updater.CheckBlocked, "the gate stops the check");
            UpdateInfo g = Updater.Check();
            T.Check(fetched == 0 && g.Error == "No update check in this test.", "the gate: GitHub is not asked");
            Updater.Gate = null;
            Updater.InstallOn = true;
            Updater.InstallGate = delegate { return "No install here."; };
            T.Equal("No install here.", Updater.InstallBlocked, "the install gate stops the install");
            T.Check(!Updater.CanInstall(Updater_Release(), true), "no install through the gate");
            Updater.InstallGate = null;
            T.Check(Updater.InstallBlocked == null, "no gate, no block");
            Updater.InstallOn = false;
            Updater.Policy = delegate (string name) { return name == Updater.PolicyCheck; };
            Updater.Gate = delegate { return "gate"; };
            T.Check(Updater.CheckBlocked.Contains(Updater.PolicyCheck), "the policy is said before the gate");
            Updater.Policy = delegate (string name) { return false; };
            Updater.Gate = null;

            // Collect holds checks and installs.
            T.Check(!Updater.OnHold, "nothing holds the check");
            Updater.Hold = delegate { return true; };
            T.Check(Updater.OnHold, "a hold is seen");
            Updater.Hold = delegate { throw new InvalidOperationException(); };
            T.Check(!Updater.OnHold, "a hold that fails does not stop PolicyVice for good");
            Updater.Hold = null;

            RunGate();
        }

        static UpdateInfo Updater_Release()
        {
            UpdateInfo r = new UpdateInfo();
            Updater.Parse(Release, "0.3.2", r);
            return r;
        }

        // UpdateGate: the one definition of the places where PolicyVice does not talk to the network by itself.
        static void RunGate()
        {
            UpdateContext c = new UpdateContext();
            c.Window = true;
            T.Check(UpdateGate.Reason(c) == null && UpdateGate.InstallReason(c) == null && UpdateGate.UsageReason(c) == null, "a plain window may check, install and count");
            T.Check(UpdateGate.Reason(null) == UpdateGate.NoWindow && UpdateGate.Reason(new UpdateContext()) == UpdateGate.NoWindow, "the command line never checks");
            T.Check(UpdateGate.InstallReason(new UpdateContext()) != null && UpdateGate.UsageReason(new UpdateContext()) != null, "the command line never installs and never counts");
            c.Screenshot = true;
            T.Check(UpdateGate.Reason(c) != null && UpdateGate.UsageReason(c) != null && UpdateGate.InstallReason(c) == null, "a screenshot run does not check or count");
            c.Screenshot = false;
            foreach (string place in new string[] { "WinPE", "System", "TaskSequence", "Oobe" })
            {
                UpdateContext x = new UpdateContext();
                x.Window = true;
                typeof(UpdateContext).GetField(place).SetValue(x, true);
                T.Check(UpdateGate.Reason(x) != null && UpdateGate.InstallReason(x) != null && UpdateGate.UsageReason(x) != null, place + " stops the check, the install and usage data");
            }
            c.Policy = true;
            T.Check(UpdateGate.Reason(c).Contains("DisableUpdateCheck") && UpdateGate.InstallReason(c).Contains("DisableUpdateCheck"), "the update policy stops the check and the install");
            T.Check(UpdateGate.UsageReason(c) == null, "the update policy does not stop usage data: it has its own policy");

            FakeReg reg = new FakeReg();
            UpdateContext d = new UpdateContext();
            UpdateGate.ReadDevice(d, reg, "ada", false, false);
            T.Check(!d.WinPE && !d.Oobe && !d.System && !d.TaskSequence, "a normal PC is not a place");
            reg.Keys[@"HKLM\SYSTEM\CurrentControlSet\Control"] = new string[] { "Class", "MiniNT" };
            reg.Values[@"HKLM\SYSTEM\Setup|OOBEInProgress"] = "1";
            UpdateGate.ReadDevice(d, reg, "ada", true, true);
            T.Check(d.WinPE && d.Oobe && d.System && d.TaskSequence, "Windows PE, setup, SYSTEM and a task sequence are read");
            UpdateContext u = new UpdateContext();
            UpdateGate.ReadDevice(u, new FakeReg(), "defaultuser0", false, false);
            T.Check(u.Oobe, "defaultuser0 is Windows setup");
        }
    }
}
