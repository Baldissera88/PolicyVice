namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The parts of the Devices tab and Connect to a PC that need no window: links, input checks, the words of the remote view,
    // the command line, the CSV and the demo devices.
    public static class RemoteUiTests
    {
        public static void Run()
        {
            Portal();
            Input();
            View();
            Args();
            Csv();
            Demo();
            SettingsRows();
        }

        static void Portal()
        {
            string url = DevicePortal.DeviceUrl("B7C4E1A2-9D3F-4E6B-8A5C-1F2E3D4C5B6A");
            T.Check(url != null && url.StartsWith("https://intune.microsoft.com/"), "the portal link is on the Intune admin center");
            T.Check(url != null && url.EndsWith("/mdmDeviceId/b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a"), "the portal link ends with the device ID in lower case");
            T.Check(DevicePortal.DeviceUrl("../x") == null, "a text that is not an ID gives no link");
            T.Check(DevicePortal.DeviceUrl(null) == null, "no ID gives no link");
            T.Check(DevicePortal.DeviceUrl("b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a/../..") == null, "an ID with a path after it gives no link");
        }

        static void Input()
        {
            RemoteTarget t;
            string s;
            T.Check(!ConnectInput.Check("", false, null, null, out t, out s) && s.Contains("Type the name"), "an empty name is asked for");
            T.Check(!ConnectInput.Check("PC 1", false, null, null, out t, out s) && s.Contains("space"), "a name with a space is refused");
            T.Check(ConnectInput.Check("\\\\contoso-pc042", false, null, null, out t, out s) && t.ShortName == "CONTOSO-PC042", "a name with backslashes is cleaned");
            T.Check(ConnectInput.Check("CONTOSO-PC042", true, "CONTOSO\\admin", "x", out t, out s), "DOMAIN\\user and a password are fine");
            T.Check(ConnectInput.Check("CONTOSO-PC042", true, "admin@contoso.com", "x", out t, out s), "a UPN and a password are fine");
            T.Check(!ConnectInput.Check("CONTOSO-PC042", true, "admin", "x", out t, out s) && s.Contains("DOMAIN\\user"), "a bare user name is explained");
            T.Check(!ConnectInput.Check("CONTOSO-PC042", true, "", "x", out t, out s) && s.Contains("account"), "an empty account is asked for");
            T.Check(!ConnectInput.Check("CONTOSO-PC042", true, "CONTOSO\\admin", "", out t, out s) && s.Contains("never saves"), "an empty password is asked for and the memory-only promise is said");
            T.Check(!ConnectInput.Check("CONTOSO-PC042", true, "a@b@c", "x", out t, out s), "two @ signs are refused");
            T.Check(ConnectInput.Check("CONTOSO-PC042", false, "", "", out t, out s), "the account is not checked when it is not used");
            T.Check(!ConnectInput.Check(Environment.MachineName, false, null, null, out t, out s) || Environment.MachineName.Length == 0, "this PC is refused");
        }

        static Snapshot Remote(string how, string rr)
        {
            Snapshot s = new Snapshot();
            s.Computer = "CONTOSO-PC017";
            s.Device.Add("Collection", RemoteCollector.LabelRead, "CONTOSO-PC017.contoso.com: " + how);
            if (rr != null) s.Device.Add("Collection", RemoteCollector.LabelRemoteRegistry, rr);
            return s;
        }

        static void View()
        {
            T.Equal("CONTOSO-PC017 over the network", RemoteView.Banner(Remote("registry through WMI", null)), "the banner names the PC");
            T.Check(RemoteView.ReasonWatch("CONTOSO-PC017").Contains("CONTOSO-PC017") && RemoteView.ReasonSync("CONTOSO-PC017").Contains("CONTOSO-PC017") && RemoteView.ReasonLogVice("CONTOSO-PC017").Contains("this PC"), "each off button has a short reason");
            T.Check(RemoteView.OffLine().Contains("Watch") && RemoteView.OffLine().Contains("Sync") && RemoteView.OffLine().Contains("LogVice"), "the banner says what is off");
            T.Check(RemoteView.CanOfferRemoteRegistry(Remote("registry through WMI, Group Policy through WMI", "Stopped (Disabled)")), "WMI and a disabled service gives the offer");
            T.Check(RemoteView.CanOfferRemoteRegistry(Remote("registry through WMI", "Stopped (Manual)")), "WMI and a stopped service gives the offer");
            T.Check(!RemoteView.CanOfferRemoteRegistry(Remote("registry through WMI", "Running (Auto)")), "a running service gives no offer");
            T.Check(!RemoteView.CanOfferRemoteRegistry(Remote("registry through the Remote Registry service", "Stopped (Manual)")), "no offer when the read already used the service");
            T.Check(!RemoteView.CanOfferRemoteRegistry(new Snapshot()), "no offer for this PC");
            T.Check(!RemoteView.CanOfferRemoteRegistry(Remote("registry through WMI", "not installed")), "no offer when the service is not installed");
            string offer = RemoteView.OfferText("CONTOSO-PC017", true);
            T.Check(offer.Contains("changes CONTOSO-PC017") && offer.Contains("puts the service back") && offer.Contains("Manual"), "the offer says it changes the PC, restores it, and sets Manual first");
            T.Check(RemoteView.PendingFile(@"C:\x").EndsWith("RemoteRegistry-pending.txt"), "the pending file has its name");
        }

        static void Args()
        {
            string pc;
            bool window;
            ComputerArgs.Parse(new string[] { "/computer", "CONTOSO-PC017" }, out pc, out window);
            T.Check(pc == "CONTOSO-PC017" && window, "/computer alone opens the window");
            ComputerArgs.Parse(new string[] { "/computer", "CONTOSO-PC017", "/snapshot", "a.json" }, out pc, out window);
            T.Check(pc == "CONTOSO-PC017" && !window, "/computer with /snapshot stays on the command line");
            ComputerArgs.Parse(new string[] { "/report", "a.html", "/computer", "PC1" }, out pc, out window);
            T.Check(pc == "PC1" && !window, "/computer after /report stays on the command line");
            ComputerArgs.Parse(new string[] { "/csv", "a.csv", "/computer", "PC1", "/days", "3" }, out pc, out window);
            T.Check(pc == "PC1" && !window, "/computer with /csv stays on the command line");
            ComputerArgs.Parse(new string[] { "-computer", "PC1" }, out pc, out window);
            T.Check(pc == "PC1" && window, "-computer is the same");
            ComputerArgs.Parse(new string[] { "/snapshot", "a.json" }, out pc, out window);
            T.Check(pc == null && !window, "no /computer, no window");
            ComputerArgs.Parse(new string[] { "/computer" }, out pc, out window);
            T.Check(pc == null && !window, "/computer without a name is not used");
            ComputerArgs.Parse(null, out pc, out window);
            T.Check(pc == null && !window, "no arguments");
        }

        static void Csv()
        {
            DeviceRow a = new DeviceRow();
            a.DeviceName = "CONTOSO-PC017";
            a.UserPrincipalName = "erik.madsen@contoso.com";
            a.OperatingSystem = "Windows";
            a.OsVersion = "10.0.26100.2605";
            a.ComplianceState = "noncompliant";
            a.Model = "Latitude, 5440";
            a.SerialNumber = "=1+1";
            DeviceRow b = new DeviceRow();
            b.DeviceName = "He said \"hi\"";
            string csv = DeviceExport.Csv(new List<DeviceRow> { a, b });
            string[] lines = csv.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
            T.Equal(3, lines.Length, "a header and two rows");
            T.Check(lines[1].Contains("\"Latitude, 5440\""), "a comma gets quotes");
            T.Check(lines[1].Contains("'=1+1"), "a formula is made harmless");
            T.Check(lines[2].StartsWith("\"He said \"\"hi\"\"\""), "a quote is doubled");
            T.Check(lines[1].Contains("Not compliant"), "the compliance is in words");
            T.Equal(1, DeviceExport.Csv(null).Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries).Length, "no list gives only the header");
        }

        static void Demo()
        {
            DateTime now = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
            DeviceListResult l = DemoDevices.List(now);
            T.Check(l.Devices.Count >= 11 && l.Devices.Count <= 14, "about twelve demo devices");
            Dictionary<string, bool> ids = new Dictionary<string, bool>();
            bool allGuid = true, contoso = true;
            int comp = 0, non = 0, grace = 0, unknown = 0, windows = 0, other = 0;
            foreach (DeviceRow d in l.Devices)
            {
                if (!Names.IsGuid(d.Id) || !Names.IsGuid(d.EntraDeviceId)) allGuid = false;
                ids[d.Id] = true;
                if (!d.DeviceName.StartsWith("CONTOSO-")) contoso = false;
                if (d.UserPrincipalName != null && !d.UserPrincipalName.EndsWith("@contoso.com")) contoso = false;
                switch (d.ComplianceRank) { case 0: non++; break; case 1: grace++; break; case 2: unknown++; break; default: comp++; break; }
                if (d.IsWindows) windows++; else other++;
            }
            T.Check(allGuid, "every demo ID is a GUID");
            T.Equal(l.Devices.Count, ids.Count, "every demo ID is different");
            T.Check(contoso, "every demo name and user is Contoso");
            T.Check(comp > 0 && non > 0 && grace > 0 && unknown > 0, "the demo has every compliance state");
            T.Check(windows > 0 && other > 0, "the demo has Windows and other devices");
            DeviceRow bad = l.Devices.Find(delegate (DeviceRow d) { return d.Id == DemoDevices.ProblemId; });
            T.Check(bad != null && bad.DeviceName == DemoDevices.ProblemName, "the problem device is in the list");
            RemoteIntuneDevice r = DemoDevices.Read(bad, now);
            T.Check(r.ProfileErrors > 0 && r.ProfileConflicts > 0 && r.ComplianceProblems > 0 && r.AppProblems > 0 && r.RemediationProblems > 0, "the problem device has a problem in every part");
            T.Check(r.AnswerLine().Contains("profiles with errors") && r.AnswerLine().Contains("apps failed"), "the answer line names the problems: " + r.AnswerLine());
            T.Check(r.Profiles[0].IsProblem && r.Apps[0].IsProblem && r.Compliance[0].IsProblem && r.Remediations[0].IsProblem, "problems come first in every part");
            T.Check(r.Part(DeviceParts.Scripts) != null && !r.WasRead(DeviceParts.Scripts) && r.ScriptsNote != null, "the scripts part says it is not read");
            string ticket = r.ToTicketText();
            T.Check(ticket.Contains("CONTOSO-PC017") && ticket.Contains("Profiles with a problem") && !ticket.Contains(DemoDevices.ProblemId), "the ticket text names the problems and has no ID");
            DeviceRow good = l.Devices.Find(delegate (DeviceRow d) { return d.DeviceName == "CONTOSO-PC018"; });
            RemoteIntuneDevice g = DemoDevices.Read(good, now);
            T.Equal(0, g.ProblemCount, "a healthy demo device has no problem");
            T.Check(g.AnswerLine().StartsWith("No problems"), "a healthy device says so");
            DeviceRow notc = l.Devices.Find(delegate (DeviceRow d) { return d.DeviceName == "CONTOSO-LT104"; });
            T.Check(DemoDevices.Read(notc, now).ComplianceProblems > 0, "a not compliant demo device has a compliance problem");
            foreach (DeviceRow d in l.Devices) DemoDevices.Read(d, now);
            Snapshot s = r.ToSnapshot();
            T.Check(SnapshotSources.Describe(s) == "CONTOSO-PC017 from Intune (Graph)", "an exported device says it came from Intune");
            T.Equal(DemoDevices.List(now).Devices[0].Id, l.Devices[0].Id, "the demo list is the same every time");
        }

        static void SettingsRows()
        {
            SettingDef d = SettingsCatalog.Find("devicelistfile");
            T.Check(d != null && d.Page == SettingsCatalog.Data && d.More.Contains("IntuneDevices-<tenant>.json"), "Data and privacy names the device list file");
            T.Check(SettingsCatalog.Find("savednames").More.Contains("list of Intune devices"), "Forget says it removes the device list");
            T.Check(SettingsCatalog.Find("devicegroups") != null && !SettingsCatalog.Find("devicegroups").Resettable, "the groups setting exists and has no default to reset");
        }
    }
}
