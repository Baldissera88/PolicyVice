namespace PolicyVice
{
    using System;

    // What the demo adds after Demo.Build, so it shows the newer things: an app that was deleted in Intune, an owner that is
    // not a leftover (Configuration Manager), a throttled read from Intune and the changes of the last 7 days. Made-up data only.
    public static class DemoExtras
    {
        public const string DeletedAppId = "5c2e9a71-3b4d-4f08-a6e1-90d2c7b4e318";

        // The sentence the status bar shows when Intune answers 429, and the technical text behind its Details link.
        public const string ThrottleSentence = "Intune is busy (too many requests). Profile states were not read, try again in a minute.";
        public const string ThrottleDetails = "GET deviceManagement/managedDevices/{id}/deviceConfigurationStates\r\nHTTP 429 Too Many Requests\r\nRetry-After: 45\r\nPolicyVice waited 45 seconds, tried again and was told to wait again. It gave up after about 60 seconds.";

        // Changes per day for the last 7 days, the oldest first.
        public static readonly int[] Days = { 2, 0, 5, 1, 0, 3, 6 };

        public static void Apply(Snapshot s, bool signedIn)
        {
            if (s == null) return;
            bool has = false;
            foreach (PolicySetting p in s.Settings) if (p.Source == Sources.ConfigMgr) has = true;
            if (!has)
            {
                PolicySetting p = new PolicySetting();
                p.Layer = Layers.Registry;
                p.Scope = "Device";
                p.Area = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
                p.Name = "WUServer";
                p.FriendlyName = "Intranet Microsoft update service location";
                p.Value = "http://sup01.contoso.com:8530";
                p.ValueKind = "REG_SZ";
                p.Source = Sources.ConfigMgr;
                p.SourceDetail = "Software update point, written by the Configuration Manager client";
                p.RegistryPath = @"HKLM\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\WUServer";
                p.PolicyKey = @"Software\Policies\Microsoft\Windows\WindowsUpdate";
                p.Description = "Set by the Configuration Manager client so that Windows Update asks the software update point. No Group Policy object and no MDM setting claims it, but it is not a leftover.";
                s.Settings.Add(p);
            }
            if (!signedIn) return;
            bool gone = false;
            foreach (ImeItem i in s.Intune) if (i.Id == DeletedAppId) gone = true;
            if (!gone)
            {
                ImeItem i = new ImeItem();
                i.Kind = ImeKinds.Win32App;
                i.Id = DeletedAppId;
                i.Deleted = true;
                i.User = "anna.hansen@contoso.com";
                i.Status = "Install failed";
                i.ErrorCode = "0x87D300C9";
                i.Failed = true;
                i.Time = DateTime.Now.AddHours(-5);
                i.Assignment = "Required";
                i.Detail = "Intent: required.\nThe install command was still running when the extension stopped watching it (0x87D300C9).";
                i.RegistryPath = @"HKLM\SOFTWARE\Microsoft\IntuneManagementExtension\Win32Apps\" + "00000000-0000-0000-0000-000000000000\\" + DeletedAppId + "_1";
                s.Intune.Add(i);
            }
        }
    }
}
