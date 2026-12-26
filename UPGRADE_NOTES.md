# PaperRoute upgrade notes

PaperRoute is designed to preserve the local research library across application upgrades.

## Installed builds

For normal upgrades, use an installed PaperRoute build rather than replacing application files manually.

- **Stable** receives stable releases.
- **Preview** receives prereleases such as Preview and release-candidate builds.
- Automatic update checks can be enabled or disabled in PaperRoute settings.
- Manual update checks are available from **Settings → Check for Updates...** in 1.0.x, and from **Settings > General > Check for Updates** in 1.1.

Developer builds, including the CI smoke-test artifact, intentionally do not replace themselves in place.

## Supported versions

PaperRoute 1.1 supports Windows 11 on x64 computers; Ubuntu 24.04 or later on x64 computers; and macOS 15 Sequoia or later on Macs with Apple silicon or an Intel processor. Windows 10 and Windows on ARM may work, but they are not tested. Other Linux distributions may work, but they are not tested. PaperRoute 1.0.x supports Windows 11 on x64 computers only. The oldest macOS is the newer of the oldest that PaperRoute's runtime, .NET 10, supports (macOS 15) and the oldest that its interface library, Avalonia 12.1.6, supports (macOS 14).

Only the 0.9 releases are supported for updating straight to 1.0. An older version's update check offers 1.0 as well: the migration tests cover that update, but no release certification does, so create a backup with **Settings → Backup Library...** first. A 1.1 Preview installs on Windows beside 1.0.x and reads and writes the same Schema 9 library, so make a backup with 1.0.x before you try one. PaperRoute 1.1 opens the library that v0.9.0 to v1.0.1 write and migrates nothing; [Moving from v1.0.x to v1.1](#moving-from-v10x-to-v11) says more.

## Trying 1.1 before its release

PaperRoute 1.1 brings PaperRoute to Linux and macOS, alongside Windows, with the same library on each. Previews and release candidates come before the Stable 1.1.0. The release notes of each say what is new in it and what its known limits are.

- **Make a backup with 1.0.x first** (**Settings → Backup Library...**), and keep it until 1.1 is Stable.
- **On Windows, a Preview or release candidate installs beside 1.0.x**, as a separate app, **PaperRoute Tracker Preview**, in `%LocalAppData%\JUhalt.PaperRouteTracker.Preview`, with its own update channel. It does not update or remove 1.0.x, and 1.0.x is never offered it. Uninstalling it leaves 1.0.x as it was, and your library with what you saved.
- **Preview 1 and Preview 2 have a fault in Restore Backup...**: if the computer shuts down or you log out while a restore is running, work that was not saved in the library being replaced can be written into the restored one. It is mended from 1.1.0-rc.1 on, so update before you restore.
- **When the Stable 1.1.0 is out**, a copy on the **Preview** channel is not offered it. On Linux and macOS, choose **Stable** under **Settings > General > Update channel**, then **Save** and **Check for Updates**. On Windows, uninstall **PaperRoute Tracker Preview** first, then choose **Stable** in 1.0.x and check for updates, or run 1.1.0's Setup. **PaperRoute Tracker Preview** itself is not offered it: it is a separate app. Preview 1 and Preview 2 do not know that yet, so do not accept 1.1.0 in them.
- The User Guide's [Installing](docs/guide-v11/installing.md) page says which file is yours, what each system shows the first time, and how to go back.

## Before upgrading

PaperRoute upgrades are designed not to overwrite the manuscript database, settings, schema metadata, managed document library, or externally linked files. Even so, creating a current PaperRoute backup before an important upgrade is a sensible precaution.

Use **Settings → Backup Library...** to create a portable backup. In v0.5 and earlier, it is **Data → Backup Library...**.

## Moving from v1.0.x to v1.1

PaperRoute v1.1 brings PaperRoute to Linux and macOS, alongside Windows. It does what 1.0 does, on all three. The app itself is rebuilt, so it looks a little different and some commands have moved.

