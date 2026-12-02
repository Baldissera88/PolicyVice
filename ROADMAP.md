# Roadmap

What is planned for the next versions of PolicyVice.

Released in 2.0.0: the look of the other Vice apps (themes, Overview, Back and Forward, Settings by subject, Help and feedback), updates from GitHub, a Microsoft Entra sign-in, the Intune profiles that set each setting, Intune's view of the device, a history of what changed since last time, Copy for ticket, setting lookup, policies for administrators, and releases built by GitHub Actions. Released in 0.3.x and earlier: the settings view, findings, Intune apps and scripts, MDM events, Watch, Snapshot, Compare, Sync and friendly names. See CHANGELOG.md.

Wishes are welcome: [Discussions](https://github.com/Baldissera88/PolicyVice/discussions) or an issue on GitHub.

## 1. Signed exe and MSI

Today SmartScreen says "Unknown publisher" on a downloaded PolicyVice.msi, and AppLocker or WDAC need your own certificate.

- Sign PolicyVice.exe and PolicyVice.msi in the GitHub workflow, with a timestamp.
- The updater checks the signature of a downloaded file as well as its checksum and the build attestation.

## 2. Remote devices through Intune

Look at a device that is not the one PolicyVice runs on. Read its Intune profiles and their state from Microsoft Graph, and match them to the catalog, without a connection to the device.

- Pick a device by name from Intune.
- Show the profiles, their state and the settings they set. What is really in the registry on that PC stays local.

## 3. Remediations output

Intune Remediations can run a detection script on many PCs. Let PolicyVice write a short report of one PC's settings and findings in a form that a script can return, so you can read it in Intune for the whole fleet.

## 4. Compare two devices from Intune

Compare the profiles and settings of two devices, or of a device and a known good one, using what Intune reports for them. Use it to see why one PC differs from another.

## 5. Settings catalog search in Intune

From a setting in PolicyVice, find it in the Intune settings catalog: open the portal at the policy that has it, or show the setting ID to search for.

## 6. LogVice deep links

PolicyVice already opens LogVice. The next step is that it sends the log, the time and the setting's ID, so one click goes from a setting or an error to the line behind it.

## 7. Winget

PolicyVice is not on winget yet. Publish it there once the publisher name (the author, or a company name for all the Vice apps) is decided, since the package ID is fixed once it is accepted. The script `winget/manifests.sh` writes the manifests for a release.
