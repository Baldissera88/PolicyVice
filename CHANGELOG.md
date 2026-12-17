# Changelog

All versions of PolicyVice, newest first.

### At a glance

| Version | Highlights | Upgrade |
|---|---|---|
| **3.1.1** (latest) | The version card is now the same as in every Vice app: the installed version and the update state on the Start page, checked every time PolicyVice opens, with Check now always on the card | Run the MSI, or select Install in the banner when PolicyVice says a new version is out. It replaces every earlier version |
| 3.1.0 | A version card on the Start page, in both layouts, with the installed version and the answer of an update check that runs every time PolicyVice opens | |
| 3.0.0 | An optional new layout with a sidebar, Home, Reports and a command palette, one update window that shows each step, What's new after an update, anonymous usage data that is off until you turn it on, Vice tools, and Collect diagnostics | |
| 2.3.0 | A Devices tab with every device in Intune, and Connect to a PC over the network | |
| 2.2.0 | Sign in with your browser (single sign-on), with a code as the fallback, and the SignInMethod policy | |
| 2.1.1 | Details text scrolls with the page, and long lines in the evidence box wrap | |
| 2.1.0 | Names that stay names, owners of policy values, Ctrl+K search, a new look, the device report, What's new and a security review | |
| 2.0.0 | The Vice look with themes, Intune sign-in with the profile of each setting, Overview, history, lookup, Copy for ticket and administrator policies | |
| 0.3.2 | The MSI installs again (error 2613) | |
| 0.3.1 | The MSI closes a running PolicyVice before it upgrades | |
| 0.3.0 | Friendly names instead of IDs and codes, with an optional read-only sign-in | |
| 0.2.0 | Intune apps and scripts, the Device tab, the Policy CSP catalog, Sync and exact conflict detection | |
| 0.1.0 | First version: settings with their source, findings, Watch, snapshots, compare, reports and the demo | |

![PolicyVice in the new layout](docs/images/policyvice-new-home.png)

## PolicyVice 3.1.1

17 December 2026.

| | |
|---|---|
| Product code | `{7B9BB6A1-3B1D-4737-AE4D-3935C5A99313}` |
| Upgrade code | `{3C84D289-D136-4103-B7CB-9E978F088172}` (unchanged) |
| Files | `PolicyVice.msi`, `PolicyVice.exe`, `SHA256SUMS.txt` |

PolicyVice 3.1.1 makes the version card the same as in every Vice app. The Start page shows the installed version and the update state, and the check runs every time PolicyVice opens.

### Version and updates on the Start page

- The version card on the Start page now uses the same shared part as the other Vice tools, in both layouts: "Installed: <version> (MSI or exe), <build date>" and the answer of the update check, with Check now always on the card.
- The words are the same everywhere: "Checking for updates…", "Up to date, checked at 08:41", "<version> is ready" with Update and What's new, "GitHub could not be reached" with Check again, "Update check is off" and "Updates are managed by your organization".
- PolicyVice checks for updates right after the window opens, also when an earlier check was recent, and then every 6 hours. Only one check runs at a time.
- A release whose files are not attached yet shows as ready. Update looks at the release again, installs it when the files are there, and says so when it is still being published.
- Check now on the card also works when Check for updates is turned off in Settings. The policy DisableUpdateCheck and the quiet places (SYSTEM, Windows PE, setup, task sequence) still stop it.
- With the policy DisableUpdateInstall the card says the version is ready and that updates are managed by your organization, with What's new and no Update.
- New option for pictures: --update uptodate, available, noinstall, checking, failed, off or managed.

## PolicyVice 3.1.0

17 December 2026.

| | |
|---|---|
| Product code | `{8C71157B-43C4-407E-BD6E-49D576C22D9D}` |
| Upgrade code | `{3C84D289-D136-4103-B7CB-9E978F088172}` (unchanged) |
| Files | `PolicyVice.msi`, `PolicyVice.exe`, `SHA256SUMS.txt` |

PolicyVice 3.1.0 shows the installed version on the Start page and checks for a new version every time it opens. The same card is planned for LogVice, TrackVice, PxeVice, NotifyVice and PackVice.

### Version and updates on the Start page

