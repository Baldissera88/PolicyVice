# Roadmap

What is planned for the next versions of PolicyVice. Everything released so far is in [CHANGELOG.md](CHANGELOG.md).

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

### Next release: version on the start page, and a check for updates at every start

The same in every Vice app (TrackVice, LogVice, PolicyVice, PxeVice, NotifyVice, DiagVice, and PackVice and PatchVice when they ship):

- **The start page shows the version.** At the top of the start page (Overview or Home), beside the app's name: the installed version, and the update state in plain words: "Up to date", "Checking for updates…", "PolicyVice X.Y.Z is out" with **Install**, or "Could not check: no connection" with **Try again**. The same place, words and look in every app.
- **A check at every start.** Each time the app opens it asks GitHub for the latest release in the background, a few seconds after the window is shown, without slowing the start. No skip because an earlier check was recent; while it stays open it checks again every 6 hours, as today.
- **Install looks again on click**, so a release whose files were attached after it was published still installs (as TrackVice 3.0.2 does).
- **Policy and settings stay in charge.** The existing "Check for updates" setting and its ADMX policy turn the check off; then the start page shows the version and "Updates are managed by your organization".
- **One shared piece of code** for the check, the words and the start-page line, so a fix in one app reaches the others.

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
