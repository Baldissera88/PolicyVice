namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;

    // What Owners.Classify needs to know about one registry value under a Policies key.
    public sealed class OwnerInput
    {
        public string Scope;
        // HKLM, HKCU or HKU\<SID>.
        public string Hive;
        // The key without the hive, such as Software\Policies\Microsoft\FVE.
        public string PolicyKey;
        public string Name;
        public string Data;
        public Snapshot Snapshot;
        // The Configuration Manager client is installed (HKLM\SOFTWARE\Microsoft\CCM exists).
        public bool CcmPresent;
        // The ADMX policy that defines this value, when one is loaded.
        public AdmxPolicy Admx;
        // The source of an MDM setting that a provider has set, even when it has no value under current (Area, Name), or null.
        public Func<string, string, string> MdmSetBy;
    }

    public sealed class OwnerVerdict
    {
        // One of the Sources owners, or null when the owner is not known.
        public string Source;
        public string Detail;
        // A "maybe" for a value that stays Unmanaged: what it might be, said in the details.
        public string Hint;
        public string Rule;
        // For a left-behind value: the sentence that replaces the general Unmanaged message.
        public string Finding;
    }

    // Finds the writer of a value under SOFTWARE\Policies or CurrentVersion\Policies that no Group Policy object and no
    // ADMX-backed MDM setting owns. Every rule names its evidence in docs/research/owners.md. A value is given an owner only when
    // the evidence is good; otherwise it stays Unmanaged and may carry a "maybe" hint.
    public static class Owners
    {
        static readonly Regex RxCloudAdal = new Regex(@"^software\\policies\\microsoft\\(\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?_ADAL\\)?cloud\\office(\\|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // The documented default values of the User Account Control settings under CurrentVersion\Policies\System.
        // Source: docs/research/owners.md (User Account Control settings and configuration).
        static readonly string[,] UacDefaults =
        {
            { "EnableLUA", "1" },
            { "ConsentPromptBehaviorAdmin", "5" },
            { "ConsentPromptBehaviorUser", "3" },
            { "EnableInstallerDetection", "1" },
            { "EnableSecureUIAPaths", "1" },
            { "EnableVirtualization", "1" },
            { "PromptOnSecureDesktop", "1" },
            { "FilterAdministratorToken", "0" },
            { "ValidateAdminCodeSignatures", "0" },
            { "EnableUIADesktopToggle", "0" },
        };

        public static OwnerVerdict Classify(OwnerInput i)
        {
            if (i == null || string.IsNullOrEmpty(i.PolicyKey)) return null;
            string key = i.PolicyKey.Trim('\\');
            string name = i.Name ?? "";
            bool machine = string.Equals(i.Hive, "HKLM", StringComparison.OrdinalIgnoreCase);

            if (machine)
            {
                // Defender keeps the settings it got from MDM under Policies\...\Windows Defender\Policy Manager.
                if (Under(key, @"Software\Policies\Microsoft\Windows Defender\Policy Manager"))
                    return V(Sources.MdmCsp, "Defender setting from MDM (Intune endpoint security, or Configuration Manager tenant attach). Microsoft documents this key as the MDM location of Defender policy.", "defender-policy-manager");

                if (Under(key, @"Software\Policies\Microsoft\Windows Advanced Threat Protection"))
                    return V(Sources.DefenderEndpoint, "Onboarding to Microsoft Defender for Endpoint (an Intune EDR policy or an onboarding script).", "defender-onboarding");

                if (Under(key, @"Software\Policies\Microsoft\FVE"))
                {
                    if (HasMdm(i.Snapshot, "BitLocker"))
                        return V(Sources.MdmCsp, "BitLocker setting copied here from the BitLocker policy that MDM delivered (the BitLocker MDM policy Refresh task does this).", "bitlocker-csp");
                    return Maybe("The BitLocker policy key. The BitLocker CSP copies MDM settings here, but this device has no BitLocker MDM setting, so it may be left by a removed profile or a Group Policy.", "bitlocker-no-mdm");
                }

                if (Under(key, @"Software\Policies\Microsoft\Windows\DataCollection") && (name.EndsWith("_PolicyManager", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "LastUpdate", StringComparison.OrdinalIgnoreCase)))
                {
                    string baseName = name.EndsWith("_PolicyManager", StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - 14) : null;
                    PolicySetting m = baseName != null ? FindMdmByName(i.Snapshot, baseName) : null;
                    if (m != null || (baseName == null && HasMdm(i.Snapshot, "System")))
                        return V(m != null ? m.Source : Sources.Intune, baseName != null ? "MDM's copy of the " + m.Area + "/" + m.Name + " setting." : "Time stamp that MDM writes next to its copy of a diagnostic data setting.", "policymanager-mirror");
                    return Maybe("A value that MDM writes next to its own settings (its name ends in _PolicyManager), but no matching MDM setting is on this device. It may be left by a removed profile.", "policymanager-mirror-orphan");
                }

                if (Under(key, @"Software\Policies\Microsoft\Windows\AdvertisingInfo") && string.Equals(name, "DisabledByGroupPolicy", StringComparison.OrdinalIgnoreCase) && (i.Data ?? "").Trim() == "65535")
                {
                    PolicySetting m = FindMdmByName(i.Snapshot, "DisableAdvertisingId");
                    if (m != null) return V(m.Source ?? Sources.Intune, "MDM's copy of the " + m.Area + "/" + m.Name + " setting. 65535 is how Windows stores a value that MDM sets.", "advertising-mirror");
                    string by = i.MdmSetBy == null ? null : i.MdmSetBy("Privacy", "DisableAdvertisingId");
                    if (by != null) return V(by, "MDM's copy of the Privacy/DisableAdvertisingId setting. 65535 is how Windows stores a value that MDM sets.", "advertising-mirror");
                }

                if (Under(key, @"Software\Policies\Microsoft\Windows\WindowsUpdate"))
                {
                    bool wsus = string.Equals(name, "WUServer", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "WUStatusServer", StringComparison.OrdinalIgnoreCase)
                        || (string.Equals(name, "UseWUServer", StringComparison.OrdinalIgnoreCase) && key.EndsWith("\\AU", StringComparison.OrdinalIgnoreCase));
                    if (wsus && i.CcmPresent)
                        return V(Sources.ConfigMgr, "The Configuration Manager client sets the software update point as the update server in this local policy key.", "ccm-wsus");
                    if (i.CcmPresent)
                        return Maybe("The Configuration Manager client is installed. It sets local Windows Update policy, so this may be its value.", "ccm-maybe");
                }

                if (Under(key, @"Software\Policies\Microsoft\Office\16.0\Common\OfficeUpdate"))
                    return V(Sources.Office365, "Update policy of Microsoft 365 Apps. It is set by Group Policy, by Intune, or by the cloud update settings of the Microsoft 365 Apps admin center; none of the first two was found here.", "office-update");

                if (Under(key, @"Software\Policies\Microsoft\Cloud\Office"))
                    return V(Sources.OfficeCloud, "Microsoft 365 Apps settings from the Office cloud policy service or the apps admin center (service management).", "office-cloud-machine");
            }
            else if (RxCloudAdal.IsMatch(key))
            {
                return V(Sources.OfficeCloud, "Policy that the Office cloud policy service (config.office.com) delivered to this user.", "office-cloud-user");
            }

            if (RxCloudAdal.IsMatch(key))
                return V(Sources.OfficeCloud, "Policy that the Office cloud policy service delivered.", "office-cloud");

            // A value that an ADMX file defines. An ingested file means an MDM setting once wrote it.
            if (i.Admx != null && i.Admx.Ingested)
            {
                OwnerVerdict v = new OwnerVerdict();
                v.Rule = "removed-admx";
                v.Finding = "The ingested ADMX file '" + i.Admx.File + "' defines this value, but no MDM setting uses it now. It was most likely left by an Intune administrative template or settings catalog setting that was removed.";
                return v;
            }
            if (i.Admx != null)
                return Maybe("Defined by the ADMX file '" + i.Admx.File + "' (policy " + i.Admx.Name + "). A Group Policy or an MDM setting can write it; none was found.", "admx-defined");

            // Vendors that write their own policy keys.
            if (machine)
            {
                if (Under(key, @"Software\Policies\Microsoft\Edge") || Under(key, @"Software\Policies\Microsoft\EdgeUpdate"))
                    return Maybe("Microsoft Edge policy. It may be left by a removed Intune profile, by Microsoft Edge management or by a script.", "edge-hint");
                if (Under(key, @"Software\Policies\Google"))
                    return Maybe("Google policy. It may be left by a removed Intune profile or written by a script.", "google-hint");
                if (Under(key, @"Software\Policies\Adobe"))
                    return Maybe("Adobe's FeatureLockDown settings need administrator rights to change. They may come from Adobe's installer or customization, or from a script.", "adobe-hint");
            }
            return null;
        }

        // The owner of a value under CurrentVersion\Policies that no GPO or MDM setting owns: a documented Windows default value.
        public static OwnerVerdict WindowsDefault(OwnerInput i)
        {
            if (i == null || string.IsNullOrEmpty(i.PolicyKey)) return null;
            if (!string.Equals(i.Hive, "HKLM", StringComparison.OrdinalIgnoreCase)) return null;
            if (!string.Equals(i.PolicyKey.Trim('\\'), @"Software\Microsoft\Windows\CurrentVersion\Policies\System", StringComparison.OrdinalIgnoreCase)) return null;
            for (int n = 0; n < UacDefaults.GetLength(0); n++)
                if (string.Equals(UacDefaults[n, 0], i.Name, StringComparison.OrdinalIgnoreCase))
                    return string.Equals((i.Data ?? "").Trim(), UacDefaults[n, 1], StringComparison.Ordinal)
                        ? V(Sources.WindowsDefault, "The default of this User Account Control setting (" + UacDefaults[n, 1] + ").", "uac-default")
                        : null;
            return null;
        }

        // The sentence about where an orphaned MDM setting came from, from its winning provider and the enrollments of this device.
        // Returns null when the setting is not an orphan after all (its winning provider is an enrollment that is still here).
        public static string OrphanText(PolicySetting p, Snapshot s)
        {
            string winner = p.WinningProvider;
            bool retired = IsRetiredArea(p.Area);
            string tail = retired ? " Windows Information Protection was retired, so this is most likely left by an old profile." : "";
            if (!string.IsNullOrEmpty(winner))
            {
                Enrollment e = s.FindAnyEnrollment(winner);
                if (e != null)
                    return null;
                return "Set in PolicyManager\\current by provider " + Names.ProviderLabel(s, winner) + ", which is not an MDM enrollment on this device any more, and no provider under PolicyManager\\providers holds it. It was left behind when that enrollment or profile was removed." + tail;
            }
            return "Set in PolicyManager\\current, but no provider is recorded for it and none under PolicyManager\\providers sets it. A removed profile or enrollment may have left it behind." + tail;
        }

        // Areas of Windows Information Protection, which Microsoft retired (docs/research/owners.md).
        public static bool IsRetiredArea(string area)
        {
            return string.Equals(area, "DataProtection", StringComparison.OrdinalIgnoreCase) || string.Equals(area, "EnterpriseDataProtection", StringComparison.OrdinalIgnoreCase);
        }

        static bool Under(string key, string root)
        {
            return key.Equals(root, StringComparison.OrdinalIgnoreCase) || key.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
        }

        static OwnerVerdict V(string source, string detail, string rule)
        {
            OwnerVerdict v = new OwnerVerdict();
            v.Source = source;
            v.Detail = detail;
            v.Rule = rule;
            return v;
        }

        static OwnerVerdict Maybe(string hint, string rule)
        {
            OwnerVerdict v = new OwnerVerdict();
            v.Hint = hint;
            v.Rule = rule;
            return v;
        }

        static bool HasMdm(Snapshot s, string area)
        {
            if (s == null) return false;
            foreach (PolicySetting p in s.Settings)
                if (p.Layer == Layers.Mdm && string.Equals(p.Area, area, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static PolicySetting FindMdmByName(Snapshot s, string name)
        {
            if (s == null) return null;
            foreach (PolicySetting p in s.Settings)
                if (p.Layer == Layers.Mdm && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }
    }
}