- **A version card** at the top of the Start page, in the classic Overview and in the new Home. It says "Installed: 3.1.0 (MSI), 17 December 2026": the version, the build date and whether this is the MSI or the exe.
- **The answer of the update check, in plain words:** "Checking for updates…", "Up to date, checked at 08:41", "3.2.0 is ready" with **Update** and **What's new**, "GitHub could not be reached" with **Check again**, and "Updates are managed by your organization". A release whose files are not attached yet says "is being published". Where PolicyVice does not check, the card says why. **Check now** is always on the card.
- **A check every time PolicyVice opens.** It starts right after the window is shown, in the background, so the start is not slower. It no longer waits 8 seconds, and it is not skipped when an earlier check was recent. While PolicyVice is open it still checks every 6 hours.
- **Update looks up the latest release again** before it opens the update window, so a release whose files were attached after it was published installs.
- **What's new** on the card shows the notes of the release that is ready.
- **The same rules as before.** Only published releases are offered, `DisableUpdateCheck` and `DisableUpdateInstall` are honoured, and nothing is checked on the command line, in demo and screenshot runs, as SYSTEM, in Windows PE, during Windows setup or in a task sequence. Nothing about you or the PC is sent.
- **Screenshots and the demo** show a made-up state and never ask GitHub. `--page version-checking`, `version-uptodate`, `version-ready`, `version-unreachable`, `version-publishing`, `version-managed` and `version-off` take a picture of each state; add `--layout new` for Home.

### Other changes

- The card is two files, `VersionStatus.cs` (the states, the texts and the decisions, without any window code) and `Ui.VersionCard.cs`, so it can be copied to the other Vice apps.
- Tests for each state, each text, each button, and for the rule that an earlier check does not stop the next one.
- The text of **Settings > Updates > Check for updates** and `PRIVACY.md` say that the check runs every time PolicyVice opens.

## PolicyVice 3.0.0

15 December 2026.

| | |
|---|---|
| Product code | `{CD887868-C188-4C5B-92A9-EF36958E8105}` |
| Upgrade code | `{3C84D289-D136-4103-B7CB-9E978F088172}` (unchanged) |
| Files | `PolicyVice.msi`, `PolicyVice.exe`, `SHA256SUMS.txt` |

PolicyVice 3.0.0 has an optional new layout with a sidebar and a command palette, a new way to update, anonymous usage data that is off until you turn it on, and Collect diagnostics. It follows the layout and the updates of LogVice 3.0.0 and TrackVice 3.0.0. The classic layout is still the default.

### New layout (optional)

- **A second layout beside the classic one.** The sidebar has **Home**, **Policies**, **Intune**, **Events**, **This PC**, **Devices** and **Reports**, a **Vice tools** group, and **Settings**, **Help** and a fold button at the bottom. Policies holds Settings, Policy registry, ADMX and Access denied. Intune holds Intune profiles, Intune apps and scripts and Enrollments. Events holds MDM events and Changes. This PC is the Device tab, and it takes the name of the PC when you read another PC over the network. The tabs of a page are a strip under the page head, and all 12 tabs are there.
- **A top bar** has Back and Forward, the search box (Ctrl+K), the source (this PC, a PC over the network, a snapshot file or the demo) and a time range of 24 hours, 3, 7, 30 or 90 days. The range sets how far back Home, Events and Changes look. When it is wider than the days that were read, the page says "Read 7 days" instead of showing less without a word.
- **Home** is the Overview in the new frame: one line on what needs attention, the counts, what needs a look, since last time, the changes of the last 7 days and the device. **Reports** has a card for each export: Device report, HTML report, Settings as CSV, Snapshot, Copy for ticket and Collect diagnostics. A card that cannot work says why, for example when a PC over the network is shown.
- **Keys.** Ctrl+1 to Ctrl+7 go to the pages, Ctrl+Tab and Ctrl+PageDown to the next tab of a page, Ctrl+Shift+Tab and Ctrl+PageUp to the one before, Alt+Home to Home, and Ctrl+B folds the sidebar to icons. It folds by itself in a window narrower than 1000 pixels. Alt+Left and Alt+Right are still Back and Forward.
- **How to switch.** Select **Try the new layout** at the top of the Overview, or in the Help menu, or turn on Settings > **Appearance** > **Use the new layout**, or use Ctrl+K. **Switch to the classic layout** in the same places switches back. A switch needs no restart and reads nothing again: the same views are shown in the other frame, with the same selections and filters. PolicyVice remembers your choice.
- **The classic layout stays the default and is unchanged**, apart from the fixes below. `--layout new` or `--layout classic` choose the layout for one run, and `--fold`, `--range` and `--scale` are new too.
- **Policy.** The new policy **Layout of the PolicyVice window** (`Layout`, Classic or New) fixes the layout for everyone, shows no switch and ignores `--layout`. `policy/PolicyVice.admx` and `en-US/PolicyVice.adml` are now revision 1.1.
- **Command palette.** Ctrl+K and Ctrl+P open it in both layouts, and it also finds the pages, the layout switch, Collect diagnostics and the Vice tools.
- **Settings in the window.** In the new layout, Settings is a page of the window, not a dialog. It applies a change at once, and Back leaves it.

