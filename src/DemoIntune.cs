namespace PolicyVice
{
    using System;
    using System.Collections.Generic;

    // Made-up Intune data for the demo (PolicyVice.exe --demo): a device, eight profiles of every kind, one with an error,
    // one with a conflict and one setting that two profiles set. Contoso names only. It goes through the same matching as a real read.
    public static class DemoIntune
    {
        public const string DefenderId = "5b1c0e7a-3d42-4f86-9a10-7c2e4d6b8f01";
        public const string OneDriveId = "6c2d1f8b-4e53-4097-8b21-8d3f5e7c9a12";
        public const string UpdateId = "7d3e209c-5f64-41a8-9c32-9e4a6f8d0b23";
        public const string AntivirusId = "8e4f31ad-6075-42b9-8d43-af5b7a9e1c34";
        public const string LogonId = "9f5042be-7186-43ca-9e54-b06c8bafd245";
        public const string RestrictionsId = "a06153cf-8297-44db-8f65-c17d9cb0e356";
        public const string EdgeId = "b17264d0-93a8-45ec-9076-d28eadc1f467";
        public const string KioskId = "c28375e1-a4b9-46fd-8187-e39fbed20578";

        public static IntuneResult Build(Snapshot snap, DateTime nowUtc, string intuneDeviceId, string entraDeviceId)
        {
            IntuneResult r = new IntuneResult();
            r.ReadUtc = nowUtc.AddMinutes(-3);
            r.Device = Device(nowUtc, intuneDeviceId, entraDeviceId);

            Profile(r, DefenderId, "Windows - Defender baseline", ProfileKinds.SettingsCatalog, ProfileStates.Succeeded, nowUtc.AddMinutes(-41), null,
                Cat("defender_allowrealtimemonitoring", "1"), Cat("defender_allowcloudprotection", "1"), Cat("defender_cloudblocklevel", "2"),
                Cat("defender_puaprotection", "1"), Cat("browser_allowsmartscreen", "1"));
            Profile(r, OneDriveId, "Windows - OneDrive", ProfileKinds.SettingsCatalog, ProfileStates.Succeeded, nowUtc.AddHours(-2), null,
                Cat("onedrivengscv2~policy~onedrivengsc_kfmsilentoptin", "tenant"), Cat("onedrivengscv2~policy~onedrivengsc_filesondemandenabled", "1"),
                Cat("onedrivengscv2~policy~onedrivengsc_silentaccountconfig", "1"));
            // The error: the device refused the deadline value, as the MDM events show.
            Profile(r, UpdateId, "Windows - Update ring Broad", ProfileKinds.SettingsCatalog, ProfileStates.Error, nowUtc.AddMinutes(-18), null,
                Cat("update_allowautoupdate", "1"), Cat("update_deferqualityupdatesperiodindays", "3"), Cat("update_deferfeatureupdatesperiodindays", "30"),
                Cat("update_activehoursstart", "7"), Cat("update_activehoursend", "18"), Cat("update_configuredeadlineforqualityupdates", "2"));
            // The conflict: it sets two settings that the Defender baseline sets too, one of them to another value.
            Profile(r, AntivirusId, "Endpoint security - Antivirus", ProfileKinds.EndpointSecurity, ProfileStates.Conflict, nowUtc.AddMinutes(-41), null,
                Cat("defender_allowrealtimemonitoring", "1"), Cat("defender_cloudblocklevel", "4"));
            Profile(r, LogonId, "Custom - Sign-in screen", ProfileKinds.Custom, ProfileStates.Succeeded, nowUtc.AddHours(-5), null,
                Oma("./Device/Vendor/MSFT/Policy/Config/WindowsLogon/HideFastUserSwitching", "1"),
                Oma("./Device/Vendor/MSFT/Policy/Config/LocalPoliciesSecurityOptions/InteractiveLogon_DoNotDisplayLastSignedIn", "1"));
            Profile(r, RestrictionsId, "Windows - Device restrictions", ProfileKinds.Template, ProfileStates.Succeeded, nowUtc.AddHours(-9), null);
            Profile(r, EdgeId, "Windows - Edge", ProfileKinds.AdministrativeTemplate, ProfileStates.Succeeded, nowUtc.AddHours(-9), null);
            Profile(r, KioskId, "Windows - Shared kiosk", ProfileKinds.Template, ProfileStates.NotApplicable, nowUtc.AddDays(-3), null);
            IntuneReport.SortForDisplay(r.Profiles);
            IntuneState.Apply(snap, r);
            return r;
        }

        static IntuneDeviceInfo Device(DateTime nowUtc, string intuneId, string entraId)
        {
            IntuneDeviceInfo d = new IntuneDeviceInfo();
            d.Id = intuneId;
            d.DeviceName = "CONTOSO-PC042";
            d.ComplianceState = "compliant";
            d.LastSyncUtc = nowUtc.AddMinutes(-27);
            d.PrimaryUser = "anna.hansen@contoso.com";
            d.PrimaryUserName = "Anna Hansen";
            d.ManagementAgent = "mdm";
            d.Ownership = "company";
            d.EnrolledUtc = nowUtc.AddDays(-212);
            d.OsVersion = "10.0.26200.7171";
            d.OperatingSystem = "Windows";
            d.Manufacturer = "LENOVO";
            d.Model = "ThinkPad T14s Gen 4";
            d.EntraDeviceId = entraId;
            return d;
        }

        static void Profile(IntuneResult r, string id, string name, string kind, int state, DateTime last, string user, params ProfileSetting[] settings)
        {
            IntuneProfile p = new IntuneProfile();
            p.Id = id;
            p.Name = name;
            p.Kind = kind;
            p.State = state;
            p.StateText = ProfileStates.Text(state);
            p.LastReport = last;
            p.User = user;
            p.BaseType = kind == ProfileKinds.Template || kind == ProfileKinds.Custom ? "DeviceConfiguration" : "DeviceManagementConfigurationPolicy";
            r.Profiles.Add(p);
            if (settings.Length == 0) return;
            ProfileDefinition d = new ProfileDefinition();
            d.Id = id;
            d.Name = name;
            d.Kind = kind;
            d.Settings.AddRange(settings);
            r.Definitions.Add(d);
        }

        static ProfileSetting Cat(string key, string value)
        {
            ProfileSetting s = new ProfileSetting();
            s.Type = ProfileSetting.Catalog;
            s.Id = "device_vendor_msft_policy_config_" + key;
            s.Value = value;
            return s;
        }

        static ProfileSetting Oma(string uri, string value)
        {
            ProfileSetting s = new ProfileSetting();
            s.Type = ProfileSetting.Oma;
            s.Id = uri;
            s.Value = value;
            return s;
        }
    }
}
