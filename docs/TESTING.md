# Testing PolicyVice on a real device

This checklist is for PolicyVice 3.1.1. It compares what PolicyVice shows with Windows' own tools and with the Intune admin center on a real device. Use an Intune-enrolled Windows 11 PC, ideally one that also gets Group Policy, and a work account that can read Intune (for example Intune read-only operator).

Everything PolicyVice does on the device is read-only, except **Sync**, which starts Windows' own MDM sync task. The Intune sign-in is read-only too: it asks for four read permissions and changes nothing in Intune. Parts 1 to 9 are the device itself and were the same in 0.3.x. Parts 10 to 15 are new in 2.0.0, and parts 18 to 24 are new in 2.1.0. The browser sign-in checks at the end of part 10 are new in 2.2.0. Parts 25 and 26, the Devices tab and Connect to a PC, are new in 2.3.0. Parts 27 to 33, the new layout, updates, usage data, Collect diagnostics, the Vice tools, a lost connection and Settings, are new in 3.0.0. Part 34, the version card on the Start page, is new in 3.1.0.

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
- [ ] Press **Get names from Intune**, sign in, and check that apps, scripts and remediations now show their Intune names. If a list cannot be read, the status bar says which and why.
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
- [ ] Press **Sign in**. The browser opens the Microsoft sign-in page, which asks for the four permissions: `DeviceManagementManagedDevices.Read.All`, `DeviceManagementConfiguration.Read.All`, `DeviceManagementApps.Read.All` and `DeviceManagementScripts.Read.All`. Sign in. The browser says "Signed in. You can close this tab and go back to PolicyVice." and PolicyVice comes to the front.
- [ ] If the app needs consent, the dialog says so in words. An administrator can approve it once for the tenant.
- [ ] After sign-in the button shows your name. The status bar says it is reading, then how many profiles it read. Nothing freezes while it reads.
- [ ] The account menu has **Stay signed in**, **Get names and profiles now** and **Sign out**.
- [ ] Sign out: the button says **Sign in** again, and the profiles that were read are still shown from the saved file, marked as saved.
- [ ] With **Stay signed in** turned on, close PolicyVice and start it again: it signs in by itself, and `account-<tenant>.bin` is in `%LOCALAPPDATA%\PolicyVice`. Sign out removes the file. The file cannot be read by another Windows user.
- [ ] **Settings > Names and sign-in > Forget** removes `IntuneNames-<tenant>.tsv`, `IntuneProfiles-<tenant>.json` and `account-<tenant>.bin`.
- [ ] A **Client ID** in Settings, and the policy value `ClientId`, change the app that signs in (the policy wins).

### Browser sign-in (2.2.0)

