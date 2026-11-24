# Intune profiles per setting: Graph calls

What PolicyVice reads from Microsoft Graph to say which Intune profile sets a local MDM setting, what was checked against which source, and what is still a guess. The code is in `src/IntuneProfiles.cs` (parsers, matcher, reader), `src/IntuneDevice.cs` and `src/GraphIntune.cs` (HTTP). The fixtures in `tests/fixtures/` are written to the shapes below, with made-up names.

## Permissions

Delegated, read-only, asked for in one device code sign-in together with `openid profile offline_access`:

| Permission | Used for |
|---|---|
| `DeviceManagementManagedDevices.Read.All` | the managed device, `deviceConfigurationStates` |
| `DeviceManagementConfiguration.Read.All` | the profile report, `configurationPolicies`, `deviceConfigurations`, `groupPolicyConfigurations` |
| `DeviceManagementApps.Read.All` | app names (existing) |
| `DeviceManagementScripts.Read.All` | script and remediation names (existing) |

The signed-in account also needs an Intune role that can read these (for example Read Only Operator or Help Desk Operator). The report is the one the Intune admin center uses, so it follows the same role rules.

## 1. The device

Order of lookup:

1. `GET /beta/deviceManagement/managedDevices/{id}` with the Intune device ID the Device tab reads from `HKLM\SOFTWARE\Microsoft\Enrollments\<id>\DMClient\MS DM Server\EntDMID`.
2. If that is missing or returns 404: `GET /beta/deviceManagement/managedDevices?$filter=azureADDeviceId eq '<Entra device ID>'`.

Fields used (managedDevice): `id, deviceName, complianceState, lastSyncDateTime, userPrincipalName, userDisplayName, managementAgent, managedDeviceOwnerType, enrolledDateTime, osVersion, operatingSystem, manufacturer, model, azureADDeviceId`. A date of 0001-01-01 means never.

Both IDs are checked as GUIDs before they go into a URL.

Status: shape known from the Graph reference (managedDevice resource). The `EntDMID` equals the managed device ID: widely used by community scripts, not stated by Microsoft in one place.

## 2. The profiles of the device: reports API

`POST https://graph.microsoft.com/beta/deviceManagement/reports/getConfigurationPoliciesReportForDevice`

Body used:

```json
{
  "select": ["IntuneDeviceId","PolicyBaseTypeName","PolicyId","PolicyStatus","UPN","UserId","PspdpuLastModifiedTimeUtc","PolicyName","UnifiedPolicyType"],
  "filter": "((PolicyBaseTypeName eq 'Microsoft.Management.Services.Api.DeviceConfiguration') or (PolicyBaseTypeName eq 'DeviceManagementConfigurationPolicy') or (PolicyBaseTypeName eq 'DeviceConfigurationAdmxPolicy') or (PolicyBaseTypeName eq 'Microsoft.Management.Services.Api.DeviceManagementIntent')) and (IntuneDeviceId eq '<Intune device ID>')",
  "skip": 0,
  "top": 50,
  "orderBy": ["PolicyName"]
}
```

Answer shape (the same as the other Intune reports):

```json
{ "TotalRowCount": 2, "Schema": [ { "Column": "IntuneDeviceId", "PropertyType": "String" }, ... ], "Values": [ [ "...", "..." ], ... ], "SessionId": "" }
```

`Schema` lists the columns in order, `Values` has one array per row. PolicyVice reads columns by name from `Schema`, so a different order or an extra column such as `UnifiedPolicyType_loc` does no harm. Paging is `skip` and `top`, 50 rows a page, until `TotalRowCount` is reached or a page is empty.

### Verified

