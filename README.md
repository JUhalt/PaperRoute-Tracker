<p align="center">
  <img src="docs/paperroute-logo.png" width="160" alt="PaperRoute logo">
</p>

# PaperRoute

[![CI](https://github.com/JUhalt/PaperRoute-Tracker/actions/workflows/build.yml/badge.svg)](https://github.com/JUhalt/PaperRoute-Tracker/actions/workflows/build.yml)
[![Latest Release](https://img.shields.io/github/v/release/JUhalt/PaperRoute-Tracker)](https://github.com/JUhalt/PaperRoute-Tracker/releases/latest)
[![License: GPL-3.0-only](https://img.shields.io/badge/License-GPL--3.0--only-blue.svg)](LICENSE.txt)

**Local-first, privacy-focused app for tracking academic manuscripts from draft through submission, revision, and publication.**

> **Track • Submit • Publish**

PaperRoute Tracker helps researchers manage manuscripts from idea through submission, peer review, revision, publication—or the File Drawer—without requiring an account or sending the core workflow database to a cloud service.

## Current status

- **Stable:** [v1.0.1 — Certification Follow-ups](https://github.com/JUhalt/PaperRoute-Tracker/releases/tag/v1.0.1) is for Windows 11. It is a patch for v1.0.0 on the same app, with what 1.0's certification noted. It fixes six ways to lose people, affiliations or typed text on the manuscript page, or to have unsaved edits written early, each present since v0.9.2 or earlier. It keeps the Schema 9 library, so v1.0.0 can still open a library it has used. It builds on v1.0.0, which is 1.0, the release to trust with your real publication pipeline. It also builds on v0.9.2, which readied PaperRoute for 1.0: your files and your library are harder to lose and easier to recover, and PaperRoute can be worked from the keyboard and with a screen reader throughout. And it builds on v0.9, which helps you decide where a manuscript should go: a journal shortlist for each manuscript, a guide to choosing a journal, journal facts and metrics from open indexes, journals that publish work like yours, your own citations, a teaching example library, packet export with RO-Crate metadata, and optional AI help, all under one local-first rule with a **Work offline** switch. See the [v1.0.1 release notes](docs/releases/1.0.1.md), the [v1.0.0 release notes](docs/releases/1.0.0.md), the [v0.9.2 release notes](docs/releases/0.9.2.md), the [v0.9 release notes](docs/releases/0.9.0.md), and the [user guide](docs/USER_GUIDE.md).
- **Next:** [v1.1 — macOS and Linux](https://github.com/JUhalt/PaperRoute-Tracker/milestone/15): PaperRoute on macOS and Linux as well as Windows, with everything 1.0 does. It is at its release candidate, [1.1.0-rc.1](https://github.com/JUhalt/PaperRoute-Tracker/releases/tag/v1.1.0-rc.1): everything planned for 1.1 is in it, and it is now checked on each system before the Stable 1.1.0. The newest build to try is on the [Releases page](https://github.com/JUhalt/PaperRoute-Tracker/releases), marked **Pre-release**. Until 1.1.0 is out, v1.0.1 stays the Stable version for Windows; the two work on the same library. See [Trying 1.1 before its release](#trying-11-before-its-release-windows-linux-and-macos) below.

v0.9 moves the library to Schema 9, which v0.8 cannot open, so keep a backup made with v0.8 before upgrading. The [upgrade notes](UPGRADE_NOTES.md) explain the save and compatibility boundaries.

**New to PaperRoute?** Start with the [PaperRoute User Guide](https://github.com/JUhalt/PaperRoute-Tracker/blob/v1.0.1/docs/USER_GUIDE.md) for a Quick Start, feature tour, and task-oriented "How do I...?" reference. PaperRoute 1.1 has [its own guide](docs/guide-v11/index.md), which also opens inside the app with **F1**.

<p align="center">
  <img src="docs/images/board.png" width="860" alt="The PaperRoute board: pipeline cards with stage, what needs attention, target journal, and each manuscript's route so far (fictional sample data)">
</p>

<p align="center"><em>The pictures on this page show the 1.1.0 release candidate with its example library of made-up manuscripts.</em></p>

## What PaperRoute does

### Track the whole route

- **Pipeline, Published, and File Drawer shelves** for the complete manuscript lifecycle. A filed manuscript can return to the active Pipeline.
- **Needs Attention** for overdue revisions, long reviews, missing target journals, and recent rejections.
- **Search, stage filtering, and sorting** across the manuscript library.
- **Visual Route View** showing submissions, decisions, revisions, and reroutes in order.
- **Version History** with immutable managed snapshots, linked files, or metadata-only versions associated with submissions, decisions, and revision rounds.
- **Work types and colored tags** to sort articles from preprints, posters, and chapters, and to group work your own way.

<p align="center">
  <img src="docs/images/deadlines.png" width="860" alt="The Deadlines page: overdue, today, next 7 days, and later items, each with its own actions (fictional sample data)">
</p>

### Learn from your routes

- **Route maps** draw a manuscript's whole route to scale, colored by who held it (the journal, you, or production), with every decision and resubmission numbered and explained. They show a student, or a researcher looking back, how much of publishing is waiting and how much is work.
- **Insights** from your own records: median time to a first decision and to acceptance, your history with each journal, and every published route side by side from day 0. Missing dates are left out, never estimated.
- **Pipeline and Route reports** to share with a supervisor or coauthor, as one web page to print or save as PDF, without notes, reviewer comments, or file paths.
- **Your citations**: how your published work has been cited, from OpenAlex, with each figure's definition. You confirm which works are yours.

<p align="center">
  <img src="docs/images/route-map.png" width="860" alt="A route map: 264 days from first submission to publication, drawn to scale and colored by who held the manuscript, with each decision and resubmission numbered and explained (fictional sample data)">
</p>

### Choose where to submit

- **Journal shortlist** for each manuscript: Considering, Preferred, Backup, and Ruled out, with your reasons, offered again when a manuscript is rerouted.
- **Choosing a journal:** trust questions adapted from Think. Check. Submit. (CC BY 4.0) and PaperRoute's own fit questions, with your history with each journal beside them.
- **Journal facts and metrics** from DOAJ and OpenAlex, previewed before anything is filled in, each with its source and date. Metrics are never combined into a score.
- **Find Journals...** suggests journals that recently published work matching keywords you review, with the evidence for each; nothing is scored or ranked.
- **Read Author Instructions...**, with the optional AI assistant, turns a journal's pasted instructions for authors into checklist requirements, each checked against the sentence it came from.

### Prepare and submit

- **Journal submission history** with manuscript numbers, dates, notes, and publisher portal links.
- **Reusable Journal Library** with favorites and a watch list, homepages, submission portals, and checklist templates.
- **Per-journal readiness checklists** applied to a manuscript and tracked as unresolved, complete, or not applicable. Readiness is advisory and never records a submission by itself.
- **Submission Packet Vault** that preserves the exact files prepared for a journal as managed copies, external links, or metadata-only records, with optional local SHA-256 checks that report unchanged, changed, or missing files. **Export Packet...** saves a packet's chosen files as a .zip with a summary page, a checksum list, and RO-Crate metadata, after showing any author names hidden inside the files.

### Revise and respond

- **Editorial decisions** including desk rejection, revision requests, acceptance, and revision deadlines.
- **Reviewer Response Matrix** for reviewer and editor comments, statuses, draft responses, manuscript locations, and an editable response-to-reviewers export.
- **Optional AI assistant**, off until you turn it on, with your own Claude key or a model on your computer: read a decision letter into the decision and reviewer comments, or start a response or a cover letter. Each window shows what it sends, and to whom, before sending, and nothing changes until you accept.
- **Correspondence and local-file tracking** for decision letters, reviewer comments, response letters, and revised manuscripts.
- **Deadlines** for everything that needs action, grouped Overdue, Today, Next 7 days, Later, and No date: revision deadlines with reviewer-comment progress, journal follow-ups, your reminders, and unfinished submission preparation. **Postpone** changes the date where it lives. Optional Windows notifications and portable `.ics` calendar export.

### Describe and publish

- **DOI & Crossref enrichment** with a preview; only selected fields are applied, and Crossref never changes stage, shelf, or target journal.
- **Publication check**, only when you ask: has a tracked manuscript appeared, by its DOI, its preprint's published version, its title, or your ORCID works? **Mark Published** records it after showing exactly what will change; **Fill Blanks** completes empty publication fields and never replaces a value.
- **ORCID public-profile import** of names, affiliations, and works, with explicit control over whether dated works go to Published.
- **Reusable authors and affiliations** with manuscript-specific order, corresponding-author designation, and optional ORCID iDs.
- **BibTeX and RIS** import with review-before-import and duplicate detection, plus export of selected records.
- **Publication & CV exports** to plain text, Markdown, and HTML.
- **Preprint and project links** for OSF-style resources and other destinations, without storing publisher credentials.

### Keep your data yours

- **Local-first storage** and a managed local document library; no PaperRoute account.
- **Online services and Work offline**: one list of every service PaperRoute can contact and exactly what it sends, and one switch that stops them all.
- **Example library for teaching**: a fictional research group's manuscripts in a separate window; your own library is never opened.
- **Portable ZIP backup and restore** with validation, a preview, and an emergency pre-restore backup.
- **Excel import/export**, legacy tracker import, and a column-mapping wizard for arbitrary spreadsheets.
- **Light, Dark, and Follow Windows themes** and a built-in offline **User Guide**.

The [User Guide](docs/USER_GUIDE.md) explains each workflow in detail.

## Privacy and local-first design

PaperRoute is designed so that its core manuscript-tracking workflow works offline. No PaperRoute account is required, and PaperRoute sends no usage data, telemetry or crash reports; the [privacy policy](PRIVACY.md) lists everything it can contact.

The one request PaperRoute makes by itself is the update check when it starts: it reads the list of PaperRoute releases and sends nothing about you or your library. Every other online feature starts only when you ask: Crossref and ORCID lookups, journal facts from DOAJ and OpenAlex, Find Journals, your citations, and the optional AI assistant. **Settings → Preferences... → Online services** (in 1.1, the **Online services** tab of **Settings**) lists each one with the hosts it contacts and exactly what it sends; **Check for updates when PaperRoute starts**, under **Updates** on the same page, turns the startup check off, and **Work offline** stops them all. Lookups are read-only and previewed before anything is applied. The AI assistant is off until you turn it on and shows what it will send, and to whom, before sending. Keys you add, such as an OpenAlex or AI assistant key, are kept by your system for your account (encrypted for your Windows account on Windows, in your login keychain on macOS, in your keyring on Linux) and never stored in settings, backups, exports, or Diagnostics; PaperRoute includes no keys of its own. PaperRoute stores no ORCID password, OAuth token, or client secret, and no publisher credentials.

PaperRoute stores its data on your computer, and copies of your files in `PaperRoute Library` in your Documents folder:

- Windows: `%LocalAppData%\PaperRoute\`
- Linux: `~/.local/share/PaperRoute/`
- macOS: `~/Library/Application Support/PaperRoute/`

Launches under a debugger use an isolated development profile instead: a `PaperRoute-Dev` folder beside the one above, with managed copies in `PaperRoute Dev Library` in Documents. This prevents experimental schema or UI work from modifying the stable library.

The manuscript database, automatic backup, settings, and storage-schema metadata are stored in the active profile. Managed document copies are stored in the corresponding PaperRoute managed library.

When legacy ManuscriptPipeline storage is migrated, PaperRoute retains the legacy source data where possible for rollback and recovery rather than silently deleting it.

## Installing PaperRoute

**Stable, on Windows 11:** download the PaperRoute Setup executable from the [latest Stable release](https://github.com/JUhalt/PaperRoute-Tracker/releases/latest) and run it. Setup is not code-signed yet (see the [Code signing policy](CODE_SIGNING.md)), so your browser and Windows may warn before it runs; the User Guide's [Installing](docs/USER_GUIDE.md#installing) section explains the warnings, how to check the download against `SHA256SUMS.txt`, which Windows versions are supported, and what "Install Partially Succeeded" means. [Uninstalling](docs/USER_GUIDE.md#uninstalling) says what is removed and what stays.

Fresh installations default to the **Stable** update channel. Users who want prereleases of 1.0.x can choose **Preview** under **Settings → Preferences... → Update channel**; that channel never offers 1.1. Use **Settings → Check for Updates...** to check immediately.

### Trying 1.1 before its release (Windows, Linux and macOS)

A Preview or a release candidate is not a Stable release. It saves to the same library as 1.0.x, so first make a backup in 1.0.x (**Settings → Backup Library...**) and keep it. On the [Releases page](https://github.com/JUhalt/PaperRoute-Tracker/releases), open the newest 1.1.0 release marked **Pre-release**, and download the file for your system:

- **Windows 11 (x64):** the file ending in `-Setup.exe`. It installs beside 1.0.x as a separate app, **PaperRoute Tracker Preview**.
- **Linux (x64, Ubuntu 24.04 or later):** the file ending in `.AppImage`. Make it executable, then open it.
- **macOS 15 or later:** the zip with `osx-arm64` in its name for Apple silicon, or `osx-x64` for Intel. Move the app to Applications before you open it.

The files are not signed by a paid certificate, so Windows and macOS ask you to confirm the first time. The [install guide](docs/guide-v11/installing.md) has every step, and the [upgrade notes](UPGRADE_NOTES.md#moving-from-v10x-to-v11) say how 1.1 and 1.0.x share a library and what changes for you.

### Portable CI build

Each run of the repository's **CI** workflow keeps what it packed for each system as an artifact, for smoke testing: `PaperRoute-Setup-win-x64`, `PaperRoute-packed-linux-x64`, `PaperRoute-packed-osx-arm64-zip` and `PaperRoute-packed-osx-x64-zip`. They are packed under a test identity, not PaperRoute's own, and a developer build from source does not update itself; install a published release to test the updater.

## Importing existing work

Choose **Import & Export → Import Spreadsheet...**. It is in 1.0.x on Windows, and in 1.1 on all three systems from its release candidate 1.1.0-rc.1 on; Preview 1 and Preview 2 do not have it.

PaperRoute uses three import paths automatically:

### 1. Standard PaperRoute workbook

Use **Import & Export → Get Import Template...** to generate the supported multi-sheet workbook. It contains:

- `Manuscripts`
- `Submissions`
- `Decisions`
- `Correspondence`

This workbook exchanges the supported manuscript, submission, decision, and correspondence fields. It does not preserve the full library, including Version History, readiness profiles, or submission packets. Use **Backup Library...** for a complete portable library backup.

### 2. Legacy tracker

PaperRoute recognizes the original development tracker when it contains the expected legacy columns such as `TITLE`, `JOURNAL`, `SUBMITTED`, `RESPONSE`, and `STATUS`.

### 3. Map your spreadsheet

If PaperRoute does not recognize either known format, it opens a column-mapping wizard. You can map headings such as:

```text
Paper Name       → Title
Authors          → Co-authors
Outlet           → Submission journal
Date Sent        → Submitted date
Current Status   → Current stage
Outcome          → Editorial decision
Decision Date    → Decision date
Comments         → Notes
```

Only **Title** is required. PaperRoute auto-suggests mappings from common academic spreadsheet headings and shows sample values before import.

## Backup and restore

Choose **Settings → Backup Library...** (also on the Import & Export page) to create a portable ZIP containing:

```text
backup-info.txt
backup.json         (v0.9.2 and later: the date, version and storage schema)
manuscripts.json
authors.json        (when reusable metadata exists)
citations.json      (v0.9 and later, when citation figures are saved)
library.xlsx
files\
```

The native JSON preserves manuscript history, readiness profiles, packet associations, and saved file fingerprints. Reusable authors, affiliations, journals, and journal checklist templates are included when present. From v0.9, saved citation figures are included too. Managed document copies, including version and packet snapshots, are included; externally linked files remain references to their original paths. The included Excel workbook is a convenient partial export, not a replacement for the ZIP backup.

**Restore Backup...** validates the archive (from v0.9.2 it refuses a backup from a newer PaperRoute), previews record/file counts and the backup's date and version, asks for explicit confirmation, creates an emergency backup of the current library, and then restores the selected archive. From v0.9, restoring an archive with saved citation figures replaces yours.

## File Drawer

PaperRoute treats **Published** and **File Drawer** as terminal shelves, while still allowing a filed manuscript to be restored to the active Pipeline. The configurable File Drawer suggestion threshold is intended as a prompt, not an automatic decision.

## Building from source

Requirements:

- .NET SDK 10.0.405, which `global.json` pins ([#269](https://github.com/JUhalt/PaperRoute-Tracker/issues/269))
- Windows, Linux or macOS

Clone the repository and build it on any of the three systems:

```powershell
git clone https://github.com/JUhalt/PaperRoute-Tracker.git
cd PaperRoute-Tracker
dotnet build PaperRoute.Desktop.slnx --configuration Release
dotnet run --project PaperRoute.Desktop --configuration Release -- --example
```

`--example` opens a fictional library; without it, the app opens and saves your own. [CONTRIBUTING.md](CONTRIBUTING.md) says how to switch off the anonymous build data that Avalonia's build package sends.

The interface is in `PaperRoute.Desktop` (the windows) and `PaperRoute.ViewModels`, over a core with the data model and the services, `PaperRoute.Core`. The Windows implementations the core asks for, such as the DPAPI key protection, are in a library of their own, `PaperRoute.Platform`, which the app references and the core does not. The core keeps the namespace `ManuscriptPipeline`, PaperRoute's first name.

The 1.0.x app, which runs on Windows only, is on the branch [`release/v1.0.x`](https://github.com/JUhalt/PaperRoute-Tracker/tree/release/v1.0.x), with its own building steps. Its patches are made there.

## Technology

- .NET 10, with the data model and services in Visual Basic .NET
- Avalonia, in C#, for the interface on Windows, Linux and macOS (1.0.x: Windows Forms, on Windows only)
- ClosedXML for Excel workbook support
- The Anthropic .NET SDK for the optional AI assistant's Claude requests
- System.Text.Json for local persistence
- GitHub Actions for building and testing on Windows, Ubuntu and macOS, and for the release builds of all three
- Velopack for packaging and automatic updates on Windows, Linux and macOS

## Independence

PaperRoute is an independent, open-source project. Its implementation, local-first data model, import/export system, backup workflow, and interface are developed for PaperRoute, and it is not affiliated with any commercial manuscript-tracking service.

## Roadmap

| | Release | Focus |
| --- | --- | --- |
| **Released** | v0.5 — Reviewer Response Workflow | Response matrix, drafting, and Markdown export |
| **Released** | v0.6 — Workspace | One window, manuscript pages, one save step, calmer design |
| **Released** | v0.7 — Deadline Center | Everything that needs action, and when; the publication check |
| **Released** | v0.8 — Route Analytics & Reports | Route maps, your own turnaround data, reports, types and tags |
| **Released** | v0.9 — Journal Choice & Guidance | Choosing a journal, journal facts, packet export, a teaching example, optional AI help |
| **Released** | v0.9.2 — 1.0 Hardening | Recovery, speed, accessibility, display scaling, certification |
| **Released** | v1.0 — Trusted Research Workflow | "I trust this application with my research workflow." |
| **Released** | v1.0.1 — Certification Follow-ups | What 1.0's certification noted, fixed on the same app |
| **Next** | [v1.1 — macOS and Linux](https://github.com/JUhalt/PaperRoute-Tracker/milestone/15) | PaperRoute on macOS and Linux as well as Windows, with everything 1.0 does; at its release candidate |
| **Then** | [v1.2 — Open Science Studies](https://github.com/JUhalt/PaperRoute-Tracker/milestone/16) | Studies, preregistration, materials and data, shared on the open-science site you choose; also date precision and Start Fresh |
| **Later** | [v1.3 — Publication Intelligence](https://github.com/JUhalt/PaperRoute-Tracker/milestone/18) | Proposed: what your own submission history shows, and File Drawer Revival |

See [`ROADMAP.md`](ROADMAP.md) for the reasoning behind each release. GitHub milestones and issues are the live source of truth for active release work.

## Contributing

Bug reports, usability feedback, importer edge cases, and pull requests are welcome. See [`CONTRIBUTING.md`](CONTRIBUTING.md).

## License

PaperRoute Tracker is licensed under the **GNU General Public License, version 3 only** (SPDX: `GPL-3.0-only`). See [`LICENSE.txt`](LICENSE.txt) for the complete license and [`NOTICE.md`](NOTICE.md) for the project-specific notice.

## Policies

- [Code signing policy](CODE_SIGNING.md): what is signed, how releases are built, and who approves them.
- [Privacy policy](PRIVACY.md): what PaperRoute can contact, what it sends, and what it never sends.
- [Security policy](.github/SECURITY.md): how to report a suspected vulnerability privately.
