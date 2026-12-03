# Intune devices from Graph: calls, columns and status values

What PolicyVice reads from Microsoft Graph to list every Intune device and to show Intune's view of one device. The code is in `src/IntuneDevices.cs` (parsers, models, reader, tests in `tests/DevicesTests.cs`) and `src/GraphDevices.cs` (HTTP). The fixtures in `tests/fixtures/devices/` are made-up Contoso data in the shapes below. Everything is read-only, delegated, and goes through the existing `GraphApi` (token only to graph.microsoft.com, throttling and Retry-After handled).

Marks: **verified** means a Microsoft page, or a working community script, shows it. **Not verified** means it follows from other pages or from how the API is used, and no source could be read in this round. A call that fails gives one plain sentence for that part and the rest is still read.

## Permissions

All of them are already requested at sign-in (`SignInConfig.Permissions`).

| Permission | Used for |
|---|---|
| `DeviceManagementManagedDevices.Read.All` | device list, one device, hardware, compliance states, config states, remediation states, app intent and state |
| `DeviceManagementConfiguration.Read.All` | the profile report, the profile settings report |
| `DeviceManagementApps.Read.All` | the app install status report (error codes of failed apps) |
| `DeviceManagementScripts.Read.All` | script and remediation names (existing name cache) |

New, optional, not part of the normal sign-in: **`Device.Read.All`** and **`GroupMember.Read.All`** (or `Directory.Read.All` alone) for the Entra groups of a device, plus an Entra role that can read devices (Directory Readers, Global Reader or Intune Administrator). Without them the groups show as "not read" and nothing else changes. See "Groups".

The signed-in account also needs an Intune role that can read these (Read Only Operator, Help Desk Operator).

## 1. The device list

`GET https://graph.microsoft.com/beta/deviceManagement/managedDevices?$select=<columns>&$top=1000`, then follow `@odata.nextLink` (a full Graph URL; `GraphApi` only follows links on graph.microsoft.com).

Columns: `id, deviceName, operatingSystem, osVersion, complianceState, lastSyncDateTime, userPrincipalName, userDisplayName, managementAgent, managedDeviceOwnerType, enrolledDateTime, model, manufacturer, serialNumber, azureADDeviceId, joinType, deviceEnrollmentType, isEncrypted`.

