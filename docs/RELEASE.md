# Releasing PolicyVice

How a release is made. The author builds and tests on the PC, then publishes a GitHub release with only the release notes. Everything else is done by the [Build workflow](../.github/workflows/build.yml) on GitHub. Nothing is signed: the exe and the MSI are unsigned, and the build is attested instead.

## What you need

- Git and the [GitHub CLI](https://cli.github.com/) (`gh auth login` once), or the GitHub web page for the release.
- To check a build before you push: Mono and msitools for `build.sh`, `package.sh` and `tests/run.sh`, or Windows with .NET Framework 4.5 or later for `build.ps1`.
- For screenshots: Xvfb (`xvfb-run`) with Mono, and Python with Pillow to crop and shrink them.
- Optional, for `release-check.sh`: `tesseract` and ImageMagick (`convert`), to read the text in the pictures for Linux paths.

## Steps

1. **Bump the version.** On a clean `main`:

   ```sh
   ./bump.sh 2.1.0
   ```

   or `.\bump.ps1 2.1.0` on Windows. It writes the version to `PolicyVice.wxs` with a new product code (the upgrade code `3C84D289-D136-4103-B7CB-9E978F088172` stays, so the MSI upgrades the old version) and to `src/AssemblyInfo.cs`, and adds an empty dated section at the top of `CHANGELOG.md`. It refuses a version that is not higher than the current one. It also sets the build date in `src/Program.cs` and, in `README.md`, the version badge, the uninstall command and the detection product code. In `CHANGELOG.md` it adds a dated section and a row in the **At a glance** table, and moves the `(latest)` mark to the new version.

2. **Write the changelog.** Fill in the new section in `CHANGELOG.md` in the same style as the others: a table with the product code, the upgrade code and the files, one short sentence on the release, then what is new, changed and fixed in parts with a `###` heading. Write the highlights in the At a glance row too, and the upgrade text on the `(latest)` row. This text is what users read, and PolicyVice shows it in Settings > Updates > What's new: `build.sh` and `build.ps1` put `CHANGELOG.md` into the exe, so keep the form `## PolicyVice <version>`, a date line, then bullets.

3. **Check.** `./release-check.sh` checks that the version is the same in `src/AssemblyInfo.cs`, `PolicyVice.wxs` and the README badge, that the README has the product code of the MSI, that the top section of `CHANGELOG.md` is this version with a date and items, that no picture in `docs/images` shows a Linux path (`/tmp/`, `/root/`, `/home/`: in its bytes, and in its text when `tesseract` is installed), that no tracked file has a word that must not be in the repository, and that every picture in `docs/images` is linked from a Markdown file. It then runs `./build.sh` and `./tests/run.sh`. `./release-check.sh --no-tests` skips the build and the tests, and `PV_NO_OCR=1` skips reading the pictures. It stops at the first problem.

4. **Build.** `./build.sh` must print `EXE_OK`, or `.\build.ps1` on Windows. `./package.sh` builds the exe and the MSI and must print `PACKAGE_OK`.

5. **Test.** `./tests/run.sh` must pass. Go through the checklist below for anything that changed. Then commit and push:

   ```sh
   git commit -am "PolicyVice 2.1.0"
   git push
   ```

   The workflow runs on the push, builds and tests, and keeps `PolicyVice.exe`, `PolicyVice.msi` and `SHA256SUMS.txt` as an artifact of the run. Check that it is green before you publish.

6. **Publish the GitHub release.** On GitHub, create a release with the tag `v<version>`, for example `v2.1.0`, on the pushed commit, with the title `PolicyVice 2.1.0`. In the description put only the release notes: the new, changed and fixed parts of the changelog section, without its title, date and table. Do not attach files, and do not write a *Verify this download* block or a *Deployment* table. Do not mark a normal release as a pre-release: PolicyVice asks GitHub for the latest release, which leaves pre-releases out.

   When the release is published, the workflow:

   1. Builds `PolicyVice.exe` and `PolicyVice.msi` with `package.sh`, and runs the tests.
   2. Reads the version and product code from the MSI. It stops when the tag and the version in `PolicyVice.wxs` differ.
   3. Writes `SHA256SUMS.txt` for the exe and the MSI.
   4. Signs a build provenance attestation for both files, so `gh attestation verify` can show that GitHub built them from this repository.
   5. Uploads `PolicyVice.exe`, `PolicyVice.msi` and `SHA256SUMS.txt` to the release.
   6. Rewrites the release description: a **Verify this download** block first, with the checksums and the commands `Get-FileHash` and `gh attestation verify`, and the commit; then **What's new** with your notes; then a **Deployment** table with the product code and the install and uninstall commands. PolicyVice reads the *What's new* part for its own update dialog, so keep those headings as they are.

7. **Check the release.** Open the release page and read the description. Download the files and compare them:

   ```powershell
   Get-FileHash .\PolicyVice.msi -Algorithm SHA256     # compare with SHA256SUMS.txt
   gh attestation verify .\PolicyVice.msi -R Baldissera88/PolicyVice
   ```

   If the workflow failed, fix the cause, push, and run the workflow again from the **Actions** page. A release that has no `SHA256SUMS.txt` is offered to users only as a download, not as an update they can install from PolicyVice.

## Screenshots

The pictures in `README.md` come from the app itself, with made-up data for CONTOSO-PC042, the user Anna Hansen and the tenant Contoso. Take all of them again for every release, after the version bump, so the status bar shows the new version and the new look. Build first, then run from the folder with `PolicyVice.exe`. The screen must be large, or the window is cut off.

**1. Take the pictures.** Each command writes a raw picture to a work folder. A raw picture has the black frame of the window, 8 pixels at the right and 27 at the bottom.

```sh
RAW=$(mktemp -d)
S() { n=$1; shift; xvfb-run -a -s "-screen 0 1920x1600x24" mono PolicyVice.exe --demo --shot "$RAW/$n.png" "$@"; }
V="--theme vice"; N="--layout new"

# The classic layout
S policyvice-overview $V --size 1480x1350
S policyvice-settings $V --size 1480x860 --tab settings --select AllowRealtimeMonitoring
S policyvice-profiles $V --size 1480x860 --tab profiles --select "Update ring"
S policyvice-device $V --size 1480x1130 --tab device
S policyvice-intune $V --size 1480x860 --tab intune
S policyvice-devices $V --size 1480x1000 --tab devices --select CONTOSO-PC017
S policyvice-remote $V --size 1480x860 --computer CONTOSO-PC017 --tab settings
S policyvice-signedout $V --size 1480x860 --signedout --tab profiles
S policyvice-narrow $V --size 760x700
S policyvice-palette $V --size 1480x860 --page palette --select sync
S policyvice-account $V --size 1480x860 --page account
S policyvice-lookup $V --size 1040x640 --page lookup --select AllowRealtime
S policyvice-settings-names $V --size 1040x700 --page settings --select names
S policyvice-settings-updates $V --size 1040x760 --page settings --select updates
S policyvice-connect $V --size 1040x760 --page connect
S policyvice-connect-error $V --size 1040x860 --page connect --select error
for t in light dark terminal synthwave; do S policyvice-$t --theme $t --size 1480x1000; done

# The new layout
S policyvice-new-home $V $N --page home --size 1320x860
S policyvice-new-home-light --theme light $N --page home --size 1320x860
S policyvice-new-policies $V $N --page policies --tab settings --select Realtime --size 1320x860
S policyvice-new-intune $V $N --page intune --tab profiles --select "Update ring" --size 1320x860
S policyvice-new-devices $V $N --page devices --select CONTOSO-PC017 --size 1320x860
S policyvice-new-reports $V $N --page reports --size 1320x860
S policyvice-new-settings $V $N --page settings --select updates --size 1320x860
S policyvice-new-palette $V $N --page palette --select sync --size 1320x860
S policyvice-new-folded $V $N --fold --page policies --tab settings --select Realtime --size 1320x860
S policyvice-new-narrow --theme dark $N --page home --size 900x700
S policyvice-new-scale $V $N --scale 125 --page home --size 1600x1080

# The version card of 3.1.0, cropped to the top of the window afterwards
for st in checking uptodate available failed managed; do S policyvice-version-$st $V --update $st --size 1100x330; done
# (the pictures are named policyvice-version-ready for available and policyvice-version-unreachable for failed)

# Windows of 3.0
S policyvice-update $V --page update --size 900x620
S policyvice-whatsnew $V --page whatsnew --size 900x760
S policyvice-collect $V --page collect --size 900x560
S policyvice-usage-ask $V --page usage-ask --size 900x600
S policyvice-usage $V --page usage --size 900x700
```

**2. Crop and shrink them.** Cut the black frame, and save each as a PNG with 256 colours into `docs/images`:

```sh
python3 - "$RAW" <<'PY'
import glob, os, sys
from PIL import Image
for f in sorted(glob.glob(os.path.join(sys.argv[1], "*.png"))):
    im = Image.open(f).convert("RGB")
    w, h = im.size
    im = im.crop((0, 0, w - 8, h - 27))
    if os.path.basename(f).startswith("policyvice-version-"): im = im.crop((0, 0, im.width, 262))
    q = im.quantize(256, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE)
    q.save(os.path.join("docs/images", os.path.basename(f)), optimize=True)
PY
```

**3. Look at every picture** with an image viewer, not only the new ones. Check that the version in the status bar is the new one, that every name is made up, and that every path is a Windows path (`C:\Users\ada\AppData\Local\PolicyVice`), never a Linux one. Then `./release-check.sh` reads the text of the pictures with `tesseract` and fails on `/tmp/`, `/root/` and `/home/`, and on a picture that no Markdown file links to. Retake a picture with a Linux path, and remove a picture that no page links to.

**Options for pictures.**

- `--shot <file>` saves a picture of the window or the page and closes. A run with `--shot` saves nothing to the registry, makes no update check, sends no usage data and asks no question.
- `--size WxH` sets the size, `--theme <name>` the theme, `--tab <name or number>` the tab (`devices` with `--select <device>` picks and reads that device), and `--select` picks a setting or a profile on the tab, or a subject or a text on a page.
- `--layout new` shows the new layout. In it `--page` takes a page of the sidebar: `home`, `policies`, `intune`, `events`, `thispc`, `devices` or `reports`, with `--tab` for the tab of that page. `--fold` folds the sidebar, `--range 24h|3d|7d|30d|90d` sets the time range, and `--scale 125` draws the window as Windows does at 125 %. `--offline` shows the lost connection bar.
- `--page` for a window: `about`, `settings` (with `--select <subject>`: `general`, `appearance`, `reading`, `names`, `updates`, `logvice` (Vice tools), `data` or `needs`; in the new layout it is the Settings page of the window), `lookup` (with `--select <query>`), `palette` (the Ctrl+K box, with `--select <text to type>`), `account`, `connect` (with `--select progress` or `--select error`), `help`, `help-problem`, `help-feature`, `help-author`, `update` (a made-up newer release), `whatsnew`, `collect` (a made-up run, with `--select running` half way), `usage-ask` (the question), `usage` (What is sent), and the Vice tools windows `tool-get`, `tool-progress`, `tool-failed`, `tool-pe`, `tool-deploying` and `trackvice-get`.
- `--update <state>` sets the version card of the Start page, in both layouts: `uptodate` (the default, checked at 08:41), `available`, `noinstall` (available, installs managed by the organization), `checking`, `failed`, `off` or `managed`. A picture never asks GitHub.
- `--computer <name>` opens the demo on a remote PC, with the banner. `--signedout` shows the demo as if nobody had signed in.

## Before a release: checklist

Try these on a Windows PC for the parts the release changes, and at least:

- [ ] Read a real device: the settings, findings, Intune apps and scripts, MDM events and the Device tab show data, and Sync works.
- [ ] Sign in with a work account. Names, Intune profiles and the Intune device details appear. Sign out removes them. With Stay signed in on, the next start signs in without a prompt, and Sign out removes the saved file under `%LOCALAPPDATA%\PolicyVice`.
- [ ] Take a snapshot, compare, and export, including **Export > Device report** (HTML, and PDF when Microsoft Edge is installed).
- [ ] The MSI: a clean install, an upgrade over the previous release with PolicyVice open, a repair as a standard user (it must not run `taskkill.exe`), and an uninstall. The upgrade closes the running PolicyVice and needs no restart.
- [ ] The update from the previous release, once published: Settings > Updates > Check now, then Install, with the MSI install and with a copy in a folder. PolicyVice opens again in the new version.
- [ ] The policies in `policy/` load in the Group Policy editor, and each value in `HKLM\SOFTWARE\Policies\PolicyVice` has its effect: `DisableUpdateCheck`, `DisableUpdateInstall`, `DisableSignIn`, `StaySignedIn`, `ClientId`, `SignInMethod` `DisableHistory`, `DisableUsageData` and `Layout`.
- [ ] The new parts, in [TESTING.md](TESTING.md): the new layout, updates, usage data, Collect diagnostics, the Vice tools, a lost connection and Settings (parts 27 to 33).
- [ ] `PolicyVice.exe /snapshot x.json` as SYSTEM exits with 0 or 2, writes the file and shows no window. TrackVice runs it that way, and the file names `PolicyVice.exe`, `PolicyVice.msi` and `SHA256SUMS.txt` stay the same in every release.
- [ ] Usage data: the question on a fresh profile, **What is sent**, turning it off, and the policy `DisableUsageData`. After the release, check the first days in Application Insights (`customEvents | where cloud_RoleInstance == 'PolicyVice'`).
- [ ] Anything that failed is in the changelog or fixed before the release.
