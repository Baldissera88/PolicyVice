<p align="center">
  <img src="docs/images/logo.png" alt="PolicyVice logo" width="112">
</p>

<h1 align="center">PolicyVice</h1>

<p align="center">
  See what policy is set on a Windows device, which Intune profile set it, and why it failed or disappeared.
</p>

<p align="center">
  <img alt="Version 3.1.1" src="https://img.shields.io/badge/version-3.1.1-ff4fa3">
  <a href="../../actions/workflows/build.yml"><img alt="Build" src="../../actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10, 11 and Server 2016 or later" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202016%2B-0078d4">
  <img alt=".NET Framework 4.5 or later, included in Windows" src="https://img.shields.io/badge/.NET%20Framework-4.5%2B%20(in%20Windows)-512bd4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-0f7b0f">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-6b4fbb"></a>
</p>

<p align="center"><a href="CODE_SIGNING.md">Code signing policy</a> · <a href="PRIVACY.md">Privacy policy</a> · <a href="SECURITY.md">Security</a></p>

![PolicyVice Overview: what changed since last time, Intune profiles with problems and what needs a look](docs/images/policyvice-overview.png)

A setting on a Windows device is not what you expected, and the registry does not say who set it. PolicyVice reads MDM (Intune) policy, ADMX ingested through MDM, Group Policy and the policy registry, and puts them side by side with the MDM errors from the event log and the state of Intune apps and scripts. When you sign in with a work account, it also says **which Intune profile** set each setting, and which profiles have an error or a conflict.

