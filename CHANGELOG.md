# Changelog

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