### Updates

- **One update window.** **Updating PolicyVice** shows the steps (downloading, checking, closing PolicyVice, installing, starting again) with a moving bar. A failed update says why, shows where `install.log` is, and has **Retry**, **Show the log** and **Release page**. When an update was started but PolicyVice is still the old version, it says so at the next start, with the likely cause.
- **What's new, once, after an update.** The notes of the versions since the last one this PC showed, drawn with headings, bullets, bold, `code` and links. A new install shows nothing. **Settings > Updates > What's new** shows them again, and the update window shows the notes of the release before you install it.
- **Safer downloads.** The files go to `%LOCALAPPDATA%\PolicyVice\Updates` and are checked against `SHA256SUMS.txt`, and checked again, locked, just before the installer runs. PolicyVice only downloads from GitHub's own hosts, does not follow a redirect to anywhere else, and does not offer pre-releases.
- **One list of quiet places.** The update check, the install and usage data all read the same one. They do nothing on the command line, in Windows PE, as SYSTEM, during Windows setup or the Enrollment Status Page, while a task sequence runs, and in a screenshot run. `DisableUpdateCheck` and `DisableUpdateInstall` work as before.
- **Waits when it must.** An update waits while Collect diagnostics runs. The first check is 8 seconds after PolicyVice opens, then every 6 hours.
- The update to 3.0.0 itself still shows the old update window, because the version you have runs it. From the next update you see the new one.

### Usage data (off until you turn it on)

- **Anonymous usage data**, once a day, so the author can see how many people use PolicyVice, on which versions and Windows builds, and which features matter. It is **off** until you turn it on. PolicyVice asks once, in a window of its own, about 4 seconds after it opens; closing the window is the same as **No thanks**. Change the answer in **Settings > Data and privacy**.
- **What is sent**: the version, the Windows build and version, the .NET release, the theme, the language of the window, MSI or exe, which features you used and how often, and the type of a crash with the names of PolicyVice's own functions. **Never** the name of a PC, user, tenant or device, a policy name or value, an address, a serial number, a path or a line of a log. A message can only hold names from a fixed list, and every value is cut down to letters, digits and a few signs.
- **See it first.** **Settings > Data and privacy > What is sent** shows the next message exactly as it is sent, with the install ID and a button to copy the text.
- **Where it goes**: Azure Application Insights in the EU, over HTTPS. The address is not stored. Data is kept for 90 days. The install ID is a random number that is deleted when you turn usage data off.
- **Only the PolicyVice window sends.** The command line, including `/snapshot`, which TrackVice runs, never counts and never sends. Neither do screenshot runs, the demo, SYSTEM, Windows PE, setup and the Enrollment Status Page, and task sequences.
- **Policy.** The new policy **Turn off usage data** (`DisableUsageData` = 1) hides the question and the setting and forces it off. No policy turns it on.
- PRIVACY.md, the README and the texts in Settings and Help now say what is sent. Earlier they said that PolicyVice has no telemetry.

### Vice tools

- **LogVice and TrackVice** are a group in the sidebar and the LogVice menu, and have a **Vice tools** page in Settings. Each shows its version, or "not on this PC yet". **Get** downloads it from its GitHub release after you press it, checks it against `SHA256SUMS.txt` and starts nothing before the check. It is not offered with `DisableUpdateCheck`, as SYSTEM, in Windows PE, setup or a task sequence.
- **Open TrackVice** starts it with the theme of PolicyVice. **Open in LogVice** also passes the theme, and still passes the time and the text only to LogVice 2 or later. PolicyVice never passes a layout.
- The settings page that was called LogVice is now called Vice tools. Its id is unchanged, so saved searches still work.

### Collect diagnostics