It is one portable exe with an MSI for deployment, and a companion to [LogVice](https://github.com/Baldissera88/LogVice), [PxeVice](https://github.com/Baldissera88/PxeVice) and [TrackVice](https://github.com/Baldissera88/TrackVice): the same themes, the same Help and Settings, and the right logs open in LogVice with one click. Free and open source under the MIT license.

## Features

- **Every setting, with its source.** MDM settings and every value under `SOFTWARE\Policies`, with the value and what it means, the CSP URI, the registry path, every provider or GPO that sets it and which one wins, and its Group Policy counterpart.
- **Which Intune profile set it.** An **Intune profile** column and a section in the detail pane, with the kind and state of the profile. A setting that two profiles set is a finding.
- **Intune profiles of this device.** A tab with the profiles that apply, with kind, state and the time of the last report. Profiles with an error or a conflict come first. One press filters the Settings tab to the settings of a profile.
- **Every device in Intune.** A **Devices** tab lists the devices of your tenant with compliance, last check-in and problems, and shows what Intune says about one: its profiles, compliance policies, apps, remediations and hardware. Read-only, after you sign in.
- **Any PC over the network.** **Connect to a PC...** reads another Windows PC the way PolicyVice reads this one, through WMI, Remote Event Log Management and file sharing, and shows the same tabs. Read-only. Watch, Sync and LogVice stay off for it.
- **Intune's view of the device.** Compliance, last check-in, primary user, management agent, ownership and enrolled date, next to the local details.
- **Findings.** Conflict, error, orphan, unmanaged value, set twice. Click a count at the top to filter on it.
- **Who wrote a value.** A value under the policy keys gets an owner when the evidence is good: Defender for Endpoint, BitLocker, Microsoft 365 Apps, Office cloud policy, Configuration Manager or a Windows default. Unmanaged is kept for what is unexplained, with a "maybe" hint where there is one, and "left by a removed Intune setting" for what a deleted setting left behind.
- **Overview.** It opens with the version card, then one line that says what needs attention, then the counts, what needs a look, what changed since last time, the changes of the last 7 days, the Intune profiles with problems, the device and the recent MDM errors.
- **Since last time.** PolicyVice keeps what it read when something changed, and tells you what is new, removed or changed since the previous start. A change of source alone is not listed unless one manager took over from another.
- **Search, jump or act.** Ctrl+K is one box for settings on the device, Intune profiles, apps and scripts, MDM events, the catalog of about 3,100 settings, tabs, Settings pages and actions such as Sync, Copy for ticket and Export.
- **Device report.** Export > Device report is a clean, printable page, saved as HTML and, with Microsoft Edge on the PC, as PDF.
- **Copy for ticket.** A short text for one setting or the whole device, to paste in a ticket or a mail. It has no tenant ID or device ID.
- **Intune apps and scripts.** Win32 apps, platform scripts and remediations from the Intune Management Extension, failed ones first, with error codes and their meaning.
- **Names, not IDs.** User names instead of SIDs, readable areas, ADMX-backed values in words, provider and enrollment names, and the names of apps, scripts and remediations from Intune. An app that no longer exists in Intune shows as **Deleted in Intune** with its short ID.
- **Gentle with Intune.** When Intune answers that it is busy (429 or 503), PolicyVice waits the time it names, asks one thing at a time, and says so in one short sentence, with a **Details** link, not raw text.
- **Watch, snapshot, compare, Sync.** See policy disappear, save the state of a device, compare two states, and start an MDM sync.
- **Read-only.** PolicyVice writes nothing to the device. The Intune sign-in asks for four read permissions and changes nothing in Intune. See [SECURITY.md](SECURITY.md).
- **For teams.** Administrators can turn off the sign-in, the history, the updates and usage data, force the layout and the app used for sign-in, and forbid Stay signed in, with a policy.
- **Updates you can verify.** PolicyVice asks GitHub for the latest release shortly after it opens and every 6 hours. **Install** checks the download against the release checksums first, and one window shows each step. **What's new** shows once after an update, and again in Settings > Updates.
- **Collect diagnostics.** One zip of what a helpdesk needs for a policy problem on this PC. Nothing is sent, and the zip is not masked, so you look at it first.
- **Vice tools.** LogVice and TrackVice are one click away, with the theme of PolicyVice, and can be downloaded and checked from PolicyVice.
- **Usage data you choose.** Anonymous counts once a day, off until you turn it on. Settings shows the exact message first.
- **Your look.** An optional new layout with a sidebar, a top bar and a command palette, seven themes, from Vice to Terminal, a narrow window that folds the buttons into **More**, and Back and Forward like a browser.
- **Try it without a device.** `PolicyVice.exe --demo` opens a made-up device with typical cases.

<table>
  <tr>
    <td><img src="docs/images/policyvice-settings.png" alt="The Settings tab with an Intune profile column and a conflict selected"></td>
    <td><img src="docs/images/policyvice-profiles.png" alt="The Intune profiles tab with an error and a conflict first"></td>
  </tr>
  <tr>
    <td align="center">Every setting, and the Intune profile that set it</td>
    <td align="center">The Intune profiles of the device, problems first</td>
  </tr>
  <tr>
    <td><img src="docs/images/policyvice-device.png" alt="The Device tab with the Intune details of the device"></td>
    <td><img src="docs/images/policyvice-lookup.png" alt="Look up a setting with the catalog entry and what this device has"></td>
  </tr>
  <tr>
    <td align="center">The device, locally and in Intune</td>
    <td align="center">Look up a setting</td>
  </tr>
  <tr>
    <td><img src="docs/images/policyvice-palette.png" alt="The Ctrl+K box with actions, Settings pages, catalog entries and settings on the device"></td>
    <td><img src="docs/images/policyvice-settings-updates.png" alt="Settings, Updates, with Check now and What's new"></td>
  </tr>
  <tr>
    <td align="center">Search, jump or act (Ctrl+K)</td>
    <td align="center">Settings > Updates, with What's new</td>
  </tr>
</table>

## What's new in 3.1.1

- **The same version card as in every Vice app.** The Start page, in both layouts, shows "Installed: <version> (MSI or exe), <build date>" and the answer of the update check, with **Check now** always on the card. The words are the same in every tool.
- **A check right after the window opens**, also when an earlier check was recent, and then every 6 hours. **Check now** on the card works also when Check for updates is turned off in Settings. The policy `DisableUpdateCheck` and the quiet places (SYSTEM, Windows PE, setup, task sequence) still stop it.
- **With the policy `DisableUpdateInstall`** the card says the version is ready and that updates are managed by your organization, with **What's new** and no **Update**.
- **For pictures:** `--update uptodate`, `available`, `noinstall`, `checking`, `failed`, `off` or `managed`.

## What's new in 3.1

- **[The version on the Start page](#updates)**: a card at the top of the Overview and of Home with the installed version, the build date, MSI or exe, and the answer of the update check.
- **A check every time PolicyVice opens**, right after the window is shown and in the background, and every 6 hours while it is open. **Update** looks up the latest release again before it installs.

![The version card on the Start page: Up to date](docs/images/policyvice-version-uptodate.png)

The full list is in [CHANGELOG.md](CHANGELOG.md). What came with 3.1.0 and 3.0 is below.

## What's new in 3.0

PolicyVice 3.0 follows LogVice 3.0 and TrackVice 3.0. The classic layout is still the default and works as before. The full list is in [CHANGELOG.md](CHANGELOG.md).

- **[A new layout](#the-new-layout)**, if you want it: a sidebar with Home, Policies, Intune, Events, This PC, Devices and Reports, a top bar with Back and Forward, a source and a time range, and a Settings page in the window. Switch with one click, no restart. A policy can fix the layout.
- **[Home and Reports](#the-new-layout)**: Home is the Overview in the new frame, and Reports has a card for each export.
- **[Collect diagnostics](#collect-diagnostics)**: one zip with the snapshot, the device report, the MDM event logs, the Intune logs and `dsregcmd /status`.
- **[Updates](#updates)**: the version and the answer of the check on the Start page, one window that shows each step, release notes read properly, **What's new** once after an update, and safer downloads.
- **[Usage data](#usage-data)**: anonymous, once a day, off until you turn it on. [PRIVACY.md](PRIVACY.md) says what is sent and what never is.
- **[Vice tools](#vice-tools)**: LogVice and TrackVice, with the theme of PolicyVice.
- **[Settings](#settings)**: Appearance, a list of what you changed, Reset for each setting, a Settings file to move settings to another PC, and a **Locked by policy** tag.
- **[A lost connection](#when-the-connection-is-lost)** is said in one line with Retry, not shown as an empty page.
- **[Command line](#command-line)**: `--layout`, `--fold`, `--range`, `--scale` and `--offline`. `/snapshot` is unchanged, so TrackVice keeps working.
- **Smaller changes**: scroll bars in the colours of the theme, readable selected rows, a better narrow window, names for screen readers, and fixes in the Intune log reader.

![PolicyVice in the new layout: Home with the version card and what needs attention](docs/images/policyvice-new-home.png)

## Download

Get the latest version from [Releases](../../releases). See the [code signing policy](CODE_SIGNING.md) for how releases are built and signed. Pick the package that suits you:

| Package | Use it when |
|---|---|
| `PolicyVice.msi` | You deploy to many PCs with Intune or ConfigMgr. Installs per machine and adds a Start menu shortcut |
| `PolicyVice.exe` | You want a portable tool on a USB stick, a share or a jump server. No install needed |
| `SHA256SUMS.txt` | Checksums of the exe and MSI, to check a download |

Every release is built by [GitHub Actions](../../actions/workflows/build.yml) from the source in this repository, not on a private PC. Check that a file you downloaded is exactly what GitHub built:

```powershell
Get-FileHash .\PolicyVice.msi -Algorithm SHA256     # compare with SHA256SUMS.txt
gh attestation verify .\PolicyVice.msi -R Baldissera88/PolicyVice
```

The files are not code signed, so SmartScreen warns on the first start.

## Requirements

- Windows 10, Windows 11 or Windows Server 2016 or later, with .NET Framework 4.5 or later. Every supported Windows has it, and nothing extra is installed.
- Run PolicyVice as administrator to read every key and Resultant Set of Policy. Without administrator rights it still works, but more owners show as Unknown.
- For the Intune parts: a work account that can read Intune, and an app that is allowed to ask for the four permissions below. Without a sign-in everything else works.

## Deploy with Intune or ConfigMgr

The MSI installs per machine, needs no restart and upgrades any earlier version in place. It closes a running PolicyVice first.

| Setting | Value |
|---|---|
| Install command | `msiexec /i PolicyVice.msi /qn` |
| Uninstall command | `msiexec /x {7B9BB6A1-3B1D-4737-AE4D-3935C5A99313} /qn` |
| Detection | MSI product code `{7B9BB6A1-3B1D-4737-AE4D-3935C5A99313}` (version 3.1.1) |
| Upgrade code | `{3C84D289-D136-4103-B7CB-9E978F088172}` (the same for every version) |
| Install context | System |

Each new version has a new product code, in the release notes. Add it as a new app that supersedes the earlier one.

Use the administrative template in [`policy/`](policy) to set the rules for everyone: import `PolicyVice.admx` and `en-US/PolicyVice.adml` in Intune under **Devices > Configuration > Import ADMX**, or copy them to the Group Policy central store. The template is revision 1.1 and needs PolicyVice 3.0.0 for `DisableUsageData` and `Layout`. The policies set these values under `HKLM\SOFTWARE\Policies\PolicyVice`:

| Value | Type and data | Effect |
|---|---|---|
| `DisableUpdateCheck` | DWORD, `1` | No update check, no Update button, and no install. The version card says the updates are managed by your organization |
| `DisableUpdateInstall` | DWORD, `1` | The check still runs, but there is no Install button. The card says a version is ready and that installing is off, and has no Update button |
| `DisableSignIn` | DWORD, `1` | No sign-in to Intune: no account button, no names, profiles or Intune device details from Graph, and saved Intune data is not shown |
| `StaySignedIn` | DWORD, `0` | Keeping the sign-in on the PC is not allowed, and a saved sign-in is removed. Not set: the user chooses |
| `ClientId` | String | The app (client) ID used for sign-in, for tenants with their own app registration. It wins over Settings |
| `SignInMethod` | String, `Browser` or `DeviceCode` | How users sign in. It wins over Settings. With `Browser`, the sign-in window still offers a code when the browser cannot sign in. With `DeviceCode`, it offers no browser. Not set: the user chooses, and the browser is the default |
| `DisableHistory` | DWORD, `1` | Reads are not saved, and there is no Since last time |
| `DisableUsageData` | DWORD, `1` | Usage data is off: no question, no setting, nothing counted or sent. There is no policy that turns it on |
| `Layout` | String, `Classic` or `New` | The layout of the window. It hides every switch and ignores `--layout`. Not set: the user chooses, and Classic is the default |

**Settings > Names and sign-in** shows each value that is set, as set by your organization, and every setting that a policy fixes says **Locked by policy**.

## What it shows

| Tab | Contents |
|---|---|
| Overview | The version card with the update check, the answer in one line, the counts, what needs a look, since last time, the changes of the last 7 days, Intune profiles with problems, the device, recent MDM errors, and a prompt to sign in |
| Devices | Every device in Intune, after sign-in: compliance, last check-in, join type and problems. Select one to see its profiles, compliance policies, apps, remediations and hardware, with Open full picture over the network, Open in Intune, Copy for ticket and Export |
| Settings | Every MDM setting and every value under `SOFTWARE\Policies`, with value and meaning, source, scope, Intune profile and findings |
| Intune profiles | The Intune profiles that apply to this device, with kind, state, last report and how many of their settings PolicyVice found here. Shown after sign-in, or from what was saved |
| Intune apps and scripts | Win32 apps, platform scripts and remediations from the Intune Management Extension, failed ones first |
| MDM events | Errors and warnings from the DeviceManagement Admin channel, parsed into CSP URI and result |
| Device | Join type, tenant, Entra device ID, Intune device ID, last sync, MDM URLs, Configuration Manager client and co-management, and the Intune details of the device |
| Enrollments | MDM enrollments first: provider, user, type, state and enrollment ID. The enrollments Windows keeps for itself come after them, in their own group |
| ADMX | ADMX files ingested through MDM, such as OneDrive and Office |
| Changes | The watch log, or the result of a comparison, with provider GUIDs shown as names |
| Policy registry | A raw view of every value under `SOFTWARE\Policies` |
| Access denied | Keys that could not be read |

Select a setting to see where it comes from: the value and what it means, the CSP URI, the registry path, every provider or GPO that sets it and which one wins, the Intune profiles that set it, its Group Policy counterpart, the findings and the description.

Names, value meanings, descriptions and Group Policy counterparts come from Microsoft's Policy CSP documentation, which is built into PolicyVice for about 3,100 settings, and from the ADMX files on the device.

**Alt+Left** and **Alt+Right**, and the mouse's back and forward buttons, go between the tabs and settings you looked at, like a browser.

## The new layout

PolicyVice has a second layout beside the classic one. The classic layout is the default and stays as it is. The new layout puts the 12 tabs in a sidebar with seven pages, and adds a top bar, so the window reads like LogVice 3.0 and TrackVice 3.0. It shows the same views with the same selections and filters, and a switch reads nothing again.

![The new layout: the Policies page with the Settings tab](docs/images/policyvice-new-policies.png)

**How to switch.** Any one of these works, and PolicyVice remembers it:

- **Try the new layout** at the top right of the Overview.
- **Try the new layout** in the Help menu.
- Settings > Appearance > **Use the new layout**.
- Ctrl+K, then type "layout".
- For one run: `PolicyVice.exe --layout new`.

In the new layout the same places say **Switch to the classic layout**. An administrator can fix the layout for everyone with the `Layout` policy (`Classic` or `New`, see [Deploy with Intune or ConfigMgr](#deploy-with-intune-or-configmgr)). It hides every switch and ignores `--layout`.

| Page | Tabs on it |
|---|---|
| Home | Overview: what needs attention, the counts, since last time, the changes of the last 7 days, the device |
| Policies | Settings, Policy registry, ADMX, Access denied |
| Intune | Intune profiles, Intune apps and scripts, Enrollments |
| Events | MDM events, Changes |
| This PC | Device. When you read another PC over the network, this page has its name |
| Devices | Every device in Intune |
| Reports | A card for each export: Device report, HTML report, Settings as CSV, Snapshot, Copy for ticket and Collect diagnostics |
| Vice tools | LogVice and TrackVice |
| Settings, Help | Settings as a page of the window, and the Help menu |

The tabs of a page are a strip under the page head. A badge on a page counts the problems on it.

![The Intune page with its three tabs](docs/images/policyvice-new-intune.png)

![The Devices page with a device that has problems](docs/images/policyvice-new-devices.png)

**The top bar** has Back and Forward, the search box (Ctrl+K), the source and the time range. The source says where the data comes from: this PC, a PC over the network, a snapshot file or the demo, and has **Read this PC again**, **Connect to a PC...** and **Open a snapshot...**. The time range (24 hours, 3, 7, 30 or 90 days) sets how far back Home, Events and Changes look. When it is wider than the days that were read, the page says "Read 7 days" and points to Settings, where the days of events can be raised. **Settings > Appearance** sets the range that pages start with.

**The sidebar** folds to icons with **Fold to icons** or Ctrl+B, and folds by itself when the window is narrower than 1000 pixels. `--fold` starts with it folded.

![The new layout with the sidebar folded to icons](docs/images/policyvice-new-folded.png)

**Settings** opens as a page of the window. Changes apply at once, and Back leaves it.

![Settings as a page of the new layout](docs/images/policyvice-new-settings.png)

**Reports** has no data of its own: each card calls the export that the classic window has, and a card that cannot work says why, for example when a PC over the network or a snapshot file is shown.

![The Reports page](docs/images/policyvice-new-reports.png)

**The palette** (Ctrl+K or Ctrl+P, in both layouts) finds settings on the device, Intune profiles, apps and scripts, MDM events, the catalog, pages, Settings pages and actions, including the layout switch, Collect diagnostics and the Vice tools.

![The palette in the new layout](docs/images/policyvice-new-palette.png)

![The new layout in a narrow window, folded by itself](docs/images/policyvice-new-narrow.png)

On a screen with 125 % scaling, everything grows with it:

![The new layout at 125 % scale](docs/images/policyvice-new-scale.png)

## Findings

| Finding | Meaning |
|---|---|
| **Conflict** | MDM and Group Policy both configure the same setting. PolicyVice matches them through the ADMX policy or the documented registry value, and says what Microsoft documents about which one wins (`MDMWinsOverGP`, `IgnoreWindowsUpdateGroupPolicies`). |
| **Error** | The DeviceManagement event log has a failure for this CSP URI in the last 7 days. |
| **Orphan** | The value is in `PolicyManager\current`, but no MDM provider sent it. A removed profile or enrollment may have left it behind. |
| **Unmanaged** | A value under the policy keys that no GPO, no MDM setting and none of the owner rules below claims. It is often tattooed, or written by a script or an app. The detail may say "maybe" and name a likely writer. |
| **Set twice** | Two Intune profiles set the same setting. PolicyVice says when their values differ. It needs the Intune sign-in. |
| **Overlap** | A hint, not counted: a GPO sets something in an area that MDM also configures, such as Windows Update, but not the same setting. |

Click a count at the top to filter on it.

### Who wrote a value

Many values under `SOFTWARE\Policies` and `CurrentVersion\Policies` are not mistakes: Windows, Defender, BitLocker, Office, Configuration Manager and some installers write there too. PolicyVice gives a value an owner in the **Source** column when the evidence is good:

| Source | What it is |
|---|---|
| Defender for Endpoint | The onboarding key under `Windows Advanced Threat Protection` |
| MDM (CSP) | Defender `Policy Manager` values, and BitLocker values when an MDM BitLocker setting exists |
| Microsoft 365 Apps | `Office\16.0\Common\OfficeUpdate` |
| Office cloud policy | `Cloud\Office`, in HKLM and HKCU |
| Configuration Manager | The update point values under `WindowsUpdate`, when the Configuration Manager client is installed |
| Windows default | A User Account Control value that equals the documented default |

Edge, Google and Adobe values stay Unmanaged with a "maybe" hint, because the registry does not say who wrote them. A value that an ingested ADMX file defines, when no MDM setting uses it now, says it was left by a removed Intune setting. An Orphan names the provider that is no longer an enrollment ("removed enrollment 5c2e9a71"). Each rule, with its source and how sure it is, is in [docs/research/owners.md](docs/research/owners.md).

## Sign in to Intune

The device cannot say which Intune profile set a setting, or what Intune thinks of the device. Intune knows. Press **Sign in** in the header, and PolicyVice reads this from Microsoft Graph in the background, while you keep working:

- the Intune device that is this computer, and its details
- the configuration profiles that apply to it and their state
- the settings of those profiles, so each can be matched to a setting on the device
- the names of apps, platform scripts and remediations

By default it signs in **through your browser**. PolicyVice opens the Microsoft sign-in page in your default browser, you sign in there, and the browser comes back to this PC on `http://localhost` with a one-time code, which PolicyVice trades for the sign-in (authorization code flow with PKCE). The listener is on this PC only, and it closes as soon as the answer comes, or after 3 minutes, or when you press Cancel. On a PC that is joined to Microsoft Entra ID (or hybrid joined), with Microsoft Edge, this is single sign-on: the browser uses the PC's own sign-in, so it is usually one click and no code. Your own multi-factor prompt and Conditional Access apply as always. PolicyVice never sees your password.

**Use another account** in the sign-in window asks the browser to show the account picker. **Sign in with a code instead** is always in the window: PolicyVice shows a code, you open the page it names and enter it there (the device code flow). PolicyVice switches to the code by itself, and says so, when the browser cannot be started or the PC will not let it listen on `localhost`. Choose the default in **Settings > Names and sign-in > Sign in with**, or for everyone with the `SignInMethod` policy.

The sign-in asks for four **delegated, read-only** permissions. Nothing is written to Intune.

| Permission | What PolicyVice reads with it |
|---|---|
| `DeviceManagementManagedDevices.Read.All` | The managed device and the state of its profiles |
| `DeviceManagementConfiguration.Read.All` | Configuration profiles, their settings and the report for the device |
| `DeviceManagementApps.Read.All` | Names of apps |
| `DeviceManagementScripts.Read.All` | Names of platform scripts and remediations |

Delegated means PolicyVice can only read what the signed-in account may read. The account needs a role that can read Intune, such as Intune read-only operator, and the app needs consent for the four permissions, once for the tenant or for you. When consent is missing, the sign-in says so, and an administrator can approve it.

PolicyVice uses the Microsoft Graph Command Line Tools app by default. A tenant with its own app registration can write its client ID in **Settings > Names and sign-in**, or set it for everyone with the `ClientId` policy. Tenants that block device code sign-in with Conditional Access can use the browser sign-in, which is the default.

**Your own app registration and the browser.** For the browser sign-in the app registration needs the redirect address `http://localhost` (no port) under **Authentication > Mobile and desktop applications**, and **Allow public client flows** turned on. Without it Entra ID answers `AADSTS50011` (redirect address mismatch) in the browser, and PolicyVice cannot see that page: it waits, then says so. Add the address, or sign in with a code. The Microsoft Graph Command Line Tools app already has it.

**The account menu.** When you are signed in, the header button shows your name. It has **Stay signed in**, **Get names and profiles now** and **Sign out**.

**Stay signed in.** It is off by default. When it is on, PolicyVice keeps the sign-in on this PC, encrypted for your Windows user with DPAPI, and signs in by itself at the next start. Another Windows user, or another PC, cannot use the file. **Sign out** removes it. An administrator can forbid it with the `StaySignedIn` policy, and can turn off the whole sign-in with `DisableSignIn`.

Without the sign-in, PolicyVice shows what it last saved for the tenant, marked as saved, or nothing for the Intune parts.

![Before sign-in, the Intune profiles tab asks you to sign in](docs/images/policyvice-signedout.png)

![The account menu](docs/images/policyvice-account.png)

## Devices

The **Devices** tab lists the devices of your tenant, from Microsoft Graph, after you sign in. It shows the name, the user, the operating system, compliance, the last check-in, the join type and how many problems Intune reports. Devices with problems come first. Search matches name, user and serial number. In a big tenant, search asks Intune for names that start with what you type.

![The Devices tab with a device that has problems](docs/images/policyvice-devices.png)

Select a device and PolicyVice reads its details in the background: the profiles and their errors and conflicts, the compliance policies, the apps, the remediations, the platform scripts, the hardware and, if you turned it on, its groups. The first lines say in plain words what is wrong. Anything it could not read is listed under **Not read**, with the reason, and is never shown as zero.

| Button | What it does |
|---|---|
| Open full picture over the network | Connects to the PC (see below) and shows all the tabs for it, as if you were on it. It needs the PC to be on and reachable |
| Open in Intune | Opens the device in the Intune admin center in your browser |
| Copy for ticket | A short text with the problems of the device, with no IDs |
| Export | The device as a snapshot, an HTML report or a CSV file |

**What it needs.** The sign-in to Intune, with the permission `DeviceManagementManagedDevices.Read.All` and the others that the sign-in already asks for (see [Sign in to Intune](#sign-in-to-intune)), and an account with a role that can read Intune, such as Intune read-only operator. Nothing else.

**Groups of a device (optional).** The groups that a device is in need two more read permissions, `Device.Read.All` and `GroupMember.Read.All`. They are off by default, and are asked for only when you turn on **Settings > Names and sign-in > Groups of a device** and sign in again. Without them everything else works, and the groups say they were not read.

The list is saved for the tenant in `%LOCALAPPDATA%\PolicyVice\IntuneDevices-<tenant>.json` and shown, marked as saved, before you sign in. **Forget** removes it with the other saved Intune data.

## Connect over the network

**Connect to a PC...** is in the header (under **More** in a narrow window), in Ctrl+K and on the Devices tab. Type a name such as `CONTOSO-PC042` or `CONTOSO-PC042.contoso.com`, and press **Connect**. PolicyVice shows each step, with **Cancel**, and then opens the PC in the same window. A bar at the top says "CONTOSO-PC042 over the network", with **Back to this PC** and **Disconnect**.

![The Connect to a PC dialog](docs/images/policyvice-connect.png)

![When the Remote Registry service is stopped, PolicyVice says so and offers to start it](docs/images/policyvice-connect-error.png)

![A PC read over the network](docs/images/policyvice-remote.png)

It reads the same things as for this PC: the MDM and policy registry through WMI (`StdRegProv`), Group Policy results through WMI, the MDM events through Remote Event Log Management, and the names of apps and scripts from the Intune logs over file sharing. Group Policy and the MDM events can be turned off in the dialog for a faster read. If one part fails, the others still show, and the failure is written down.

**What it needs on the other PC, and on the way to it:**

- **Administrator rights.** The account you run PolicyVice with must be an administrator on that PC. Or turn on **Use another account** in the dialog and type `DOMAIN\user` or a user principal name and its password. They are kept in memory for that connection only and never saved.
- **Firewall rules.** On that PC: *Windows Management Instrumentation (WMI-In)*, *Remote Event Log Management* and, for the names of apps and scripts and the Remote Registry service, *File and Printer Sharing* (SMB, port 445). In practice: ports 135, the dynamic RPC ports and 445 must be open from your PC.
- **A path to the PC.** The PC must be on and answer by name. Over VPN, the VPN must be up and the name must resolve. An Entra joined PC that is not on the company network is usually not reachable this way: use the Devices tab for what Intune says instead.
- **Remote Registry.** WMI is used first. If it is blocked and the Remote Registry service on that PC is stopped, PolicyVice says so and offers to start it. **It starts it only when you press the button.** If the service is disabled it sets it to Manual first. When you disconnect, go back to this PC or close PolicyVice, it puts the service back as it was. If PolicyVice is closed in a way that skips this, the next start restores it before anything else. This is the only thing PolicyVice ever changes on another PC.

Errors are written as sentences that say what to do, such as "Its firewall blocks remote administration" or "Access is denied. The account is not an administrator on that PC", not as error codes.

**What is off over the network.** Watch (it follows this PC's registry), Sync (it starts this PC's task), the admin banner and Open in LogVice. Each is greyed out with the reason in the bar and in Ctrl+K. Snapshots, Compare, Copy for ticket and the exports work, and a snapshot says in its header that it was read over the network, from which PC, and how. A remote read never replaces what is saved for this PC.

On the command line, `PolicyVice.exe /computer CONTOSO-PC042` opens the window on that PC. With `/snapshot`, `/report` or `/csv` no window opens, and the file is written for that PC.

## What is saved where

| What | Where | Removed by |
|---|---|---|
| Your settings | `HKEY_CURRENT_USER\Software\PolicyVice` | Reset on each Settings page |
| Names of apps, scripts and remediations | `%LOCALAPPDATA%\PolicyVice\IntuneNames-<tenant>.tsv` | Settings > Names and sign-in > Forget |
| Intune profiles and device, as last read | `%LOCALAPPDATA%\PolicyVice\IntuneProfiles-<tenant>.json` | The same Forget |
| The list of Intune devices, as last read | `%LOCALAPPDATA%\PolicyVice\IntuneDevices-<tenant>.json` | The same Forget |
| The saved sign-in, only with Stay signed in | `%LOCALAPPDATA%\PolicyVice\account-<tenant>.bin`, encrypted with DPAPI | Sign out, or the same Forget |
| History of reads | `%LOCALAPPDATA%\PolicyVice\History\*.json.gz`, 30 days and at most 200 files | Settings > Data and privacy > Clear |
| The choice about usage data, the install ID and the counts waiting to be sent | `HKEY_CURRENT_USER\Software\PolicyVice` | Turning off Share usage data removes the ID and the counts |
| A downloaded update, until it is installed | `%LOCALAPPDATA%\PolicyVice\Updates` | PolicyVice, at the next start |
| LogVice or TrackVice that you downloaded with Get | `%LOCALAPPDATA%\PolicyVice\LogVice` or `...\TrackVice` when only the exe is kept. Settings > Vice tools says which way it will take | You |
| Collect diagnostics, while it runs | A private folder in `%TEMP%` | PolicyVice, when you close the window |
| Files you save | Where you choose: snapshots, reports, CSV files, the Settings file and the diagnostics zip | You |

The sign-in itself, the access token and the code, are only in memory, unless you turn on Stay signed in. **Settings > Data and privacy** lists these places and has buttons to open them.

PolicyVice talks to Microsoft (when you sign in, and what it reads is only used on this PC), to GitHub (the update check, the Vice tools you choose to download, and the pages of Help that you choose to open) and, only if you turn it on, to Azure Application Insights with [usage data](#usage-data). The [privacy policy](PRIVACY.md) lists each of them.

## Intune profiles

After the sign-in, the **Intune profiles** tab lists the profiles that apply to this device. Each line has the name, the kind (settings catalog, endpoint security, template, custom or administrative template), the state, the time of the last report and how many of its settings PolicyVice found on this device. Profiles with an error or a conflict come first. Search by words, filter by kind, or show only profiles with problems.

![The Intune profiles tab](docs/images/policyvice-profiles.png)

Select a profile to see its details and its settings on this device. **Show its settings** (or a double-click) filters the Settings tab to them, and a chip above the list stops the filter.

How a profile is matched to a setting:

- A **settings catalog** or **endpoint security** setting is matched on its name, such as `device_vendor_msft_policy_config_defender_allowrealtimemonitoring`, with the scope.
- A **custom** profile is matched on its OMA-URI, ignoring case and the `./Device`, `./User` and `./Vendor` forms.
- An **administrative template** is matched when PolicyVice can map it to the ADMX setting.
- **Template** profiles, and some endpoint security policies, are listed but have no settings on this device that PolicyVice can match. That is shown, not hidden.
- A state that Microsoft does not document is shown as `Status <number>`, not guessed.

When two profiles set the same setting, the setting gets the finding **Set twice**, and the detail says if their values differ.

## Since last time

After a complete read of this device in the window, PolicyVice saves a compressed snapshot in `%LOCALAPPDATA%\PolicyVice\History`, unless nothing changed since the last one. The Overview compares with the newest read saved before this start, never with a read from the same run, and says what was added, removed or changed, and since when. A setting whose value is the same but whose source changed is listed only when one manager took over from another (for example Group Policy to Intune), or a managed setting became Unmanaged. Names and profiles that arrive after sign-in are not changes. **Open in Changes** shows them on the Changes tab. A small chart shows the changes of the last 7 days. Files older than 30 days are removed, and there are at most 200. Reads that failed half-way, reads from the command line, the demo and screenshots are not saved. Turn it off in **Settings > Data and privacy**, or with the `DisableHistory` policy.

## Search, jump or act

**Ctrl+K** opens one box. Type a few letters to find a setting on this device, an Intune profile, an app or script, an MDM event, a catalog setting, a tab, a Settings page or an action (Refresh, Sync, Sign in, Copy for ticket, Export, and more). Up and Down move, **Enter** does it and **Esc** closes. A catalog entry opens Look up a setting.

![The Ctrl+K box](docs/images/policyvice-palette.png)

## Look up a setting

**Help > Look up a setting**, or a catalog entry in the Ctrl+K box. Type a name such as `AllowRealtimeMonitoring`, a Group Policy name such as *Turn off real-time protection*, part of a CSP URI or a word from the description. The best match is shown in full, with its values, the Group Policy counterpart and the CSP URI. It says whether this device has the setting, with its value and source, and **Show on the Settings tab** opens it. It works without a device and without a sign-in.

![Look up a setting](docs/images/policyvice-lookup.png)

## Copy for ticket

**Copy for ticket** on a setting (the button, or right-click) puts a short text on the clipboard: the name, the value and what it means, the CSP URI, the registry path, where it comes from, the Intune profiles, the Group Policy setting, the findings and the recent errors for it. **Export > Copy for ticket (this device)** does the same for the device: the device, the counts, the findings, the failed apps and scripts and the profiles with problems. It has no tenant ID, device ID or user name, so it is fine to paste in a mail.

## Names instead of IDs

PolicyVice shows names wherever Windows stores an ID or a code: user names instead of SIDs and Intune user object IDs, the provider and user instead of enrollment GUIDs (in the Orphans, the details, the Changes tab, the events and the Access denied list), readable areas, and ADMX-backed values in words. Value names that start with a type letter, such as `tWhiteList`, read as "White List".

Win32 app names come from the Intune Management Extension logs. Platform scripts and remediations have no name on the device, so sign in, or press **Get names from Intune** on the Intune apps and scripts tab. PolicyVice reads every app type and every page of each list, matches IDs in any case and form, and asks one by one for an ID that is still missing. When Intune says the object does not exist, the row shows **Deleted in Intune** and the short ID, and PolicyVice remembers that for 30 days per tenant. The names are saved per tenant, so they show next time without signing in. Every view, the ticket text and the reports use the same names, and all of them update when the names arrive.

When Intune is busy (429 or 503), PolicyVice waits the time Intune names, for at most about a minute per call, and reads one thing at a time. The status bar says "Intune is busy (too many requests)" in one sentence, with a **Details** link. See [docs/research/graph-names.md](docs/research/graph-names.md).

![Intune apps and scripts with a failed platform script](docs/images/policyvice-intune.png)

## Device report

**Export > Device report** makes one clean page to attach to a ticket or hand over: the answer first, the key figures, the findings, the Intune profiles with problems, the failed apps and scripts, and the settings by area. It is saved as HTML and, when Microsoft Edge is on the PC, also as PDF (`msedge --headless --print-to-pdf`). IDs, links and e-mail addresses are masked as in Copy for ticket. The page holds no script and loads nothing from the network.

## Watch and compare

**Watch** follows `PolicyManager\current` and the `Policies` keys while PolicyVice is open. Every time they change, it reads the device again and records what was added, removed or changed, together with the MDM events from two minutes around it. This catches policy that disappears, such as keys wiped by another tool.

**Snapshot** saves the whole state as a JSON file, with the Intune profiles that were read. **Compare** compares the device with a saved snapshot, or two snapshots with each other, for example before and after a change, or a working device against a broken one. Snapshots from 0.3.x still open.

## Sync

**Sync** starts an MDM sync with Intune by running Windows' own sync task for each Intune enrollment, the same as **Sync** under *Access work or school*. It needs administrator rights. Turn on *Watch after Sync* in **Settings > Reading** to record what the sync changed.

## Vice tools

PolicyVice works with two other Vice apps. **LogVice** shows the logs behind a setting or an error, and **TrackVice** follows installations and Autopilot. Both are one click away from the sidebar (Vice tools), from the LogVice button in the header and from **Settings > Vice tools**, which shows each version, or "not on this PC yet".

- **Open in LogVice.** The **LogVice** button opens the MDM event logs, the Intune Management Extension log, Group Policy events or Entra ID events in LogVice. The Intune tab opens the IME logs, and the MDM events tab opens the DeviceManagement channel. With LogVice 2 or later, PolicyVice also gives the time and the text to find, and the theme.
- **Open TrackVice.** It starts TrackVice with the theme of PolicyVice. TrackVice opens snapshots of PolicyVice too, and runs `PolicyVice.exe /snapshot` on a device (see [Command line](#command-line)).
- **Where they are found.** From the MSI install, from `App Paths`, or next to `PolicyVice.exe`. If a tool is somewhere else, choose **Locate** in the LogVice menu, or **Browse** in Settings > Vice tools, once.
- **Get a tool.** When one is missing, **Get** downloads it from its GitHub release after you press it, checks it against `SHA256SUMS.txt` of that release and starts nothing before the check. It only downloads from GitHub's own hosts, and not with `DisableUpdateCheck`, as SYSTEM, in Windows PE, during setup or in a task sequence. It is a download of the app, not usage data.

## Collect diagnostics

**Collect diagnostics** makes one zip of what a helpdesk needs for a policy problem on **this PC**. It is on the Reports page of the new layout, in Ctrl+K and in the LogVice menu of the header.

![Collect diagnostics, finished, with made-up data from the demo](docs/images/policyvice-collect.png)

| In the zip | From |
|---|---|
| `policyvice-snapshot.json` | The read of this PC, as Snapshot saves it |
| The device report and the settings as CSV | The same read |
| `mdm-admin.evtx` and `mdm-operational.evtx` | The MDM event logs, exported with `wevtutil` |
| The Intune Management Extension logs, and `ime-registry.txt` | `%ProgramData%\Microsoft\IntuneManagementExtension\Logs`, and the Win32Apps and SideCarPolicies keys |
| `dsregcmd /status` | The join state, with a 30 second limit |
| The MDM diagnostics cab | `MdmDiagnosticsTool.exe`, with a 2 minute limit |
| `diagnostics-notes.txt` | What ran, what is in, and what failed and why |

Start shows each step and can be cancelled. A part that cannot be read, such as one that needs administrator rights, is left out and named in the notes, and the zip is still made. It is limited to 60 MB and made in a private folder that is deleted when you close the window. Then **Save zip** and **Open in LogVice**.

**The zip is not masked.** It has device names, user names, policy values, registry values and logs as they are, like the MDM pack of TrackVice. Look at it before you send it. PolicyVice sends nothing: you choose where it goes. It is off for a PC over the network and for a snapshot file, and says why. Updates wait while it runs. In the demo, it plays a made-up run and makes no zip.

## Updates

The Start page has a **version card** at the top, in the classic Overview and in Home of the new layout. It says which version is installed, when it was built and whether it is the MSI or the exe, for example "Installed: 3.1.1 (MSI), 17 December 2026". Next to it is the answer of the update check:

| The card says | When | Buttons |
|---|---|---|
| Checking for updates… | A check is running | **Check now** is off until it is done |
| Up to date, checked at 08:41 | The installed version is the latest published release | **Check now** |
| 3.2.0 is ready | A newer release is published | **Update**, **What's new**, **Check now** |
| GitHub could not be reached | No answer, for example without internet | **Check again** |
| Updates are managed by your organization | The policy `DisableUpdateCheck` is on | **Check now** is off |
| Update check is off | The setting Check for updates is off | **Check now** still asks |
| No update check in Windows PE (or SYSTEM, setup, a task sequence), and why | No check is made here | **Check now** is off |

![The version card when a new version is ready](docs/images/policyvice-version-ready.png)

| Checking | GitHub could not be reached | Managed by policy |
|---|---|---|
| ![The version card while it checks](docs/images/policyvice-version-checking.png) | ![The version card when GitHub could not be reached](docs/images/policyvice-version-unreachable.png) | ![The version card when the policy manages updates](docs/images/policyvice-version-managed.png) |

PolicyVice asks GitHub for the latest release **every time it opens**: right after the window is shown, in the background, so the start is not slower. It does this also when the last check was a minute ago. While it stays open it checks again every 6 hours. A release whose files are not attached yet shows as ready; **Update** looks at it again and says when it is still being published. Pre-releases and drafts are not offered. Nothing about you or the device is sent: it is one request for the latest release of `Baldissera88/PolicyVice`, like a browser would make. `PolicyVice.exe /checkupdate` does the same from the command line.

**Update** looks up the latest release again, so a release whose files were attached after it was published still installs, and then shows the release notes and the release page, and **Install** when it can. When the policy `DisableUpdateInstall` is on, the card says the version is ready and that updates are managed by your organization, with **What's new** and no **Update**. **What's new** on the card shows the notes of the release that is ready.

![The update window with made-up release notes](docs/images/policyvice-update.png)

**Update** (on the card, in the banner, and in Settings > Updates) shows the release notes and the release page, and **Install** when it can. Installing is **off** until you turn on *Install updates from PolicyVice* in Settings > Updates, since the MSI needs administrator rights. When it is on, **Install** opens **Updating PolicyVice**, one window that shows each step: downloading, checking, closing PolicyVice, installing and starting again. It downloads the MSI (or `PolicyVice.exe` when this copy was not installed with the MSI) from GitHub's own hosts only, checks it against `SHA256SUMS.txt` of the same release, and checks it again, locked, just before the installer runs. A file that does not match is deleted and not installed.

If an update fails, the window says why, shows where `install.log` is, and has **Retry**, **Show the log** and **Release page**. If PolicyVice is still the old version at the next start, it says so, with the likely cause.

**What's new** shows once after an update: the notes of the versions since the last one this PC showed, with headings, bullets, bold, `code` and links. A new install shows nothing. **Settings > Updates > What's new** shows them again, read from the change log inside the exe, so it works offline.

![What's new in PolicyVice, read from the change log inside the exe](docs/images/policyvice-whatsnew.png)

The card, the banner and the check follow one list of quiet places. PolicyVice checks and installs nothing by itself on the command line (`/checkupdate` is a check you ask for), in Windows PE, as SYSTEM, during Windows setup or the Enrollment Status Page, while a task sequence runs, or while Collect diagnostics runs. To turn it off for everyone, set `DisableUpdateCheck` or `DisableUpdateInstall` (see [Deploy with Intune or ConfigMgr](#deploy-with-intune-or-configmgr)). In a demo and in a screenshot run the card shows a made-up state and asks nobody. The update from 2.3.0 to 3.0.0 still uses the old update window, because the version you have runs it.

## Usage data

PolicyVice is made by one person. Anonymous usage data shows how many people use it, on which versions and Windows builds, and which features matter most, so new versions go where they help. **It is off until you turn it on.**

![The question PolicyVice asks once](docs/images/policyvice-usage-ask.png)

- **Asked once.** About 4 seconds after it opens, PolicyVice asks in a window of its own: **Turn on**, **No thanks** or **What is sent**. Closing the window is the same as No thanks. Change the answer in **Settings > Data and privacy**.
- **What is sent**, once a day: the PolicyVice version, the Windows build and version, the .NET release, the theme, the language of the window, MSI or exe, which features you used and how often, and the type of a crash with the names of PolicyVice's own functions. **Never** the name of a PC, user, tenant or device, a policy name or value, an address, a serial number, a path or a line of a log. A message can only hold names from a fixed list, and every value is cut down to letters, digits and a few signs.
- **See it yourself.** **Settings > Data and privacy > What is sent** shows the next message exactly as it is sent, with Copy the text.

![What is sent: the next message with made-up counts](docs/images/policyvice-usage.png)

- **Where it goes.** Azure Application Insights in the EU, over HTTPS. The address of your PC is not stored. Data is kept for 90 days.
- **The install ID** is a random number made when you turn usage data on. It is made from nothing on the PC, and it is deleted when you turn usage data off.
- **Only the window sends.** The command line, including `/snapshot`, never counts and never sends. Nothing is sent from a screenshot run or the demo, as SYSTEM, in Windows PE, during setup or the Enrollment Status Page, or in a task sequence.
- **For an organization.** The policy `DisableUsageData` = 1 hides the question and the setting and turns it off. `DisableUpdateCheck` does not turn it off, and no policy turns it on.

The [privacy policy](PRIVACY.md) has the same text.

## When the connection is lost

When PolicyVice cannot reach Microsoft Graph for the Intune pages, it says "No connection, showing what was read at 10:42" in a bar, with **Retry**, and shows what it had. It tries again by itself when the network comes back, and does not ask Intune again for a few seconds after a failure. A PC over the network that does not answer is not a lost connection: the bar says it is not reachable, with the reasons the Connect dialog gave. `--offline` shows the bar in a screenshot.

## Command line

```text
PolicyVice.exe                          Open the window
PolicyVice.exe <snapshot.json>          Open a saved snapshot
PolicyVice.exe /snapshot <file.json>    Save a snapshot of this device
PolicyVice.exe /report <file.html>      Save an HTML report of this device
PolicyVice.exe /csv <file.csv>          Save all settings as CSV
PolicyVice.exe /computer <name>         Open the window on another PC, read over the network
PolicyVice.exe /computer <name> /snapshot <file.json>   Also with /report and /csv: save a file for that PC, no window
PolicyVice.exe /diff <a.json> <b.json> [/out <file.html>]
PolicyVice.exe /explain <name> [/out <file.txt>]
PolicyVice.exe /checkupdate             Ask GitHub if there is a newer PolicyVice
/days <n>                               Days of MDM events to read (default 7)
```

These options are for the window. They go with any of the forms that open it:

| Option | What it does |
|---|---|
| `--theme <name>` | Start with a theme for this run: System, Light, Dark, Vice, Terminal, Amber or Synthwave |
| `--layout new` or `--layout classic` | Start with that layout for this run. The `Layout` policy wins over it |
| `--fold` | Start the new layout with the sidebar folded to icons |
| `--range <id>` | Start the new layout with a time range: `24h`, `3d`, `7d`, `30d` or `90d` |
| `--scale <percent>` | For screenshots, with `--shot`: draw the window as Windows does at that scale, for example `--scale 125` |
| `--offline` | For screenshots, with `--shot`: show the lost connection bar |
| `--demo` | Open the window with made-up data (see [Try it without a device](#try-it-without-a-device)) |
| `--timing` | Write how long each step of the start took to `%TEMP%\PolicyVice-start.txt` |

A value that is not valid is ignored. `--shot`, `--page`, `--size`, `--select`, `--tab` and `--signedout` take the screenshots in this README. They are in [docs/RELEASE.md](docs/RELEASE.md).

**TrackVice runs `PolicyVice.exe /snapshot <file>`** on a device, as SYSTEM, and reads exit code 0 or 2 as saved. That is unchanged in 3.0: the command line has no window, no question about usage data, no update check and no usage count.

`/explain` looks a setting up in the built-in catalog, the same as Look up a setting, and writes the text to the file. It exits with 1 when nothing is found. The command line never signs in and never saves history. With `/computer` it reads with the account that runs PolicyVice and prints each step.

The exit code is 0 when done, 1 on an error, and 2 when `/snapshot`, `/report` or `/csv` found conflicts, errors, orphans or unmanaged values. PolicyVice is a Windows app, so PowerShell does not wait for it on its own. Use `Start-Process` with `-Wait`:

```powershell
$p = Start-Process -FilePath "$env:ProgramFiles\PolicyVice\PolicyVice.exe" -ArgumentList '/report', "$env:TEMP\PolicyVice.html" -Wait -PassThru
$p.ExitCode
```

## Keyboard

| Key | Action |
|---|---|
| F5 | Refresh |
| Ctrl+1 to Ctrl+9, Ctrl+0 | Classic layout: go to a tab. Ctrl+1 is the Overview |
| Ctrl+1 to Ctrl+7 | New layout: go to Home, Policies, Intune, Events, This PC, Devices or Reports |
| Ctrl+Tab, Ctrl+PageDown | New layout: the next tab of the page |
| Ctrl+Shift+Tab, Ctrl+PageUp | New layout: the tab before |
| Alt+Home | New layout: go to Home |
| Ctrl+B | New layout: fold the sidebar to icons, or open it |
| Ctrl+F | Classic layout: search settings. New layout: search the page you are on |
| Ctrl+K, Ctrl+P | Search, jump or act, in both layouts |
| Ctrl+S | Save a snapshot |
| Ctrl+E | Export an HTML report |
| Ctrl+C | Copy the selected row |
| Ctrl+, | Settings |
| Alt+Left, Alt+Right | Back and Forward |
| Esc | Close the palette, or clear the search in Settings |
| F1 | About and command line help |

## Settings

**Settings** (Ctrl+,) has subjects on the left and a search: General, Appearance, Reading, Names and sign-in, Updates, Vice tools, Data and privacy, and What you need (the rights each part uses). In the new layout it is a page of the window. A dot marks what you changed.

![Settings by subject](docs/images/policyvice-settings-names.png)

- **Changed** lists every setting that is not at its default, across all subjects.
- **Reset** is on each setting and on each page.
- **Locked by policy** marks a setting that an administrator fixed with a policy. It cannot be changed here.
- **Settings file** (Data and privacy) exports the settings that have a default, and imports them from a file, for example on another PC. The sign-in, the usage data choice and the install ID are never in the file, and a value that a policy fixes is not imported.
- **Appearance** has the theme, the layout, the time range that the pages of the new layout start with, and the sidebar.
- **Updates** has Check now, the version you have, the release page and What's new.
- **Vice tools** shows LogVice and TrackVice, with Get and Locate.
- **Data and privacy** lists what PolicyVice saves and where, has **Share usage data** and **What is sent**, and shows what PolicyVice sends.

![Settings, Updates](docs/images/policyvice-settings-updates.png)

## Themes

Settings shows seven choices as tiles: **System** (follows the Windows app mode), **Light**, **Dark**, **Vice** (the default), and **Terminal**, **Amber** and **Synthwave**. Terminal and Amber have square corners and show counts in a monospace font. They are the same themes as in LogVice and TrackVice, in both layouts. The Theme button steps through them, and `--theme <name>` starts PolicyVice with one for that run only.

<table>
  <tr>
    <td><img src="docs/images/policyvice-light.png" alt="PolicyVice in the Light theme"></td>
    <td><img src="docs/images/policyvice-dark.png" alt="PolicyVice in the Dark theme"></td>
  </tr>
  <tr>
    <td align="center">Light</td>
    <td align="center">Dark</td>
  </tr>
  <tr>
    <td><img src="docs/images/policyvice-terminal.png" alt="PolicyVice in the Terminal theme"></td>
    <td><img src="docs/images/policyvice-synthwave.png" alt="PolicyVice in the Synthwave theme"></td>
  </tr>
  <tr>
    <td align="center">Terminal</td>
    <td align="center">Synthwave</td>
  </tr>
</table>

<table>
  <tr>
    <td><img src="docs/images/policyvice-new-home-light.png" alt="The new layout in the Light theme"></td>
  </tr>
  <tr>
    <td align="center">The new layout in the Light theme</td>
  </tr>
</table>

## A narrow window

When the window is narrow, the buttons fold into **More** and the account button stays in view, so PolicyVice is usable next to another window. In the new layout the sidebar folds to icons by itself.

![PolicyVice in a narrow window](docs/images/policyvice-narrow.png)

## Help

The **Help** button has **Look up a setting**, **Report a problem**, **Suggest a feature**, **Tell the author you use PolicyVice**, PolicyVice on GitHub, the layout switch and About. Report a problem, Suggest a feature and Tell the author open a GitHub issue, a GitHub discussion or an e-mail, filled in with what is on the page. You look it through and send it: these buttons send nothing by themselves, and they are not [usage data](#usage-data). What PolicyVice adds is the version, Windows, what was open and the last errors, with names, tenant IDs, GUIDs, user names, device names and links replaced by `<name>`, `<id>`, `<mac>` and `<link>`.

## Try it without a device

`PolicyVice.exe --demo` opens the window with sample data from a made-up device, CONTOSO-PC042, including conflicts, an orphan, an unmanaged value, failed apps and scripts, eight Intune profiles (with an error, a conflict and a setting that two profiles set), the Intune details of the device, a saved change since last time and changes over 7 days, an app that was deleted in Intune, a throttled read from Intune, a value owned by Configuration Manager, enrollments that Windows keeps for itself, and a simulated change when you press Watch, twelve Intune devices (one with problems in every part) and a PC to connect to: choose **Connect to a PC...** and keep the name. `--layout new` shows it in the new layout. **Collect diagnostics** plays a made-up run and makes no zip, and the demo sends no usage data and checks for no update. **Sign in** works in the demo without a network. The screenshots in this README come from the demo.

## How it works

| Source | Location |
|---|---|
| MDM values | `HKLM\SOFTWARE\Microsoft\PolicyManager\current\device` and `current\<SID>`, with `_WinningProvider` |
| MDM providers | `PolicyManager\providers\<enrollment ID>\default` |
| Enrollments | `HKLM\SOFTWARE\Microsoft\Enrollments` |
| Ingested ADMX | `PolicyManager\AdmxInstalled` and `%ProgramData%\Microsoft\PolicyManager\ADMXIngestion` |
| Policy registry | `SOFTWARE\Policies` and `SOFTWARE\Microsoft\Windows\CurrentVersion\Policies` in HKLM, HKCU, and HKU for MDM users and the signed-in user |
| Group Policy | WMI `root\RSOP\Computer` and `root\RSOP\User\<SID>`, `RSOP_RegistryPolicySetting` and `RSOP_GPO` |
| Intune apps and scripts | `HKLM\SOFTWARE\Microsoft\IntuneManagementExtension`, and app names from the IME logs |
| Device | The Windows join APIs, `CloudDomainJoin`, `Enrollments`, `Provisioning\OMADM` and `SOFTWARE\Microsoft\CCM` |
| Intune profiles and device | Microsoft Graph, after you sign in: the managed device, its configuration report and the settings of each profile |
| Intune devices | Microsoft Graph, after you sign in: the list of managed devices, and for one device its profiles, compliance policies, apps, remediations, hardware and, if turned on, groups |
| Another PC | WMI (`root\default` StdRegProv, `root\RSOP`, `root\cimv2`), the Remote Registry service when needed, Remote Event Log Management and the `C$` share, with the account you choose |
| MDM errors | `Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin` |
| Names and descriptions | The built-in Policy CSP catalog, and the ADMX and ADML files in `%WINDIR%\PolicyDefinitions` and the ingested ADMX |

PolicyVice only reads. Over the network it changes nothing on the other PC, except starting the Remote Registry service when you ask it to and putting it back. It writes nothing to the device except its own settings in `HKEY_CURRENT_USER\Software\PolicyVice`, its own files in `%LOCALAPPDATA%\PolicyVice` (see [What is saved where](#what-is-saved-where)) and the files you save. The one exception is **Sync**, which starts Windows' own sync task when you press it.

Where each location comes from, and what is documented by Microsoft or only observed on devices, is written down in [docs/research](docs/research).


## Known limitations

- The Policy CSP catalog is from Microsoft's documentation as of July 2025. Settings added later get their name from the setting itself, such as `AllowAutoUpdate` shown as Allow Auto Update, and have no value meanings.
- Some Policy CSP settings and their Group Policy counterparts mean the opposite of each other, such as `AllowRealtimeMonitoring` and *Turn off real-time protection*. PolicyVice shows both values but does not judge whether they agree.
- Security settings without a registry value, such as audit policy and user rights, are not matched to Group Policy.
- The Intune profiles come from Microsoft Graph beta endpoints that Microsoft may change. Template profiles and some endpoint security policies have no settings that PolicyVice can match. A profile state that Microsoft does not document is shown as a number. See [docs/research/intune-profiles.md](docs/research/intune-profiles.md).
- Set twice is based on the profiles that Intune reports for this device. A setting that a profile sets through a value PolicyVice cannot compare is reported as set twice, without a statement on the values.
- Owner rules are conservative. A value written by Edge, Chrome, Adobe or an installer still shows as Unmanaged, with a hint. See [docs/research/owners.md](docs/research/owners.md).
- Without a sign-in, app names come from the IME logs, so apps that have not been processed since the logs rolled over show their ID, and scripts and remediations always do.
- Sign-in uses the browser by default. With your own app registration it needs the redirect address `http://localhost`. The code sign-in is the fallback, and tenants that block it with Conditional Access need the browser, or the Intune parts stay empty.
- A PC read over the network needs administrator rights on it, open firewall rules and a path to it. It cannot be read when it is off, when it is only on the internet, or when a firewall blocks WMI, and Group Policy results of a PC that nobody has signed in to may be empty. See [Connect over the network](#connect-over-the-network).
- The Devices tab shows what Intune reports, which can be hours old. A device that was never in the list does not show up, and the groups of a device need two extra permissions.
- Collect diagnostics reads this PC only, and its zip is not masked. Some parts need administrator rights and are left out without them, and the notes in the zip say which.
- The update from 2.3.0 to 3.0.0 uses the old update window, because the version you have runs it. Later updates use the new one.
- Usage data counts features, not people: the install ID is random, and turning usage data off and on again makes a new one.
- Watch only runs while PolicyVice is open.
- The exe and MSI are unsigned. SmartScreen warns on downloaded copies, and AppLocker or WDAC need them signed with your own certificate.

## Build from source

PolicyVice is plain C# 5 and Windows Forms on .NET Framework 4.5, with no NuGet packages, just like LogVice.

**On Windows**, with the compiler that ships with .NET Framework:

```powershell
.\build.ps1          # PolicyVice.exe
.\build.ps1 -Msi     # also PolicyVice.msi, needs WiX Toolset 3
```

**On Linux or macOS**, with Mono and msitools:

```sh
./build.sh           # PolicyVice.exe
./package.sh         # PolicyVice.exe and PolicyVice.msi
./tests/run.sh       # the tests
./release-check.sh   # before a release: versions, change log, pictures and banned words, then build and tests
```

| Path | Contents |
|---|---|
| `src/Model.cs` | Snapshot, settings, findings, enrollments, JSON save and load |
| `src/Sources.cs` | Registry, Resultant Set of Policy and event log readers |
| `src/Admx.cs` | ADMX and ADML catalog for names and registry mapping |
| `src/Collect.cs` | Reads the device and finds conflicts, errors, orphans and unmanaged values |
| `src/Device.cs` | Join state, tenant, MDM and Configuration Manager details |
| `src/Ime.cs` | Win32 apps, platform scripts and remediations from the Intune Management Extension |
| `src/Account.cs`, `src/Graph*.cs` | The Entra sign-in, and the calls to Microsoft Graph |
| `src/IntuneProfiles.cs`, `src/IntuneDevice.cs`, `src/IntuneState.cs` | Intune profiles and device, matching them to settings, and the saved copy |
| `src/History.cs`, `src/Overview*.cs` | Saved reads, and the Overview with its cards |
| `src/Lookup.cs`, `src/Ticket.cs` | Look up a setting and Copy for ticket |
| `src/IntuneDevices.cs`, `src/GraphDevices.cs`, `src/RemoteUi.cs` | The Intune device list and details, the calls to Graph for them, and the rules of the Devices tab and the Connect dialog |
| `src/Remote*.cs` | Reading another PC: target and preflight, WMI and Remote Registry, the Remote Registry start and restore, errors in words |
| `src/Names.cs`, `src/IntuneNames.cs` | User names, provider names, readable areas and values, the saved name cache, and reading names from Intune one by one |
| `src/Owners.cs` | The rules that say who wrote a value under the policy keys |
| `src/CspCatalog.cs`, `src/Enrich.cs` | The Policy CSP catalog, and the names, value meanings and conflicts it gives |
| `src/Diff.cs` | Snapshot comparison and the registry watcher |
| `src/Report.cs`, `src/DeviceReport.cs` | HTML and CSV export, and the device report |
| `src/NetSafety.cs`, `src/SafeIo.cs` | Rules for calls that carry a token, throttling, and safe saving and loading of files |
| `src/Changelog.cs`, `src/Timing.cs` | What's new from the built-in change log, and `--timing` |
| `src/Updater.cs`, `src/Feedback.cs`, `src/Governance.cs` | Updates, Help messages, and the policy values |
| `src/VersionCard.cs`, `src/Ui.VersionCard.cs` | The version card of the Start page, the same files in every Vice tool: the model and texts (no window code), and the card that draws them |
| `src/VersionHost.cs`, `src/Ui.VersionHost.cs` | PolicyVice's side of the card: the updater's answers in its words, what Update installs, the pictures, and the window part |
| `src/ToolGet.cs`, `src/ToolLink.cs`, `src/LogViceLink.cs` | Finds, downloads and opens LogVice and TrackVice |
| `src/ShellModel.cs`, `src/ViewState.cs`, `src/LayoutChoice.cs`, `src/StartExtras.cs` | The pages, keys, time range and layout of the new layout, and the options of the window |
| `src/Usage.cs`, `src/UpdateGate.cs` | Usage data (counts, messages, the store) and the places where PolicyVice stays quiet |
| `src/ReleaseNotes.cs`, `src/Offline.cs`, `src/CollectDiagnostics.cs` | Release notes for What's new, the lost connection, and the plan of Collect diagnostics |
| `src/SettingsPolicy.cs`, `src/SettingsTransfer.cs`, `src/SettingsPageState.cs` | The policies of Settings, the Settings file, and the page state |
| `src/Ui.*.cs` | The window, the shell of the new layout (`Ui.Shell*.cs`, `Ui.V3*.cs`), controls, the Ctrl+K box and themes (the same palettes as LogVice) |
| `src/Demo.cs`, `src/DemoIntune.cs`, `src/DemoDevices.cs`, `src/Ui.Shot.cs` | Sample data for `--demo`, and the screenshot pages |
| `tests/` | Tests for the collector, findings, owners, snapshots, diff, exports, throttling, sign-in, Intune matching, the layout, updates, usage data, the Vice tools, Collect diagnostics and the command line TrackVice uses |
| `policy/` | The administrative template |
| `res/PolicyCsp.tsv.gz` | The Policy CSP catalog, built by `tools/build_csp_catalog.py` (see [docs/research/catalog.md](docs/research/catalog.md)) |
| `art/` | The icon, drawn in the same style as the LogVice icon |

How to report a flaw privately, and what PolicyVice reads and saves, is in [SECURITY.md](SECURITY.md). What PolicyVice sends over the network, and the usage data that you can turn on, is in the [privacy policy](PRIVACY.md), and how releases are signed in the [code signing policy](CODE_SIGNING.md). Releases are described in [docs/RELEASE.md](docs/RELEASE.md), and checked by hand with [docs/TESTING.md](docs/TESTING.md). What may come next is in [ROADMAP.md](ROADMAP.md).

## License

PolicyVice is released under the [MIT license](LICENSE). The built-in Policy CSP catalog is derived from Microsoft's documentation under CC BY 4.0, see [NOTICE](NOTICE).


## Author

Developed by **Daniel L. Baldissera**.
