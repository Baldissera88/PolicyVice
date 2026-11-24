namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    public static class HistoryTests
    {
        static void Check(bool ok, string what)
        {
            T.Check(ok, "history: " + what);
        }

        static Snapshot Snap(DateTime taken, string realtime, string telemetry)
        {
            Snapshot s = new Snapshot();
            s.Computer = "CONTOSO-LT0417";
            s.ToolVersion = "2.0.0";
            s.Elevated = true;
            s.TakenUtc = taken;
            s.Settings.Add(Setting("Defender", "AllowRealtimeMonitoring", realtime));
            if (telemetry != null) s.Settings.Add(Setting("System", "AllowTelemetry", telemetry));
            return s;
        }

        static PolicySetting Setting(string area, string name, string value)
        {
            PolicySetting p = new PolicySetting();
            p.Layer = Layers.Mdm;
            p.Scope = "Device";
            p.Area = area;
            p.Name = name;
            p.Value = value;
            p.Source = Sources.Intune;
            p.CspUri = "./Device/Vendor/MSFT/Policy/Config/" + area + "/" + name;
            return p;
        }

        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "policyvice-history-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            History h = new History(Path.Combine(dir, "History"));
            DateTime t0 = new DateTime(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
            Check(h.List().Count == 0 && !h.Summary().HasPrevious && h.Summary().Text.StartsWith("No earlier"), "empty folder");

            HistoryEntry e1 = h.SaveIfChanged(Snap(t0, "1", "1"), t0);
            Check(e1 != null && Path.GetFileName(e1.Path) == "20261101-080000.json.gz", "first read is saved: " + (e1 == null ? "null" : e1.Path));
            Check(h.SaveIfChanged(Snap(t0.AddHours(1), "1", "1"), t0.AddHours(1)) == null && h.List().Count == 1, "unchanged read is not saved");
            Check(h.Summary().HasPrevious == false && h.Summary().NewestUtc == t0, "one entry has nothing to compare");
            HistoryEntry e2 = h.SaveIfChanged(Snap(t0.AddDays(1), "0", "1"), t0.AddDays(1));
            Check(e2 != null && h.List().Count == 2 && h.List()[0].Path == e2.Path, "changed read is saved, newest first");
            HistoryEntry e3 = h.SaveIfChanged(Snap(t0.AddDays(2), "0", null), t0.AddDays(2));
            Check(e3 != null, "removed setting is a change");
            HistoryEntry e4 = h.SaveIfChanged(Snap(t0.AddDays(2), "0", "5"), t0.AddDays(2));
            Check(e4 != null && e4.Path != e3.Path && h.List().Count == 4, "two reads in the same second get two files");

            Snapshot loaded = h.Load(h.List()[3]);
            Check(loaded.Settings.Count == 2 && loaded.Computer == "CONTOSO-LT0417" && loaded.Settings[0].Value == "1", "load an entry");

            HistorySummary s = h.Summary();
            Check(s.HasPrevious && s.Added == 1 && s.Total == 1 && s.SinceUtc == t0.AddDays(2) && s.Text.Contains("1 added since"), "summary of newest against the one before: " + s.Text);
            HistorySummary live = h.SinceLast(Snap(t0.AddDays(3), "1", "5"));
            Check(live.HasPrevious && live.Changed == 1 && live.Text.Contains("1 changed"), "since last time for a read just made: " + live.Text);
            Check(h.SinceLast(Snap(t0.AddDays(3), "0", "5")).Text.StartsWith("No changes since"), "no changes text");

            // 30 days and 200 files.
            DateTime now = t0.AddDays(2);
            History h2 = new History(Path.Combine(dir, "History2"));
            Directory.CreateDirectory(h2.Folder);
            Snapshot base1 = Snap(t0, "1", "1");
            for (int i = 0; i < 205; i++)
            {
                DateTime t = now.AddMinutes(-i);
                using (FileStream fs = File.Create(Path.Combine(h2.Folder, t.ToString("yyyyMMdd-HHmmss") + ".json.gz"))) fs.WriteByte(1);
            }
            File.WriteAllText(Path.Combine(h2.Folder, "notes.txt"), "keep");
            File.WriteAllText(Path.Combine(h2.Folder, "abc.json.gz"), "keep");
            Check(h2.Prune(now) == 5 && h2.List().Count == 200, "at most 200 files: " + h2.List().Count);
            History h3 = new History(Path.Combine(dir, "History3"));
            Directory.CreateDirectory(h3.Folder);
            foreach (int days in new int[] { 0, 10, 29, 31, 90 })
                using (FileStream fs = File.Create(Path.Combine(h3.Folder, now.AddDays(-days).ToString("yyyyMMdd-HHmmss") + ".json.gz"))) fs.WriteByte(1);
            Check(h3.Prune(now) == 2 && h3.List().Count == 3, "older than 30 days are removed");
            Check(File.Exists(Path.Combine(h2.Folder, "notes.txt")) && File.Exists(Path.Combine(h2.Folder, "abc.json.gz")), "other files are left alone");

            // A broken newest file does not stop a new save, and a snapshot without settings is not saved.
            History h4 = new History(Path.Combine(dir, "History4"));
            Directory.CreateDirectory(h4.Folder);
            File.WriteAllText(Path.Combine(h4.Folder, "20261101-080000.json.gz"), "not gzip");
            Check(h4.SaveIfChanged(base1, t0.AddDays(1)) != null, "broken newest entry");
            Check(h4.SaveIfChanged(new Snapshot(), t0.AddDays(2)) == null, "empty snapshot is not saved");
            Check(new History(Path.Combine(dir, "nothing")).SaveIfChanged(null, t0) == null, "null snapshot");
            Directory.Delete(dir, true);

            Tickets();
            Search();
        }

        static void Tickets()
        {
            Snapshot snap = Snap(new DateTime(2026, 11, 24, 7, 0, 0, DateTimeKind.Utc), "1", "1");
            snap.UserName = "CONTOSO\\anna";
            snap.Device.Add("Device", "Windows", "Windows 11 Pro 24H2");
            snap.Device.Add("Device", "Join type", "Hybrid Entra joined");
            snap.Device.Add("Intune", "Tenant ID", "0f9e8d7c-6b5a-4938-8271-a0b1c2d3e4f5");
            PolicySetting p = snap.Settings[0];
            p.FriendlyName = "Allow Realtime Monitoring";
            p.ValueMeaning = "Allowed";
            p.RegistryPath = @"HKLM\SOFTWARE\Microsoft\PolicyManager\current\device\Defender";
            p.GroupPolicyName = "Turn on real-time protection";
            p.GroupPolicyPath = "Windows Components > Microsoft Defender Antivirus > Real-time Protection";
            p.Profiles.Add(new ProfileRef { ProfileId = "p1", ProfileName = "Windows - Defender baseline", Kind = ProfileKinds.SettingsCatalog, State = 2, StateText = "Succeeded", Value = "1" });
            p.Add(FindingKinds.Conflict, "Group Policy sets 0, Intune sets 1.");
            MdmError err = new MdmError();
            err.Time = new DateTime(2026, 11, 23, 14, 5, 0);
            err.CspUri = p.CspUri;
            err.Result = "0x86000011";
            err.Message = "The setting could not be applied.";
            snap.Errors.Add(err);
            MdmError other = new MdmError();
            other.Time = err.Time;
            other.CspUri = "./Device/Vendor/MSFT/Policy/Config/Other/Thing";
            snap.Errors.Add(other);
            string t = Ticket.ForSetting(snap, p);
            Check(t.StartsWith("Setting: Allow Realtime Monitoring") && t.Contains("Value: 1 (Allowed)") && t.Contains("Source: Intune") && t.Contains("CSP URI: ./Device/Vendor/MSFT/Policy/Config/Defender/AllowRealtimeMonitoring"), "setting ticket top: " + t);
            Check(t.Contains("Group Policy: Turn on real-time protection (Windows Components") && t.Contains("Windows - Defender baseline (Settings catalog, Succeeded), value 1") && t.Contains("Conflict: Group Policy sets 0") && t.Contains("0x86000011") && !t.Contains("Other/Thing") && t.Contains("Registry: HKLM"), "setting ticket body");
            Check(!t.Contains("0f9e8d7c"), "no tenant ID in the setting ticket");

            snap.Intune.Add(new ImeItem { Kind = ImeKinds.Win32App, Id = "a1", Name = "7-Zip 24.08", Failed = true, ErrorCode = "0x87D1041C" });
            snap.Intune.Add(new ImeItem { Kind = ImeKinds.PlatformScript, Id = "s1", Name = "Set wallpaper", Failed = false });
            snap.IntuneProfiles.Add(new IntuneProfile { Id = "p2", Name = "Windows - Custom Contoso", Kind = ProfileKinds.Custom, State = 5, StateText = "Error" });
            string d = Ticket.ForDevice(snap);
            Check(d.StartsWith("Device: CONTOSO-LT0417") && d.Contains("Windows: Windows 11 Pro 24H2") && d.Contains("Join type: Hybrid Entra joined") && d.Contains("1 conflicts"), "device ticket top: " + d);
            Check(d.Contains("Conflict: Allow Realtime Monitoring") && d.Contains("Failed apps and scripts (1):") && d.Contains("7-Zip 24.08 (0x87D1041C)") && !d.Contains("Set wallpaper") && d.Contains("Windows - Custom Contoso (Custom, Error)"), "device ticket lists");
            Check(!d.Contains("0f9e8d7c") && d.TrimEnd().EndsWith("with PolicyVice 2.0.0"), "device ticket footer, no tenant ID");
            Check(Ticket.ForSetting(null, null) == "" && Ticket.ForDevice(null) == "", "null input");
        }

        static void Search()
        {
            string tsv = "#commit\tabc\n" + "Area\tName\tScope\tFriendlyName\tDescription\tGpPath\tAdmxPolicy\n"
                + "Defender\tAllowRealtimeMonitoring\tDevice\tTurn on real-time protection\tThis policy allows you to configure real-time protection.\tWindows Components > Microsoft Defender Antivirus > Real-time Protection\tRealtimeProtection\n"
                + "Defender\tAllowBehaviorMonitoring\tDevice\tTurn on behavior monitoring\tAllows or disallows Defender behavior monitoring.\tWindows Components > Microsoft Defender Antivirus\t\n"
                + "System\tAllowTelemetry\tDevice\tAllow Diagnostic Data\tControls how much diagnostic data is sent. Realtime monitoring not involved.\tWindows Components > Data Collection\tAllowTelemetry\n"
                + "Browser\tHomePages\tUser\tHome pages\tSets the home page URLs.\t\t\n";
            MemoryStream ms = new MemoryStream();
            using (System.IO.Compression.GZipStream gz = new System.IO.Compression.GZipStream(ms, System.IO.Compression.CompressionMode.Compress, true))
            {
                byte[] b = new System.Text.UTF8Encoding(false).GetBytes(tsv);
                gz.Write(b, 0, b.Length);
            }
            ms.Position = 0;
            CspCatalog c = CspCatalog.Load(ms);
            Check(c.Count == 4, "search catalog loaded: " + c.Count);
            List<CspEntry> r = c.Search("AllowTelemetry", 5);
            Check(r.Count >= 1 && r[0].Name == "AllowTelemetry", "exact name first");
            r = c.Search("allow real time", 5);
            Check(r.Count >= 1 && r[0].Name == "AllowRealtimeMonitoring", "words in the name, any order: " + (r.Count > 0 ? r[0].Name : "none"));
            r = c.Search("allow", 10);
            Check(r.Count == 3 && r[0].Name.StartsWith("Allow") && r[2].Name.StartsWith("Allow"), "prefix matches");
            r = c.Search("realtime", 10);
            Check(r.Count == 2 && r[0].Name == "AllowRealtimeMonitoring" && r[1].Name == "AllowTelemetry", "name before description: " + r.Count);
            r = c.Search("real-time protection", 5);
            Check(r.Count >= 1 && r[0].Name == "AllowRealtimeMonitoring", "Group Policy name");
            r = c.Search("microsoft defender antivirus", 5);
            Check(r.Count == 2, "Group Policy path");
            r = c.Search("./Device/Vendor/MSFT/Policy/Config/System/AllowTelemetry", 5);
            Check(r.Count >= 1 && r[0].Name == "AllowTelemetry", "CSP URI");
            r = c.Search("home url", 5);
            Check(r.Count == 1 && r[0].Name == "HomePages", "description");
            Check(c.Search("allow", 1).Count == 1 && c.Search("", 5).Count == 0 && c.Search("zzzz", 5).Count == 0 && c.Search("allow", 0).Count == 0, "limits and empty queries");
            CspCatalog embedded = CspCatalog.Embedded();
            if (embedded.Count > 0) Check(embedded.Search("AllowRealtimeMonitoring", 3).Count >= 1, "search in the embedded catalog");
        }
    }
}