- Verified: all these properties exist on the beta managedDevice resource, with the enums `complianceState` (unknown, compliant, noncompliant, conflict, error, inGracePeriod, configManager), `managementAgent`, `managedDeviceOwnerType` (unknown, company, personal), `deviceEnrollmentType` and `joinType` (unknown, azureADJoined, azureADRegistered, hybridAzureADJoined). Source: https://learn.microsoft.com/en-us/graph/api/resources/intune-devices-manageddevice?view=graph-rest-beta
- Verified: paging is done by following `@odata.nextLink` read from each answer (not by building the URL). Source: Microsoft Tech Community thread "With Graph API we are only getting 1000 devices" https://techcommunity.microsoft.com/t5/windows-powershell/with-graph-api-we-are-only-getting-1000-devices/m-p/2699484
- Not verified: that `$top=1000` is accepted and what the largest page is. The thread above is about a first page of about 1000 devices; no page states a maximum `$top`. PolicyVice follows `nextLink` whatever the page size, so a smaller page only makes more calls.
- Not verified: that `$select` of every column is accepted without error on all tenants. The page says some properties (hardwareInformation, notes and a few more) are null in a list and must be asked for by ID; the columns above are not among them.
- Known quirk: a tenant reported a first page of 995 devices with `@odata.count` 995 and no nextLink although it had more than 1000 devices (https://learn.microsoft.com/en-us/answers/questions/484466/the-manageddevices-graph-api-call-does-not-include). PolicyVice cannot tell this from a complete list; the list says how many devices it read.
- Known quirk: `$filter=operatingSystem ne 'Windows'` returned the Windows devices (https://learn.microsoft.com/en-us/answers/questions/214403/intune-graph-api-filter-errors). PolicyVice does not filter by OS on the server: it reads all OS and sorts Windows first on the client.

Limits: at most 60 pages and 50,000 devices. When the limit or a page failure cuts the list, the result says so (`Truncated`, one sentence) and a name search by prefix is offered.

### Search

Client side, on the list in memory or in the saved copy: every word of the search must be in the device name, user name or UPN, serial number, model or OS (case-insensitive).

Server side, for a large tenant: `GET /beta/deviceManagement/managedDevices?$filter=startswith(deviceName,'<prefix>')&$select=...&$top=1000`.

- Not verified: that `startswith(deviceName,...)` is accepted on this endpoint. No Microsoft page lists the supported `$filter` operators for managedDevices; the Intune portal and community scripts use `eq`, `startswith` and `contains` on `deviceName` but no source was readable. If Graph refuses it, the user gets the usual one-sentence error, and the client-side search still works on the saved list.
- Threshold: `DeviceList.LargeTenant` = 3,000 devices. From that size on, or when the list was cut short, a search of 3 or more characters is meant to go to the server (`DeviceList.UseServerSearch`). Below it, the saved list is filtered in memory, because one full read of a few thousand devices is cheaper than a call for each search.
- The prefix is checked (`DeviceList.CleanPrefix`): ASCII letters, digits, dash, dot, underscore, at most 64 characters, so a search text cannot change the filter. A server-side answer is never saved as the list.

### Cache

`%LOCALAPPDATA%\PolicyVice\IntuneDevices-<tenant>.json` (the folder of the name cache): the rows, when they were read (UTC) and whether the list was cut short. It holds device names, user names and serial numbers, so the Data and privacy page must say where it is and that Forget removes it (`DeviceListCache.Delete`). A file that cannot be read is moved aside, like the other caches.

## 2. One device

Read in this order, each part alone (a failure is one sentence in `Problems` and in the part's `Note`). After a busy answer (429 or 503) the remaining parts are not asked and say so once. A device that is not found stops the read. Progress is reported by part name.

### Facts

`GET /beta/deviceManagement/managedDevices/{id}?$select=<IntuneDeviceInfo.Select>,userId,serialNumber,isEncrypted,joinType,deviceEnrollmentType,deviceRegistrationState,autopilotEnrolled,totalStorageSpaceInBytes,freeStorageSpaceInBytes`

Verified: the properties exist (managedDevice page above). Storage is `totalStorageSpaceInBytes` and `freeStorageSpaceInBytes` (names read from the property list of the page, abbreviated there as one row). `userId` is the primary user's object ID and is needed for the app list.

### Hardware

`GET /beta/deviceManagement/managedDevices/{id}?$select=hardwareInformation`

Verified: Microsoft says `hardwareInformation` is null in a list and must be asked for by ID with `$select`. Fields used (hardwareInformation resource, https://learn.microsoft.com/en-us/graph/api/resources/intune-devices-hardwareinformation?view=graph-rest-beta): `operatingSystemEdition, tpmVersion, tpmSpecificationVersion, tpmManufacturer, systemManagementBIOSVersion, ipAddressV4, wifiMac, deviceGuardVirtualizationBasedSecurityState, deviceGuardLocalSystemAuthorityCredentialGuardState`. Not used: `totalStorageSpace`, `freeStorageSpace` of this resource, because the page gives no unit.

### Configuration profiles and their state

1. The report the Intune portal uses, the same call as in `intune-profiles.md` (`getConfigurationPoliciesReportForDevice`, `IntuneReport`), verified there.
2. `GET /beta/deviceManagement/managedDevices/{id}/deviceConfigurationStates` adds template profiles that the report does not list (by name, as in `intune-profiles.md`). The state's own ID is kept (`StateId`) to ask for its settings.
3. Setting level, for each profile in Error or Conflict (the first 10, worst first):
   - `POST /beta/deviceManagement/reports/getConfigurationSettingsReport` with
     ```json
     { "select": ["SettingName","SettingStatus","ErrorCode","SettingId","SettingInstanceId"],
       "filter": "(PolicyId eq '<id>') and (DeviceId eq '<Intune device id>') and (UserId eq '<user id>')",
       "skip": 0, "top": 50, "search": "" }
     ```
     `UserId` is added only when the profile row has one (not the all-zero GUID). Verified as a working call: the open-source IntuneDiff module (`Get-DeviceSettingStatusData.ps1`, https://www.powershellgallery.com/packages/IntuneDiff/1.1.5/Content/Private%5CGraph%5CGet-DeviceSettingStatusData.ps1) sends this body, pages by 50, and reads `SettingStatus` 0 or 2 as succeeded, 1 not applicable, 5 error, 6 conflict. The Microsoft report list (https://learn.microsoft.com/en-us/intune/device-management/reports/ref-graph-available-reports) names the same columns (`SettingName, SettingStatus, ErrorCode, SettingId, SettingInstanceId, ErrorType, StateDetails`) for the export reports `DevicePolicySettingsComplianceReport` and `ADMXSettingsByDeviceByPolicy` (filters `DeviceId`, `PolicyId`, `UserId`). **Not verified**: that the all-in-one `getConfigurationSettingsReport` is documented by Microsoft; it is the call the portal's settings view makes, as seen in IntuneDiff. Whether `UserId` must be present for a device-targeted profile is not known; PolicyVice leaves it out then, and the profile shows a note when the report lists nothing.
   - `GET /beta/deviceManagement/managedDevices/{id}/deviceConfigurationStates/{stateId}?$expand=settingStates` for the profiles that have a state. `settingStates` is a collection of `deviceConfigurationSettingState` with `setting, settingName, instanceDisplayName, state, errorCode, errorDescription, currentValue, sources` (verified from the Graph SDK model documentation, https://www.rubydoc.info/gems/microsoft_graph/0.22.1/MicrosoftGraph/Models/DeviceConfigurationSettingState). `sources` ("Contributing policies": `id`, `displayName`) is what names the other profile of a conflict: the sources that are not the profile itself. **Not verified**: that `$expand=settingStates` is accepted for the single state (the cmdlet documentation shows `-ExpandProperty settingStates`), and that new-style settings catalog profiles have a deviceConfigurationState at all (most likely only template profiles do; for the others a conflict shows the setting but not the other profile).
   - Only settings in error, conflict or not compliant are kept. The two sources are merged by the setting's last name part (the report writes "Area > Name (Device)", the state "Name").
4. Meaning of the error code: the existing `ImeCodes.Format` (`0x87D1041C: meaning`). A description from Intune is used when the code has no meaning.

### Compliance policies

`GET /beta/deviceManagement/managedDevices/{id}/deviceCompliancePolicyStates` (all pages).

- Verified: the path exists (the Graph SDK documents `managedDevices/{id}/deviceCompliancePolicyStates` with a `Get` that returns a collection with `value` and `nextLink`, https://pkg.go.dev/github.com/microsoftgraph/msgraph-sdk-go@v0.0.2/users/item/manageddevices/item/devicecompliancepolicystates). Fields `displayName, state, platformType, settingCount, version, settingStates` (https://www.rubydoc.info/gems/microsoft_graph/MicrosoftGraph/Models/DeviceCompliancePolicyState). The state is `complianceStatus`: unknown, notApplicable, compliant, remediated, nonCompliant, error, conflict, notAssigned (https://learn.microsoft.com/en-us/graph/api/resources/intune-deviceconfig-devicecompliancesettingstate).
- Setting level: any inline `settingStates` is used. For a policy that is not compliant and has none, `GET .../deviceCompliancePolicyStates/{stateId}/settingStates` is asked (up to 10 policies). The setting fields are those of `deviceCompliancePolicySettingState`: `setting, settingName, instanceDisplayName, state, errorCode, errorDescription, currentValue, sources` (https://www.rubydoc.info/gems/microsoft_graph/MicrosoftGraph/Models/DeviceCompliancePolicySettingState). **Not verified**: the `/settingStates` path itself. No page that could be read states it. If it fails once, PolicyVice stops asking, says so once, and keeps the policy list.
- The Microsoft export reports `DeviceStatusByCompliancePolicySettingReport` and `DevicesStatusBySettingReport` exist (same reports page) but they are export jobs (asynchronous, zip), not an affordable call for one device.

### Apps

`GET /beta/users('{userId}')/mobileAppIntentAndStates('{managedDeviceId}')`, with the `userId` of the device's primary user.

- Verified as working: a Microsoft Q&A answer that the asker confirmed returns the app installation status of one device with exactly this call (https://learn.microsoft.com/en-us/answers/questions/1506870/how-can-i-specify-a-device-id-in-the-graph-api). The answer is a `mobileAppIntentAndState` with `mobileAppList`, a collection of `mobileAppIntentAndStateDetail`: `applicationId, displayName, mobileAppIntent, displayVersion, installState, supportedDeviceTypes` (https://learn.microsoft.com/en-us/graph/api/resources/intune-troubleshooting-mobileappintentandstate). The page types `installState` as a string and does not list values. PolicyVice expects the `resultantAppState` words (installed, failed, notInstalled, uninstallFailed, pendingInstall, unknown, notApplicable, listed at https://learn.microsoft.com/en-us/graph/api/resources/intune-apps-mobileappinstallstatus) and shows any other word split into plain words.
- This list has no error code and no time. For a failed app (`failed`, `uninstallFailed`; the first 15) PolicyVice asks the install status report for this app and device, best effort: `POST /v1.0/deviceManagement/reports/microsoft.graph.retrieveDeviceAppInstallationStatusReport` with the body Microsoft staff and users give in https://learn.microsoft.com/en-us/answers/questions/1355537/how-to-retrieve-install-status-for-specific-app-in (`select`: `DeviceName, UserPrincipalName, AppVersion, InstallState, InstallStateDetail, LastModifiedDateTime, DeviceId, ErrorCode, ApplicationId, HexErrorCode`; `skip`, `top`, `orderBy`) and `filter` `(ApplicationId eq '<app>') and (DeviceId eq '<device>')`. Verified: the path works in v1.0 (confirmed by a user in https://learn.microsoft.com/en-us/answers/questions/2243203/replacement-for-devicemanagement-reports-getdevice) and the report's columns (`DeviceInstallStatusByApp` in the Microsoft report list, with `ApplicationId` as the one required filter). **Not verified**: the `DeviceId` filter next to `ApplicationId`: a user who tried that filter in `getDeviceInstallStatusReport` got `UnknownError`, and no source shows it working. If the call fails once, PolicyVice stops, adds one sentence, and keeps the apps without a code. The error code is shown through `ImeCodes.Format` (the IME meanings), from `HexErrorCode` first.
- A device without a primary user (userless Autopilot, kiosk, shared) has no `userId`: the apps part says so in one sentence. No per-device apps call without a user is verified.
- Not used: `GET /deviceAppManagement/mobileApps/{id}/deviceStatuses` (removed, 400), `managedDevices/{id}/detectedApps` (inventory of what is installed, not Intune's app state).

### Remediations

`GET /beta/deviceManagement/managedDevices('{id}')/deviceHealthScriptStates` (all pages).

- Verified: works in a published script (SMSAgent, https://gist.github.com/SMSAgentSoftware/0e6fff650d4c668002393d2cc03af384) and the relationship `deviceHealthScriptStates` (deviceHealthScriptPolicyState collection, "results of device health scripts that ran for this device") is on the managedDevice resource.
- Fields (https://learn.microsoft.com/en-us/graph/api/resources/intune-devices-devicehealthscriptpolicystate?view=graph-rest-beta): `policyId, policyName, deviceId, userName, detectionState, remediationState, lastStateUpdateDateTime, expectedStateUpdateDateTime, lastSyncDateTime, preRemediationDetectionScriptOutput, preRemediationDetectionScriptError, remediationScriptError, postRemediationDetectionScriptOutput, postRemediationDetectionScriptError`.
- `detectionState` (runState): unknown, success, fail, scriptError, pending, notApplicable. `remediationState`: unknown, skipped, success, remediationFailed, scriptError, unknownFutureValue.
- Name: `policyName`; when Intune does not give it, the saved name of the tenant by `policyId`, then "Remediation <short id>". Output texts are cut at 1,000 characters.
- Problem rules (PolicyVice's own): a script error, a failed remediation, or an issue found (`fail`) that is not fixed (`remediationState` not `success`). An issue found and fixed is not a problem.

### Platform scripts: left out

Platform script results exist only per script: `GET /beta/deviceManagement/deviceManagementScripts/{id}/deviceRunStates?$expand=managedDevice` (verified shape: https://learn.microsoft.com/en-us/graph/api/resources/intune-devices-devicemanagementscriptdevicestate, and the msec PowerShell module, https://www.powershellgallery.com/packages/msec/0.10.0/Content/public%5CGet-MsecIntuneScriptResult.ps1). There is no per-device list. Asking by key fails ("No method match route template", https://learn.microsoft.com/en-us/answers/questions/1623393/devicehealthscriptdevicestate-how-to-retrieve-devi) and `$filter` on the run states is ignored (https://learn.microsoft.com/en-us/answers/questions/5604347/beta-graph-api-devicerunstates-filter-not-works). The only way is one call for each script, paging through all its devices, which is too much for a quick look at one device. `RemoteIntuneDevice.ScriptsNote` says so and the part "Scripts" is listed as not read.

### Groups (optional)

`GET /v1.0/devices(deviceId='{azureADDeviceId}')/memberOf?$select=id,displayName,groupTypes` (all pages), using the Entra device ID of the device.

- Verified: path, direct memberships only (not transitive), delegated least privilege `Device.Read.All`, and the signed-in user needs an Entra role such as Directory Readers, Global Reader or Intune Administrator (https://learn.microsoft.com/graph/api/device-list-memberOf). Verified: a member whose type the app may not read comes back with only `@odata.type` and `id`.
- Not verified: whether `Device.Read.All` alone returns group names, or `GroupMember.Read.All` is needed for that. PolicyVice asks for both, and a group without a name is shown by its short ID and counted in `GroupsNote`.
- Only items of type group are kept; `groupTypes` containing `DynamicMembership` marks a dynamic group.
- A 401 or 403 is not a problem: `GroupsRead` is false and `GroupsNote` says which permissions are missing.

## 3. Status values and texts

| Where | Values | Shown as |
|---|---|---|
| complianceState (list, facts) | compliant, noncompliant, inGracePeriod, conflict, error, configManager, unknown | Compliant, Not compliant, In grace period, Conflict, Error, Managed by Configuration Manager, Unknown (existing `IntuneDeviceInfo.ComplianceText`) |
| Profile (report PolicyStatus) | 1, 2, 5, 6 | Not applicable, Succeeded, Error, Conflict (as in `intune-profiles.md`); other numbers as "Status N" |
| Setting (report SettingStatus) | 1, 2 (and 0), 5, 6 | notApplicable, compliant, error, conflict; only error and conflict are kept |
| Setting and compliance policy (`complianceStatus`) | unknown, notApplicable, compliant, remediated, nonCompliant, error, conflict, notAssigned | Unknown, Not applicable, Compliant, Remediated, Not compliant, Error, Conflict, Not assigned; error, conflict, nonCompliant are problems |
| App install state | installed, failed, notInstalled, uninstallFailed, pendingInstall, unknown, notApplicable | Installed, Failed, Not installed, Uninstall failed, Pending install, Unknown, Not applicable; failed and uninstallFailed are problems |
| Remediation detection | success, fail, scriptError, pending, notApplicable, unknown | No issue found, Issue found, Script error, Pending, Not applicable, Unknown |
| Remediation fix | success, skipped, remediationFailed, scriptError, unknown | Fixed, Not run, Fix failed, Script error, Unknown |

Order, problems first: profiles error, conflict, other, pending, succeeded, not applicable; compliance error, conflict, not compliant, other, compliant; apps failed, pending, not installed, unknown, installed, not applicable; remediations script error, fix failed, issue not fixed, pending, fine. Settings inside a profile or policy use the compliance order.

## 4. Answer line and snapshot

`RemoteIntuneDevice.AnswerLine()`: "2 profiles with errors, 1 profile in conflict, 2 compliance policies not met, 2 apps failed, 2 remediations with problems", or "No problems found in Intune", with ". Not read: apps" when a part failed.

`RemoteIntuneDevice.ToSnapshot()` returns a `Snapshot` with `Computer`, `IntuneDevice`, `IntuneProfiles`, `IntuneReadUtc`, `IntuneProblems`, the device lines, and the new fields `SourceKind`, `SourceText` ("CONTOSO-PC042 from Intune (Graph)") and `IntuneRemote` (everything above). It saves and loads like any snapshot; an older file has none of these and loads unchanged. `ToTicketText()` is the plain text for a ticket, with no device, tenant or object IDs.

## Not done

- Platform scripts per device (above).
- Assignment, filters and the order in which profiles apply.
- Intent-based endpoint security profiles are listed with their state; their settings are not read.
- Per-setting detail for Settings catalog conflicts naming the other profile (see above).
- Devices of other tenants, and any change to Intune.
