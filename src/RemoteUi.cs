namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // The parts of the Devices tab and of Connect to a PC that need no window, so they can be tested.

    // Where a device is in the Intune admin center.
    public static class DevicePortal
    {
        // The page of one Intune device, or null when the ID is not an ID.
        public static string DeviceUrl(string intuneDeviceId)
        {
            if (!Names.IsGuid(intuneDeviceId)) return null;
            return "https://intune.microsoft.com/#view/Microsoft_Intune_Devices/DeviceSettingsMenuBlade/~/overview/mdmDeviceId/" + intuneDeviceId.Trim().Trim('{', '}').ToLowerInvariant();
        }
    }

    // The device list as CSV.
    public static class DeviceExport
    {
        public static string Csv(IList<DeviceRow> list)
        {
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append("Device,User,Operating system,OS version,Compliance,Last check-in (UTC),Join type,Owner,Manufacturer,Model,Serial number\r\n");
            if (list != null)
                foreach (DeviceRow d in list)
                {
                    string[] f =
                    {
                        d.DeviceName, d.UserPrincipalName, d.OperatingSystem, d.OsVersion, d.ComplianceText,
                        d.LastSyncUtc == DateTime.MinValue ? "" : d.LastSyncUtc.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
                        d.JoinText, d.Ownership, d.Manufacturer, d.Model, d.SerialNumber
                    };
                    for (int i = 0; i < f.Length; i++)
                    {
                        if (i > 0) b.Append(',');
                        b.Append(Field(f[i]));
                    }
                    b.Append("\r\n");
                }
            return b.ToString();
        }

        // A field that cannot start a formula in a spreadsheet, and is quoted when it has a comma, a quote or a line break.
        static string Field(string v)
        {
            if (string.IsNullOrEmpty(v)) return "";
            if ("=+-@".IndexOf(v[0]) >= 0) v = "'" + v;
            if (v.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) >= 0) return "\"" + v.Replace("\"", "\"\"") + "\"";
            return v;
        }
    }

    // What the Connect to a PC dialog checks before it reads anything.
    public static class ConnectInput
    {
        // True when the input can be used. Otherwise sentence says what to change.
        public static bool Check(string name, bool otherAccount, string account, string password, out RemoteTarget target, out string sentence)
        {
            sentence = null;
            RemoteIssue issue;
            if (!RemoteTarget.TryParse(name, out target, out issue))
            {
                sentence = issue.ToString();
                return false;
            }
            if (!otherAccount) return true;
            string a = (account ?? "").Trim();
            if (a.Length == 0)
            {
                sentence = "Type the account to connect with, as DOMAIN\\user or user@contoso.com.";
                return false;
            }
            int at = a.IndexOf('@');
            int slash = a.IndexOf('\\');
            bool upn = at > 0 && at < a.Length - 1 && at == a.LastIndexOf('@') && slash < 0;
            bool down = slash > 0 && slash < a.Length - 1 && at < 0;
            if (!upn && !down)
            {
                sentence = "The account must be written as DOMAIN\\user or user@contoso.com.";
                return false;
            }
            if (string.IsNullOrEmpty(password))
            {
                sentence = "Type the password of that account. PolicyVice keeps it in memory only and never saves it.";
                return false;
            }
            return true;
        }
    }

    // The words of the remote view: the banner, and why a button that only works on this PC is off.
    public static class RemoteView
    {
        public static string Banner(Snapshot s)
        {
            return SnapshotSources.OverNetwork(s == null ? null : s.Computer);
        }

        public static string ReasonWatch(string pc)
        {
            return "Watch follows the policy keys of this PC. It cannot watch " + pc + ".";
        }

        public static string ReasonSync(string pc)
        {
            return "Sync starts an MDM sync on this PC only. PolicyVice does not change " + pc + ".";
        }

        public static string ReasonLogVice(string pc)
        {
            return "LogVice opens the log files of this PC, not those of " + pc + ".";
        }

        public static string ReasonAdmin()
        {
            return "The read of another PC uses the account you connected with.";
        }

        // One line for the banner: what is off.
        public static string OffLine()
        {
            return "Watch, Sync and LogVice are off: they work on this PC only.";
        }

        // True when the PC was read through WMI and its Remote Registry service is stopped or disabled, so starting it (when the user
        // agrees) would give the faster path.
        public static bool CanOfferRemoteRegistry(Snapshot s)
        {
            if (!RemoteFacts.IsRemote(s)) return false;
            string how = RemoteFacts.HowRead(s) ?? "";
            if (how.IndexOf("through WMI", StringComparison.OrdinalIgnoreCase) < 0) return false;
            string state = s.Device.Get(RemoteCollector.LabelRemoteRegistry) ?? "";
            return state.StartsWith("Stopped", StringComparison.OrdinalIgnoreCase) || state.IndexOf("Disabled", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The question before the Remote Registry service is started.
        public static string OfferText(string pc, bool disabled)
        {
            return "The Remote Registry service on " + pc + " is " + (disabled ? "turned off" : "stopped") + ". Starting it makes the read faster.\n\n" +
                "This changes " + pc + ": PolicyVice starts the service" + (disabled ? " (and sets it to Manual first)" : "") + ". It puts the service back as it was when you disconnect.\n\n" +
                "Start it now?";
        }

        // The file that remembers a service PolicyVice started, so the next start can put it back after a crash.
        public static string PendingFile(string folder)
        {
            return Path.Combine(folder, "RemoteRegistry-pending.txt");
        }
    }

    // /computer <name> on the command line.
    public static class ComputerArgs
    {
        // computer is the name after /computer, or null. window is true when PolicyVice should open its window on that PC, that is when
        // nothing asks for a file or another command.
        public static void Parse(string[] args, out string computer, out bool window)
        {
            computer = null;
            window = false;
            bool other = false;
            if (args == null) return;
            for (int i = 0; i < args.Length; i++)
            {
                string a = (args[i] ?? "").TrimStart('/', '-').ToLowerInvariant();
                switch (a)
                {
                    case "computer":
                        if (i + 1 < args.Length) computer = args[++i];
                        break;
                    case "snapshot":
                    case "report":
                    case "csv":
                    case "diff":
                    case "explain":
                    case "checkupdate":
                    case "help":
                    case "h":
                    case "?":
                        other = true;
                        break;
                }
            }
            window = computer != null && !other;
        }
    }
}