- Endpoint, the nine select columns, the four `PolicyBaseTypeName` values, the `IntuneDeviceId` filter, paging with `skip`/`top` 50, `orderBy` `PolicyName`, and the answer with `TotalRowCount`, `Schema`, `Values`, `SessionId`: from Microsoft's Intune customer success blog, "Removal of several Microsoft Graph Beta APIs for Intune device configuration reports", which names this report as the replacement for the removed device configuration report APIs and gives an example body and answer (https://techcommunity.microsoft.com/t5/intune-customer-success/removal-of-several-microsoft-graph-beta-api-s-for-intune-device/ba-p/4027667, read through a mirror of the same text). Sample rows in that post: "ASR Rules 02" and "Intent Policy with AF".
- The same body and the same row mapping by column index, with the namespace written out for the `DeviceConfiguration` and `DeviceManagementIntent` base types: the open-source IntuneDiff PowerShell module, `Get-DevicePolicyAssignmentsData.ps1` (https://www.powershellgallery.com/packages/IntuneDiff/1.1.5/Content/Private%5CGraph%5CGet-DevicePolicyAssignmentsData.ps1).
- Reports in general are listed in Microsoft Learn, "Intune Graph reports available" (https://learn.microsoft.com/en-us/intune/device-management/reports/ref-graph-available-reports). The page lists `IntuneDeviceId` as a filter of the neighbouring per-device policy reports, but the part of the page that was readable did not include a section for `ConfigurationPoliciesReportForDevice` itself.

### PolicyStatus

| Code | Shown as | Source |
|---|---|---|
| 1 | Not applicable | IntuneDiff status map; `complianceStatus` enum `notApplicable = 1` |
| 2 | Succeeded | IntuneDiff (2 = Succeeded); `complianceStatus` `compliant = 2` |
| 5 | Error | IntuneDiff; `complianceStatus` `error = 5` |
| 6 | Conflict | IntuneDiff; `complianceStatus` `conflict = 6` |
| anything else | `Status N` | not documented for this report |

The `complianceStatus` enum (https://learn.microsoft.com/en-us/graph/api/resources/intune-shared-compliancestatus) also has `unknown = 0`, `remediated = 3`, `nonCompliant = 4` and `notAssigned = 7`. IntuneDiff treats 0 as Succeeded, and a Microsoft Tech Community thread about a different report (the assignment failure CSV) gives other meanings for 4, 5 and 6. Because the sources disagree on 0, 3, 4 and 7, PolicyVice shows them as a number and does not guess. The portal's "Pending" is not a code PolicyVice has seen; pending profiles may be missing from the report.

The statuses the portal documents for a profile (Succeeded, Error, Conflict, Pending, Not applicable) are in https://learn.microsoft.com/en-us/intune/device-configuration/monitor-device-profile.

### Uncertain

- Whether `PolicyBaseTypeName` comes back with or without the namespace for each type. PolicyVice cuts the namespace off before it compares, so both work.
- The values of `UnifiedPolicyType` are not documented. PolicyVice uses the word "custom" in it only to tell a custom profile from a template profile before it has read the profile itself; the profile's own `@odata.type` and `omaSettings` decide afterwards.
- The shape of `PspdpuLastModifiedTimeUtc` (read as a UTC time, empty when null). It is the time of the last report from the device for that row, as far as the sample answers show.
- A profile assigned to a user can appear with the user's UPN and `UserId` and another row for the device. PolicyVice keeps one row per `PolicyId`, the one with the worst state, and the UPN of that row.
- The report is a beta API and Microsoft can change it. A failure is shown as a problem next to the profiles, and the rest of the read goes on.

## 3. Template profiles

`GET /beta/deviceManagement/managedDevices/{id}/deviceConfigurationStates` lists the per-device state of device configuration profiles (`displayName`, `state`, `platformType`, `settingCount`, `userPrincipalName`, `version`). The state text is `complianceStatus` (compliant, nonCompliant, error, conflict, notApplicable, and so on). PolicyVice adds a profile from here only when the report has no profile with the same name, and shows it as a Template profile. It matches by name because the `id` of a state is not documented to be the profile ID.

Source: Microsoft Graph reference for deviceConfigurationState (path and fields checked through the Microsoft Graph PowerShell cmdlet page `Get-MgDeviceManagementManagedDeviceConfigurationState`). The page for the REST call itself could not be read, so the field list is from the resource documentation as recalled and from the sample shape.

PolicyVice cannot match template profiles (Device restrictions, Update rings, Wi-Fi and so on) to local settings, because their settings are properties of the profile and not Policy CSP names. They are listed with their state only.

## 4. What a profile sets

| Kind | Call | What is read |
|---|---|---|
| Settings catalog, endpoint security (new style) | `GET /beta/deviceManagement/configurationPolicies/{id}/settings` | `settingInstance.settingDefinitionId`, and the value of a choice (`choiceSettingValue.value`, with the setting ID cut off the front) or simple setting (`simpleSettingValue.value`) |
| Kind of those profiles | `GET /beta/deviceManagement/configurationPolicies?$select=id,name,templateReference` | `templateReference.templateFamily`: `endpointSecurity*` and `baseline` are shown as Endpoint security, anything else as Settings catalog |
| Custom (OMA-URI) | `GET /beta/deviceManagement/deviceConfigurations/{id}` | `omaSettings[].omaUri` and `value`; an encrypted value is not compared |
| Administrative templates | `GET /beta/deviceManagement/groupPolicyConfigurations/{id}/definitionValues?$expand=definition` | `definition.displayName`, `definition.classType` (machine or user), `enabled` |
| Endpoint security, intent based | none | listed with state; the template settings are not matched |

Verified from Microsoft Learn: `windows10CustomConfiguration.omaSettings` is a collection of `omaSetting` with `omaUri`, `displayName`, `isEncrypted` (https://learn.microsoft.com/en-us/graph/api/resources/intune-deviceconfig-windows10customconfiguration); `deviceManagementConfigurationSettingInstance` has `settingDefinitionId` (https://learn.microsoft.com/en-us/graph/api/resources/intune-deviceconfigv2-devicemanagementconfigurationsettinginstance).

From knowledge of the API and not re-read in this round (marked uncertain): the subtype names `deviceManagementConfigurationChoiceSettingInstance` and `...SimpleSettingInstance` with `choiceSettingValue` / `simpleSettingValue`, the `children` array, the `templateFamily` values (`none`, `baseline`, `endpointSecurityAntivirus`, `endpointSecurityFirewall`, `endpointSecurityDiskEncryption` and so on), and the `definitionValues` fields. The parsers ignore anything they do not know, and a call that fails gives a problem line for that profile.

Child settings (the `children` of a choice or group setting) are values of their parent and are not matched on their own.

## 5. Matching to local settings

All of it is in `ProfileMatcher` and has tests.

- Settings catalog ID: lower case, strip `device_vendor_msft_policy_config_` or `user_vendor_msft_policy_config_` (the prefix gives the scope), compare the rest with the local setting's lower-case `Area + "_" + Name`. This also covers ingested ADMX, for example `onedrivengscv2~policy~onedrivengsc_kfmoptinwithwizard`. IDs that are not Policy CSP (other CSPs, such as Defender configuration or firewall) are not matched in this version.
- Scope: a `device_` ID only matches a local Device setting, a `user_` ID a User setting.
- OMA-URI: lower case, remove `./`, `Device/`, `User/` and `Vendor/MSFT/`, so `./Device/Vendor/MSFT/Policy/Config/System/AllowTelemetry`, `./Vendor/MSFT/Policy/Config/System/AllowTelemetry` and `Policy/Config/System/AllowTelemetry` are the same. A `./User/` URI only matches a User setting.
- Administrative template: the definition's display name against the local setting's Group Policy name, case-insensitive, with the same scope rule (machine is Device).
- A profile whose state is Not applicable sets nothing. All other profiles are kept, with their state.
- One setting can have several profile references, one for each profile. Two or more profiles is a finding: `FindingKinds.SetTwice`, added by `ProfileMatcher.AddSetTwiceFindings`. When both profiles give a value and the values differ, the message says so.

## 6. Cache

After a read the result is saved to `%LOCALAPPDATA%\PolicyVice\IntuneProfiles-<tenant>.json`: device, profiles with state, what each profile sets, and when it was read (UTC). It is used next time for the same device without signing in, with the read time shown, and replaced by the next sign-in. The file is only used when the Intune device ID matches. It holds profile names, so the Data and privacy page should say where it is and that Forget removes it (`IntuneCache.Delete`).

## Not done

- Intent based endpoint security profiles and template profiles are listed but not matched to settings.
- Settings catalog settings that are not Policy CSP are not matched.
- Assignment, filters and the order in which profiles apply are not read.
