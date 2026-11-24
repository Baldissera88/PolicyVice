# Testing PolicyVice on a real device

This checklist is for PolicyVice 2.0.0. It compares what PolicyVice shows with Windows' own tools and with the Intune admin center on a real device. Use an Intune-enrolled Windows 11 PC, ideally one that also gets Group Policy, and a work account that can read Intune (for example Intune read-only operator).

Everything PolicyVice does on the device is read-only, except **Sync**, which starts Windows' own MDM sync task. The Intune sign-in is read-only too: it asks for four read permissions and changes nothing in Intune. Parts 1 to 9 are the device itself and were the same in 0.3.x. Parts 10 to 15 are new in 2.0.0.

## Before you start

1. Install `PolicyVice.msi`, or copy `PolicyVice.exe` to a folder that only administrators can change, such as `C:\Program Files\PolicyVice`. A folder like `C:\Temp` can be changed by every user, which is not a good place for a program you run as administrator.
2. Open an elevated PowerShell in a working folder, for example your Documents folder, and collect the reference data:

```powershell
dsregcmd /status > dsregcmd.txt
gpresult /h gpresult.html /f
MdmDiagnosticsTool.exe -area 'DeviceEnrollment;DeviceProvisioning;Autopilot' -zip "$PWD\MDMDiag.zip"
```

`MDMDiagHtmlReport.html` in the zip lists the managed policies and the enrollments that Windows knows about. You get the same report as `MDMDiagReport.html` from **Settings > Accounts > Access work or school > Export your management log files**.

3. Start `PolicyVice.exe` as administrator.

## 1. Start and read

- [ ] The window opens without an error, and the status bar says how many settings were read.
- [ ] Reading takes less than about 30 seconds.
- [ ] The yellow "not running as administrator" bar is not shown.
- [ ] The status bar says "Resultant Set of Policy read". If it shows a note instead, write it down.
- [ ] The **Access denied** tab is empty, or note which keys it lists.

## 2. Enrollments and device

Compare with `dsregcmd.txt`.

- [ ] **Enrollments** shows the Intune enrollment with provider Intune and the right user.
- [ ] On a co-managed device, the Configuration Manager enrollment is shown too.
- [ ] **Device**: join type, tenant ID and name, and device ID match `dsregcmd` (`AzureAdJoined`, `DomainJoined`, `TenantId`, `TenantName`, `DeviceId`).
- [ ] **Device**: the MDM URLs match `MdmUrl` and `MdmComplianceUrl` in `dsregcmd`.

## 3. MDM settings

Compare with the managed policies in the MDM diagnostics report.

- [ ] Click **MDM settings**. The count is close to the number of managed policies in the report.
- [ ] Pick five settings you know from Intune, such as one from Windows Update rings, Defender, a settings catalog profile, an ADMX-backed setting and an ingested ADMX setting like OneDrive. Each one has:
  - [ ] the right value
  - [ ] source **Intune**, with your UPN or the enrollment in the details
  - [ ] a readable name instead of the raw setting name, and a readable area
  - [ ] ADMX-backed values in words, such as *Enabled*, instead of `<enabled/>`
  - [ ] **Winning provider** shows *Intune · your UPN*
  - [ ] a value with its meaning, for example `1 (Allowed)`, where the docs define one
- [ ] User-scoped settings, if you have any, show scope **User**.
- [ ] Note any setting with source **Unknown**, and whether you expected it to have an owner.

## 4. Group Policy

Compare with `gpresult.html`.

- [ ] Click **Group Policy values**. The values come from the GPOs in `gpresult`, with the right GPO names.
- [ ] Where two GPOs set the same value, the winning GPO is marked **Wins** in the details.
- [ ] User Group Policy values show the user GPO, not Unknown.

## 5. Findings

- [ ] **Conflicts**: each one is a setting that really is set by both Intune and a GPO. Check one or two in `gpresult` and the Intune portal.
- [ ] **Overlap** in the Findings column is only a hint: a GPO sets something in an area that Intune also configures, such as Windows Update, but not the same setting. It is not counted as a conflict.
- [ ] Values written by Intune ADMX-backed settings, such as a security baseline, device control or OneDrive, show source **MDM (ADMX)**, not Unmanaged.
- [ ] **Settings with errors**: each one matches an error in Event Viewer under *Applications and Services Logs > Microsoft > Windows > DeviceManagement-Enterprise-Diagnostics-Provider > Admin*. A setting that Windows never applied is listed too, with an empty value.
- [ ] The **MDM events** tab shows readable messages, also with Danish regional settings.
- [ ] **Orphans** and **Unmanaged values**: check one of each. Do they make sense, or is PolicyVice wrong about the owner?

