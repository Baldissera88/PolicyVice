# Code signing policy

PolicyVice releases (`PolicyVice.exe` and `PolicyVice.msi`) are built by GitHub Actions from this public repository, from the tagged commit of each release. Nothing is built or signed on a personal computer.

## Signing

PolicyVice has applied to the SignPath Foundation program for open source projects. Once it is accepted, Windows release files will be signed with:

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

Until then, release files are not signed. Each release has `SHA256SUMS.txt` and a build attestation that links the files to the workflow run that built them, see [SECURITY.md](SECURITY.md#checking-a-download).

Only files built from this repository's own source code are signed. Every signing request is approved by hand for each release.

## Team roles

| Role | Members |
|---|---|
| Authors (committers) | [Daniel L. Baldissera](https://github.com/Baldissera88) |
| Reviewers | [Daniel L. Baldissera](https://github.com/Baldissera88) |
| Approvers (approve each signing request) | [Daniel L. Baldissera](https://github.com/Baldissera88) |

Changes from other people come as pull requests and are reviewed before they are merged. Team members use multi-factor authentication for GitHub and SignPath.

## Privacy

See the [privacy policy](PRIVACY.md).
