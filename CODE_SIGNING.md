# Code signing policy

**Status:** PaperRoute Tracker's Windows releases are not code-signed yet. The project applied to the [SignPath Foundation](https://signpath.org) for free code signing for open-source projects on October 30, 2026, after v0.9.2 was published. On October 31, 2026, SignPath declined for now: the Foundation program looks for signs of public adoption that a young project does not yet have, and welcomes a new application later ([#216](https://github.com/JUhalt/PaperRoute-Tracker/issues/216)). Until releases are signed, your browser and Windows may warn before Setup runs; the User Guide's [Installing](docs/USER_GUIDE.md#installing) section explains the warning and how to check a download against `SHA256SUMS.txt`.

When signing begins, this section will read: "Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)."

## What is signed

- Only files built from this repository's source code by the release workflow: PaperRoute's own program files (`PaperRouteTracker.exe` and `PaperRouteTracker.dll`, and from v1.1 also `PaperRoute.ViewModels.dll`, `PaperRoute.Core.dll` and `PaperRoute.Platform.dll`) and, if SignPath's terms allow it, the Setup program that installs them.
- Third-party libraries and the bundled .NET runtime are shipped as their publishers released them and are never signed with PaperRoute's certificate. Their names, versions and licenses are in [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt).
- Every signed file carries the product name "PaperRoute Tracker" and the version of the release it belongs to.

<!-- == What 1.1's packages for Linux and macOS carry (#437, NOTES) == -->
## Linux and macOS

From v1.1, PaperRoute is also released for Linux and macOS, built by the same release workflow from the same tag.

- **Windows**: as above. Setup and PaperRoute's program files are not code-signed until a signing application is approved ([#216](https://github.com/JUhalt/PaperRoute-Tracker/issues/216)).
- **Linux**: the AppImage is not signed. Check it against `SHA256SUMS.txt`, as the User Guide's [Installing](docs/guide-v11/installing.md#checking-a-download) page describes.
- **macOS**: each zipped app carries an ad hoc signature, made by the release workflow with `codesign` and no certificate. An ad hoc signature is not a Developer ID, and the app is not notarised by Apple, because the project pays no Apple fee; so macOS asks you to confirm the first time you open it. No step of the guide turns off Gatekeeper.
- The ad hoc signature seals the whole bundle: PaperRoute's own program, `PaperRouteTracker`, and its libraries, and also the third-party libraries, the bundled .NET runtime and Velopack's updater inside it, because macOS runs no program file of a bundle without a signature. An ad hoc signature uses no certificate and names no one: it shows only that the bundle has not changed since the release workflow built it. The third-party files' names, versions and licenses are in [`THIRD-PARTY-NOTICES.txt`](THIRD-PARTY-NOTICES.txt).

## How a release is built and signed

- Releases are built only by [`.github/workflows/release.yml`](.github/workflows/release.yml), on GitHub-hosted runners, from a clean checkout of a `v*` tag on `master`, or of a `v1.0.*` patch tag on `release/v1.0.x`, with no files carried over from earlier builds. Before it builds anything, the workflow refuses a tag whose commit is not on `master`, unless it is a 1.0 tag whose commit is on `release/v1.0.x`; no other branch counts. The maintainer checks the same before making the tag.
- The workflow uploads the unsigned files as a workflow artifact and submits them to SignPath, which verifies where they came from: the repository, the branch, the commit and the build job.
- Every signing request is approved by hand by an approver listed below before anything is signed.
- Signing happens before `SHA256SUMS.txt` is written and before the release is published, so the published checksums are those of the signed files.
- Build scripts and workflow files are source code too: they change only through the same reviewed pull requests as the app.

The signing step is added to the release workflow if a signing application is approved; until then the workflow publishes unsigned builds as described above.

<!-- == The release's jobs after the build job (#437, RW2B) == -->

The same workflow can be started by hand as a rehearsal, by someone with write access to the repository: it builds every system's files from the branch it is started on, under a test identity unless the maintainer chooses the release identity from `master`, uploads them into one draft release named `rehearsal-<run number>`, checks the draft as it would check a release, and then deletes the draft, unless the person who started a test-identity rehearsal asked to keep it. A rehearsal never publishes and never makes a git tag: only the run of a pushed `v*` tag reaches the publish step, and a rehearsal is never a substitute for that run.

## Team and roles

| Role | Members |
| --- | --- |
| Committers and reviewers | [Joshua Uhalt (@JUhalt)](https://github.com/JUhalt), the project's maintainer |
| Approvers | [Joshua Uhalt (@JUhalt)](https://github.com/JUhalt) |

Every change reaches `master` through a pull request that the maintainer reviews and merges after the automated build and tests pass. Some changes are prepared with an AI coding assistant; they are reviewed and merged the same way, and their commits say so. Everyone in these roles uses multi-factor authentication on GitHub and on SignPath.

## Privacy

PaperRoute sends no usage data, telemetry or crash reports. What it can contact, and what it sends, is in the [privacy policy](PRIVACY.md).

## Reporting a problem

Report a suspected security problem privately, as described in the [security policy](.github/SECURITY.md).
