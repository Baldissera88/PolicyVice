namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Security.AccessControl;
    using System.Security.Principal;
    using System.Text;

    // ---------- the programs Collect diagnostics may start ----------

    // Everything Collect diagnostics starts on this PC, each from the Windows system folder by its full path. There is
    // nothing else: no text of the user is part of a program name or an argument, and the one path in an argument is the
    // private folder of the collection, which has no quote in it.
    public enum DiagTool
    {
        Dsreg,
        EventsAdmin,
        EventsOperational,
        ImeWin32Apps,
        ImeSideCarPolicies,
        MdmDiagnostics
    }

    public static class DiagCommands
    {
        public const string MdmArea = "Autopilot;DeviceEnrollment;DeviceProvisioning;TPM";
        public const string CabName = "MDMDiagnostics.cab";
        public const string AdminChannel = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin";
        public const string OperationalChannel = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Operational";
        public const string Win32AppsKey = @"HKLM\SOFTWARE\Microsoft\IntuneManagementExtension\Win32Apps";
        public const string SideCarKey = @"HKLM\SOFTWARE\Microsoft\IntuneManagementExtension\SideCarPolicies";
        public const string AdminFile = "mdm-admin.evtx", OperationalFile = "mdm-operational.evtx";

        public static readonly DiagTool[] All = { DiagTool.Dsreg, DiagTool.ImeWin32Apps, DiagTool.ImeSideCarPolicies, DiagTool.EventsAdmin, DiagTool.EventsOperational, DiagTool.MdmDiagnostics };

        public static string Exe(DiagTool t)
        {
            switch (t)
            {
                case DiagTool.Dsreg: return "dsregcmd.exe";
                case DiagTool.EventsAdmin:
                case DiagTool.EventsOperational: return "wevtutil.exe";
                case DiagTool.ImeWin32Apps:
                case DiagTool.ImeSideCarPolicies: return "reg.exe";
                case DiagTool.MdmDiagnostics: return "MdmDiagnosticsTool.exe";
                default: throw new ArgumentException("Not a program PolicyVice starts.");
            }
        }

        // What the notes call it.
        public static string Title(DiagTool t)
        {
            switch (t)
            {
                case DiagTool.Dsreg: return "dsregcmd /status";
                case DiagTool.EventsAdmin: return "MDM admin event log";
                case DiagTool.EventsOperational: return "MDM operational event log";
                case DiagTool.ImeWin32Apps: return "Intune Management Extension: Win32Apps registry key";
                case DiagTool.ImeSideCarPolicies: return "Intune Management Extension: SideCarPolicies registry key";
                default: return "MDM diagnostics cab";
            }
        }

        // The arguments. folder is the private folder of the collection; it only matters to the tools that write a file.
        public static string Arguments(DiagTool t, string folder)
        {
            switch (t)
            {
                case DiagTool.Dsreg: return "/status";
                case DiagTool.EventsAdmin: return "epl \"" + AdminChannel + "\" \"" + Safe(folder, AdminFile) + "\" /ow:true";
                case DiagTool.EventsOperational: return "epl \"" + OperationalChannel + "\" \"" + Safe(folder, OperationalFile) + "\" /ow:true";
                case DiagTool.ImeWin32Apps: return "query \"" + Win32AppsKey + "\" /s";
                case DiagTool.ImeSideCarPolicies: return "query \"" + SideCarKey + "\" /s";
                case DiagTool.MdmDiagnostics: return "-area \"" + MdmArea + "\" -cab \"" + Safe(folder, CabName) + "\"";
                default: throw new ArgumentException("Not a program PolicyVice starts.");
            }
        }

        // The file a tool writes in the private folder, or null for one that only prints.
        public static string OutputFile(DiagTool t)
        {
            return t == DiagTool.EventsAdmin ? AdminFile : t == DiagTool.EventsOperational ? OperationalFile : t == DiagTool.MdmDiagnostics ? CabName : null;
        }

        static string Safe(string folder, string name)
        {
            if (string.IsNullOrEmpty(folder) || folder.IndexOf('"') >= 0) throw new ArgumentException("The folder cannot be used.");
            return Path.Combine(folder, name);
        }

        public static int TimeoutMs(DiagTool t)
        {
            switch (t)
            {
                case DiagTool.MdmDiagnostics: return 120000;
                case DiagTool.Dsreg: return 30000;
                case DiagTool.EventsAdmin:
                case DiagTool.EventsOperational: return 60000;
                default: return 60000;
            }
        }
    }

    // Starts the programs of DiagCommands. Faked in the tests, so nothing is started there.
    public interface IDiagRunner
    {
        bool Exists(DiagTool tool);
        // Runs the program and returns its exit code and what it wrote. Throws TimeoutException, after stopping it, when it
        // runs longer than DiagCommands.TimeoutMs.
        int Run(DiagTool tool, string folder, out string output);
        // Stops the program that runs now.
        void Stop();
    }

    public sealed class WinDiagRunner : IDiagRunner
    {
        // More text than this from one program is cut.
        public const int MaxOutputChars = 8 * 1024 * 1024;
        volatile Process running;

        static string PathOf(DiagTool tool)
        {
            return Path.Combine(Environment.SystemDirectory, DiagCommands.Exe(tool));
        }

        public bool Exists(DiagTool tool)
        {
            return File.Exists(PathOf(tool));
        }

        // Adds a line of output, and never more than max characters in all: one very long line is cut too.
        public static void AddLine(StringBuilder sb, string line, int max)
        {
            int left = max - sb.Length;
            if (left <= 0 || line == null) return;
            if (line.Length > left) sb.Append(line, 0, left);
            else sb.AppendLine(line);
        }

        public int Run(DiagTool tool, string folder, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo(PathOf(tool), DiagCommands.Arguments(tool, folder));
            // No shell: the arguments go to the program as they are.
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Environment.SystemDirectory;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            StringBuilder sb = new StringBuilder();
            object gate = new object();
            int timeout = DiagCommands.TimeoutMs(tool);
            using (Process p = Process.Start(psi))
            {
                running = p;
                try
                {
                    DataReceivedEventHandler got = delegate (object s, DataReceivedEventArgs e)
                    {
                        if (e.Data == null) return;
                        lock (gate) AddLine(sb, e.Data, MaxOutputChars);
                    };
                    p.OutputDataReceived += got;
                    p.ErrorDataReceived += got;
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeout))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        throw new TimeoutException(DiagCommands.Exe(tool) + " did not finish in " + (timeout / 1000) + " seconds.");
                    }
                    // Lets the readers deliver what is left.
                    p.WaitForExit();
                    lock (gate) output = sb.ToString();
                    return p.ExitCode;
                }
                finally { running = null; }
            }
        }

        public void Stop()
        {
            Process p = running;
            if (p != null) { try { if (!p.HasExited) p.Kill(); } catch (Exception) { } }
        }
    }

    // ---------- the zip ----------

    // What one collection is given and does.
    public sealed class DiagInput
    {
        // The parts PolicyVice makes itself, from the snapshot of this PC. Null leaves the part out with its reason.
        public byte[] SnapshotJson;
        public string ReportHtml;
        public byte[] SettingsCsv;
        public string SnapshotNote;
        // The Intune Management Extension log folder, or null.
        public string ImeLogFolder;
        public string Computer = "";
        public string Version = "";
        public DateTime NowUtc = DateTime.UtcNow;
        public IDiagRunner Runner;
        // A folder only this user, SYSTEM and the administrators can use (DiagnosticsPack.MakePrivateFolder).
        public string WorkFolder;
        // Tells what is being done: "Collecting the MDM event logs".
        public Action<string> Progress;
        public DiagCancel Cancel = new DiagCancel();
        // Tools to leave out (the user turned the part off).
        public HashSet<DiagTool> Skip = new HashSet<DiagTool>();
        public long MaxBytes = DiagnosticsPack.MaxBytes;
    }

    public sealed class DiagCancel
    {
        public volatile bool Cancelled;
    }

    // One file in the zip.
    public sealed class DiagEntry
    {
        public string Name;
        public long Bytes;

        public DiagEntry(string name, long bytes)
        {
            Name = name;
            Bytes = bytes;
        }
    }

    public sealed class DiagResult
    {
        public string ZipPath;
        public long Bytes;
        public readonly List<DiagEntry> Entries = new List<DiagEntry>();
        // One line for each part: what is in, what is not and why. Also in the zip as the notes file.
        public readonly List<string> Notes = new List<string>();
        public bool Cancelled;
        public string Error;
        public int Failed;
    }

    public static class DiagnosticsPack
    {
        public const string NotesName = "diagnostics-notes.txt";
        public const string SnapshotName = "policyvice-snapshot.json";
        public const string ReportName = "device-report.html";
        public const string SettingsName = "settings.csv";
        public const string DsregName = "dsregcmd-status.txt";
        public const string ImeRegistryName = "ime-registry.txt";
        public const string ImeLogsFolder = "ime-logs";
        public const string CabEntry = "mdm-diagnostics/" + DiagCommands.CabName;
        // The most the parts add up to, before they are zipped.
        public const long MaxBytes = 60L * 1024 * 1024;
        // One log is cut to its last part, and the logs together are limited.
        public const long MaxLogBytes = 8L * 1024 * 1024, MaxLogsTotal = 24L * 1024 * 1024;
        public const string NotMasked = "Nothing in this zip is hidden or masked: it has the device and user names, policy values, registry values and logs as they are. Look at it before you send it to anyone.";

        // Why Collect diagnostics cannot run for what the window shows now, or null when it can. It only reads this PC.
        public static string UnavailableReason(bool remote, bool snapshotFile, bool demo)
        {
            if (remote) return "Collect diagnostics reads this PC. A PC over the network is shown now: go back to this PC first.";
            if (snapshotFile) return "Collect diagnostics reads this PC. A snapshot file is shown now: go back to this PC first.";
            if (demo) return "Collect diagnostics reads this PC, and the demo has no PC to read.";
            return null;
        }

        // A folder for the collection that only this user, SYSTEM and the administrators can open. Throws when it cannot be made.
        public static void MakePrivateFolder(string path)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                Directory.CreateDirectory(path);
                return;
            }
            DirectorySecurity sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            List<SecurityIdentifier> who = new List<SecurityIdentifier>();
            who.Add(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null));
            who.Add(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            using (WindowsIdentity me = WindowsIdentity.GetCurrent())
                if (me.User != null && !who.Contains(me.User)) who.Add(me.User);
            foreach (SecurityIdentifier sid in who)
                sec.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            if (Directory.Exists(path)) throw new IOException("The folder is there already.");
            Directory.CreateDirectory(path, sec);
        }

        public static string ZipName(string computer, DateTime nowUtc)
        {
            string pc = Clean(computer);
            return "PolicyVice-diagnostics-" + (pc.Length > 0 ? pc + "-" : "") + nowUtc.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".zip";
        }

        static string Clean(string s)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in s ?? "") if (char.IsLetterOrDigit(c) || c == '-' || c == '_') b.Append(c);
            return b.Length > 40 ? b.ToString(0, 40) : b.ToString();
        }

        // Makes the zip at zipPath. Never throws for a part that fails: that part is named in the notes and the rest goes on.
        public static DiagResult Build(string zipPath, DiagInput input)
        {
            DiagResult r = new DiagResult();
            r.ZipPath = zipPath;
            if (input == null || input.Runner == null || string.IsNullOrEmpty(input.WorkFolder)) { r.Error = "Nothing to collect with."; return r; }
            try
            {
                using (FileStream fs = new FileStream(zipPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (ZipArchive z = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    Collect(z, input, r);
                    // The notes go last, so they say what the rest did.
                    r.Notes.Add(NotMasked);
                    Put(z, NotesName, Encoding.UTF8.GetBytes(string.Join("\r\n", r.Notes.ToArray()) + "\r\n"), r, false);
                }
                r.Bytes = new FileInfo(zipPath).Length;
            }
            catch (Exception ex) { r.Error = ex.Message; }
            if (r.Cancelled) r.Error = null;
            return r;
        }

        static long Used(DiagResult r)
        {
            long n = 0;
            foreach (DiagEntry e in r.Entries) n += e.Bytes;
            return n;
        }

        static void Say(DiagInput i, string text)
        {
            if (i.Progress != null) { try { i.Progress(text); } catch (Exception) { } }
        }

        // True when the part was added.
        static bool Put(ZipArchive z, string name, byte[] data, DiagResult r, bool count)
        {
            ZipArchiveEntry e = z.CreateEntry(name, CompressionLevel.Optimal);
            using (Stream s = e.Open()) s.Write(data, 0, data.Length);
            if (count) r.Entries.Add(new DiagEntry(name, data.Length));
            return true;
        }

        static bool Fits(DiagInput i, DiagResult r, long bytes, string what)
        {
            if (Used(r) + bytes <= i.MaxBytes) return true;
            r.Notes.Add("Left out: " + what + " (" + Size(bytes) + "). With it the collection is above " + Size(i.MaxBytes) + ".");
            return false;
        }

        public static string Size(long bytes)
        {
            if (bytes >= 1024 * 1024) return (bytes / (1024.0 * 1024.0)).ToString("0.#", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB";
            return bytes + " bytes";
        }

        static void Add(ZipArchive z, DiagInput i, DiagResult r, string name, byte[] data, string what)
        {
            if (!Fits(i, r, data.Length, what)) return;
            Put(z, name, data, r, true);
            r.Notes.Add("In: " + name + " (" + Size(data.Length) + "): " + what + ".");
        }

        static void Collect(ZipArchive z, DiagInput i, DiagResult r)
        {
            r.Notes.Add("PolicyVice " + i.Version + " on " + i.Computer + ", " + i.NowUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC.");
            Say(i, "Saving what PolicyVice read");
            if (i.SnapshotJson != null) Add(z, i, r, SnapshotName, i.SnapshotJson, "the policies of this PC as PolicyVice reads them");
            else { r.Notes.Add("Left out: " + SnapshotName + ": " + (i.SnapshotNote ?? "no snapshot was made") + "."); r.Failed++; }
            if (i.ReportHtml != null) Add(z, i, r, ReportName, new UTF8Encoding(false).GetBytes(i.ReportHtml), "the device report");
            if (i.SettingsCsv != null) Add(z, i, r, SettingsName, i.SettingsCsv, "every setting with its value, owner and where it comes from");
            if (r.Cancelled = i.Cancel.Cancelled) return;

            Text(z, i, r, DiagTool.Dsreg, DsregName, "Reading the join state (dsregcmd)");
            if (r.Cancelled = i.Cancel.Cancelled) return;
            Registry(z, i, r);
            if (r.Cancelled = i.Cancel.Cancelled) return;
            Events(z, i, r, DiagTool.EventsAdmin, DiagCommands.AdminFile, "Exporting the MDM admin event log");
            if (r.Cancelled = i.Cancel.Cancelled) return;
            Events(z, i, r, DiagTool.EventsOperational, DiagCommands.OperationalFile, "Exporting the MDM operational event log");
            if (r.Cancelled = i.Cancel.Cancelled) return;
            Say(i, "Adding the Intune Management Extension logs");
            ImeLogs(z, i, r);
            if (r.Cancelled = i.Cancel.Cancelled) return;
            Cab(z, i, r);
            r.Cancelled = i.Cancel.Cancelled;
        }

        // Runs a tool and returns its output, or null with the reason in the notes.
        static string Run(DiagInput i, DiagResult r, DiagTool tool, out int code, out bool ran)
        {
            code = -1;
            ran = false;
            string title = DiagCommands.Title(tool);
            if (i.Skip.Contains(tool)) { r.Notes.Add("Left out: " + title + ": turned off."); return null; }
            if (!i.Runner.Exists(tool)) { r.Notes.Add("Left out: " + title + ": " + DiagCommands.Exe(tool) + " is not on this PC."); r.Failed++; return null; }
            try
            {
                string output;
                code = i.Runner.Run(tool, i.WorkFolder, out output);
                ran = true;
                return output ?? "";
            }
            catch (TimeoutException ex) { r.Notes.Add("Left out: " + title + ": " + ex.Message); r.Failed++; }
            catch (Exception ex) { r.Notes.Add("Left out: " + title + ": " + Short(ex.Message)); r.Failed++; }
            return null;
        }

        static string Short(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > 200 ? s.Substring(0, 200) + "..." : s;
        }

        static string LastLine(string output)
        {
            string last = "";
            foreach (string l in (output ?? "").Replace("\r\n", "\n").Split('\n')) if (l.Trim().Length > 0) last = l.Trim();
            return Short(last);
        }

        static void Text(ZipArchive z, DiagInput i, DiagResult r, DiagTool tool, string name, string say)
        {
            Say(i, say);
            int code;
            bool ran;
            string output = Run(i, r, tool, out code, out ran);
            if (!ran) return;
            if (code != 0 && output.Trim().Length == 0) { r.Notes.Add("Left out: " + DiagCommands.Title(tool) + ": the program ended with code " + code + " and wrote nothing."); r.Failed++; return; }
            Add(z, i, r, name, new UTF8Encoding(false).GetBytes(output), DiagCommands.Title(tool));
        }

        static void Registry(ZipArchive z, DiagInput i, DiagResult r)
        {
            Say(i, "Reading the Intune Management Extension registry keys");
            StringBuilder b = new StringBuilder();
            foreach (DiagTool t in new DiagTool[] { DiagTool.ImeWin32Apps, DiagTool.ImeSideCarPolicies })
            {
                int code;
                bool ran;
                string output = Run(i, r, t, out code, out ran);
                if (!ran) continue;
                // reg.exe ends with 1 when the key is not there: the app was never deployed on this PC.
                if (code != 0 && output.Trim().Length == 0) { r.Notes.Add(DiagCommands.Title(t) + ": not on this PC (reg.exe ended with code " + code + ")."); continue; }
                b.Append("; ").Append(DiagCommands.Title(t)).Append("\r\n").Append(output).Append("\r\n");
            }
            if (b.Length > 0) Add(z, i, r, ImeRegistryName, new UTF8Encoding(false).GetBytes(b.ToString()), "the Intune Management Extension registry keys (Win32Apps, SideCarPolicies)");
        }

        // A tool that writes a file in the work folder: the file is read into the zip and removed.
        static byte[] RunToFile(DiagInput i, DiagResult r, DiagTool tool, out bool failed)
        {
            failed = false;
            int code;
            bool ran;
            string output = Run(i, r, tool, out code, out ran);
            string file = Path.Combine(i.WorkFolder, DiagCommands.OutputFile(tool));
            if (!ran) { failed = !i.Skip.Contains(tool); return null; }
            if (code != 0) { r.Notes.Add("Left out: " + DiagCommands.Title(tool) + ": " + DiagCommands.Exe(tool) + " ended with code " + code + (LastLine(output).Length > 0 ? ": " + LastLine(output) : ".")); failed = true; return null; }
            if (!File.Exists(file)) { r.Notes.Add("Left out: " + DiagCommands.Title(tool) + ": " + DiagCommands.Exe(tool) + " wrote no file."); failed = true; return null; }
            long len = new FileInfo(file).Length;
            if (!Fits(i, r, len, DiagCommands.Title(tool))) { TryDelete(file); return null; }
            byte[] data = File.ReadAllBytes(file);
            TryDelete(file);
            return data;
        }

        static void TryDelete(string file)
        {
            try { File.Delete(file); } catch (Exception) { }
        }

        static void Events(ZipArchive z, DiagInput i, DiagResult r, DiagTool tool, string name, string say)
        {
            Say(i, say);
            bool failed;
            byte[] data = RunToFile(i, r, tool, out failed);
            if (failed) r.Failed++;
            if (data == null) return;
            Put(z, name, data, r, true);
            r.Notes.Add("In: " + name + " (" + Size(data.Length) + "): " + DiagCommands.Title(tool) + ".");
        }

        static void Cab(ZipArchive z, DiagInput i, DiagResult r)
        {
            Say(i, "Running the MDM diagnostics tool (this can take a minute or two)");
            bool failed;
            byte[] data = RunToFile(i, r, DiagTool.MdmDiagnostics, out failed);
            if (failed) r.Failed++;
            if (data == null) return;
            Put(z, CabEntry, data, r, true);
            r.Notes.Add("In: " + CabEntry + " (" + Size(data.Length) + "): the MDM diagnostics report for Autopilot, enrollment, provisioning and the TPM.");
        }

        static void ImeLogs(ZipArchive z, DiagInput i, DiagResult r)
        {
            if (string.IsNullOrEmpty(i.ImeLogFolder) || !Directory.Exists(i.ImeLogFolder))
            {
                r.Notes.Add("Left out: the Intune Management Extension logs: " + (string.IsNullOrEmpty(i.ImeLogFolder) ? "no folder" : i.ImeLogFolder + " is not there") + ".");
                return;
            }
            List<FileInfo> files = new List<FileInfo>();
            try { files.AddRange(new DirectoryInfo(i.ImeLogFolder).GetFiles("*.log")); }
            catch (Exception ex) { r.Notes.Add("Left out: the Intune Management Extension logs: " + Short(ex.Message)); r.Failed++; return; }
            // The newest first: when the limit is reached it is the oldest that stay out.
            files.Sort(delegate (FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            long total = 0;
            int added = 0, cut = 0, left = 0;
            foreach (FileInfo f in files)
            {
                if (i.Cancel.Cancelled) return;
                long len = f.Length, take = Math.Min(len, MaxLogBytes);
                if (total + take > MaxLogsTotal || Used(r) + take > i.MaxBytes) { left++; continue; }
                byte[] data;
                try { data = ReadTail(f.FullName, take); }
                catch (Exception) { left++; continue; }
                Put(z, ImeLogsFolder + "/" + f.Name, data, r, true);
                total += data.Length;
                added++;
                if (take < len) cut++;
            }
            r.Notes.Add("In: " + ImeLogsFolder + "/ (" + added + " files, " + Size(total) + "): the Intune Management Extension logs, newest first." + (cut > 0 ? " " + cut + (cut == 1 ? " file is" : " files are") + " cut to its last " + Size(MaxLogBytes) + "." : ""));
            if (left > 0) r.Notes.Add("Left out: " + left + (left == 1 ? " older log" : " older logs") + ": over the limit of " + Size(MaxLogsTotal) + " for the logs, or not readable.");
        }

        // The last len bytes of a file that may be in use.
        public static byte[] ReadTail(string path, long len)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long size = fs.Length;
                long take = Math.Min(len, size);
                fs.Seek(size - take, SeekOrigin.Begin);
                byte[] data = new byte[take];
                int got = 0;
                while (got < take)
                {
                    int n = fs.Read(data, got, (int)(take - got));
                    if (n <= 0) break;
                    got += n;
                }
                if (got < take) Array.Resize(ref data, got);
                return data;
            }
        }
    }
}