**Your library stays as it is.** 1.1 uses the same **Schema 9** library as v0.9.0 to v1.0.1 and migrates no data. 1.0.x can still open a library that 1.1 has used, with every change saved there. 1.0.x and 1.1 share their settings too. Close one before you open the other.

**Backups.** Make one with 1.0.x before you move (**Settings → Backup Library...**), and keep it outside PaperRoute's own folders. Besides that, each 1.1 version makes one backup by itself before its first save to your library: a ZIP named "Before PaperRoute" with that version and the date, in the `backups` folder of the data folder. That first save takes longer. A backup made by 1.0.x restores in 1.1, and 1.1 writes its backups in the same format.

- **On Windows**, a Preview or release candidate installs beside 1.0.x. The Stable 1.1.0 is made to take the place of 1.0.x: it has the same identity and comes on the same **Stable** channel. When these notes were written, that update had not yet been tried from an installed 1.0.x, so have your backup first. The library is not in the folder an update replaces.
- **On Linux and macOS** there is no 1.0.x. To bring your library from Windows, make a backup there and choose **Import & Export > Restore Backup...** on the new computer. Your settings and any keys do not travel in a backup, so choose and add those again. Files you linked and did not copy into the PaperRoute Library do not travel either: copy them yourself and choose them again.

**What you find in another place:**

- **Preferences** is now the **Settings** page, with four tabs: **General**, **Attention & reminders**, **Online services** and **AI assistant**.
- **Check for Updates** and **Update channel** are under **Settings > General**.
- **Backup Library...** and **Restore Backup...** are on **Import & Export**, and also under **Settings > General**.
- **Work Offline** is on the **Online** button at the foot of the rail.
- Most of what 1.0 opened in a window of its own now opens in the page. What you change on a manuscript's page is kept when you choose **Save**, as before.
- **F1** opens the User Guide beside the page. The guide is written anew for 1.1.
- On Linux and macOS, a reminder at start is a notice in PaperRoute's window, and not a notification of the system.

**To go back**, open the library in 1.0.x on Windows. If 1.0.x is no longer installed, uninstall 1.1 and run 1.0.1's Setup; uninstalling keeps your library. To have the library as it was before 1.1 first saved to it, choose **Settings → Restore Backup...** in 1.0.x and pick the oldest "Before PaperRoute 1.1.0" ZIP. The next library upgrade, Schema 10, is planned for v1.2.

The [privacy policy](PRIVACY.md) names the data folder on each system, and the User Guide's [When something goes wrong](docs/guide-v11/troubleshooting.md#paperroute-is-slow) says where 1.1.0 is slower than we want.

## Moving from v1.0.0 to v1.0.1

PaperRoute v1.0.1 — Certification Follow-ups — is a patch for v1.0.0 on the same app, with no new windows. It fixes six ways to lose people, affiliations or typed text on the manuscript page, or to have unsaved edits written early, each present since v0.9.2 or earlier: an ORCID import started on the manuscript page, which wrote the page's unsaved author changes to disk and lost the works it imported; people a Crossref lookup added before Save; people saved from the page's Manage Library and then overwritten by a BibTeX or RIS import; a person deleted from the page while the saved manuscript still named them; people a Crossref lookup added, missing from a recovered draft; and a typed title, target journal or chosen stage replaced by the saved value before Save. The v1.0.1 release notes say who was affected and how to get the data back. **v1.0.1 is the current Stable release.** It uses the same **Schema 9** library as v0.9.0 to v1.0.0 and migrates no data, and v1.0.0 can still open a library that v1.0.1 has used. The recovery draft, which PaperRoute writes only when a session ends without asking, gains one optional part for the people the page had not saved; v0.9.2 to v1.0.0 skip it, so they recover such a draft's manuscript without those people.

Updating from v1.0.0 or v0.9.2 asks about unsaved edits first. If you tried the 1.0.1 Preview, an install on the Stable channel is offered v1.0.1; while the channel is Preview, the Stable release is not offered, so choose **Stable** again under **Settings → Preferences... → Update channel**. Setup is still not code-signed, so your browser and Windows may warn before a new install; the User Guide's **Installing** section explains the warnings.

