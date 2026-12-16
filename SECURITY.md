# Security

## Supported versions

Security fixes go into a new release of the newest version. Older versions do not get fixes of their own. Update from Settings > Updates, or install the newest `PolicyVice.msi`.

## Reporting a vulnerability

Please do not open a public issue, discussion or pull request for a vulnerability.

- Report it privately on GitHub: [Report a vulnerability](https://github.com/Baldissera88/PolicyVice/security/advisories/new) (the repository's Security tab, private vulnerability reporting).
- Or send an e-mail to dbal.itx@gmail.com.

Say what is affected, the version, and how to reproduce it. Leave out real tenant names, device names, user names and tokens; made-up ones are enough. When it is fixed, the release notes say so.

## What PolicyVice reads

PolicyVice only reads. On the device it reads the registry (PolicyManager, Enrollments, the policy keys, the Intune Management Extension), Resultant Set of Policy through WMI, the MDM event log, the IME logs and the ingested ADMX files. It changes nothing on the device, apart from **Sync**, which asks Windows to sync with Intune, and its own settings in `HKCU\Software\PolicyVice`.

## Reading another PC

**Connect to a PC...** reads another Windows PC with the permissions of the account that runs PolicyVice, or of an account you type for that connection. It uses WMI (registry, Group Policy results and, for the Remote Registry service, service control), Remote Event Log Management and the `C$` share for the Intune logs, over the Windows remote administration protocols (DCOM, RPC, SMB). Nothing is installed on the other PC and nothing is written to it.

- The one change is the **Remote Registry service**, and only when you answer yes to the offer. PolicyVice sets a disabled service to Manual, starts it, and puts both back when you disconnect or close. What it must restore is written to `RemoteRegistry-pending.txt` in `%LOCALAPPDATA%\PolicyVice` before the change, and the next start restores it first and removes the file.
- Another account's password is held in memory for that connection, passed to Windows for it, and then cleared. It is never saved, logged, put in a snapshot or sent anywhere but the PC you name.
- The name is checked before anything is sent: only a host name, a fully qualified name or an IP address is accepted.
- Everything the other PC returns is data. A snapshot of it is marked as read over the network, with the name of the PC and how it was read.
- A remote read never replaces what is saved for this PC.

## What it saves

Under `%LOCALAPPDATA%\PolicyVice`: the names of Intune apps, scripts and remediations, the Intune profiles of the device, the list of Intune devices of the tenant, the history of reads (30 days, at most 200 files), a downloaded update until it is installed, a LogVice or TrackVice that you downloaded with Get and, only if you turn on **Stay signed in**, the sign-in, encrypted for your Windows user with DPAPI. In `HKCU\Software\PolicyVice`: the settings and, if you turned on usage data, the install ID and the counts that wait to be sent. Files are written whole or not at all. A file that cannot be read is kept aside as `<name>.broken-<time>` and PolicyVice starts without it. Snapshots and reports are saved only where you choose.

## The sign-in

**Sign in** (optional) opens the Microsoft sign-in page in your browser (authorization code flow with PKCE, answered on `http://localhost` on this PC only; or a device code if you choose it) with the Microsoft Graph Command Line Tools app, or your own app registration (`ClientId`). It asks for four read-only permissions: `DeviceManagementApps.Read.All`, `DeviceManagementScripts.Read.All`, `DeviceManagementConfiguration.Read.All` and `DeviceManagementManagedDevices.Read.All`. Only if you turn on **Groups of a device**, it also asks for `Device.Read.All` and `GroupMember.Read.All`. It changes nothing in Intune.

- The token goes only to `graph.microsoft.com` and `login.microsoftonline.com`, over HTTPS. No call that carries a token follows a redirect, and the next page of a list is followed only on `graph.microsoft.com`.
- The token stays in memory. With **Stay signed in**, only the refresh token is saved, encrypted; **Sign out** removes it. An administrator can forbid it with the policy `StaySignedIn`, or turn the sign-in off with `DisableSignIn`.
- A busy service (429, 503) is asked again after the time it names, for at most about a minute. Errors are shown as one short sentence, not as the answer of the service.

## Usage data

Usage data is off until you turn it on, and can be forced off with the policy `DisableUsageData`. A message is built from fixed names: the properties (version, day, Windows build and version, .NET release, theme, language, install type), the feature counters, and for a crash the type of the exception and the names of PolicyVice's own functions. Every value is cut down to letters, digits and a few signs, and at most 400 characters, and a counter name that is not on the list is dropped. There is no name of a PC, user, tenant or device, no policy name or value, no path and no log text. The write-only ingestion key is in the source, as in LogVice and TrackVice, and it cannot read anything. The service is asked not to store the IP address, and keeps data for 90 days. **What is sent** in Settings shows the next message exactly as it is sent. See [PRIVACY.md](PRIVACY.md).

## Collect diagnostics

**Collect diagnostics** reads this PC only, with the rights of the account that runs PolicyVice, and runs `wevtutil.exe`, `reg.exe`, `dsregcmd.exe` and `MdmDiagnosticsTool.exe` by their full paths with fixed arguments, each with a time limit that ends it. It makes the zip in a private folder that only this user, SYSTEM and the administrators can open, caps it at 60 MB and deletes the folder when you close the window. **The zip is not masked**: it has device and user names, policy values and logs as they are, and PolicyVice says so. It sends nothing anywhere. It is off for a PC over the network and a snapshot file, and an update waits while it runs.

## Reports and exports

HTML reports hold no script and load nothing from the network (a Content-Security-Policy in the page), and everything in them is escaped. A CSV cell that starts with `=`, `+`, `-`, `@`, a tab or a carriage return gets a quote in front, so a spreadsheet does not run it. The device report and Copy for ticket leave out IDs, links and e-mail addresses.

## What it treats as data

Everything read from the device, from Intune and from files is data: names, JSON answers, snapshots and history files. Saved files and downloads have size limits, and a broken file never stops the app.

## The installer

The MSI closes a running PolicyVice before an upgrade or an uninstall, with `taskkill.exe` by its full path, as SYSTEM. It does not do that in a repair, which a standard user can start (`NOT REINSTALL`).

## The network

PolicyVice talks to GitHub (the update check and the download of an update or of LogVice or TrackVice, over HTTPS, without any sign-in token), if you sign in, to Microsoft, and, only if you turned it on, to Azure Application Insights in the EU (`northeurope-2.in.applicationinsights.azure.com`), which receives the usage data. A download is accepted only from GitHub's own hosts, and no redirect is followed to another host. An update, or a tool, is installed or started only after its SHA-256 matches `SHA256SUMS.txt` of the release (or the digest GitHub gives for the file), and an update is checked again, locked, just before the installer runs. An update is installed only if you turned **Install** on. Pre-releases are not offered.

The update check, the install and usage data do nothing on the command line, in Windows PE, as SYSTEM, during Windows setup or the Enrollment Status Page, while a task sequence runs, and in a screenshot run; usage data is not sent from the demo either. The one command line check is `/checkupdate`, which you run yourself. `/snapshot`, which TrackVice runs on a device, opens no window, asks nothing and sends nothing.

What remains open, by design: someone who controls the GitHub release can hold back a newer release, and `SHA256SUMS.txt` comes from the same release as the files, so it shows that a download is complete, not who made it.

## Checking a download

Each release has `SHA256SUMS.txt` with one `<hash>  <file>` line for `PolicyVice.msi` and `PolicyVice.exe`. Download it from the [release page](https://github.com/Baldissera88/PolicyVice/releases/latest) with the file, then compare.

In PowerShell:

```powershell
$want = (Select-String -Path .\SHA256SUMS.txt -Pattern '  PolicyVice\.msi$').Line.Split(' ')[0]
$have = (Get-FileHash -Path .\PolicyVice.msi -Algorithm SHA256).Hash
if ($have -eq $want) { 'OK' } else { 'The hash does not match. Do not run this file.' }
```

On Linux or macOS, in the folder with the downloads:

```sh
sha256sum --check --ignore-missing SHA256SUMS.txt
```

Releases also carry a signed build attestation that links the files to the workflow that built them.
