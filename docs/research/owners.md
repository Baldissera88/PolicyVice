# Who writes values under the policy keys

PolicyVice shows a value under `SOFTWARE\Policies` or `CurrentVersion\Policies` as Unmanaged when no Group Policy object and no MDM setting owns it. Many of these are not mistakes: Windows, Defender, BitLocker, Office and some installers write there themselves. This file lists each rule in `src/Owners.cs` and how sure we are.

Evidence levels:

- Documented: Microsoft documents the location or behaviour.
- Observed: seen on test and real devices; no Microsoft page says it plainly.
- Not verified: a guess. These never set an owner. They only add a "Maybe" hint, and the value stays Unmanaged.

All test fixtures use Contoso names. No real device data is kept in the repository.

## Rules that set an owner

| Rule | Key or value | Owner shown | Evidence | Source |
|---|---|---|---|---|
| defender-policy-manager | `Policies\Microsoft\Windows Defender\Policy Manager` | MDM (CSP) | Documented | Microsoft Learn, Policy CSP - Defender, and the Defender "Configure ... with Group Policy / MDM" pages: MDM-delivered Defender settings live under `Policy Manager`. |
| defender-onboarding | `Policies\Microsoft\Windows Advanced Threat Protection` | Defender for Endpoint | Observed | Onboarding script and Intune EDR policy write `OnboardingInfo` here. Microsoft Learn "Onboard Windows devices to Defender for Endpoint" describes the onboarding but not this key. |
| bitlocker-csp | `Policies\Microsoft\FVE`, only when an MDM `BitLocker` setting exists | MDM (CSP) | Documented | Microsoft Learn, BitLocker CSP: the BitLocker policy refresh copies MDM values into the FVE policy key. |
| policymanager-mirror | `Policies\Microsoft\Windows\DataCollection`: `<Name>_PolicyManager`, `LastUpdate` | the MDM setting `<Name>` | Observed | Same device pattern in several tenants. Only matched when the MDM setting `<Name>` is on this device. |
| advertising-mirror | `Policies\Microsoft\Windows\AdvertisingInfo\DisabledByGroupPolicy = 65535` | the MDM setting `Privacy/DisableAdvertisingId` | Observed | Value 65535 only appears together with that MDM setting. Without it the value stays Unmanaged. |
| ccm-wsus | `Policies\Microsoft\Windows\WindowsUpdate`: `WUServer`, `WUStatusServer`, `AU\UseWUServer`, only when the Configuration Manager client is installed | Configuration Manager | Documented | Microsoft Learn, Configuration Manager software updates: the client sets the update point as the local WSUS server. Community write-ups show the same keys. |
| office-update | `Policies\Microsoft\Office\16.0\Common\OfficeUpdate` | Microsoft 365 Apps | Documented | Microsoft Learn, "Configure update settings for Microsoft 365 Apps": the same values can come from Group Policy, Intune or the Microsoft 365 Apps admin center. |
| office-cloud | `Policies\Microsoft\Cloud\Office` (HKLM or HKCU) and `Policies\Microsoft\<GUID>_ADAL\Cloud\Office` | Office cloud policy | Documented | Microsoft Learn, Office cloud policy service: policies are stored under `Cloud\Office`. The `_ADAL` form with a GUID is seen on devices where the user signs in with Entra ID. |
| uac-default | `CurrentVersion\Policies\System` values that equal the documented UAC default | Windows default | Documented | Microsoft Learn, "User Account Control settings and configuration". Any value that differs from the default stays Unknown. |
| removed-admx | any value that an ingested ADMX file defines, when no MDM setting uses it now | Unmanaged, with the sentence "left by an Intune ... setting" | Observed | Ingested ADMX files are kept under `PolicyManager\AdmxInstalled` and `ADMXIngestion`. A value they define was written by an MDM setting that is gone. |

## Rules that only give a hint ("Maybe")

These never change the source. The value stays Unmanaged.

| Rule | Key | Hint | Evidence |
|---|---|---|---|
| bitlocker without MDM | `Policies\Microsoft\FVE` | may be left by a removed profile or a Group Policy | Not verified |
| mirror without its setting | `*_PolicyManager`, `LastUpdate` | may be left by a removed profile | Not verified |
| ccm-maybe | other `WindowsUpdate` values when the Configuration Manager client is installed | may be set by the client | Not verified |
| admx-defined | a value defined by a normal (not ingested) ADMX file | a Group Policy or MDM setting can write it | Documented (ADMX files define the keys) |
| edge-hint | `Policies\Microsoft\Edge`, `EdgeUpdate` | may be a removed Intune profile, Edge management or a script | Not verified |
| google-hint | `Policies\Google` | may be a removed profile or a script | Not verified |
| adobe-hint | `Policies\Adobe` (FeatureLockDown) | may come from Adobe's installer, customization or a script | Not verified |

Edge, Google and Adobe are not given an owner on purpose. Each can be written by an installer, a script, a removed profile or Group Policy, and the registry does not say which.

## Orphans

An MDM value under `PolicyManager\current` is an Orphan when nothing that could own it is left.

- The winning provider (`<Name>_WinningProvider`) is an enrollment that is still on the device: not an Orphan, even when its copy under `providers` is missing (the detail says the copy was not found).
- The winning provider is not an enrollment any more: Orphan. The text names the provider ("removed enrollment 1a2b3c4d"), never a bare GUID.
- No winning provider and no copy under `providers`: Orphan.
- A value with `<Name>_LastWrite`, no provider, that equals the documented default: not an Orphan. The detail says it was left at the default after a profile was removed (Observed).
- Areas `DataProtection` and `EnterpriseDataProtection` are Windows Information Protection. Microsoft retired it, so the Orphan text adds that note (Documented: Microsoft Learn, "Support tip: Windows Information Protection is retired").
- Browser, SmartScreen and LetAppsAccessLocation stay real Orphans when the above fits.

## Enrollment names

Type 6 is Intune. Type 26 is "Microsoft management platform". Type 32 is the Windows Update deployment service and can win update values. Type 12 with provider `WMI_Bridge_SCCM_Server` is Configuration Manager co-management. Types 28, 30 and 31 are Windows authorities. Enrollments with an empty provider and another type are internal and are kept apart from the list of MDM enrollments. Evidence: Observed (registry dump of enrollments), with the Intune and co-management names Documented.

## Not implemented

- Telling Edge, Chrome or Adobe values apart by writer: no reliable marker in the registry.
- Reading the Configuration Manager policy store to confirm a value: needs WMI classes that are not always readable without admin rights.

## Uncertain

- The meaning of type 26 and the exact names of types 28, 30 and 31 are not in public Microsoft pages; the labels are descriptive.
- The 65535 mirror value was only seen with `DisableAdvertisingId`.