## 6. Intune apps and scripts

Compare with the app and script status in the Intune portal, or Company Portal on the device.

- [ ] Win32 apps are listed with the right status. A failed app shows its error code and meaning.
- [ ] App names are shown, not only IDs. They come from the IME logs, so new apps may still show only an ID.
- [ ] Platform scripts and remediations are listed with the right result.
- [ ] The **User** column shows user names, not GUIDs.
- [ ] Press **Get names from Intune**, sign in with the code, and check that apps, scripts and remediations now show their Intune names. If a list cannot be read, the status bar says which and why.
- [ ] Close and start PolicyVice again: the names are still there without signing in.

## 7. Watch, snapshots and compare

- [ ] Press **Snapshot > Save snapshot** and save the file.
- [ ] Press **Watch**, then run `gpupdate /force` or **Sync**. Changes appear on the **Changes** tab, with the MDM events around them. "No setting changed" is also a fine result if nothing changed.
- [ ] To force a visible change, create and remove a test value in an elevated PowerShell while Watch is on:

```powershell
New-Item -Path 'HKLM:\SOFTWARE\Policies\PolicyViceTest' -Force | Out-Null
Set-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\PolicyViceTest' -Name 'Test' -Value 1 -Type DWord
Start-Sleep -Seconds 60
Remove-Item -Path 'HKLM:\SOFTWARE\Policies\PolicyViceTest' -Recurse
```

  - [ ] The watch log shows **Added** and then **Removed** for `PolicyViceTest\Test`.
- [ ] **Compare > Compare with a saved snapshot** shows the differences since your snapshot.

## 8. Sync and LogVice

- [ ] **Sync** starts an MDM sync. "Last sync" on the Device tab and in Settings > Accounts > Access work or school is updated.
- [ ] **LogVice > MDM events (Admin)** opens the channel in LogVice.
- [ ] **LogVice > Intune Management Extension log** opens the log in LogVice.

## 9. Exports and the command line

- [ ] **Export > HTML report** opens a readable report with the findings first.
- [ ] **Export > CSV** opens in Excel in columns, with one row per setting. It uses the list separator of your regional format, so `;` with Danish settings.
- [ ] From the command line:

```powershell
$p = Start-Process -FilePath .\PolicyVice.exe -ArgumentList '/report', "$PWD\report.html" -Wait -PassThru
$p.ExitCode
```

  The exit code is 0 when there are no findings and 2 when there are.

## 10. Intune sign-in

Start without a saved sign-in: delete `account-*.bin` and `IntuneProfiles-*.json` in `%LOCALAPPDATA%\PolicyVice` first.

- [ ] The header button says **Sign in**. The Overview has a card that asks you to sign in, and the Intune profiles tab says so too.
- [ ] Press **Sign in**. The page shows a code and the four permissions: `DeviceManagementManagedDevices.Read.All`, `DeviceManagementConfiguration.Read.All`, `DeviceManagementApps.Read.All` and `DeviceManagementScripts.Read.All`. Sign in with the code.
- [ ] If the app needs consent, the dialog says so in words. An administrator can approve it once for the tenant.
- [ ] After sign-in the button shows your name. The status bar says it is reading, then how many profiles it read. Nothing freezes while it reads.
- [ ] The account menu has **Stay signed in**, **Get names and profiles now** and **Sign out**.
- [ ] Sign out: the button says **Sign in** again, and the profiles that were read are still shown from the saved file, marked as saved.
- [ ] With **Stay signed in** turned on, close PolicyVice and start it again: it signs in by itself, and `account-<tenant>.bin` is in `%LOCALAPPDATA%\PolicyVice`. Sign out removes the file. The file cannot be read by another Windows user.
- [ ] **Settings > Names and sign-in > Forget** removes `IntuneNames-<tenant>.tsv`, `IntuneProfiles-<tenant>.json` and `account-<tenant>.bin`.
- [ ] A **Client ID** in Settings, and the policy value `ClientId`, change the app that signs in (the policy wins).

## 11. Intune profiles and the Intune device

Compare with **Devices > (the device) > Device configuration** in the Intune admin center.