- [ ] On an Entra joined or hybrid joined PC with Microsoft Edge as the default browser, signed in to Windows with a work account: **Sign in** opens Edge and signs in with one click or none (single sign-on). The tab says "Signed in. You can close this tab and go back to PolicyVice." and the PolicyVice window comes to the front. No code is shown.
- [ ] The sign-in window shows no code and no token anywhere. The address in the browser has `login_hint` with the user name when it is known, and no `prompt`.
- [ ] With another default browser (Chrome or Firefox): the sign-in works, with the account picker or a password prompt when that browser has no single sign-on.
- [ ] **Cancel** (the window's Close) while the browser waits: the window closes at once. Then try the sign-in again: it works, so the listener was released.
- [ ] Press **Cancel** in the Microsoft page: the window says "The sign-in was cancelled in the browser." No account is signed in.
- [ ] Do nothing for 3 minutes: the window says that no answer came from the browser, and the link **Sign in with a code instead** still works.
- [ ] **Use another account** shows the account picker, also when the PC would sign in by itself. After it, the header shows the other account.
- [ ] **Sign in with a code instead** shows a code as before and signs in. **Sign in with the browser instead** goes back.
- [ ] Set the default browser to a program that cannot open links (or block `localhost` listening with a firewall rule for PolicyVice): the window switches to the code by itself and says why.
- [ ] A **Client ID** of your own app registration that has no `http://localhost` redirect: the browser shows `AADSTS50011`, PolicyVice waits and then says what is missing. After the redirect address is added, the browser sign-in works.
- [ ] A user without consent for the four permissions: the window says that an administrator has to consent. A Conditional Access block says so in words. A sign-in that needs multi-factor authentication can be finished in the browser.
- [ ] **Settings > Names and sign-in > Sign in with** (Browser, A code) is remembered. Reset on that page puts it back to Browser.
- [ ] A tenant that blocks the device code flow with Conditional Access: the browser sign-in works, and the code sign-in says it was blocked.
- [ ] With **Stay signed in** on: close and start again. It signs in by itself with the saved sign-in, no browser opens.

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

- [ ] **Help > Look up a setting**, or a catalog entry in the Ctrl+K box, opens the lookup. Search for `AllowRealtimeMonitoring`, for a Group Policy name such as *Turn off real-time protection*, and for a CSP URI. Each finds the setting.
- [ ] The detail shows the values, the Group Policy counterpart and the CSP URI. It says whether this device has the setting, and **Show on the Settings tab** opens it.
- [ ] From the command line: `PolicyVice.exe /explain AllowRealtimeMonitoring /out explain.txt` writes the text. A name that does not exist exits with 1.
- [ ] **Copy for ticket** on a setting (the button, or right-click) puts a short text on the clipboard. Paste it in a mail: it has no tenant ID or device ID, and is short enough to read.
- [ ] **Export > Copy for ticket (this device)** has the device, the counts, the findings, the failed apps and scripts and the profiles with problems.

## 14. Administrator policies

Set each value under `HKLM\SOFTWARE\Policies\PolicyVice` (or import the files in `policy/`) and start PolicyVice again.

- [ ] `DisableSignIn` = 1: no account button, no Sign in on the Overview or the profiles tab, no Graph call, and the saved Intune data is not shown.
- [ ] `StaySignedIn` = 0: Stay signed in is off and cannot be turned on. A saved sign-in file is removed at start.
- [ ] `ClientId` = a GUID: the sign-in uses it, and Settings shows it as set by your organization.
- [ ] `SignInMethod` = `Browser` or `DeviceCode`: the sign-in uses it, the window has no link to the other method, and Settings > Sign in with is set by your organization. A value such as `Smoke` is ignored and Settings says so.
- [ ] `DisableHistory` = 1: nothing is saved in `History`, and the Overview has no Since last time card.
- [ ] `DisableUpdateCheck` and `DisableUpdateInstall`: no check and no Update button, or no Install button.
- [ ] **Settings > Names and sign-in > Set by your organization** lists every value that is set.

## 15. Updates

- [ ] Settings > Updates > **Check now** shows the newest release on GitHub. Part 22 covers the timing and What's new.
- [ ] With a newer release published: the banner offers **Update**. **Install** is off until it is turned on in Settings, then it downloads, checks the checksum, closes, installs and opens again.

## 16. Upgrade

- [ ] With PolicyVice 0.3.x open (also as administrator), install the new `PolicyVice.msi` by double-clicking and with `msiexec /i PolicyVice.msi /qn`. PolicyVice closes, the upgrade finishes without a restart, and **Apps** in Settings lists only the new version.
- [ ] Your settings under `HKCU\Software\PolicyVice` and your saved names are still there.
- [ ] A snapshot saved by 0.3.x or 2.x opens in 3.1.0.
- [ ] The `DisableUpdateCheck`, `DisableUpdateInstall`, `DisableSignIn`, `StaySignedIn`, `ClientId`, `SignInMethod` and `DisableHistory` policies still work after the upgrade, and the new `DisableUsageData` and `Layout` are in the ADMX (revision 1.1).
- [ ] Run `PolicyVice.exe /snapshot x.json` as SYSTEM, the way TrackVice does: it exits with 0 or 2, writes the file, opens no window and asks nothing.

## 17. Look and feel

- [ ] **Theme** steps through System, Light, Dark, Vice, Terminal, Amber and Synthwave, and every tab is readable in each.
- [ ] Nothing is cut off at your display scaling, for example 125% or 150%.
- [ ] In a narrow window the buttons fold into **More**, and the account button stays in view.
- [ ] **Alt+Left** and **Alt+Right**, and the mouse side buttons, go back and forward between tabs and settings.
- [ ] The window opens at the same size and place next time.

## 18. Names that stay names

Needs a sign-in and a device with apps from Intune. Compare with **Apps** and **Scripts** in the Intune admin center.

- [ ] After sign-in, the Overview, the Intune apps and scripts tab, the Changes tab, the detail pane, the tab counts and a copied ticket show the Intune name of every Win32 app, platform script and remediation. None shows a bare GUID.
- [ ] Include an app that is not a Win32 app (a Microsoft Store app or a Microsoft 365 Apps app) and a user-assigned app, if you have them.
- [ ] Delete a test app in Intune that the device already reported on. After the next read, it shows **Deleted in Intune** with the short ID, and not the GUID. Start PolicyVice again: it shows the same without asking Intune again for it (the mark is kept for 30 days per tenant, in `IntuneNames-<tenant>.tsv`).
- [ ] The Orphans, the details, the events and the Changes tab name a provider as `Intune (user)` or `removed enrollment <short id>`. **Access denied** names the enrollment in a key path.
- [ ] **Settings > Names and sign-in > Forget** removes the deleted marks too.

## 19. Intune busy

- [ ] With a tenant that throttles, or by pressing **Get names and profiles now** several times in a row, the status bar says "Intune is busy (too many requests)" in one sentence and has a **Details** link. It never shows JSON.
- [ ] The rest of the window keeps working, and names that were read stay.
- [ ] Press **Get names and profiles now** again after a minute: the read finishes.

## 20. Owners of policy values

Use an elevated PowerShell for the test values, and remove them afterwards. Press Refresh after each change.

```powershell
New-Item -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Cloud\Office\16.0\Test' -Force | Out-Null
Set-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Cloud\Office\16.0\Test' -Name 'PolicyViceTest' -Value 1 -Type DWord
New-Item -Path 'HKLM:\SOFTWARE\Policies\PolicyViceTest' -Force | Out-Null
Set-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\PolicyViceTest' -Name 'Test' -Value 1 -Type DWord
Remove-Item -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Cloud\Office\16.0\Test' -Recurse
Remove-Item -Path 'HKLM:\SOFTWARE\Policies\PolicyViceTest' -Recurse
```

- [ ] The `Cloud\Office` value shows source **Office cloud policy**. The `PolicyViceTest` value stays **Unmanaged**.
- [ ] On a device with the Configuration Manager client: the `WUServer` value shows **Configuration Manager**. On a device without it, the value stays Unmanaged.
- [ ] On a device with Defender for Endpoint: values under `Windows Advanced Threat Protection` show **Defender for Endpoint**. Values under `Windows Defender\Policy Manager` show **MDM (CSP)**.
- [ ] Values under `Microsoft\Office\16.0\Common\OfficeUpdate` show **Microsoft 365 Apps**.
- [ ] `CurrentVersion\Policies\System` values that are the Windows default show **Windows default**. A value that differs stays Unknown or Unmanaged.
- [ ] Edge, Google and Adobe values stay **Unmanaged**, with "maybe" in the details.
- [ ] After you remove an Intune profile that had ADMX-backed settings, a value it left behind says "left by a removed Intune setting".
- [ ] Check ten **Unmanaged values** and **Orphans** on your device against what you know. Write down every one with a wrong owner, with its key path, for [docs/research/owners.md](research/owners.md).

## 21. Since last time and the Changes tab

- [ ] Start PolicyVice twice a few minutes apart without changing anything. The second start says nothing changed, not "108 changes".
- [ ] Sign in after the start: the profiles and names that arrive do not appear as changes.
- [ ] Press **Refresh** twice in one run. The comparison is still with the read before this start.
- [ ] Change a policy (a test value as in part 7, or a profile in Intune and a sync), start PolicyVice again: the Overview lists that change, and the chart of the last 7 days counts it.
- [ ] A setting that only moved from Unknown to Unmanaged (for example when you start without administrator rights) is not listed.
- [ ] Value names such as `tWhiteList` or `fDenyTSConnections` read as "White List" and "Deny TS Connections".
- [ ] The **Changes** tab and its detail pane show names for providers and enrollments, never a bare provider GUID.
- [ ] Close PolicyVice during a read, and run `PolicyVice.exe --demo`: neither adds a file to `History`.

## 22. Updates, What's new and Ctrl+K

- [ ] PolicyVice checks GitHub every time it opens, right after the window is shown, and again after 6 hours with the window open (see part 34).
- [ ] A release that is published but has no files yet is not installed: the status bar says it is being published.
- [ ] **Settings > Updates > What's new** shows the newest three versions from the change log, with the running one marked. **Show all** shows the rest, and the button then says **Show fewer**. It works without a network.
- [ ] **Ctrl+K** opens the box. Type `sync`, `defender`, the name of a profile, an app, an event and a Settings page. Each finds its row. Up and Down move, **Enter** does it, **Esc** closes. A setting on the device opens in the Settings tab, a profile on the Intune profiles tab, a catalog entry in Look up a setting, and an action runs (Refresh, Sync, Sign in, Copy for ticket, Export).

## 23. Device report and the new look

- [ ] **Export > Device report** saves an HTML page, and with Microsoft Edge on the PC a PDF next to it. The page starts with one sentence, then the key figures, the findings, the profiles with problems, the failed apps and scripts, and the settings by area.
- [ ] The report has no tenant ID, device ID, link or e-mail address, and it opens in a browser without loading anything from the network.
- [ ] The Overview opens with one line, number cards and a **Needs attention** list. The header chips show the device name, join type, tenant, account, last sync and Windows version.
- [ ] The details of a setting, app, event and change say what happened, the likely why and what to do, with the evidence in a box. **Open in LogVice** opens the log at the right line, or the log, if LogVice cannot.
- [ ] In the **Vice** theme a failure is red, not pink. Look at every tab in three themes at 125% and 150% scaling.
- [ ] With Windows animations off (Settings > Accessibility > Visual effects), and in a Remote Desktop session, nothing animates.
- [ ] **Enrollments** lists the MDM enrollments first, then the ones Windows keeps for itself, with the group **Windows internal**.

## 24. Start time, security and the MSI

- [ ] `PolicyVice.exe --timing` writes `%TEMP%\PolicyVice-start.txt` with a time for each step of the start.
- [ ] Break a saved file on purpose (for example write text into `IntuneNames-<tenant>.tsv`): PolicyVice starts, and the file is kept as `IntuneNames-<tenant>.tsv.broken-<time>`.
- [ ] A CSV export of a device with a value that starts with `=`, `+`, `-` or `@` shows it as text in Excel, not as a formula.
- [ ] Open the device report and a changes report in a browser: no script runs and no request leaves the PC.
- [ ] MSI as an administrator: an upgrade or uninstall with PolicyVice open closes it. A repair started by a standard user (`msiexec /fa PolicyVice.msi`, or **Repair** in Apps) does not run `taskkill.exe`.
- [ ] `msiexec /i PolicyVice.msi /qn` over 2.0.x or 0.3.x finishes without error 2613 and without a restart.

## 25. Devices (2.3.0)

Signed in with an account that can read Intune.

- [ ] The Devices tab lists the devices of the tenant, problems first. The count in the tab name matches the Intune admin center under Devices > All devices.
- [ ] Search finds a device by name, by user and by serial number. In a big tenant, typing starts a search for names that start with the text, and the line above the list says the list is not complete.
- [ ] Select a device with problems: the first lines say what is wrong, and the profiles, compliance policies, apps and remediations agree with the device page in the Intune admin center.
- [ ] A device that has not checked in for weeks shows an old check-in date and is not called compliant just because it was.
- [ ] Anything the account may not read is listed under **Not read** with a reason, and is not shown as zero.
- [ ] **Open in Intune** opens the right device page. **Copy for ticket** has no IDs or links. **Export** saves a snapshot, an HTML report and a CSV that Excel shows without formulas.
- [ ] Settings > Names and sign-in > Groups of a device on, then sign in again: the consent asks for Device.Read.All and GroupMember.Read.All, and the groups show. Off: the groups say they were not read.
- [ ] Close and start PolicyVice without signing in: the list is shown, marked as saved. **Forget** removes `IntuneDevices-<tenant>.json`, and the list is empty.

## 26. Connect to a PC (2.3.0)

You need a second Windows PC, a name that resolves to it and an administrator account on it.

- [ ] Header > Connect (or Ctrl+K > Connect to a PC...) opens the dialog. A name with a space, a slash or `\` is refused with a sentence, before anything is sent.
- [ ] Connect reads the PC. The progress shows each step, and Cancel stops it quickly. The bar says "<PC> over the network", the tabs show that PC (settings, Intune apps and scripts, MDM events, Device), and the Device tab and the snapshot say it was read over the network and how.
- [ ] Watch, Sync and Open in LogVice are off, with a reason. Back to this PC shows this PC again, and what is saved for this PC did not change.
- [ ] Wrong name: a sentence says the PC was not found. Powered-off PC: it says it does not answer. Firewall rules off (WMI-In and Remote Event Log Management): it names the rules. A standard user account: it says access is denied and that the account must be an administrator.
- [ ] **Use another account** with `DOMAIN\user` and a password connects, and nothing about the password is on disk or in the snapshot.
- [ ] Stop the Remote Registry service on the PC, block WMI (or use a PC where it is blocked): PolicyVice offers to start Remote Registry. Answer no: nothing changes on the PC. Answer yes: the read works, and after Back to this PC the service is stopped again (and Disabled again if it was).
- [ ] Do the same and end PolicyVice with Task Manager while connected. At the next start the service is put back, before anything else.
- [ ] `PolicyVice.exe /computer <name>` opens the window on that PC. `PolicyVice.exe /computer <name> /snapshot x.json` writes the file, opens no window, and the file opens in PolicyVice as a snapshot of that PC.
- [ ] The Devices tab: select a device that is on and press **Open full picture over the network**. It connects to that PC.

## 27. The new layout (3.0.0)

- [ ] A fresh profile starts in the **classic** layout. **Try the new layout** at the top of the Overview, in the Help menu, Settings > Appearance > **Use the new layout** and Ctrl+K each switch to the new layout at once, with no restart and without reading the PC again. The selection, the filters and the open tab are the same after the switch, and after switching back.
- [ ] Close and open PolicyVice: it opens in the layout you used last. `PolicyVice.exe --layout classic` and `--layout new` choose one for that run only.
- [ ] The sidebar has Home, Policies, Intune, Events, This PC, Devices and Reports, a Vice tools group, and Settings, Help and Fold at the bottom. Every one of the 12 tabs is on a page: Policies (Settings, Policy registry, ADMX, Access denied), Intune (Intune profiles, Intune apps and scripts, Enrollments), Events (MDM events, Changes), Home (Overview), This PC (Device), Devices. A badge counts the problems on Policies, Intune and Events.
- [ ] Ctrl+1 to Ctrl+7 go to the pages. Ctrl+Tab and Ctrl+PageDown go to the next tab of a page, Ctrl+Shift+Tab and Ctrl+PageUp to the one before. Alt+Home goes to Home, and Alt+Left and Alt+Right are Back and Forward. Ctrl+K and Ctrl+P open the palette, and Ctrl+F searches the page.
- [ ] Ctrl+B folds the sidebar to icons and opens it again. Make the window narrower than 1000 pixels: it folds by itself. `--fold` starts folded. Close and open: the fold is remembered.
- [ ] The time range (24 hours, 3, 7, 30 and 90 days) changes what Home, Events and Changes show. Set Settings > Reading > days of events to 7 and the range to 30 days: the page says "Read 7 days" and does not show less without saying so. `--range 30d` starts with it.
- [ ] The source in the top bar says This PC. Connect to another PC: it names that PC, the bar says "<PC> over the network", and the sidebar page "This PC" has the name of the PC. The Devices page does not change. Open a snapshot: the source says it is a snapshot file. **Back to this PC** works from each.
- [ ] With another PC open: Collect diagnostics, Watch, Sync and Open in LogVice are off with a reason, on the Reports page too.
- [ ] Settings is a page of the window. A change applies at once, **Back** leaves it, and Esc clears the search. Switch the layout from there: it switches and stays on Settings.
- [ ] **Reports** has six cards and each one works: Device report, HTML report, Settings as CSV, Snapshot, Copy for ticket and Collect diagnostics. With a snapshot file open, the cards that need this PC say why they are off.
- [ ] Look at every page in the Light, Dark and Vice themes at 100%, 125% and 150% scaling. Nothing is cut off, the scroll bars are in the colours of the theme, and a selected row can be read.
- [ ] Policy `Layout` = `New` (under `HKLM\SOFTWARE\Policies\PolicyVice`, string): PolicyVice opens in the new layout, shows no switch (Overview, Help menu, Appearance, palette) and ignores `--layout classic`. `Classic` does the same the other way. Settings > Appearance says **Locked by policy**. Delete the value: the switches are back.
- [ ] The palette opens in both layouts with Ctrl+K and Ctrl+P, finds a page, the layout switch, Collect diagnostics and a setting, and Enter does it.

## 28. Updates in 3.0.0

Needs a published release newer than the one you run. Use a copy of the previous release in a folder, and an MSI install.

- [ ] Settings > Updates > **Check now** shows the newer version and its release notes. The banner says Update.
- [ ] **Update** shows the notes, drawn with headings, bullets and bold text, and **Install** is there only when *Install updates from PolicyVice* is on. With `DisableUpdateInstall` = 1 there is no Install, and the window says why.
- [ ] **Install** opens **Updating PolicyVice**. It shows downloading, checking, closing PolicyVice, installing and starting again, with a moving bar, and no Windows Installer window and no console window. Windows asks for administrator rights once for the MSI. PolicyVice opens again in the new version.
- [ ] After the update, **What's new** opens once with the notes of the versions since the last one. Close and open PolicyVice: it does not open again. **Settings > Updates > What's new** shows it. A new install on a fresh profile shows nothing.
- [ ] Make it fail on purpose (take the network away during the download, or rename the folder under `%LOCALAPPDATA%\PolicyVice\Updates`): the window says what went wrong and where `install.log` is, and **Retry**, **Show the log** and **Release page** work.
- [ ] Damage a downloaded file before the install, or use a release whose `SHA256SUMS.txt` does not match: the install stops, the file is deleted and nothing is installed.
- [ ] No check and no Install: as SYSTEM (`psexec -s`), in Windows PE, during Windows setup (OOBE or the Enrollment Status Page), while a task sequence runs, on the command line, and with `DisableUpdateCheck` = 1.
- [ ] While **Collect diagnostics** runs, an update waits. The update from 2.3.0 to 3.0.0 itself shows the old update window.

## 29. Usage data (3.0.0)

Start with a fresh profile (delete `HKCU\Software\PolicyVice`). Use a PC that may reach `*.applicationinsights.azure.com`.

- [ ] About 4 seconds after the window opens, **Send anonymous usage data?** asks once. **No thanks** and closing the window both mean no. It is not asked again, and Settings > Data and privacy > **Share usage data** is off.
- [ ] Turn it on in Settings. **What is sent** shows the next message, with the install ID and no name of a PC, user, tenant, device or path. **Copy the text** copies it.
- [ ] Use a few features, close PolicyVice, and open **What is sent**: the counts have gone up and nothing in them is a name. The message in the window is the message that is sent: compare it with a capture (a proxy or Fiddler) of the request to `northeurope-2.in.applicationinsights.azure.com`.
- [ ] Turn it off: the install ID and the counts are gone from `HKCU\Software\PolicyVice`, and no request is sent. Turn it on again: a new ID.
- [ ] Nothing is sent, and no question is asked, for `PolicyVice.exe /snapshot x.json` (also run by TrackVice's agent), for `/report`, `/csv`, `/explain` and `/checkupdate`, for `--demo`, as SYSTEM, in Windows PE, during setup, and in a task sequence.
- [ ] Policy `DisableUsageData` = 1: no question, no row in Settings, nothing counted or sent, and a profile that had it on stops. `DisableUpdateCheck` = 1 alone does not turn usage data off.
- [ ] After a crash (end the process from a test build, or use a build that throws), the next start sends a crash with the type and the names of PolicyVice's own functions, and no message text.
- [ ] After the first day: in Application Insights, `customEvents | where cloud_RoleInstance == 'PolicyVice'` shows the day, and the properties are only the ones listed in PRIVACY.md.

## 30. Collect diagnostics (3.0.0)

Run as an administrator on a managed Windows PC, and once as a standard user.

- [ ] Reports > **Collect diagnostics**, Ctrl+K and the LogVice menu all open it. **Collect** shows each step, and **Cancel** stops it and keeps nothing.
- [ ] The zip has `policyvice-snapshot.json`, the device report, the settings CSV, `mdm-admin.evtx`, `mdm-operational.evtx`, the Intune Management Extension logs, `ime-registry.txt`, `dsregcmd` output, the MDM diagnostics cab and `diagnostics-notes.txt`. The notes say what ran and what failed.
- [ ] As a standard user, parts that need administrator rights are left out and named in the notes, and the zip is still made.
- [ ] The window says the zip is not masked. Open the zip: it has the real names, so it is not masked. **Save zip** saves it where you choose, and **Open in LogVice** opens the logs.
- [ ] Close the window: the private folder under `%TEMP%` is gone. Nothing was sent anywhere (check the network).
- [ ] With another PC or a snapshot file open, Collect diagnostics is off and says why. While it runs, no update check or install starts.
- [ ] The zip stays below 60 MB, also on a PC with big logs, and the notes say what was left out.

## 31. Vice tools (3.0.0)

- [ ] With LogVice and TrackVice installed, the Vice tools group in the sidebar, the LogVice menu and Settings > Vice tools show their versions. **Open in LogVice** from a setting, an app and an event opens the right log. With LogVice 2 or later it passes the theme, the time and the text.
- [ ] **Open TrackVice** opens TrackVice in the theme of PolicyVice. From TrackVice, **Open in PolicyVice** opens PolicyVice with a snapshot and the theme.
- [ ] Remove one of them: the menu says "not on this PC yet", with **Get**. **Get** asks first, downloads from GitHub, checks the hash and then opens it. Edit the downloaded file during the download (or use a wrong `SHA256SUMS.txt`): it is deleted and not started.
- [ ] **Get** is off, with a reason, with `DisableUpdateCheck`, as SYSTEM, in Windows PE, during setup and in a task sequence.
- [ ] **Locate** (in the menu) and **Browse** (in Settings > Vice tools) accept a LogVice or TrackVice that is somewhere else, and refuse another exe.

## 32. A lost connection (3.0.0)

- [ ] Sign in and read the Intune pages, then turn off the network. Press Refresh on Intune: the bar says "No connection, showing what was read at <time>", with **Retry**, and the page keeps what it had.
- [ ] Turn the network on: it reads again by itself within a short time, and the bar goes. **Retry** also works, and pressing it many times does not send many requests.
- [ ] A PC over the network that is off says it is not reachable, not "No connection".
- [ ] The bar is on the pages that read from Graph (Intune, Devices) and not on the pages that only show what was read.

## 33. Settings (3.0.0)

- [ ] **Changed** lists the settings you changed and nothing else. **Reset** on a setting and on a page puts the default back, and a layout or theme reset applies at once.
- [ ] A setting that a policy fixes says **Locked by policy** and cannot be changed (try `Layout`, `SignInMethod`, `ClientId`).
- [ ] **Settings file**: Export, change a few settings, Import: they come back. The file has no sign-in, no usage data choice and no install ID, and a value that a policy fixes is not imported. A broken file says so and changes nothing.
- [ ] Settings > Data and privacy lists what PolicyVice saves and where, and the row **What PolicyVice sends** names the update check, the sign-in and usage data.

## 34. Version and updates on the Start page (3.1.0)

Use an MSI install and a copy of the exe, so you see both. A newer published release is needed for the Ready state. Watch the network with a proxy log or Process Monitor where it says so.

**The card**

- [ ] The classic Overview has a card at the top with "Installed: 3.1.1 (MSI), 17 December 2026". The version and date are those of About. It says **exe** for a copy that was not installed with the MSI.
- [ ] The new layout has the same card at the top of Home, with the same words. Switch layout with **Try the new layout**: the card stays and keeps its answer, and no new check starts.
- [ ] The card is readable in all four themes, at 125 % scale and in a narrow window (the buttons then sit under the text).

**Check at every start**

- [ ] Open PolicyVice: the window is shown first, then the card says "Checking for updates…" and, a moment later, an answer. The window is not slower to open than in 3.0.0.
- [ ] Close it and open it again at once, and again: every start asks GitHub, also when the last check was a minute ago.
- [ ] With the window open, change the time of the PC by 6 hours, or leave it open for 6 hours: it checks again.
- [ ] **Check now** is on the card in every state. While a check runs it is off, and a second click does not start a second check.

**Each state**

- [ ] Up to date: "Up to date, checked at HH:mm", with the local time of the check, and **Check now**.
- [ ] Ready: with a newer published release the card says "X.Y.Z is ready" with **Update**, **What's new** and **Check now**. **What's new** shows the notes of that release.
- [ ] Being published: a release without files (take them away from a test release) says "X.Y.Z is ready" with **Update**. Pressing **Update** says in the status bar that it is still being published, and installs nothing.
- [ ] Not reached: turn off the network, or block `api.github.com`. The card says "GitHub could not be reached" with **Check again**. Turn the network on and press it: the card gets an answer.
- [ ] Managed: with `DisableUpdateCheck` = 1 the card says "Updates are managed by your organization", has **Check now** switched off, and nobody is asked.
- [ ] Off: with Settings > Updates > Check for updates turned off, the card says "Update check is off", and **Check now** still asks GitHub.
- [ ] A pre-release or a draft is never offered as Ready.

**Update looks again**

- [ ] With a Ready card, press **Update**: the card says "Checking for updates…" first, and then the update window opens. Watch the network: the request for the latest release is made again.
- [ ] Publish a release, press **Update** before its files are attached, then attach them: pressing **Update** again offers the install. Remove the release before pressing **Update**: no window opens, and the card shows the new answer.

**Policies and quiet places**

- [ ] `DisableUpdateInstall` = 1: the card says X.Y.Z is ready and "Updates are managed by your organization.", with **What's new** and no **Update**.
- [ ] `DisableUpdateCheck` = 1: nothing is asked from GitHub at any time (watch the network), the banner never appears.
- [ ] No check, and the card says why where it can: as SYSTEM (`psexec -s`), in Windows PE, during Windows setup, while a task sequence runs. On the command line (`/snapshot`, `/report`, `/csv`) there is no window and no request.
- [ ] `PolicyVice.exe --demo` and a `--shot` run show a made-up state and make no request. `--update checking`, `uptodate`, `available`, `noinstall`, `failed`, `off` and `managed` each show their state, also with `--layout new --page home`.

## What to send back

- Screenshots of anything that looks wrong.
- The text of any error message.
- For a wrong value or owner: the setting name and what the MDM diagnostics report or `gpresult` says instead.

The HTML report and snapshots contain user names, GPO names and tenant details, so check them before you share them.