- **One zip of what a helpdesk needs for a policy problem**, from this PC: the PolicyVice snapshot, the device report and a CSV of the settings, the MDM admin and operational event logs, the Intune Management Extension logs and registry keys, `dsregcmd /status` and the MDM diagnostics cab. It is on the Reports page, in the palette and in the Vice tools menu.
- It shows what it is doing, can be cancelled, and then offers **Save zip** and **Open in LogVice**. A part that cannot be read, for example without administrator rights, is left out and named in `diagnostics-notes.txt` in the zip. The zip is limited to 60 MB, is made in a private folder and is deleted when you close the window.
- **The zip is not masked.** It has device and user names, policy values and logs as they are, and the window says so: look at it before you send it. PolicyVice sends nothing. It is off for a PC over the network and for a snapshot file, with the reason.

### Settings

- **Appearance** is a new subject with the theme, the layout, the time range the pages start with and the sidebar. **Changed** lists every setting you changed, **Reset** is on each setting and on each page, and a setting a policy fixes says **Locked by policy**.
- **Settings file.** Export and import the settings that have a default, for example to move them to another PC. The sign-in, the usage data choice and the install ID are never in it, and a value a policy fixes is not imported.
- **Data and privacy** has **Share usage data** and **What is sent**. The row "What PolicyVice sends" lists the update check, the sign-in and usage data.
- The Settings page and the search remember where you were, and Esc clears the search.

### Lost connection

- When PolicyVice cannot reach Microsoft Graph, it says "No connection, showing what was read at 10:42", with **Retry**, instead of an empty page, and tries again by itself when the network comes back. A PC that does not answer over the network is not a lost connection: that says "PC not reachable" and keeps the reasons it had. `--offline` shows the bar in a screenshot.

### Other changes

- **Scroll bars** in the colours of the theme on the pages, the palette and the update windows, with smooth touchpad and fine wheel scrolling. The grids keep the Windows scroll bar.
- **Selected and hovered rows** keep a readable contrast in all themes.
- **A narrow window**: rows, settings and buttons wrap and fold instead of being cut off.
- **Screen readers**: the new controls have names and roles and can be used with the keyboard.
- **Intune apps and scripts**: an app that a newer app replaces shows "Replaced by a newer app" instead of an error. Dates and times with dots or dashes, as in Danish Windows, are read day first, and a log message that repeats a marker many times is read much faster.
- **Command line**: `--layout`, `--fold`, `--range`, `--scale` and `--offline`. `/snapshot` is exactly as before, with no window, no question and no update check. TrackVice still runs it the same way.
- **Screenshots**: `--page` has a page for every page of the window, with made-up names only and Windows paths. See docs/RELEASE.md.
- Usage counts for starts, pages, Settings, Look up, sign-in, the demo and the exports.
- Tests for the layout, the keys, the updater, the usage data, the Vice tools, Collect diagnostics, the lost connection, the Settings file, the scroll maths and the command line that TrackVice uses.
- `release-check.sh` checks the versions, the changelog, Linux paths in pictures and words that must not be in the repository before a release.

## PolicyVice 2.3.0

3 December 2026.

- **Devices tab**: every device of your tenant from Microsoft Graph, with compliance, last check-in, join type and problems, problems first. Search by name, user or serial number. Select a device to read its profiles, compliance policies, apps, remediations, platform scripts and hardware in the background, with a plain sentence on what is wrong. What could not be read is listed with the reason. **Open full picture over the network**, **Open in Intune**, **Copy for ticket** and **Export** (snapshot, HTML, CSV).
- **Connect to a PC...**: read another Windows PC over the network, read-only, with WMI, Remote Event Log Management and file sharing. It is in the header, in More and in Ctrl+K. Name, optional other account (kept in memory only), progress, Cancel, and errors as plain sentences. The PC opens in the same window under a bar, "<PC> over the network", with **Back to this PC**. Watch, Sync and Open in LogVice are off for it, each with a reason, and a remote read never replaces what is saved for this PC.
- **Remote Registry on request**: when WMI is blocked and the Remote Registry service is stopped, PolicyVice offers to start it, and only does after you agree. It puts the service back when you disconnect or close, and at the next start if it was closed in a way that skipped that.
- **Command line**: `/computer <name>` opens the window on another PC. With `/snapshot`, `/report` or `/csv` it saves a file and opens no window.
- **Sources in snapshots**: a snapshot says whether it was read on this PC or over the network, from which PC and how. The header shows it.
- **Groups of a device (optional)**: Settings > Names and sign-in > Groups of a device adds the read permissions `Device.Read.All` and `GroupMember.Read.All` at the next sign-in. Off by default.
- **Saved device list**: the list is saved per tenant in `IntuneDevices-<tenant>.json`, named in Settings > Data and privacy, and removed by Forget.
- **Demo**: twelve Contoso devices, one with problems in every part, and a PC to connect to.
- Tests for the portal link, the CSV export, the Connect input checks, the remote view texts, the command line, the demo devices, and the settings rows.