- [ ] The **Intune profiles** tab lists the profiles that apply to this device. Each has the kind, the state and the time of the last report that the portal shows. Profiles with an error or a conflict come first.
- [ ] A state that is not Succeeded, Error, Conflict or Not applicable is shown as `Status <number>`. Write down which number and what the portal says for it.
- [ ] Pick a settings catalog profile. **Settings on this device** lists its settings that PolicyVice read here, and **Show its settings** (also double-click) filters the Settings tab to them. The chip above the list stops the filter.
- [ ] The **Intune profile** column on the Settings tab names the profile for a setting. Check five settings against the portal, including one from a custom OMA-URI profile and one ADMX-backed setting.
- [ ] A setting that two profiles set shows the finding **Set twice**. If their values differ, the detail says so. Check one against the portal.
- [ ] Template profiles and some endpoint security policies are listed but have no settings on this device. That is expected.
- [ ] The **Device** tab has an **Intune (Graph)** card: name, compliance, last check-in, primary user, management agent, ownership, enrolled date and OS version. They match the portal.
- [ ] Without the **Managed devices** permission or a role, the status bar and the Overview say what could not be read, and the rest still shows.

## 12. Overview and history

- [ ] The Overview opens first, with the counts, **Needs a look**, the device card and recent MDM errors.
- [ ] **Intune profiles with problems** lists a profile that has an error or a conflict, and **Open** goes to it.
- [ ] **Since last time** says that this is the first read saved. Change something (for example `gpupdate` after a policy change, or add and remove a test value as in part 7), press Refresh and start PolicyVice again: the card lists what changed since the last saved read, and **Open in Changes** shows them on the Changes tab.
- [ ] `%LOCALAPPDATA%\PolicyVice\History` holds `.json.gz` files, one for each read that changed something. A read with no change is not saved. Reads from the command line are not saved.
- [ ] **Settings > Data and privacy > History of reads** turned off stops saving. **Clear** removes the files.

## 13. Look up a setting and Copy for ticket

- [ ] **Ctrl+K**, or Help > Look up a setting, opens the lookup. Search for `AllowRealtimeMonitoring`, for a Group Policy name such as *Turn off real-time protection*, and for a CSP URI. Each finds the setting.
- [ ] The detail shows the values, the Group Policy counterpart and the CSP URI. It says whether this device has the setting, and **Show on the Settings tab** opens it.
- [ ] From the command line: `PolicyVice.exe /explain AllowRealtimeMonitoring /out explain.txt` writes the text. A name that does not exist exits with 1.
- [ ] **Copy for ticket** on a setting (the button, or right-click) puts a short text on the clipboard. Paste it in a mail: it has no tenant ID or device ID, and is short enough to read.
- [ ] **Export > Copy for ticket (this device)** has the device, the counts, the findings, the failed apps and scripts and the profiles with problems.

## 14. Administrator policies

Set each value under `HKLM\SOFTWARE\Policies\PolicyVice` (or import the files in `policy/`) and start PolicyVice again.

- [ ] `DisableSignIn` = 1: no account button, no Sign in on the Overview or the profiles tab, no Graph call, and the saved Intune data is not shown.
- [ ] `StaySignedIn` = 0: Stay signed in is off and cannot be turned on. A saved sign-in file is removed at start.
- [ ] `ClientId` = a GUID: the sign-in uses it, and Settings shows it as set by your organization.
- [ ] `DisableHistory` = 1: nothing is saved in `History`, and the Overview has no Since last time card.
- [ ] `DisableUpdateCheck` and `DisableUpdateInstall`: no check and no Update button, or no Install button.
- [ ] **Settings > Names and sign-in > Set by your organization** lists every value that is set.

## 15. Updates

- [ ] Settings > Updates > **Check now** shows the newest release on GitHub.
- [ ] With a newer release published: the banner offers **Update**. **Install** is off until it is turned on in Settings, then it downloads, checks the checksum, closes, installs and opens again.

## 16. Upgrade

- [ ] With PolicyVice 0.3.x open (also as administrator), install the new `PolicyVice.msi` by double-clicking and with `msiexec /i PolicyVice.msi /qn`. PolicyVice closes, the upgrade finishes without a restart, and **Apps** in Settings lists only the new version.
- [ ] Your settings under `HKCU\Software\PolicyVice` and your saved names are still there.
- [ ] A snapshot saved by 0.3.x opens in 2.0.0.

## 17. Look and feel

- [ ] **Theme** steps through System, Light, Dark, Vice, Terminal, Amber and Synthwave, and every tab is readable in each.
- [ ] Nothing is cut off at your display scaling, for example 125% or 150%.
- [ ] In a narrow window the buttons fold into **More**, and the account button stays in view.
- [ ] **Alt+Left** and **Alt+Right**, and the mouse side buttons, go back and forward between tabs and settings.
- [ ] The window opens at the same size and place next time.

## What to send back

- Screenshots of anything that looks wrong.
- The text of any error message.
- For a wrong value or owner: the setting name and what the MDM diagnostics report or `gpresult` says instead.

The HTML report and snapshots contain user names, GPO names and tenant details, so check them before you share them.
