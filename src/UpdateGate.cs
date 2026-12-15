namespace PolicyVice
{
    using System;
    using System.Globalization;

    // What decides whether PolicyVice may ask GitHub for updates, or send usage data. Each one, when true, stops it.
    public sealed class UpdateContext
    {
        // False for the command line (/snapshot and the others), which never checks and never sends.
        public bool Window;
        public bool Screenshot;
        public bool WinPE;
        public bool System;
        // Windows setup or the Enrollment Status Page runs on this device, or the user is defaultuser0.
        public bool Oobe;
        public bool TaskSequence;
        // The policy value DisableUpdateCheck.
        public bool Policy;
    }

    // One definition of the places where PolicyVice does not talk to the network by itself. The update check, the install
    // and usage data all read it.
    public static class UpdateGate
    {
        public const string PolicyValue = Governance.DisableUpdateCheck;
        public const string NoWindow = "PolicyVice checks for updates only when it runs with its window, not on the command line.";

        // Null when PolicyVice may check, otherwise why not.
        public static string Reason(UpdateContext c)
        {
            if (c == null || !c.Window) return NoWindow;
            if (c.Screenshot) return "No update check while PolicyVice takes a screenshot.";
            if (c.WinPE) return "No update check in Windows PE.";
            if (c.System) return "No update check while PolicyVice runs as SYSTEM.";
            if (c.TaskSequence) return "No update check while a task sequence runs on this device.";
            if (c.Oobe) return "No update check while Windows setup or the Enrollment Status Page runs on this device.";
            if (c.Policy) return "Your organization has turned this off with the policy value " + PolicyValue + ".";
            return null;
        }

        // Null when PolicyVice may install an update now, otherwise why not.
        public static string InstallReason(UpdateContext c)
        {
            if (c == null || !c.Window) return NoWindow;
            if (c.WinPE) return "It is not installed in Windows PE.";
            if (c.System) return "It is not installed while PolicyVice runs as SYSTEM.";
            if (c.TaskSequence) return "It is not installed while a task sequence runs on this device.";
            if (c.Oobe) return "It is not installed while Windows setup or the Enrollment Status Page runs on this device.";
            if (c.Policy) return "Your organization has turned updates off with the policy value " + PolicyValue + ".";
            return null;
        }

        // Null when usage data may be counted and sent here: the same places, but not the update policy. Usage data has its own
        // policy value, DisableUsageData.
        public static string UsageReason(UpdateContext c)
        {
            if (c == null) return NoWindow;
            UpdateContext u = new UpdateContext();
            u.Window = c.Window;
            u.Screenshot = c.Screenshot;
            u.WinPE = c.WinPE;
            u.System = c.System;
            u.Oobe = c.Oobe;
            u.TaskSequence = c.TaskSequence;
            if (!u.Window) return "PolicyVice sends usage data only when it runs with its window, not on the command line.";
            return Reason(u);
        }

        // Reads the parts of the context that come from the device itself.
        public static void ReadDevice(UpdateContext c, IRegSource reg, string user, bool system, bool tsRunning)
        {
            c.System = system;
            c.TaskSequence = tsRunning;
            c.WinPE = Has(reg.SubKeys(@"HKLM\SYSTEM\CurrentControlSet\Control"), "MiniNT");
            c.Oobe = On(reg, @"HKLM\SYSTEM\Setup", "OOBEInProgress") || On(reg, @"HKLM\SYSTEM\Setup", "SystemSetupInProgress")
                || (user ?? "").StartsWith("defaultuser", StringComparison.OrdinalIgnoreCase);
            c.Policy = Governance.Flag(PolicyValue);
        }

        // The state of this device now, read fresh each time. Runs on any thread.
        public static UpdateContext Now(bool screenshot)
        {
            UpdateContext c = new UpdateContext();
            c.Window = true;
            c.Screenshot = screenshot;
            bool system = false;
            try
            {
                using (System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent()) system = id.IsSystem;
            }
            catch (Exception) { }
            bool ts = false;
            try
            {
                foreach (string n in new string[] { "TSManager", "TsProgressUI" })
                {
                    System.Diagnostics.Process[] ps = System.Diagnostics.Process.GetProcessesByName(n);
                    if (ps.Length > 0) ts = true;
                    foreach (System.Diagnostics.Process p in ps) p.Dispose();
                }
            }
            catch (Exception) { }
            try
            {
                using (LiveRegistry reg = new LiveRegistry()) ReadDevice(c, reg, Environment.UserName, system, ts);
            }
            catch (Exception) { }
            return c;
        }

        static bool On(IRegSource reg, string path, string name)
        {
            RegValue v = reg.Get(path, name);
            long n;
            return v != null && long.TryParse((v.Data ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n != 0;
        }

        static bool Has(string[] names, string name)
        {
            if (names == null) return false;
            foreach (string n in names) if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
    }
}