## PolicyVice 2.2.0

2 December 2026.

- **Sign in with your browser**: Sign in now opens the Microsoft sign-in page in your default browser (authorization code flow with PKCE, answered on `http://localhost` on this PC only). On a PC joined to Microsoft Entra ID, with Microsoft Edge, this is single sign-on: usually one click and no code. The same app, the same four read-only permissions and the same Stay signed in as before.
- **The code is still there**: the sign-in window always has **Sign in with a code instead**, and **Use another account** shows the account picker. PolicyVice switches to the code by itself, and says so, when the browser cannot be started or the PC will not let it listen on `localhost`. Cancel and a 3 minute timeout close the listener at once.
- **Settings > Names and sign-in > Sign in with**: Browser (default) or A code, kept for your Windows user.
- **New policy `SignInMethod`** (`Browser` or `DeviceCode`) in the ADMX and ADML, for tenants that block the device code flow or that want it. It wins over Settings, and Settings > Set by your organization lists it. With `Browser`, a code is still offered when the browser cannot sign in, as in TrackVice; with `DeviceCode`, no browser is offered.
- **Your own app registration** needs the redirect address `http://localhost` under Mobile and desktop applications for the browser sign-in. Settings, the README and the error text say so.
- **Clearer sign-in errors** in plain words for a missing redirect address (AADSTS50011), missing consent (65001), a Conditional Access block (53003), multi-factor authentication (50076, 50079), an app that is not in the tenant (700016) and a sign-in cancelled in the browser.
- Tests for PKCE (with the RFC 7636 test vector), the sign-in address, the request line and query, a wrong state, the page the browser shows, the error texts, the policy and a full browser sign-in over the loopback address.

## PolicyVice 2.1.1

2 December 2026.

This is the first published release since 0.3.2. It includes everything in 2.1.0 and 2.0.0 below, which were never released on their own.

