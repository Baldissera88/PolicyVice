namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Text;

    // Collect diagnostics: the programs it may start, the zip it makes and what it does when a part fails.
    public static class CollectTests
    {
        public static void Run()
        {
            Commands();
            Zip();
            Failures();
            Limits();
            Cancel();
            Reasons();
        }

        sealed class Fake : IDiagRunner
        {
            public readonly Dictionary<DiagTool, string> Output = new Dictionary<DiagTool, string>();
            public readonly Dictionary<DiagTool, int> Code = new Dictionary<DiagTool, int>();
            public readonly HashSet<DiagTool> Missing = new HashSet<DiagTool>();
            public readonly HashSet<DiagTool> Slow = new HashSet<DiagTool>();
            public readonly HashSet<DiagTool> NoFile = new HashSet<DiagTool>();
            public readonly List<string> Ran = new List<string>();
            public readonly List<string> Arguments = new List<string>();
            public int FileBytes = 2000;
            public Action OnRun;
            public bool Stopped;

            public bool Exists(DiagTool t) { return !Missing.Contains(t); }

            public int Run(DiagTool t, string folder, out string output)
            {
                Ran.Add(t.ToString());
                Arguments.Add(DiagCommands.Arguments(t, folder));
                if (OnRun != null) OnRun();
                if (Slow.Contains(t)) throw new TimeoutException(DiagCommands.Exe(t) + " did not finish in 1 seconds.");
                string file = DiagCommands.OutputFile(t);
                int code;
                if (!Code.TryGetValue(t, out code)) code = 0;
                if (file != null && code == 0 && !NoFile.Contains(t))
                {
                    byte[] data = new byte[FileBytes];
                    for (int i = 0; i < data.Length; i++) data[i] = (byte)(i * 31 + 7);
                    File.WriteAllBytes(Path.Combine(folder, file), data);
                }
                string o;
                output = Output.TryGetValue(t, out o) ? o : "";
                return code;
            }

            public void Stop() { Stopped = true; }
        }

        static string Temp()
        {
            string d = Path.Combine(Path.GetTempPath(), "pv-diag-" + Guid.NewGuid().ToString("N"));
            DiagnosticsPack.MakePrivateFolder(d);
            return d;
        }

        static void Clean(string d)
        {
            try { Directory.Delete(d, true); } catch (Exception) { }
        }

        static DiagInput Input(Fake f, string work, string ime)
        {
            DiagInput i = new DiagInput();
            i.Runner = f;
            i.WorkFolder = work;
            i.ImeLogFolder = ime;
            i.SnapshotJson = Encoding.UTF8.GetBytes("{\"computer\":\"CONTOSO-PC042\"}");
            i.ReportHtml = "<html>report</html>";
            i.SettingsCsv = Encoding.UTF8.GetBytes("a,b\r\n");
            i.Computer = "CONTOSO-PC042";
            i.Version = "3.0.0";
            i.NowUtc = new DateTime(2026, 12, 1, 10, 42, 0, DateTimeKind.Utc);
            f.Output[DiagTool.Dsreg] = "AzureAdJoined : YES\r\n";
            f.Output[DiagTool.ImeWin32Apps] = "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\IntuneManagementExtension\\Win32Apps\r\n";
            f.Output[DiagTool.ImeSideCarPolicies] = "HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\IntuneManagementExtension\\SideCarPolicies\r\n";
            return i;
        }

        static List<string> Names(string zip)
        {
            List<string> l = new List<string>();
            using (FileStream fs = File.OpenRead(zip)) using (ZipArchive z = new ZipArchive(fs, ZipArchiveMode.Read)) foreach (ZipArchiveEntry e in z.Entries) l.Add(e.FullName);
            return l;
        }

        static string Read(string zip, string name)
        {
            using (FileStream fs = File.OpenRead(zip))
            using (ZipArchive z = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                ZipArchiveEntry e = z.GetEntry(name);
                if (e == null) return null;
                using (StreamReader r = new StreamReader(e.Open(), Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        static void Commands()
        {
            T.Equal("dsregcmd.exe", DiagCommands.Exe(DiagTool.Dsreg), "collect: dsregcmd from the system folder");
            T.Equal("wevtutil.exe", DiagCommands.Exe(DiagTool.EventsAdmin), "collect: wevtutil for the event logs");
            T.Equal("reg.exe", DiagCommands.Exe(DiagTool.ImeWin32Apps), "collect: reg for the IME keys");
            T.Equal("MdmDiagnosticsTool.exe", DiagCommands.Exe(DiagTool.MdmDiagnostics), "collect: the MDM diagnostics tool");
            T.Equal("/status", DiagCommands.Arguments(DiagTool.Dsreg, null), "collect: dsregcmd /status");
            T.Equal("epl \"Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin\" \"C:\\work\\mdm-admin.evtx\" /ow:true", DiagCommands.Arguments(DiagTool.EventsAdmin, "C:\\work").Replace("C:\\work/", "C:\\work\\"), "collect: wevtutil epl, the admin log, to the private folder");
            T.Check(DiagCommands.Arguments(DiagTool.EventsOperational, "C:\\work").Contains("/Operational\""), "collect: the operational log");
            T.Equal("query \"HKLM\\SOFTWARE\\Microsoft\\IntuneManagementExtension\\Win32Apps\" /s", DiagCommands.Arguments(DiagTool.ImeWin32Apps, null), "collect: Win32Apps key");
            T.Equal("query \"HKLM\\SOFTWARE\\Microsoft\\IntuneManagementExtension\\SideCarPolicies\" /s", DiagCommands.Arguments(DiagTool.ImeSideCarPolicies, null), "collect: SideCarPolicies key");
            T.Check(DiagCommands.Arguments(DiagTool.MdmDiagnostics, "C:\\work").StartsWith("-area \"Autopilot;DeviceEnrollment;DeviceProvisioning;TPM\" -cab \"C:\\work", StringComparison.Ordinal), "collect: the MDM tool with its four areas and a cab in the private folder");
            T.Equal(120000, DiagCommands.TimeoutMs(DiagTool.MdmDiagnostics), "collect: the MDM tool has two minutes");
            T.Equal(30000, DiagCommands.TimeoutMs(DiagTool.Dsreg), "collect: dsregcmd has 30 seconds");
            bool threw = false;
            try { DiagCommands.Arguments(DiagTool.MdmDiagnostics, "C:\\a\"b"); } catch (ArgumentException) { threw = true; }
            T.Check(threw, "collect: a folder with a quote is never put in an argument");
            threw = false;
            try { DiagCommands.Arguments(DiagTool.EventsAdmin, ""); } catch (ArgumentException) { threw = true; }
            T.Check(threw, "collect: no folder, no argument");
            T.Equal(6, DiagCommands.All.Length, "collect: six programs and no more");
            T.Check(DiagnosticsPack.ZipName("CONTOSO-PC042", new DateTime(2026, 12, 1, 10, 42, 0)) == "PolicyVice-diagnostics-CONTOSO-PC042-20261201-1042.zip", "collect: the name of the zip");
            T.Check(DiagnosticsPack.ZipName("a\\b:c*", new DateTime(2026, 12, 1, 10, 42, 0)) == "PolicyVice-diagnostics-abc-20261201-1042.zip", "collect: a name with odd characters is cleaned");
        }

        static void Zip()
        {
            string work = Temp(), ime = Temp();
            try
            {
                File.WriteAllText(Path.Combine(ime, "IntuneManagementExtension.log"), "log one");
                File.WriteAllText(Path.Combine(ime, "AgentExecutor.log"), "log two");
                File.WriteAllText(Path.Combine(ime, "other.txt"), "not a log");
                Fake f = new Fake();
                DiagInput i = Input(f, work, ime);
                List<string> said = new List<string>();
                i.Progress = delegate (string s) { said.Add(s); };
                string zip = Path.Combine(work, "out.zip");
                DiagResult r = DiagnosticsPack.Build(zip, i);
                T.Check(r.Error == null && !r.Cancelled && File.Exists(zip) && r.Failed == 0, "collect zip: made without a failure");
                List<string> names = Names(zip);
                foreach (string n in new string[] { "policyvice-snapshot.json", "device-report.html", "settings.csv", "dsregcmd-status.txt", "ime-registry.txt", "mdm-admin.evtx", "mdm-operational.evtx", "ime-logs/IntuneManagementExtension.log", "ime-logs/AgentExecutor.log", "mdm-diagnostics/MDMDiagnostics.cab", "diagnostics-notes.txt" })
                    T.Check(names.Contains(n), "collect zip: has " + n);
                T.Check(!names.Contains("ime-logs/other.txt"), "collect zip: only .log files of the IME folder");
                T.Equal(11, names.Count, "collect zip: nothing else");
                T.Equal("log one", Read(zip, "ime-logs/IntuneManagementExtension.log"), "collect zip: a log as it is");
                T.Check(Read(zip, "dsregcmd-status.txt").Contains("AzureAdJoined : YES"), "collect zip: the dsregcmd text");
                T.Check(Read(zip, "ime-registry.txt").Contains("Win32Apps") && Read(zip, "ime-registry.txt").Contains("SideCarPolicies"), "collect zip: both registry keys");
                string notes = Read(zip, DiagnosticsPack.NotesName);
                T.Check(notes.Contains("In: policyvice-snapshot.json") && notes.Contains("In: mdm-admin.evtx") && notes.Contains(DiagnosticsPack.NotMasked), "collect zip: the notes say what is in and that nothing is masked");
                T.Check(notes.Contains("PolicyVice 3.0.0 on CONTOSO-PC042"), "collect zip: the notes name the version and the PC");
                T.Check(said.Count >= 5 && said[0].Length > 0, "collect zip: progress is told");
                T.Check(f.Ran.Count == 6 && f.Ran.IndexOf("MdmDiagnostics") == 5, "collect zip: six programs, the MDM tool last");
                T.Check(!Directory.Exists(Path.Combine(work, "x")) && !File.Exists(Path.Combine(work, "mdm-admin.evtx")) && !File.Exists(Path.Combine(work, "MDMDiagnostics.cab")), "collect zip: the files of the programs are not left in the private folder");
                T.Check(r.Bytes == new FileInfo(zip).Length && r.Entries.Count == 10, "collect zip: the result counts its parts");
            }
            finally { Clean(work); Clean(ime); }
        }

        static void Failures()
        {
            string work = Temp();
            try
            {
                Fake f = new Fake();
                f.Missing.Add(DiagTool.MdmDiagnostics);
                f.Slow.Add(DiagTool.Dsreg);
                f.Code[DiagTool.EventsAdmin] = 5;
                f.Output[DiagTool.EventsAdmin] = "Access is denied.\r\n";
                f.NoFile.Add(DiagTool.EventsOperational);
                f.Code[DiagTool.ImeSideCarPolicies] = 1;
                DiagInput i = Input(f, work, Path.Combine(work, "missing-ime"));
                i.Skip.Add(DiagTool.Dsreg);
                f.Output[DiagTool.ImeSideCarPolicies] = "";
                string zip = Path.Combine(work, "out.zip");
                DiagResult r = DiagnosticsPack.Build(zip, i);
                T.Check(r.Error == null && File.Exists(zip), "collect fail: parts that fail do not stop the zip");
                string notes = Read(zip, DiagnosticsPack.NotesName);
                T.Check(notes.Contains("Left out: MDM diagnostics cab: MdmDiagnosticsTool.exe is not on this PC."), "collect fail: a missing program is named");
                T.Check(notes.Contains("MDM admin event log: wevtutil.exe ended with code 5: Access is denied."), "collect fail: a program that fails gives its last line (run without administrator rights)");
                T.Check(notes.Contains("MDM operational event log: wevtutil.exe wrote no file."), "collect fail: a program that writes no file");
                T.Check(notes.Contains("Left out: dsregcmd /status: turned off."), "collect fail: a part that was turned off");
                T.Check(notes.Contains("the Intune Management Extension logs: ") && notes.Contains("missing-ime"), "collect fail: no IME folder");
                T.Check(notes.Contains("Intune Management Extension: SideCarPolicies registry key: not on this PC"), "collect fail: a registry key that is not there is not a failure");
                List<string> names = Names(zip);
                T.Check(names.Contains("policyvice-snapshot.json") && names.Contains("ime-registry.txt") && names.Contains("diagnostics-notes.txt") && !names.Contains("mdm-admin.evtx") && !names.Contains("dsregcmd-status.txt"), "collect fail: what worked is in, what did not is not");
                T.Check(r.Failed >= 3, "collect fail: the failures are counted");
                // Slow program: its timeout is a note too.
                f = new Fake();
                f.Slow.Add(DiagTool.EventsAdmin);
                i = Input(f, work, null);
                r = DiagnosticsPack.Build(Path.Combine(work, "slow.zip"), i);
                T.Check(Read(Path.Combine(work, "slow.zip"), DiagnosticsPack.NotesName).Contains("did not finish in 1 seconds."), "collect fail: a program that runs too long is stopped and named");
                // No snapshot.
                f = new Fake();
                i = Input(f, work, null);
                i.SnapshotJson = null;
                i.SnapshotNote = "PolicyVice could not read this PC";
                r = DiagnosticsPack.Build(Path.Combine(work, "nosnap.zip"), i);
                T.Check(!Names(Path.Combine(work, "nosnap.zip")).Contains("policyvice-snapshot.json") && Read(Path.Combine(work, "nosnap.zip"), DiagnosticsPack.NotesName).Contains("PolicyVice could not read this PC"), "collect fail: no snapshot is said in the notes");
                // Nothing to collect with.
                DiagResult bad = DiagnosticsPack.Build(Path.Combine(work, "bad.zip"), new DiagInput());
                T.Check(bad.Error != null && !File.Exists(Path.Combine(work, "bad.zip")), "collect fail: no runner gives an error and no file");
                // An unwritable zip path.
                DiagResult nope = DiagnosticsPack.Build(Path.Combine(work, "no-such-folder", "x.zip"), Input(new Fake(), work, null));
                T.Check(nope.Error != null, "collect fail: a zip that cannot be written is an error, not an exception");
            }
            finally { Clean(work); }
        }

        static void Limits()
        {
            string work = Temp(), ime = Temp();
            try
            {
                // Logs: the newest first, 8 MB at most of one, and a limit for all.
                for (int n = 0; n < 5; n++)
                {
                    string p = Path.Combine(ime, "log" + n + ".log");
                    using (FileStream fs = File.Create(p)) fs.SetLength(10L * 1024 * 1024);
                    File.SetLastWriteTimeUtc(p, new DateTime(2026, 12, 1, 10, n, 0, DateTimeKind.Utc));
                }
                Fake f = new Fake();
                DiagInput i = Input(f, work, ime);
                DiagnosticsPack.Build(Path.Combine(work, "limit.zip"), i);
                List<string> names = Names(Path.Combine(work, "limit.zip"));
                T.Check(names.Contains("ime-logs/log4.log") && names.Contains("ime-logs/log3.log") && names.Contains("ime-logs/log2.log"), "collect limit: the newest logs are in");
                T.Check(!names.Contains("ime-logs/log0.log") && !names.Contains("ime-logs/log1.log"), "collect limit: the oldest stay out over the limit of 24 MB");
                string notes = Read(Path.Combine(work, "limit.zip"), DiagnosticsPack.NotesName);
                T.Check(notes.Contains("3 files are cut to its last 8 MB") || notes.Contains("cut to its last 8 MB"), "collect limit: a cut log is said");
                T.Check(notes.Contains("2 older logs"), "collect limit: the logs left out are counted");
                // The whole: parts above the limit are left out, with the reason.
                f = new Fake();
                f.FileBytes = 3000;
                i = Input(f, work, null);
                i.MaxBytes = 5000;
                DiagnosticsPack.Build(Path.Combine(work, "small.zip"), i);
                names = Names(Path.Combine(work, "small.zip"));
                notes = Read(Path.Combine(work, "small.zip"), DiagnosticsPack.NotesName);
                T.Check(names.Contains("mdm-admin.evtx") && !names.Contains("mdm-operational.evtx") && !names.Contains("mdm-diagnostics/MDMDiagnostics.cab"), "collect limit: what no longer fits is left out, in the order of the parts");
                T.Check(notes.Contains("Left out: MDM operational event log (2.9 KB). With it the collection is above 4.9 KB."), "collect limit: and the notes say why");
                T.Equal(60L * 1024 * 1024, DiagnosticsPack.MaxBytes, "collect limit: 60 MB");
                byte[] tail = DiagnosticsPack.ReadTail(Path.Combine(ime, "log4.log"), 100);
                T.Equal(100, tail.Length, "collect limit: the tail of a file");
                File.WriteAllText(Path.Combine(work, "t.txt"), "0123456789");
                T.Equal("56789", Encoding.ASCII.GetString(DiagnosticsPack.ReadTail(Path.Combine(work, "t.txt"), 5)), "collect limit: the last bytes");
                T.Equal("0123456789", Encoding.ASCII.GetString(DiagnosticsPack.ReadTail(Path.Combine(work, "t.txt"), 500)), "collect limit: a short file whole");
                T.Equal("512 bytes", DiagnosticsPack.Size(512), "collect limit: sizes in words");
            }
            finally { Clean(work); Clean(ime); }
        }

        static void Cancel()
        {
            string work = Temp();
            try
            {
                Fake f = new Fake();
                DiagInput i = Input(f, work, null);
                f.OnRun = delegate { if (f.Ran.Count == 2) i.Cancel.Cancelled = true; };
                DiagResult r = DiagnosticsPack.Build(Path.Combine(work, "c.zip"), i);
                T.Check(r.Cancelled && r.Error == null, "collect cancel: Cancel ends the collection and is not an error");
                T.Check(f.Ran.Count < 6 && !f.Ran.Contains("MdmDiagnostics"), "collect cancel: nothing more is started after it");
            }
            finally { Clean(work); }
        }

        static void Reasons()
        {
            T.Check(DiagnosticsPack.UnavailableReason(false, false, false) == null, "collect reason: this PC can be collected");
            T.Check(DiagnosticsPack.UnavailableReason(true, false, false).Contains("over the network"), "collect reason: a PC over the network says why");
            T.Check(DiagnosticsPack.UnavailableReason(false, true, false).Contains("snapshot file"), "collect reason: a snapshot file says why");
            T.Check(DiagnosticsPack.UnavailableReason(false, false, true).Contains("demo"), "collect reason: the demo says why");
        }
    }
}
