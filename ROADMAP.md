# Roadmap

What is planned for the next versions of PolicyVice. Everything released so far is in [CHANGELOG.md](CHANGELOG.md).

## Released in 3.1.0

These were on the roadmap, and are in 3.1.0:

The same in every Vice tool: LogVice, TrackVice, PolicyVice, PxeVice, NotifyVice and PackVice. One shared part, so it looks, reads and works the same everywhere, and a fix in one tool reaches the others. In 3.1.0 PolicyVice has it. The card is two files, `VersionCard.cs` and `Ui.VersionCard.cs`, the same in every tool, plus a small adapter in each tool.

- **The installed version on the Start page.** A small card at the top of the Start page (Home or Overview, in both layouts) shows the installed version, its build date and whether it is the MSI or the exe, for example "Installed: 3.1.0 (MSI), 16 December 2026".
- **A check every time PolicyVice opens.** PolicyVice asks GitHub for the latest release right after the window is shown, in the background so the start is not slower, and also when an earlier check was recent. While PolicyVice is open it still checks every 6 hours.
- **The answer on the card, in plain words:** "Checking for updates…", "Up to date, checked at 08:41", "3.2.0 is ready" with **Update** and **What's new**, "GitHub could not be reached" with **Check again**, or "Updates are managed by your organization". **Check now** is always on the card.
- **Update looks again on click**, so a release whose files were attached after it was published still installs.
- **The same rules as today.** Only published releases, no pre-releases or drafts. The setting **Check for updates** and the policies `DisableUpdateCheck` and `DisableUpdateInstall` stay in charge. Nothing about you or the PC is sent, only the request for the latest release. No check on the command line, in demo and screenshot runs, as SYSTEM, in Windows PE, during Windows setup or in a task sequence.

## Released in 3.0.0

These were on the roadmap or were asked for, and are in 3.0.0:

- **An optional new layout** with a sidebar, a top bar, Home, Reports and a command palette, like LogVice 3.0 and TrackVice 3.0. The classic layout stays the default, and the policy `Layout` can fix it.
- **One update window** that shows each step, release notes that read properly, **What's new** after an update, and the same rules in one place for where PolicyVice stays quiet.
- **Collect diagnostics**: one zip for a helpdesk, from this PC. It is a first step towards the remediation report in item 2 below, which still has to run on many PCs.
- **Vice tools**: LogVice and TrackVice in the sidebar and in Settings, with the theme, and a download that is checked. Item 5 below, the deep links, is still open.
- **Anonymous usage data**, off until you turn it on, with What is sent.
- **Settings**: Appearance, Changed, Reset for each setting, a Settings file and Locked by policy.
- **A lost connection** says so, with Retry.
- **Release checks**: `release-check.sh` before every release.

Released in 2.3.0 and earlier: the Devices tab, Connect to a PC, sign-in through the browser, the look of the other Vice apps, updates from GitHub, the Intune profile of each setting, history, Copy for ticket and the settings view with its findings. See CHANGELOG.md.

## Planned

Wishes are welcome: [Discussions](https://github.com/Baldissera88/PolicyVice/discussions) or an issue on GitHub.

### 1. Signed exe and MSI

Today SmartScreen says "Unknown publisher" on a downloaded PolicyVice.msi, and AppLocker or WDAC need your own certificate.

- Sign PolicyVice.exe and PolicyVice.msi in the GitHub workflow, with a timestamp.
- The updater checks the signature of a downloaded file as well as its checksum and the build attestation.

### 2. Remediations output

Intune Remediations can run a detection script on many PCs. Let PolicyVice write a short report of one PC's settings and findings in a form that a script can return, so you can read it in Intune for the whole fleet.

### 3. Compare two devices from Intune

Compare the profiles and settings of two devices, or of a device and a known good one, using what Intune reports for them. Use it to see why one PC differs from another.

### 4. Settings catalog search in Intune

From a setting in PolicyVice, find it in the Intune settings catalog: open the portal at the policy that has it, or show the setting ID to search for.

### 5. LogVice deep links

PolicyVice already opens LogVice. The next step is that it sends the log, the time and the setting's ID, so one click goes from a setting or an error to the line behind it.

### 6. Winget

PolicyVice is not on winget yet. Publish it there once the publisher name (the author, or a company name for all the Vice apps) is decided, since the package ID is fixed once it is accepted. The script `winget/manifests.sh` writes the manifests for a release.
