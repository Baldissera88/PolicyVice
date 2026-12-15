namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The Vice tools: getting LogVice and TrackVice with consent, and opening them with the theme.
    public static class ToolGetTests
    {
        sealed class FakeWeb : IReleaseWeb
        {
            public string Json;
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>();
            public readonly List<string> Asked = new List<string>();

            public string Text(string url) { Asked.Add(url); return Json; }

            public void Save(string url, string path, Action<long, long> progress, Func<bool> cancelled)
            {
                Asked.Add(url);
                byte[] b;
                if (!Files.TryGetValue(url, out b)) throw new System.Net.WebException("not found");
                File.WriteAllBytes(path, b);
                if (progress != null) progress(b.Length, b.Length);
            }
        }

        static string Json(string name, string version, bool sums)
        {
            string at = "https://github.com/Baldissera88/" + name + "/releases/download/v" + version + "/";
            return "{\"tag_name\":\"v" + version + "\",\"html_url\":\"https://github.com/Baldissera88/" + name + "/releases/tag/v" + version + "\",\"assets\":[" +
                "{\"size\":2048,\"browser_download_url\":\"" + at + name + ".msi\"}," +
                "{\"size\":1024,\"browser_download_url\":\"" + at + name + ".exe\"}," +
                (sums ? "{\"size\":200,\"browser_download_url\":\"" + at + "SHA256SUMS.txt\"}," : "") +
                "{\"size\":5,\"browser_download_url\":\"https://github.com/evil/" + name + "/releases/download/v" + version + "/" + name + ".exe\"}]}";
        }

        public static void Run()
        {
            RunLinks();
            RunWay();
            RunGet();
        }

        static void RunLinks()
        {
            // Theme names: Vice and the others pass, System and strangers do not.
            T.Equal("vice", ToolLink.ThemeOption("Vice"), "the theme of PolicyVice is passed in lower case");
            T.Equal("dark", ToolLink.ThemeOption(" Dark "), "spaces are cut");
            T.Equal(null, ToolLink.ThemeOption("System"), "System passes nothing");
            T.Equal(null, ToolLink.ThemeOption(""), "no name, no option");
            T.Equal(null, ToolLink.ThemeOption("--layout new"), "an unknown name passes nothing");
            T.Equal(null, ToolLink.ThemeOption(null), "null passes nothing");

            // TrackVice: the theme only. No files, no --layout.
            T.Equal("--theme vice", ToolLink.TrackViceArguments("Vice"), "TrackVice gets the theme");
            T.Equal("", ToolLink.TrackViceArguments("System"), "TrackVice gets nothing for System");
            T.Check(!ToolLink.TrackViceArguments("Dark").Contains("--layout") && !ToolLink.TrackViceArguments("Dark").Contains("--fold"), "TrackVice keeps its own layout");

            // LogVice 2 and later take the jump options.
            T.Check(ToolLink.SupportsJump("3.0.0") && ToolLink.SupportsJump("2.0.0") && ToolLink.SupportsJump("2.1.0.0"), "LogVice 2 and later jump");
            T.Check(!ToolLink.SupportsJump("1.9.9") && !ToolLink.SupportsJump("") && !ToolLink.SupportsJump(null) && !ToolLink.SupportsJump("abc"), "older or unknown LogVice does not");
            LogViceJump j = new LogViceJump();
            j.Time = new DateTime(2026, 12, 15, 9, 30, 5);
            j.Find = "error 5";
            j.Theme = "Dark";
            string[] targets = new string[] { ToolLink.MdmAdmin, @"C:\Logs\a b.log", "-odd.log" };
            T.Equal("\"" + ToolLink.MdmAdmin + "\" \"C:\\Logs\\a b.log\" \".\\-odd.log\" --time \"2026-12-15 09:30:05\" --find \"error 5\" --theme dark", ToolLink.BuildArguments(targets, j, "3.0.0"), "LogVice 3 gets targets, time, find and theme");
            T.Equal("\"" + ToolLink.MdmAdmin + "\" \"C:\\Logs\\a b.log\" \".\\-odd.log\"", ToolLink.BuildArguments(targets, j, "1.5.0"), "an old LogVice only gets the targets");
            T.Equal("\"C:\\Logs\\a.log\" --line 12 --theme vice", ToolLink.BuildArguments(new string[] { @"C:\Logs\a.log" }, new LogViceJump(12, "Vice"), "3.0.0"), "a line in one file");
            T.Equal("\"" + ToolLink.Aad + "\" --theme vice", ToolLink.BuildArguments(new string[] { ToolLink.Aad }, new LogViceJump(7, "vice"), "3.0.0"), "no line for an event channel");
            T.Equal("\"C:\\a b\\\\\"", ToolLink.Quote(@"C:\a b\"), "a trailing backslash is doubled before the quote");
            T.Equal("\"a\\\"b\"", ToolLink.Quote("a\"b"), "a quote is escaped");
        }

        static void RunWay()
        {
            ToolGet lv = ToolGet.LogVice;
            string why;
            ToolContext c = new ToolContext();
            T.Check(lv.Way(c, out why) == ToolWay.Blocked && why != null, "no window, no download");
            c.Window = true;
            T.Check(lv.Way(c, out why) == ToolWay.Keep && why == null, "a user keeps the exe in PolicyVice's folder");
            c.Admin = true;
            T.Check(lv.Way(c, out why) == ToolWay.Install, "an administrator installs the MSI");
            c.Screenshot = true;
            T.Check(lv.Way(c, out why) == ToolWay.Blocked, "no download in a screenshot run");
            c.Screenshot = false;
            c.WinPE = true;
            T.Check(lv.Way(c, out why) == ToolWay.NeedsWindows && why.Contains("Windows PE"), "Windows PE needs Windows");
            c.WinPE = false;
            c.Policy = true;
            T.Check(lv.Way(c, out why) == ToolWay.Blocked && why.Contains("DisableUpdateCheck"), "the update policy stops the download");
            c.Policy = false;
            c.Oobe = true;
            T.Check(lv.Way(c, out why) == ToolWay.Temp, "a device in setup keeps it in a temporary folder");
            c.Oobe = false;
            c.TaskSequence = true;
            T.Check(lv.Way(c, out why) == ToolWay.Temp, "a task sequence keeps it in a temporary folder");
            c.TaskSequence = false;
            c.System = true;
            T.Check(lv.Way(c, out why) == ToolWay.Blocked && why.Contains("SYSTEM"), "not as SYSTEM");

            UpdateContext u = new UpdateContext();
            u.Window = true;
            u.Policy = true;
            ToolContext from = ToolContext.From(u, true);
            T.Check(from.Window && from.Policy && from.Admin && !from.Oobe, "the tool context follows the update gate");
            T.Check(ToolContext.From(null, false).Window == false, "no gate, no window");

            T.Equal("LogVice is not on this PC. Download LogVice from GitHub?", lv.Question(null), "the question before a download");
            T.Check(lv.Question(new ToolRelease { Version = "3.0.0" }).Contains("3.0.0"), "the question has the version");
            T.Equal("TrackVice", ToolGet.TrackVice.Name, "TrackVice is a tool");
            T.Equal("TrackVicePath", ToolGet.TrackVice.PrefName, "its saved path");
            T.Equal("Baldissera88/TrackVice", ToolGet.TrackVice.Repo, "its repository");
            T.Equal("1 KB", ToolGet.Bytes(1), "a byte is a KB");
            T.Equal("1.5 MB", ToolGet.Bytes(1572864), "megabytes");
            T.Check(ToolGet.RateLimit(403, "0", null, null).Contains("rate limit") && ToolGet.RateLimit(200, "0", null, null) == null && ToolGet.RateLimit(403, "50", null, null) == null, "the rate limit is told");
            T.Check(ToolGet.PrivateFolderSddl("S-1-5-21-1-2-3-1001").Contains("S-1-5-21-1-2-3-1001") && !ToolGet.PrivateFolderSddl("S-1-5-18").Contains("S-1-5-18"), "a private folder for this user only");

            // Where a tool is found: the chosen path, the registry, beside PolicyVice, Program Files.
            Func<string, bool> exists = delegate (string p) { return p == @"D:\Tools\LogVice.exe" || p == Path.Combine(@"C:\Reg", "LogVice.exe") || p == "/beside/LogVice.exe"; };
            T.Equal(@"D:\Tools\LogVice.exe", lv.Find(@"D:\Tools\LogVice.exe", false, null, null, null, exists), "the chosen path first");
            T.Equal(Path.Combine(@"C:\Reg", "LogVice.exe"), lv.Find(null, false, delegate (string n) { return n == "LogVice" ? @"C:\Reg" : null; }, null, null, exists), "where the MSI registered it");
            T.Equal("/beside/LogVice.exe", lv.Find(null, false, null, null, "/beside", exists), "beside PolicyVice.exe");
            T.Equal(null, lv.Find(null, false, null, null, null, delegate (string p) { return false; }), "not found is null");
            T.Check(lv.Find(@"D:\Tools\LogVice.exe", true, null, null, null, exists) == null, "an administrator does not trust a path a user chose outside Program Files");
        }

        static void RunGet()
        {
            IReleaseWeb web = ToolGet.Web;
            Func<string, int> msi = ToolGet.RunMsi;
            string root = Path.Combine(Path.GetTempPath(), "policyvice-tools-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                ToolGet t = new ToolGet("LogVice");
                t.KeepFolder = Path.Combine(root, "keep");
                FakeWeb fake = new FakeWeb();
                ToolGet.Web = fake;
                string at = "https://github.com/Baldissera88/LogVice/releases/download/v3.0.0/";
                byte[] exe = Encoding.ASCII.GetBytes("exe bytes");
                byte[] msiBytes = Encoding.ASCII.GetBytes("msi bytes");
                string exeHash = Hash(root, exe), msiHash = Hash(root, msiBytes);
                fake.Json = Json("LogVice", "3.0.0", true);
                fake.Files[at + "LogVice.exe"] = exe;
                fake.Files[at + "LogVice.msi"] = msiBytes;
                fake.Files[at + "SHA256SUMS.txt"] = Encoding.ASCII.GetBytes(msiHash + "  LogVice.msi\n" + exeHash + "  LogVice.exe\n");

                // The question is asked from the release information alone: nothing is downloaded.
                ToolRelease r = t.Latest();
                T.Check(r.Error == null && r.Version == "3.0.0" && r.Exe != null && r.Msi != null && r.Sums != null, "the release is read");
                T.Check(r.Exe.Size == 1024 && ToolGet.SizeText(r.Exe) == "1 KB", "the size is known before the question");
                T.Check(r.Exe.Url.StartsWith("https://github.com/Baldissera88/LogVice/") && r.Url.Contains("/releases/tag/v3.0.0"), "only files of the tool's own repository are taken");
                T.Equal(1, fake.Asked.Count, "only the release information was asked");
                T.Check(t.WhatHappens(ToolWay.Keep, r, true).Contains("github.com/Baldissera88/LogVice") && t.WhatHappens(ToolWay.Keep, r, true).Contains("SHA256SUMS.txt"), "the consent text says where from and how it is checked");

                // A user: the exe is kept in PolicyVice's folder after its hash is checked.
                ToolContext user = new ToolContext();
                user.Window = true;
                MemorySettingStore prefs = new MemorySettingStore();
                ToolResult res = t.Get(r, user, Path.Combine(root, "w1"), prefs, null, null);
                T.Check(res.Way == ToolWay.Keep && File.Exists(res.Exe) && res.Exe == Path.Combine(t.KeepFolder, "LogVice.exe"), "the checked exe is kept");
                T.Equal(res.Exe, prefs.Get("LogVicePath"), "the path is remembered");
                T.Equal("exe bytes", File.ReadAllText(res.Exe), "the file is the downloaded one");

                // An administrator installs the MSI after the check, and the saved path is cleared.
                ToolContext admin = new ToolContext();
                admin.Window = true;
                admin.Admin = true;
                string ran = null;
                ToolGet.RunMsi = delegate (string file) { ran = File.ReadAllText(file); return 0; };
                t.InstalledExe = delegate { return "installed.exe"; };
                prefs.Set("LogVicePath", "x");
                res = t.Get(r, admin, Path.Combine(root, "w2"), prefs, null, null);
                T.Check(res.Way == ToolWay.Install && ran == "msi bytes" && res.Exe == "installed.exe" && prefs.Get("LogVicePath") == null, "the MSI is installed after the check");
                ToolGet.RunMsi = delegate (string file) { return 1223; };
                AssertFails(delegate { t.Get(r, admin, Path.Combine(root, "w3"), prefs, null, null); }, "administrator rights", "no rights, nothing installed");
                ToolGet.RunMsi = delegate (string file) { return 1618; };
                AssertFails(delegate { t.Get(r, admin, Path.Combine(root, "w4"), prefs, null, null); }, "Another installation", "another install runs");
                ToolGet.RunMsi = msi;

                // A file that does not match, or a list that does not name it, is never used.
                fake.Files[at + "LogVice.exe"] = Encoding.ASCII.GetBytes("swapped");
                string before = Path.Combine(t.KeepFolder, "LogVice.exe");
                File.Delete(before);
                AssertFails(delegate { t.Get(r, user, Path.Combine(root, "w5"), prefs, null, null); }, "does not match", "a changed file is refused");
                T.Check(!File.Exists(before), "a refused file is not kept");
                fake.Files[at + "SHA256SUMS.txt"] = Encoding.ASCII.GetBytes(msiHash + "  LogVice.msi\n");
                AssertFails(delegate { t.Get(r, user, Path.Combine(root, "w6"), prefs, null, null); }, "does not list", "a list without the file is refused");
                fake.Files[at + "SHA256SUMS.txt"] = new byte[(int)Updater.MaxSums + 1];
                AssertFails(delegate { t.Get(r, user, Path.Combine(root, "w7"), prefs, null, null); }, "larger than expected", "a huge list is refused");

                // Blocked places never download.
                ToolContext pol = new ToolContext();
                pol.Window = true;
                pol.Policy = true;
                int asked = fake.Asked.Count;
                AssertFails(delegate { t.Get(r, pol, Path.Combine(root, "w8"), prefs, null, null); }, "DisableUpdateCheck", "the policy stops the download");
                ToolContext pe = new ToolContext();
                pe.Window = true;
                pe.WinPE = true;
                AssertFails(delegate { t.Get(r, pe, Path.Combine(root, "w9"), prefs, null, null); }, "Windows PE", "Windows PE gets nothing");
                AssertFails(delegate { t.Get(r, new ToolContext(), Path.Combine(root, "w10"), prefs, null, null); }, "window", "the command line gets nothing");
                T.Equal(asked, fake.Asked.Count, "nothing was asked or downloaded in a blocked place");

                // Release problems are said, not guessed.
                ToolRelease nosums = new ToolRelease();
                t.Parse(Json("LogVice", "3.0.0", false), nosums);
                T.Check(nosums.Error != null && nosums.Error.Contains("SHA256SUMS.txt"), "a release without SHA256SUMS.txt cannot be checked");
                ToolRelease none = new ToolRelease();
                t.Parse("{}", none);
                T.Check(none.Error != null, "an answer without a version is an error");
                fake.Json = null;
                ToolRelease rl = ToolGet.TrackVice.Latest();
                T.Check(rl.Error != null, "an answer that cannot be read is an error");
            }
            finally
            {
                ToolGet.Web = web;
                ToolGet.RunMsi = msi;
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static string Hash(string root, byte[] data)
        {
            string f = Path.Combine(root, "h-" + Guid.NewGuid().ToString("N"));
            File.WriteAllBytes(f, data);
            string h = Updater.FileHash(f);
            File.Delete(f);
            return h;
        }

        static void AssertFails(Action a, string contains, string what)
        {
            try { a(); T.Check(false, what + ": no error"); }
            catch (ToolException ex) { T.Check(ex.Message.Contains(contains), what + ": " + ex.Message); }
            catch (Exception ex) { T.Check(false, what + ": wrong error " + ex.GetType().Name + " " + ex.Message); }
        }
    }
}