- Fixed: on Windows, the text in the details pane stayed in place while its boxes and bars scrolled, so they slid over each other and parts went blank. Everything in the pane now scrolls together.
- Fixed: a long line in the Evidence box, such as a registry path, was cut off at the right. It now wraps after a `\`, a space, a comma or a `-`.

## PolicyVice 2.1.0

1 December 2026.

This is the first release that includes the 2.0.0 changes too, because 2.0.0 was never released. Read the 2.0.0 section below as part of this release.

- **Names that stay names**: an app, script or remediation from Intune no longer shows as a GUID after you sign in. PolicyVice now reads every app type and every page of each list, matches IDs in any case, with or without braces and with a revision suffix, and asks for each ID that is still missing one by one. When Intune says the object does not exist, PolicyVice shows **Deleted in Intune** with the short ID, and remembers it for 30 days per tenant, so it does not ask again at every start. Provider and enrollment GUIDs have names too, in the Orphans, the details, the Changes tab, the events and the Access denied list. Every view, the ticket text, the reports and the CSV use the same lookup, and all of them update when the names arrive.
- **Intune busy**: a 429 or 503 from Microsoft Graph is asked again after the time Intune names (`Retry-After`, in seconds or as a date), with a small random extra, for at most about a minute per call. Calls run one after another with a short pause. The status bar says it in one sentence, such as "Intune is busy (too many requests). Profile states were not read, try again in a minute.", with a **Details** link for the technical text. It no longer shows the raw answer.
- **Fewer wrong Unmanaged values and Orphans**: values under the policy keys now get an owner when the evidence is good: Defender for Endpoint, BitLocker (MDM), Microsoft 365 Apps update settings, Office cloud policy, Configuration Manager (the update point, when the client is installed) and Windows defaults (the User Account Control defaults). Edge, Google and Adobe values stay Unmanaged with a "maybe" hint, because the registry does not say who wrote them. A value that a removed Intune setting left behind says "left by a removed Intune setting". Orphans check the winning provider against the enrollments, including internal Windows enrollments, and name it. Every rule, its source and how sure it is are in [docs/research/owners.md](docs/research/owners.md).
- **Since last time, less noise**: it compares with the newest read saved before this start, not with a read from the same run, and ignores a change of source alone unless one manager of the setting took over from another, or a managed setting became Unmanaged. Names and profiles that arrive after sign-in are not changes. History is saved only for a complete read, and never in the demo or for a screenshot.
- **Value names with a type letter**: names such as `tWhiteList` or `fDenyTSConnections` read as "White List" and "Deny TS Connections", not "t White List".
- **Search, jump or act (Ctrl+K)**: one box for settings on the device, Intune profiles, apps and scripts, MDM events, the catalog (Look up a setting), tabs, Settings pages and actions such as Refresh, Sync, Sign in, Copy for ticket and Export. Enter does it, Esc closes.
- **A new look**, with the same information:
  - The Overview starts with one line that says what needs attention, calmer number cards, cards for what needs a look and a small chart of the changes of the last 7 days.
  - The header shows chips for the device name, join type, tenant, account, last sync and Windows version.
  - The details of a setting, app, event or change say what happened, the likely reason and what to do, put the evidence in a box, and open LogVice at the line that applies.
  - Buttons, switches, tabs, pills, grids and the Settings pages are redrawn. In the Vice theme a failure is red, so it never looks like the accent.
  - Short animations, off when Windows animations are off and in a Remote Desktop session.
- **Device report**: Export > Device report is one clean, printable page: the answer first, the key figures, the findings, the Intune profiles with problems, the failed apps and scripts, and the settings by area. It is saved as HTML and, with Microsoft Edge on the PC, as PDF. IDs, links and e-mail addresses are masked as in Copy for ticket.
- **Settings > Updates** has Check now, the version you have, the release page and **What's new**, read from the change log inside the exe, so it works offline. It shows the newest three versions, and **Show all** the rest.
- **Updates, checked more often**: about 8 seconds after PolicyVice opens, and every 6 hours while it is open. A release whose files are not attached yet is not offered; PolicyVice says it is being published.
- **Enrollments**: the enrollments that Windows keeps for itself come after the MDM ones, with their own group.
- `--timing` writes how long each step of the start took to `%TEMP%\PolicyVice-start.txt`.
- `--demo` shows the new parts: an app deleted in Intune, a throttled read, an owner found by a rule (Configuration Manager), enrollments of Windows itself and changes over 7 days.
- **Security review**, with every flaw found fixed and tested. Nothing is known to have been misused:
  - The sign-in token is only sent to `graph.microsoft.com` and `login.microsoftonline.com`. No call with a token follows a redirect, and the next page of a list is only followed on Graph.
  - HTML reports and the device report forbid scripts and remote content, and escape everything. CSV cells cannot start a formula (`=`, `+`, `-`, `@`, tab, carriage return).
  - Saved files (names, profiles, history, the sign-in) are written whole or not at all. A file that cannot be read is kept aside as `<name>.broken-<time>`, not overwritten, and PolicyVice starts without it.
  - Snapshots, history and saved files have size limits, and broken input does not stop PolicyVice.
  - **MSI**: closing a running PolicyVice (`taskkill.exe` as SYSTEM, by its full path) now runs on install, upgrade and uninstall only, not in a repair, which a standard user can start.
  - **SECURITY.md**: how to report a flaw privately, what PolicyVice reads and saves, the sign-in and how to check a download.

## PolicyVice 2.0.0

25 November 2026.

PolicyVice, PxeVice, LogVice and TrackVice now release the same way and share a major version. PolicyVice looks and works like them, and can sign in to Intune to show which profile sets each setting.

**New in 2.0.0**

- **Sign in to Intune**: the **Sign in** button in the header signs in with a work account, with a device code. It asks for four read-only permissions (`DeviceManagementManagedDevices.Read.All`, `DeviceManagementConfiguration.Read.All`, `DeviceManagementApps.Read.All` and `DeviceManagementScripts.Read.All`) and changes nothing in Intune. It also reads the names that **Get names from Intune** read before. The account menu has **Stay signed in**, **Get names and profiles now** and **Sign out**
- **Stay signed in**: off by default. When it is on, PolicyVice keeps the sign-in encrypted for your Windows user under `%LOCALAPPDATA%\PolicyVice` and signs in by itself at the next start. Sign out removes it
- **Which Intune profile sets a setting**: an **Intune profile** column on the Settings tab and a section in the detail pane, with the kind and state of each profile. It works for settings catalog and endpoint security profiles, custom OMA-URI profiles and administrative templates that PolicyVice can match to a setting on the device
- **Set twice**: a new finding for a setting that two Intune profiles set. It says when their values differ
- **Intune profiles tab**: the profiles that apply to this device, with kind, state, time of the last report and how many settings PolicyVice found on the device. Profiles with an error or a conflict come first. Filter by words, kind and problems only, and press **Show its settings** to filter the Settings tab to one profile
- **Intune device details**: compliance, last check-in as Intune sees it, primary user, management agent, ownership, enrolled date and OS version, next to the local details on the Device tab
- **Overview**: a home page with the counts, what needs a look, the device, recent MDM errors, and new cards: **Since last time**, **Intune profiles with problems** and **Sign in to Intune**. Open it with Ctrl+1; the other tabs move up by one
- **Since last time**: PolicyVice saves what it read, when something changed, in `%LOCALAPPDATA%\PolicyVice\History` (30 days, at most 200 files), and says what changed since the last read. **Open in Changes** shows it. Turn it off in Settings, or with a policy
- **Look up a setting** (Ctrl+K, or Help): search the built-in catalog by name, area, CSP URI, Group Policy name or description. It shows the values, the Group Policy counterpart, the CSP URI and whether this device has the setting
- `/explain <name> /out <file>` writes the same lookup to a file from the command line. It exits with 1 when nothing is found
- **Copy for ticket**: a short text for one setting (right-click, or the detail pane) and for the whole device (Export menu), with the profiles that set it, the findings and the recent errors. It has no tenant ID or device ID
- **Back and Forward**: Alt+Left and Alt+Right, and the mouse's back and forward buttons, go between the tabs and settings you looked at
- **Seven themes**: System, Light, Dark, Vice (the default), Terminal, Amber and Synthwave, as tiles in Settings. The Theme button steps through them, and `--theme <name>` starts PolicyVice with one for that run
- **Settings by subject**: General, Reading, Names and sign-in, Updates, LogVice, Data and privacy, and What you need. A search finds a setting by name or by what it does, a dot marks what you changed, and each page has its own Reset. Every earlier setting is kept
- **A narrow window** folds the buttons into **More**, and the account button stays in view
- **Help**: **Report a problem**, **Suggest a feature**, **Tell the author you use PolicyVice**, PolicyVice on GitHub and About. The first three open a GitHub issue, a discussion or an e-mail that you look through and send. Names, tenant IDs, GUIDs, user names, device names and links are replaced first
- **Updates**: once a day PolicyVice asks GitHub for the latest release and shows a banner. **Install** is off until you turn it on in Settings > Updates, and checks the download against the release checksums first. `/checkupdate` does the same from the command line
- **Policies for administrators**: `DisableUpdateCheck`, `DisableUpdateInstall`, `DisableSignIn`, `StaySignedIn`, `ClientId` and `DisableHistory` under `HKLM\SOFTWARE\Policies\PolicyVice`, with an administrative template in `policy/`. Settings shows what your organization has set
- **Releases are built by GitHub Actions**: `PolicyVice.exe`, `PolicyVice.msi` and `SHA256SUMS.txt` come from the source in the repository, with a signed build attestation
- `--demo` has made-up Intune profiles, an Intune device, a profile with an error, a conflict, a setting that two profiles set, and a saved change

**Changed**

- **Get names from Intune** on the Intune apps and scripts tab now uses the same sign-in as the header button, so one sign-in gives names, profiles and the Intune device. Saved names are still used, and **Settings > Names and sign-in** removes them, with the saved profiles and the saved sign-in
- Sign-in now also asks for `DeviceManagementManagedDevices.Read.All`. A tenant that approved the earlier three permissions for its own app needs to approve this one too, or the profiles and the Intune device stay unread and names still work

**Not in 2.0.0**: reading other devices through Intune, and code signing. See [ROADMAP.md](ROADMAP.md). The Intune reads follow Microsoft's documentation and community sources, see [docs/research/intune-profiles.md](docs/research/intune-profiles.md); some status codes are shown as numbers because Microsoft does not document them.

## PolicyVice 0.3.2

9 November 2026.

- The MSI installs again: 0.3.1 stopped with error 2613 because the step that closes PolicyVice ran in a place where Windows Installer does not allow it. A running PolicyVice is still closed first, and the old version is now removed after the new one is installed


## PolicyVice 0.3.1

9 November 2026.

- The MSI closes a running PolicyVice before it upgrades or uninstalls, also a copy running as administrator, so the upgrade no longer stalls on files in use and needs no restart


## PolicyVice 0.3.0

9 November 2026. Friendly names instead of IDs and codes.

- **Get names from Intune** on the Intune apps and scripts tab: an optional, read-only sign-in to Microsoft Graph with a device code. It reads the names of apps, platform scripts and remediations, and saves them per tenant on this computer, so they show next time without signing in. The sign-in itself is not saved.
- Sign-in uses the Microsoft Graph Command Line Tools app by default; another client ID can be set in **Settings**, where saved names can also be removed
- User names instead of SIDs and Intune user object IDs, from the enrollments, the Windows sign-in cache and the user profiles
- Readable areas, such as *Terminal Server (ADMX)* and *Office 16: Microsoft Office System > Security Settings*
- ADMX-backed values in words, such as *Enabled, KFM Silent Opt In Box: tenant ID*, instead of `<enabled/><data … />`
- Security options and user rights use their Group Policy names, such as *Interactive logon: Don't display last signed-in*
- The provider of a setting is shown as *Intune · user* instead of the enrollment GUID
- MDM events show the name of the setting they are about


## PolicyVice 0.2.0

9 November 2026.

### New

- **Intune apps and scripts** tab: Win32 apps, platform scripts and remediations from the Intune Management Extension, with status, assignment, error code and meaning, and app names from the IME logs
- **Device** tab: join type, tenant, Entra and Intune device IDs, last sync, MDM URLs, Configuration Manager client and co-management
- **Policy CSP catalog** built in, from Microsoft's documentation: names, descriptions and value meanings for about 3,100 settings, such as `5 (Turn off automatic updates)`, and each setting's Group Policy counterpart
- Exact conflict detection through the ADMX policy or the documented registry value, for every documented Policy CSP setting
- User Group Policy from Resultant Set of Policy, so user policy values show their GPO
- **Sync** button that starts Windows' MDM sync task, and an option to start Watch after a sync
- `SOFTWARE\Microsoft\Windows\CurrentVersion\Policies` is read and watched, with Group Policy and MDM owners, so settings like HideFastUserSwitching are covered
- Values written by ADMX-backed MDM settings, such as security baselines, device control and OneDrive, are attributed to MDM
- Settings that Windows failed to apply are listed with one Error finding each, with the number of failures
- The signed-in user's policy is read when PolicyVice runs as another administrator account
- Settings and About windows, F1 and Ctrl+, shortcuts
- Copy cell, row or all rows from every grid, and Ctrl+C
- HTML report with Device and Intune apps and scripts sections; CSV with the value meaning and Group Policy counterpart

### Fixed and improved

- Every registry, Group Policy and event source is checked against Microsoft's documentation and community sources (see `docs/research`)
- Conflict notes say exactly what Microsoft documents about `MDMWinsOverGP` and `IgnoreWindowsUpdateGroupPolicies`
- A source that fails or times out no longer stops the rest; reading Group Policy can no longer hang the app
- A winning provider that is not an MDM enrollment shows as Unknown instead of Other MDM
- No Orphan findings when a provider key could not be read
- More MDM event formats are parsed, including events without a message text, and messages are read in the Windows display language so they are not empty with Danish regional settings
- Area matches between Group Policy and MDM are now an Overlap hint instead of a Conflict
- The watch log no longer shows changes of source only, and a manual refresh while watching no longer hides changes
- The CSV uses the list separator of the regional format, so it opens in columns in Excel
- Saved reports open in the signed-in user's browser, not as administrator; Windows DLLs load from System32 only
- A refresh requested while reading is queued instead of lost
- Errors in buttons and menus show in the status bar instead of closing the app

## PolicyVice 0.1.0

First version, 8 November 2026.

- Settings view with every MDM setting and every value under `SOFTWARE\Policies`, with source, scope and findings
- Source of each MDM setting from the winning provider and the enrollments, and of each policy value from Resultant Set of Policy or the MDM setting behind it
- Findings: conflicts between MDM and Group Policy, MDM errors from the event log, orphaned MDM values and unmanaged policy values
- Friendly names and descriptions from the ADMX and ADML files on the device and from ingested ADMX
- MDM events, enrollments, ingested ADMX, raw policy registry and access denied views
- Watch mode that records every change to the policy keys with the MDM events around it
- Snapshots as JSON, and comparison with a snapshot or between two snapshots
- HTML report and CSV export
- Open MDM, Intune Management Extension, Group Policy and Entra ID logs in LogVice
- Light, Dark and Vice themes, the same as LogVice
- Command line: `/snapshot`, `/report`, `/csv` and `/diff`
- Demo mode: `PolicyVice.exe --demo`