## Moving from v0.9.2 to v1.0

PaperRoute v1.0 — Trusted Research Workflow — is the release the project asks you to trust with your real publication pipeline, and adds no new workflow to v0.9.2. It uses the same **Schema 9** library as v0.9.0, v0.9.1 and v0.9.2 and migrates no data, and v0.9.2 can still open a library that v1.0 has used. Restore a backup made by v1.0 with v0.9.2 or later. The next library upgrade, Schema 10, is planned for v1.2; v1.1 stays on Schema 9.

Updating from v0.9.2 asks about unsaved edits first. From v0.9.0 or v0.9.1, save any open manuscript page before you choose **Download & Restart**: those versions do not ask, so the edits would be lost. The sections below say what v0.9.1 and v0.9.2 changed. Setup is still not code-signed, so your browser and Windows may warn before a new install; the User Guide's **Installing** section explains the warnings. After an update from v0.9.2, the install folder holds two launchers, the new `PaperRoute Tracker.exe` and the old `PaperRouteTracker.exe`; both start v1.0, so a shortcut you made to the old one keeps working, and uninstalling removes both.

## Moving from v0.9.1 to v0.9.2

PaperRoute v0.9.2 is the hardening release before 1.0: safer handling of your files, recovery when something goes wrong, faster pages on a large library, and keyboard, screen-reader, display-scaling and contrast-theme work across the app. It uses the same **Schema 9** library as v0.9.0 and v0.9.1 and migrates no data, and v0.9.1 can still open a library that v0.9.2 has used. The next library upgrade, Schema 10, waits until after 1.0.

Save any open manuscript page before you choose **Download & Restart**: v0.9.1 does not ask about unsaved edits before it updates, so they would be lost. From v0.9.2 on, updating asks first.

After upgrading:

- When you delete a manuscript, a version or a packet file and save, PaperRoute moves its managed copies into a dated `removed` folder inside `Documents\PaperRoute Library` instead of deleting them. Nothing empties that folder; delete what you no longer want yourself. The User Guide's **Removed files** section says more.
- **Restore Backup...** restarts PaperRoute into the restored library instead of reloading the window.
- Backups now include `backup.json`, which records the PaperRoute version, date and storage schema, and Restore refuses a backup from a newer storage schema or backup format. Backups made by v0.9.1 and earlier restore as before. Restore a backup made by v0.9.2 with v0.9.2 or later.
- An unexpected error is written to a text report in the `logs` folder of `%LocalAppData%\PaperRoute\`. Nothing is sent anywhere.
- On a Windows set to another language, the few texts Windows Forms supplies itself are now in English, like the rest of PaperRoute.
- Releases no longer include a Portable.zip. Install with Setup, as the User Guide's **Installing** section describes.

## Moving from v0.9.0 to v0.9.1

PaperRoute v0.9.1 fixes one defect: saving could delete the packet snapshots of manuscripts the open library did not contain. It uses the same **Schema 9** library as v0.9.0 and migrates no data, and v0.9.0 can still open a library that v0.9.1 has used.

If PaperRoute runs on more than one computer that shares a Documents folder, update every one of them before saving on any of them: a computer still on v0.9.0 deletes, on its first save, the packet snapshots of manuscripts its own library does not contain, and a synced folder carries the deletion to the others. Until every computer is updated, keep a portable backup (**Settings > Backup Library...**) made on the computer whose library is complete.

## Moving from v0.8 to v0.9

PaperRoute v0.9 adds a journal shortlist for each manuscript, a guide to choosing a journal, journal facts and metrics, Find Journals, Your Citations, an example library, the Online services page with Work offline, an optional AI assistant, and packet export. v0.9 upgrades the library to **Schema 9**, which adds journal shortlists (with the evidence behind a suggested journal), journal ISSNs, links, facts, and metrics, and a record of where an accepted AI suggestion came from.

Before upgrading, create a portable ZIP backup with v0.8 (**Settings → Backup Library...**) and keep it separately.

The Schema 8-to-9 upgrade validates the existing library first and then changes only the schema marker, keeping the previous marker as `schema.v8.bak`. Manuscript and author data, managed files, and automatic backups stay byte-for-byte, and every manuscript starts with an empty journal shortlist; nothing is inferred. If validation fails, nothing changes and PaperRoute says why.

After upgrading:

- A manuscript's journal shortlist is on its Overview. The Journal Library's own mark that used to be called **Shortlist** is now **Watch list**; marked journals keep their mark.
- **Settings → Preferences... → Online services** lists every service PaperRoute can contact. The services you used before stay on; **Work offline** turns them all off, update checks included.
- The AI assistant stays off until you turn it on in **Settings → Preferences... → AI assistant**. Its keys are kept encrypted for your Windows account and are never in backups, so add them again on another computer or account.
- Backups now include saved citation figures (`citations.json`).
- v0.8 refuses to open a Schema 9 library. To go back, restore the backup you made with v0.8; changes made in v0.9 are not in it. Restore v0.9 backups with v0.9 or later.

## Moving from v0.7 to v0.8

PaperRoute v0.8 adds route maps, the Insights page, shareable reports, and work types and tags. v0.8 upgrades the library to **Schema 8**, which adds work types, tags, and tag colors.

Before upgrading, create a portable ZIP backup with v0.7 (**Settings → Backup Library...**) and keep it separately.

The Schema 7-to-8 upgrade validates the existing library first and then changes only the schema marker, keeping the previous marker as `schema.v7.bak`. Manuscript and author data, managed files, and automatic backups stay byte-for-byte, and every manuscript starts with no type and no tags; nothing is inferred. If validation fails, nothing changes and PaperRoute says why.

After upgrading:

- Open **Insights** (Ctrl+5). Import & Export moves to Ctrl+6.
- Open any submitted manuscript's Route to see its route map. A revision stretch shows as "not recorded" when the return to review was never entered; add an Under Review history entry with that date to split it.
- v0.7 refuses to open a Schema 8 library. To go back, restore the backup you made with v0.7; changes made in v0.8 are not in it. Restore v0.8 backups with v0.8 or later.

## Moving from v0.6 to v0.7

PaperRoute v0.7 replaces the Reminders page with **Deadlines** and adds the publication check. It upgrades the library to **Schema 7**, which remembers possible publications you have reviewed.

Before upgrading, create a portable ZIP backup with v0.6 (**Settings → Backup Library...**) and keep it separately.

The Schema 6-to-7 upgrade validates the existing library first and then changes only the schema marker, keeping the previous marker as `schema.v6.bak`. Manuscript and author data, managed files, and automatic backups stay byte-for-byte. If validation fails, nothing changes and PaperRoute says why.

After upgrading:

- Open **Deadlines** (Ctrl+4). Your revision deadlines, follow-ups, and reminders are all there, with work that has no date yet under **No date**.
- **Postpone** changes the date on the record that owns it, so the manuscript page shows the same date.
- v0.6 refuses to open a Schema 7 library. To go back, restore the backup you made with v0.6; changes made in v0.7 are not in it. Restore v0.7 backups with v0.7 or later.

## Moving from v0.5 to v0.6

PaperRoute v0.6 changes where things live and how they look. It does **not** migrate your data: the library stays on **Schema 6**, so v0.5 can still open a library that v0.6 has used, and portable backups made by either version restore in both. A backup before upgrading is still a sensible precaution.

What to expect after upgrading:

- PaperRoute opens in one window. The left rail replaces the **Data** and **Settings** menus; the User Guide's "Finding your way around" table lists each command's new location.
- A manuscript opens as a page instead of the Manuscript Details dialog. Edits collect in one **Unsaved changes** bar; choose **Save** (or press Ctrl+S) to keep them, or **Discard**. Leaving the page or closing PaperRoute with unsaved changes asks first.
- Submission details, editorial decisions, reviewer responses, and correspondence are edited on the manuscript's **Submissions** tab and saved with the manuscript.
- A Markdown response draft escapes fewer characters, so its raw text differs from a v0.5 export. It renders the same.

## Moving from v0.4 to v0.5

PaperRoute v0.5 adds the Reviewer Response Matrix and uses storage **Schema 6**. Installed v0.4-to-v0.5 migration, clean installation, and portable backup/restore were certified before Stable publication.

Before upgrading, create a portable ZIP backup with v0.4 and retain it separately. The Schema 5-to-6 migration validates the existing library, retains the original manuscript and author data bytes and previous schema marker, and preserves existing histories, readiness profiles, packets, managed files, and external links. It does not invent reviewer comments, editorial decisions, or revision rounds.

After upgrading, confirm your existing manuscript, version, submission, and packet histories first. On a disposable manuscript, open a submission with an editorial decision, choose **Reviewer Responses...**, add a comment, and choose **Save Comment**. Choose **Save & Close** in the matrix, **Close** in Submission Details, and **Save & Close** in Manuscript Details. Reopen it to confirm the reviewer response persisted. A Markdown export is a separate draft; exporting alone does not save the matrix.

### Backups and returning to an older version

v0.5 ZIP backups preserve reviewer-response fields and their decision/round links, statuses, drafts, and stored order alongside the existing library data. Restore a v0.5 backup with **v0.5 or later**. Older restore code may ignore the new fields and lose reviewer responses, even though older applications refuse to open a Schema 6 library directly.

If you need to return to v0.4, use the separate backup made by v0.4 before the upgrade. A v0.5 backup is not a supported rollback path, and changes made after the pre-upgrade backup will not be present in it. Do not edit the schema marker to force an older application to open newer data.

Excel exports remain partial interchange files and do not preserve the response matrix or complete workflow. Use a portable ZIP backup for the full library; retain externally linked original files separately.

## Earlier upgrade: v0.3 to v0.4

Installed v0.3-to-v0.4 migration and clean-install behavior were certified before v0.4 Stable publication. That migration moves compatible Schema 4 libraries to Schema 5 while preserving existing manuscript history and managed/linked files.

v0.4 uses storage **schema 5**. The schema-4-to-5 migration adds readiness profiles, submission packets, and reusable journal checklist templates while retaining existing manuscripts, versions, submissions, and chronology. Older records can have empty preparation histories; migration does not invent checklists, submitted files, or submission events.

Before upgrading, create a portable ZIP backup with v0.3 and retain it separately. A v0.4 library is not intended to be opened directly by v0.3, so keep that pre-upgrade backup if you need to return to the older application.

After upgrading, confirm the existing manuscript and version history first. Then try the new preparation workflow on a disposable manuscript: create a readiness profile, associate a packet with an exact version, save the child dialog, and choose **Save & Close** in Manuscript Details. Reopen the manuscript to confirm the saved associations.

v0.4 ZIP backups preserve readiness, journal templates, packet associations, saved fingerprints, and PaperRoute-managed packet/version snapshots. Externally linked originals remain external references and must be retained separately. The Excel workbook alone does not preserve this complete workflow.

## Legacy ManuscriptPipeline data

PaperRoute can migrate compatible legacy ManuscriptPipeline storage into the current PaperRoute storage layout.

The migration is intentionally conservative: legacy source data is retained where practical for rollback and recovery rather than silently deleted.

`ManuscriptPipeline` was PaperRoute's first name. PaperRoute's source keeps it as an internal namespace, which does not change the application name you see or where PaperRoute stores your library.

## After upgrading

Confirm the following:

1. PaperRoute opens normally.
2. Your manuscript count and shelves look correct.
3. A few manuscript, submission, decision, and correspondence records open as expected.
4. **Diagnostics** reports the expected application version and storage schema.
5. Your managed document links still open.
6. A fresh backup can be created successfully.

If PaperRoute reports that local storage cannot be validated safely, do not delete or replace the data files. Preserve the reported files and use the diagnostics/recovery information to investigate the problem.
