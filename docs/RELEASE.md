# Releasing PolicyVice

How a release is made. The author builds and tests on the PC, then publishes a GitHub release with only the release notes. Everything else is done by the [Build workflow](../.github/workflows/build.yml) on GitHub. Nothing is signed: the exe and the MSI are unsigned, and the build is attested instead.

## What you need

- Git and the [GitHub CLI](https://cli.github.com/) (`gh auth login` once), or the GitHub web page for the release.
- To check a build before you push: Mono and msitools for `build.sh`, `package.sh` and `tests/run.sh`, or Windows with .NET Framework 4.5 or later for `build.ps1`.
- For screenshots: Xvfb (`xvfb-run`) with Mono.
- A repository secret `WINGET_TOKEN` for the winget pull request: a classic GitHub token with the `public_repo` scope. Without it the workflow only keeps the manifests as an artifact.

## Steps

1. **Bump the version.** On a clean `main`:

   ```sh
   ./bump.sh 2.1.0
   ```

   or `.\bump.ps1 2.1.0` on Windows. It writes the version to `PolicyVice.wxs` with a new product code (the upgrade code `3C84D289-D136-4103-B7CB-9E978F088172` stays, so the MSI upgrades the old version) and to `src/AssemblyInfo.cs`, and adds an empty dated section at the top of `CHANGELOG.md`. It refuses a version that is not higher than the current one. It does not touch `README.md`: change the version badge and the product code there by hand.

2. **Write the changelog.** Fill in the new section in `CHANGELOG.md` in the same style as the others: one short sentence on the release, then what is new, changed and fixed. This text is what users read, and PolicyVice shows it in Settings > Updates > What's new: `build.sh` and `build.ps1` put `CHANGELOG.md` into the exe, so keep the form `## PolicyVice <version>`, a date line, then bullets.

3. **Build.** `./build.sh` must print `EXE_OK`, or `.\build.ps1` on Windows. `./package.sh` builds the exe and the MSI and must print `PACKAGE_OK`.

4. **Test.** `./tests/run.sh` must pass. Go through the checklist below for anything that changed. Then commit and push:

   ```sh
   git commit -am "PolicyVice 2.1.0"
   git push
   ```

   The workflow runs on the push, builds and tests, and keeps `PolicyVice.exe`, `PolicyVice.msi` and `SHA256SUMS.txt` as an artifact of the run. Check that it is green before you publish.

5. **Sync the winget fork.** Before you publish, open [Baldissera88/winget-pkgs](https://github.com/Baldissera88/winget-pkgs) on GitHub and select **Sync fork**. The pull request that `wingetcreate` opens starts from the fork, so an old fork gives a pull request with conflicts or old files.

6. **Publish the GitHub release.** On GitHub, create a release with the tag `v<version>`, for example `v2.1.0`, on the pushed commit, with the title `PolicyVice 2.1.0`. In the description put only the release notes: the new, changed and fixed parts of the changelog section, without its title and date. Do not attach files, and do not write a *Verify this download* block or a *Deployment* table. Do not mark a normal release as a pre-release: PolicyVice asks GitHub for the latest release, which leaves pre-releases out, and the winget pull request is skipped for them.

   When the release is published, the workflow:

   1. Builds `PolicyVice.exe` and `PolicyVice.msi` with `package.sh`, and runs the tests.
   2. Reads the version and product code from the MSI. It stops when the tag and the version in `PolicyVice.wxs` differ.
   3. Writes `SHA256SUMS.txt` for the exe and the MSI.
   4. Signs a build provenance attestation for both files, so `gh attestation verify` can show that GitHub built them from this repository.
   5. Uploads `PolicyVice.exe`, `PolicyVice.msi` and `SHA256SUMS.txt` to the release.
   6. Rewrites the release description: a **Verify this download** block first, with the checksums and the commands `Get-FileHash` and `gh attestation verify`, and the commit; then **What's new** with your notes; then a **Deployment** table with the product code and the install and uninstall commands. PolicyVice reads the *What's new* part for its own update dialog, so keep those headings as they are.
   7. Writes the winget manifests (`DanielBaldissera.PolicyVice`) with `winget/manifests.sh` and keeps them as the `winget-<version>` artifact.
   8. For a release that is not a pre-release, a second job submits the manifests to [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) with `wingetcreate`, which opens the pull request from the fork. It needs the `WINGET_TOKEN` secret. Without it, the job says so and stops.

7. **Check the release.** Open the release page and read the description. Download the files and compare them:

   ```powershell
   Get-FileHash .\PolicyVice.msi -Algorithm SHA256     # compare with SHA256SUMS.txt
   gh attestation verify .\PolicyVice.msi -R Baldissera88/PolicyVice
   ```

   Then look at the winget pull request, and answer the questions of its checks. If the workflow failed, fix the cause, push, and run the workflow again from the **Actions** page. A release that has no `SHA256SUMS.txt` is offered to users only as a download, not as an update they can install from PolicyVice.

## Screenshots

The pictures in `README.md` come from the app itself, with made-up data for CONTOSO-PC042. Take them again when the look of PolicyVice changes. Build first, then run from the folder with `PolicyVice.exe`. The screen must be large, or the window is cut off:

```sh
X='xvfb-run -a -s "-screen 0 1920x1600x24" mono PolicyVice.exe --demo'
eval $X --theme vice --size 1480x1350 --shot docs/images/policyvice-overview.png
eval $X --theme vice --size 1480x860 --tab settings --select "AllowRealtimeMonitoring" --shot docs/images/policyvice-settings.png
eval $X --theme vice --size 1480x860 --tab profiles --select "Update ring" --shot docs/images/policyvice-profiles.png
eval $X --theme vice --size 1480x1130 --tab device --shot docs/images/policyvice-device.png
eval $X --theme vice --size 1040x640 --page lookup --select "AllowRealtime" --shot docs/images/policyvice-lookup.png
eval $X --theme vice --size 1040x700 --page settings --select names --shot docs/images/policyvice-settings-names.png
eval $X --theme vice --size 1040x760 --page settings --select updates --shot docs/images/policyvice-settings-updates.png
eval $X --theme vice --size 1480x860 --page palette --select sync --shot docs/images/policyvice-palette.png
eval $X --theme vice --size 1480x860 --page account --shot docs/images/policyvice-account.png
eval $X --theme vice --size 1480x860 --tab intune --shot docs/images/policyvice-intune.png
eval $X --theme vice --size 760x700 --shot docs/images/policyvice-narrow.png
eval $X --theme vice --size 1480x860 --signedout --tab profiles --shot docs/images/policyvice-signedout.png
```

Use `--theme light`, `dark`, `terminal` and `synthwave` with `--size 1480x1000` for the theme pictures (the Amber theme has no picture). `--tab <name or number>` picks a tab, and `--select` picks a setting or a profile on it. `--page` picks a window or a page: `about`, `settings` (with `--select <subject>`: `general`, `reading`, `names`, `updates`, `logvice`, `data` or `needs`), `lookup` (with `--select <query>`), `palette` (the Ctrl+K box, with `--select <text to type>`), `account`, `help`, `help-problem`, `help-feature`, `help-author` and `update`. `--signedout` shows the demo as if nobody had signed in. A run with `--shot` saves nothing to the registry and makes no update check. Take every picture again after the version bump, so the status bar shows the new version. Look at each picture before you commit it, and remove pictures that no page links to.

## Before a release: checklist

Try these on a Windows PC for the parts the release changes, and at least:

- [ ] Read a real device: the settings, findings, Intune apps and scripts, MDM events and the Device tab show data, and Sync works.
- [ ] Sign in with a work account. Names, Intune profiles and the Intune device details appear. Sign out removes them. With Stay signed in on, the next start signs in without a prompt, and Sign out removes the saved file under `%LOCALAPPDATA%\PolicyVice`.
- [ ] Take a snapshot, compare, and export, including **Export > Device report** (HTML, and PDF when Microsoft Edge is installed).
- [ ] The MSI: a clean install, an upgrade over the previous release with PolicyVice open, a repair as a standard user (it must not run `taskkill.exe`), and an uninstall. The upgrade closes the running PolicyVice and needs no restart.
- [ ] The update from the previous release, once published: Settings > Updates > Check now, then Install, with the MSI install and with a copy in a folder. PolicyVice opens again in the new version.
- [ ] The policies in `policy/` load in the Group Policy editor, and each value in `HKLM\SOFTWARE\Policies\PolicyVice` has its effect: `DisableUpdateCheck`, `DisableUpdateInstall`, `DisableSignIn`, `StaySignedIn`, `ClientId` and `DisableHistory`.
- [ ] Anything that failed is in the changelog or fixed before the release.
