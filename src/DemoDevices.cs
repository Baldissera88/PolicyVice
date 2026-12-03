namespace PolicyVice
{
    using System;
    using System.Collections.Generic;

    // Made-up Intune devices for the demo (PolicyVice.exe --demo): about twelve Contoso devices with mixed states, and one with a
    // problem in every part. No real names, users or IDs.
    public static class DemoDevices
    {
        // The device of the demo window itself, and the one with problems in every part.
        public const string ThisPcName = "CONTOSO-PC042";
        public const string ProblemName = "CONTOSO-PC017";
        public const string ThisPcId = "b7c4e1a2-9d3f-4e6b-8a5c-1f2e3d4c5b6a";
        public const string ProblemId = "d41a7e90-52c3-4b18-9f6d-8a3e0c7b1d25";

        static DeviceRow Row(string id, string name, string os, string osVersion, string compliance, double hoursAgo, string upn, string user, string join, string model, string maker, string serial, DateTime now)
        {
            DeviceRow r = new DeviceRow();
            r.Id = id;
            r.DeviceName = name;
            r.OperatingSystem = os;
            r.OsVersion = osVersion;
            r.ComplianceState = compliance;
            r.LastSyncUtc = now.AddHours(-hoursAgo);
            r.UserPrincipalName = upn;
            r.UserDisplayName = user;
            r.ManagementAgent = "mdm";
            r.Ownership = os.StartsWith("Windows", StringComparison.Ordinal) || os == "iOS" ? "company" : "personal";
            r.EnrolledUtc = now.AddDays(-200);
            r.Model = model;
            r.Manufacturer = maker;
            r.SerialNumber = serial;
            r.JoinType = join;
            r.EntraDeviceId = Twin(id, 7);
            r.IsEncrypted = os.StartsWith("Windows", StringComparison.Ordinal) ? (bool?)true : null;
            return r;
        }

        // A second ID that looks like the first and is not it.
        static string Twin(string id, int shift)
        {
            char[] c = id.ToCharArray();
            for (int i = 0; i < c.Length; i++)
            {
                if (c[i] == '-') continue;
                int v = Convert.ToInt32(c[i].ToString(), 16);
                c[i] = "0123456789abcdef"[(v + shift) % 16];
            }
            return new string(c);
        }

        // The same text always gives the same ID, so the demo looks the same each time.
        static string Stable(string seed)
        {
            using (System.Security.Cryptography.MD5 md5 = System.Security.Cryptography.MD5.Create())
                return new System.Guid(md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes(seed))).ToString();
        }

        public static DeviceListResult List(DateTime nowUtc)
        {
            DateTime n = nowUtc;
            DeviceListResult r = new DeviceListResult();
            r.ReadUtc = n.AddMinutes(-14);
            r.Devices.Add(Row(ThisPcId, ThisPcName, "Windows", "10.0.26200.7171", "compliant", 0.5, "anna.hansen@contoso.com", "Anna Hansen", "hybridAzureADJoined", "ThinkPad T14s Gen 4", "LENOVO", "PF4X2K9Q", n));
            r.Devices.Add(Row(ProblemId, ProblemName, "Windows", "10.0.26100.2605", "noncompliant", 3, "erik.madsen@contoso.com", "Erik Madsen", "azureADJoined", "Latitude 5440", "Dell Inc.", "7KQ2M93", n));
            r.Devices.Add(Row("0a3c5e71-2b4d-4f68-8a90-c1d2e3f40516", "CONTOSO-PC018", "Windows", "10.0.26100.2605", "compliant", 1.5, "maria.jensen@contoso.com", "Maria Jensen", "hybridAzureADJoined", "EliteBook 840 G10", "HP", "5CG3481XPT", n));
            r.Devices.Add(Row("1b4d6f82-3c5e-4a79-9ba1-d2e3f4051627", "CONTOSO-PC023", "Windows", "10.0.26100.2314", "inGracePeriod", 20, "jonas.nielsen@contoso.com", "Jonas Nielsen", "hybridAzureADJoined", "ThinkPad T14 Gen 3", "LENOVO", "PF3Z8C1D", n));
            r.Devices.Add(Row("2c5e7093-4d6f-4b8a-8cb2-e3f405162738", "CONTOSO-PC031", "Windows", "10.0.26200.7171", "compliant", 6, "sofie.larsen@contoso.com", "Sofie Larsen", "azureADJoined", "Surface Laptop 5", "Microsoft Corporation", "0F36291A7", n));
            r.Devices.Add(Row("3d6f81a4-5e70-4c9b-9dc3-f40516273849", "CONTOSO-LT104", "Windows", "10.0.22631.4460", "noncompliant", 52, "peter.holm@contoso.com", "Peter Holm", "hybridAzureADJoined", "ThinkPad X1 Carbon Gen 11", "LENOVO", "PF4A7B2E", n));
            r.Devices.Add(Row("4e70925b-6f81-4dac-8ed4-051627384950", "CONTOSO-LT118", "Windows", "10.0.26100.2605", "compliant", 216, "line.andersen@contoso.com", "Line Andersen", "azureADJoined", "Latitude 7440", "Dell Inc.", "2HNK7P3", n));
            r.Devices.Add(Row("5f81a36c-7092-4ebd-9fe5-162738495061", "CONTOSO-LT131", "Windows", "10.0.26100.2605", "unknown", 70, "mikkel.dahl@contoso.com", "Mikkel Dahl", "azureADRegistered", "ProBook 450 G10", "HP", "CND3501QRS", n));
            r.Devices.Add(Row("60920b47-8103-4fce-8af6-273849506172", "CONTOSO-VM007", "Windows", "10.0.26100.2605", "compliant", 2, null, null, "azureADJoined", "Virtual Machine", "Microsoft Corporation", "6710-2204-4409", n));
            r.Devices.Add(Row("7103a158-9214-40df-9b07-384950617283", "CONTOSO-KIOSK02", "Windows", "10.0.22631.4460", "compliant", 9, null, null, "azureADJoined", "OptiPlex 3000", "Dell Inc.", "9XQ4T61", n));
            r.Devices.Add(Row("8214b269-a325-41e0-8c18-495061728394", "CONTOSO-IPAD05", "iOS", "18.1.1", "compliant", 4, "anna.hansen@contoso.com", "Anna Hansen", null, "iPad (10th generation)", "Apple", "DMPXK3L7QF", n));
            r.Devices.Add(Row("9325c37a-b436-42f1-9d29-5061728394a5", "CONTOSO-AND03", "Android", "14", "compliant", 30, "maria.jensen@contoso.com", "Maria Jensen", null, "Pixel 8", "Google", "35A7B9C1D2E3F4", n));
            DeviceList.SortForList(r.Devices);
            return r;
        }

        static string Ago(DateTime now, double hours)
        {
            return now.AddHours(-hours).ToString("o");
        }

        static DeviceProfileState Profile(string name, string kind, int state, DateTime t, string user)
        {
            DeviceProfileState p = new DeviceProfileState();
            p.Id = Stable("profile:" + name);
            p.Name = name;
            p.Kind = kind;
            p.State = state;
            p.StateText = ProfileStates.Text(state);
            p.LastReport = t;
            p.User = user;
            return p;
        }

        static SettingResult Setting(string name, string state, string stateText, string code, string description, string current, params string[] others)
        {
            SettingResult s = new SettingResult();
            s.Name = name;
            s.State = state;
            s.StateText = stateText;
            s.ErrorText = DeviceRequests.ErrorText(code, description);
            s.CurrentValue = current;
            s.OtherProfiles.AddRange(others);
            return s;
        }

        static CompliancePolicyState Policy(string name, string state, int settings, string user)
        {
            CompliancePolicyState c = new CompliancePolicyState();
            c.Id = Stable("policy:" + name);
            c.Name = name;
            c.State = state;
            c.StateText = ComplianceStates.Text(state);
            c.Platform = "Windows 10 and later";
            c.SettingCount = settings;
            c.Version = 3;
            c.User = user;
            return c;
        }

        static DeviceAppState App(string name, string version, string state, string intent, string code, string description, DateTime t)
        {
            DeviceAppState a = new DeviceAppState();
            a.AppId = Stable("app:" + name);
            a.Name = name;
            a.Version = version;
            a.Intent = intent;
            a.InstallState = state;
            a.InstallStateText = DeviceAppState.StateText(state);
            a.ErrorText = code == null ? null : DeviceRequests.ErrorText(code, description);
            a.LastChange = t;
            return a;
        }

        static RemediationState Remediation(string name, string detection, string remediation, string pre, string post, string error, DateTime t)
        {
            RemediationState r = new RemediationState();
            r.PolicyId = Stable("script:" + name);
            r.Name = name;
            r.Detection = detection;
            r.DetectionText = RemediationState.DetectionWord(detection);
            r.Remediation = remediation;
            r.RemediationText = RemediationState.RemediationWord(remediation);
            r.PreOutput = pre;
            r.PostOutput = post;
            r.RemediationError = error;
            r.LastRun = t;
            r.NextRun = t.AddDays(1);
            return r;
        }

        // Intune's view of one demo device. The device with problems has them in the profiles, compliance, apps and remediations.
        public static RemoteIntuneDevice Read(DeviceRow row, DateTime nowUtc)
        {
            DateTime n = nowUtc;
            RemoteIntuneDevice d = new RemoteIntuneDevice();
            d.IntuneDeviceId = row.Id;
            d.Facts = row;
            d.ReadUtc = n;
            if (row.IsWindows)
            {
                HardwareFacts h = new HardwareFacts();
                h.OsEdition = "Enterprise";
                h.TpmVersion = "2.0";
                h.TpmManufacturer = "IFX";
                h.BiosVersion = "N3HET82W (1.58)";
                h.IpAddress = "10.20.4." + (10 + (row.DeviceName.Length * 7 + row.DeviceName[row.DeviceName.Length - 1]) % 200);
                h.VirtualizationBasedSecurity = "Running";
                d.Hardware = h;
                row.TotalStorage = 512L * 1073741824L;
                row.FreeStorage = (long)(180 + (row.DeviceName.Length * 7 + row.DeviceName[row.DeviceName.Length - 1]) % 200) * 1073741824L;
                row.RegistrationState = "registered";
                row.AutopilotEnrolled = row.DeviceName != ProblemName;
            }
            string user = row.UserPrincipalName;
            bool bad = row.DeviceName == ProblemName;
            bool noncompliant = row.ComplianceRank == 0;
            bool grace = row.ComplianceRank == 1;

            d.Profiles.Add(Profile("Windows - Update ring (Broad)", ProfileKinds.SettingsCatalog, ProfileStates.Succeeded, n.AddHours(-2), user));
            d.Profiles.Add(Profile("Windows - Wi-Fi (Contoso corporate)", ProfileKinds.SettingsCatalog, ProfileStates.Succeeded, n.AddHours(-2), user));
            d.Profiles.Add(Profile("Windows - OneDrive known folders", ProfileKinds.SettingsCatalog, ProfileStates.Succeeded, n.AddHours(-5), user));
            if (bad)
            {
                DeviceProfileState def = Profile("Windows - Defender baseline", ProfileKinds.SettingsCatalog, ProfileStates.Error, n.AddHours(-1), user);
                def.Settings.Add(Setting("Block potentially unwanted apps", "error", "Error", "0x87D1FDE8", "Remediation failed", "Not set"));
                def.Settings.Add(Setting("Cloud-delivered protection level", "error", "Error", "0x87D1B3B8", null, "Not set"));
                d.Profiles.Add(def);
                DeviceProfileState edge = Profile("Windows - Edge settings", ProfileKinds.SettingsCatalog, ProfileStates.Conflict, n.AddHours(-1), user);
                edge.Settings.Add(Setting("Homepage URL", "conflict", "Conflict", null, "Set to two different values", "https://intranet.contoso.com", "Windows - Edge kiosk"));
                d.Profiles.Add(edge);
                DeviceProfileState bl = Profile("Windows - BitLocker (OS drive)", ProfileKinds.SettingsCatalog, ProfileStates.Error, n.AddHours(-1), user);
                bl.Settings.Add(Setting("Require device encryption", "error", "Error", "0x80070057", "The parameter is incorrect.", "Off"));
                d.Profiles.Add(bl);
            }
            else if (noncompliant)
            {
                d.Profiles.Add(Profile("Windows - Defender baseline", ProfileKinds.SettingsCatalog, ProfileStates.Succeeded, n.AddHours(-3), user));
            }

            d.Compliance.Add(Policy("Windows - Baseline compliance", noncompliant || bad ? "noncompliant" : grace ? "inGracePeriod" : "compliant", 7, user));
            d.Compliance.Add(Policy("Windows - Minimum OS version", "compliant", 1, user));
            if (bad || noncompliant)
            {
                CompliancePolicyState c = d.Compliance[0];
                c.Settings.Add(Setting("Require BitLocker", "nonCompliant", "Not compliant", null, "The drive is not encrypted", "Not encrypted"));
                if (bad) c.Settings.Add(Setting("Microsoft Defender Antimalware", "nonCompliant", "Not compliant", null, "Real-time protection is off", "Off"));
            }
            if (grace) d.Compliance[0].Settings.Add(Setting("Firewall", "nonCompliant", "Not compliant", null, "Firewall is off for the public profile", "Off"));

            d.Apps.Add(App("Google Chrome Enterprise", "131.0.6778.86", "installed", "required", null, null, n.AddDays(-3)));
            d.Apps.Add(App("7-Zip 24.08 (x64)", "24.08", "installed", "available", null, null, n.AddDays(-9)));
            d.Apps.Add(App("Microsoft 365 Apps", "16.0.18227", "installed", "required", null, null, n.AddDays(-1)));
            if (bad)
            {
                d.Apps.Add(App("Adobe Acrobat Reader (64-bit)", "24.005", "failed", "required", "0x87D1041C", null, n.AddMinutes(-47)));
                d.Apps.Add(App("Cisco Secure Client 5.1", "5.1.6.103", "failed", "required", "0x80070652", "Another installation is already in progress.", n.AddHours(-3)));
                d.Apps.Add(App("Notepad++ 8.7.1", "8.7.1", "pendingInstall", "required", null, null, n.AddHours(-1)));
            }

            d.Remediations.Add(Remediation("Check BitLocker recovery key backup", "success", "skipped", "Recovery key is backed up", null, null, n.AddHours(-20)));
            d.Remediations.Add(Remediation("Restore OneDrive policy keys", bad ? "fail" : "success", bad ? "remediationFailed" : "skipped", bad ? "2 values missing" : "OK", bad ? "2 values missing" : null, bad ? "Access to the registry path is denied." : null, n.AddMinutes(-95)));

            string[] parts = { DeviceParts.Facts, DeviceParts.Hardware, DeviceParts.Profiles, DeviceParts.Compliance, DeviceParts.Apps, DeviceParts.Remediations };
            foreach (string p in parts)
            {
                ReadPart rp = new ReadPart();
                rp.Name = p;
                rp.Read = p != DeviceParts.Hardware || row.IsWindows;
                if (!rp.Read) rp.Note = "Hardware details are read for Windows devices only.";
                d.Parts.Add(rp);
            }
            d.ScriptsNote = "Platform scripts are not shown per device: Intune lists their results for each script, not for each device.";
            d.Parts.Add(new ReadPart { Name = DeviceParts.Scripts, Read = false, Note = d.ScriptsNote });
            d.GroupsNote = "Groups were not asked for.";
            d.SortProblemsFirst();
            return d;
        }
    }
}
