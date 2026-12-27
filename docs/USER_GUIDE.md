# PaperRoute User Guide

PaperRoute is a local-first academic manuscript tracker for researchers. It is designed to keep the complete route of a paper understandable: idea, writing, submission, peer review, revision, publication, or the File Drawer.

This guide describes **PaperRoute v1.0.1 — Certification Follow-ups**. See the [v1.0.1 release notes](releases/1.0.1.md) for what changed, the [v1.0.0 release notes](releases/1.0.0.md) for what 1.0 means, the [v0.9.2 release notes](releases/0.9.2.md) for the hardening it builds on, and the [repository homepage](../README.md) for current release availability.

## Quick Start

If you only read one section, read this one.

1. Open PaperRoute. An empty library opens on a welcome: choose **+ Add Manuscript** for a paper you are working on, or **Import Existing Work** to bring in published work from ORCID, BibTeX or RIS, or a spreadsheet. To see a whole library first, choose **Explore an example library** on the welcome: a fictional research group's manuscripts open in a separate window, and your own library is not changed (see **Teaching with PaperRoute**).
2. Give the manuscript a title and place it at the stage that best matches reality.
3. Open the manuscript from its card to add structured authors, a target journal, metadata, links, and submission history.
4. Before submitting, record the exact manuscript snapshot in **Version History**, use **Submission Readiness...** for the journal's checklist, and assemble **Submission Packets...** for the files you intend to send.
5. When you actually submit the paper, use the packet's **Record Submission...** action or add a **Journal Submission** with the journal, date, Journal manuscript ID if available, portal URL, and optional follow-up date.
6. Save each focused window, then choose **Save** in the manuscript page's **Unsaved changes** bar (or press **Ctrl+S**) to keep the complete workflow.
7. When the journal responds, open that submission and record the **Editorial Decision**. Revision decisions can carry a revision deadline.
8. Select that submission on the **Submissions** tab and open its **Reviewer Responses** tab to track individual comments, actions, and response drafts, then choose **Save** on the manuscript page. Keep original letters and revised files under the submission's correspondence.
9. Open **Deadlines** in the left rail to see revision deadlines, journal follow-ups, your reminders, and unfinished submission preparation in one place.
10. Use **Settings > Backup Library...** before major changes or moving PaperRoute to another computer.

PaperRoute does not require an account for its core workflow, and the manuscript-tracking database is stored locally.

---

## Installing

PaperRoute runs on Windows 11 (x64). Windows 10 and Windows on ARM may work, but they are not tested.

Setup is published only on this repository's [Releases page](https://github.com/JUhalt/PaperRoute-Tracker/releases): download `JUhalt.PaperRouteTracker-stable-Setup.exe` from the latest Stable release and run it. PaperRoute is installed for your Windows account, under `%LocalAppData%\JUhalt.PaperRouteTracker`, with a Start menu entry; no administrator password is needed.

### What Windows shows

Setup is not code-signed, so your browser and Windows may warn before it runs. In Microsoft Edge, the download says `JUhalt.PaperRouteTracker-stable-Setup.exe` "isn't commonly downloaded": choose **More actions**, then **Keep**. Edge then asks you to make sure you trust the file, and shows its name and "Publisher: Unknown"; check the name, open the menu on **Delete**, and choose **Keep anyway**. Other browsers may only offer to delete the file; keep it. When you open the file, Microsoft Defender SmartScreen may show **Windows protected your PC** ("Microsoft Defender SmartScreen prevented an unrecognized app from starting"). If it does, choose **More info**, check that the app is `JUhalt.PaperRouteTracker-stable-Setup.exe` and the publisher is unknown, and choose **Run anyway**. On Windows 11 with Edge, once Edge had kept the file, Setup opened without that window.

To check the download first, compare its SHA-256 hash with the line for the Setup file in the release's `SHA256SUMS.txt`. In PowerShell, in the folder you downloaded to:

```powershell
Get-FileHash -Algorithm SHA256 -LiteralPath .\JUhalt.PaperRouteTracker-stable-Setup.exe
```

The two must match; case doesn't matter.

### "Install Partially Succeeded"

Setup's last step starts PaperRoute once, briefly, to finish installing, and waits 30 seconds for it. On a slow or busy computer that first start can take longer, and Setup then reports **Install Partially Succeeded**. It stopped waiting; nothing failed. PaperRoute is installed: open it from the Start menu.

### Updates and the Preview channel

An installed PaperRoute checks GitHub Releases for a newer version when it starts, and **Settings > Check for Updates...** checks now; see **Updates** under Preferences, Updates, and Diagnostics. A new installation starts on the Stable channel, even when you install with a Preview release's Setup, so a Preview install is offered the newest Stable release once one is newer than it, and no later Preview release, unless you choose **Preview** under **Settings > Preferences... > Update channel**. A reinstall keeps the channel you chose, since uninstalling keeps your settings. While the channel is Preview, PaperRoute is not offered the Stable release that follows, so switch back to **Stable** there once that release is out.

## Uninstalling

Uninstall PaperRoute from Windows **Settings > Apps > Installed apps** (**PaperRoute Tracker**), as you would any app. That removes the Apps entry, PaperRoute's shortcuts, and the install folder, `%LocalAppData%\JUhalt.PaperRouteTracker`, and nothing else.

Your library stays, so a reinstall finds it again:

- `%LocalAppData%\PaperRoute\`: the library, its automatic backup, your settings, and any keys you added (encrypted, in its `keys` folder);
- `Documents\PaperRoute Library`: the managed copies of your files, including the `removed` folder.

To remove everything, delete those two folders after uninstalling. If you may want the library back, make a backup first (**Settings > Backup Library...**); a backup holds the library and its files, not your preferences or keys.

---

## What PaperRoute Does

### The three shelves

PaperRoute organizes manuscripts into three broad locations:

- **Pipeline**: active work, including ideas, drafts, submissions, reviews, and revisions.
- **Published**: completed published work.
- **File Drawer**: work you are not currently pursuing.

A manuscript can move through stages without losing its history. The File Drawer is not a deletion mechanism; a filed manuscript can be restored to the active Pipeline.

### Manuscript stages

PaperRoute currently supports these stages:

- Idea
- Draft
- Submitted
- Under Review
- Revision
- Accepted
- In Press
- Published

The stage describes the manuscript's current lifecycle position. Submission history, editorial decisions, and correspondence provide the detailed record underneath that stage.

### Finding your way around

PaperRoute opens in one window. The left rail lists its pages: **Board**, **Library**, **Journals**, **Deadlines**, **Insights**, and **Import & Export**, with **Settings** and **Help** at the bottom. Press **Ctrl+1** to **Ctrl+6** to open the pages in that order, **Alt+Left** and **Alt+Right** to go back and forward, and **F1** for this guide.

For more room, choose the **«** button beside the PaperRoute name to collapse the rail to icons; hover over an icon to see its page, and choose **»** to expand the rail again. PaperRoute remembers your choice. Double-click the logo for **About PaperRoute**.

Earlier versions reached these places through menus. Every command is still available:

| Earlier location | Now |
| --- | --- |
| Data > Import Spreadsheet..., Import BibTeX / RIS..., Get Import Template... | **Import & Export** page |
| Data > Export Library to Excel..., as BibTeX..., as RIS..., Publication & CV Export... | **Import & Export** page |
| Data > Backup Library..., Restore Backup... | **Settings** in the rail, and the **Import & Export** page |
| Data > Authors & Affiliations... | **Library** page, **Authors & Affiliations** |
| Data > Journal Library... | **Journals** page |
| Settings > Reminders & Calendar... | **Deadlines** page |
| The **Reminders** page (v0.6) | **Deadlines** page |
| Settings > Preferences..., Check for Updates..., Diagnostics..., About | **Settings** in the rail |
| Settings > User Guide... and the Help button | **Help** in the rail, or **F1** |

The **Library** page lists every manuscript on every shelf in a sortable table; press Enter or double-click a row to open it. Type in its filter box to narrow the table by title, journal, stage, or route.

An empty list or table says what belongs there and how to add the first item.

### The Needs Attention area

The main board can flag manuscripts that may need action, including:

- overdue revision deadlines;
- revision deadlines approaching within your configured warning window;
- unusually long reviews;
- missing target journals; and
- recent rejections.

These are prompts, not automatic decisions. PaperRoute does not move manuscripts or file them simply because a threshold was reached.

Only items that currently apply are listed, each as a chip with its count. Click a chip, or Tab to it and press Enter or Space, to show just those manuscripts; activate it again to clear the filter.

### Board shelves and cards

Pipeline, Published, and File Drawer are tabs with counts; one shelf is shown at a time, with its cards in as many columns as the window fits. Each card shows:

- the stage and, for active work, what needs attention now (such as "Revision due in 9 days") or how long the manuscript has been in its stage;
- the title and target journal; and
- the route so far: one dot per journal submission (grey when it ended in a rejection or withdrawal, an accent ring for the current submission, a filled accent dot when accepted) and a short summary such as "2nd journal · major revision". The summary uses recorded submissions and decisions only.

Click a card, or Tab to its title and press Enter, to open it. **View route →** opens the Route. Move to File Drawer, Restore to Pipeline, and Delete are in the card's **⋯** menu, which also opens on right-click or with the keyboard's context-menu key.

### Search, filters, and sorting

The main board supports search, stage filtering, and sorting. Press **Ctrl+F** to jump to search. Search includes manuscript information and structured author metadata where available.

---

## The manuscript page

Click a card on the board, or a row in the Library, to open the manuscript as a page in the main window. **← Board** (or **Alt+Left**) returns to where you opened it. The header shows the title, stage, target journal, and route so far, with **Copy Citation** and **View Route** beside it; its **⋯** menu has **Route Report...**, **Check for Publication...**, and **Delete Manuscript...**.

The page's tabs are **Overview** (title, target journal, stage, revision deadline, metadata, links, File Drawer details, and the linked journal's notes from the Journal Library), **Authors**, **Versions**, **Submissions**, and **Readiness & Packets**. Together they cover:

- title;
- legacy co-author text;
- target journal;
- current stage;
- publication metadata;
- structured authors and affiliations;
- manuscript Version History;
- journal-specific readiness and submission packets;
- journal submissions and their reviewer-response matrices;
- preprint and project links; and
- File Drawer information when relevant.

PaperRoute edits a working copy while the page is open. Every tab, and every focused window opened from one (readiness, packets, submissions, reviewer responses), changes that working copy. As soon as anything differs from the saved manuscript, an **Unsaved changes** bar appears at the bottom of the page:

- **Save** (or **Ctrl+S**) stores the manuscript; managed-file copies and deletions happen only when this save succeeds.
- **Discard** returns the page to the last saved version.

If you go to another page, open another manuscript, or close PaperRoute while there are unsaved changes, PaperRoute asks whether to save them, discard them, or stay. When there is no one to ask, because Windows is shutting down or an error has stopped PaperRoute, it keeps them in a recovery draft instead, and the next start offers to open the manuscript with them or to discard them; the draft changes nothing in your library until you save. Nothing is lost silently.

### Version History and the Route

**Version History** records meaningful manuscript snapshots without overwriting earlier files. A version may be:

- copied into the PaperRoute Library as an immutable historical snapshot;
- linked to an original file that remains under your control; or
- tracked as metadata only.

A version can be associated with the journal submission for which that exact file was sent. A later revised version can also be associated with the editorial decision that prompted it and with a revision-round number.

**Current Version** means the manuscript snapshot you currently consider your active working version. This is different from **Current State**, which means the manuscript's lifecycle position such as Submitted, Revision, Accepted, or Draft.

Use **View route →** from the main board to see the manuscript's deterministic publication history. The Route is read-only: double-clicking or opening a Route waypoint returns you to the authoritative record on the manuscript page rather than creating a second editing pathway. **View Route** in the page header opens the same view.

Once a manuscript has a recorded submission, the Route opens on its **route map**: the whole route drawn to scale, from the first submission to publication (or to today, while it is under way). Each stretch is colored by who held it:

- **With the journal** (teal): from a submission or resubmission to the journal's decision.
- **With you** (amber): revising, from a revision request to the recorded return to review, and rerouting, from a rejection to the next submission.
- **In production** (slate): from acceptance to the publication date.
- **Not recorded** (hatched): time the record does not assign, such as a revision whose resubmission date was never entered. It is shown as such, never estimated. To split it, record the return to review in the manuscript's history.

The journals are named above their stretches, and every event after the first submission is numbered on the route and explained underneath: "Desk rejected, Jan 12: 7 days after submission", "Resubmitted, Jun 10: after 69 days of revising". Totals across the top say how many days the route spent with journals, with you, and in production. The same map is useful for teaching: it shows at a glance how much of publishing is waiting and how much is work.

Deleting a Version History record is also working-copy based. If the version owns an immutable PaperRoute Library snapshot, the snapshot is removed only when **Save** succeeds. Choosing **Discard** leaves the saved version history and managed snapshot intact. Deleting a linked-file version never deletes the original external file.

### Submission Readiness and Packets

These features were introduced in PaperRoute v0.4.0.

On the manuscript's **Readiness & Packets** tab, open **Submission Readiness...** to apply a reusable journal checklist and track manuscript-specific requirements. Complete, not-applicable, and unresolved states explain the readiness summary. Readiness is advisory: it does not change the manuscript stage or prevent recording a real submission.

Choose **New from Journal...** to copy that journal's current template into a new readiness profile. Later template edits do not rewrite existing profile wording or progress. **Add New Template Requirements** adds requirements that are new to the selected profile while retaining its existing states and notes.

Open **Submission Packets...** to assemble file records tied to an exact **Version History** entry. You can optionally associate a packet with an existing journal submission and revision round. Preparing a packet does not record a submission. Managed copies become separate snapshots when the manuscript is saved; external links continue to point to the original files. Metadata-only entries contain no file to check.

#### Move between related records

In readiness, **Save & Go To... > Save & View Packets** opens the packets linked to the selected profile. **Open Submission Portal** uses that profile's linked journal when it has a web portal recorded.

In the vault, **Save & Go To...** can return to the manuscript page, select the packet's exact version, or open its linked readiness profile or actual submission. **Submission Packets...** in Version History shows packets for the selected version; **View Submission Packets...** under a selected submission shows packets for that submission. The vault explains which records it is showing, and **Show all packets** removes that filter. New packets inherit the selected context, with choices visible in the packet editor.

For an unlinked preparation packet, choose **Save & Go To... > Record Submission...** and complete **Record Journal Submission**. Cancel returns to the prepared packet without recording an event. Adding the submission associates that packet with the new record and applies the usual manuscript-stage rules. Unresolved readiness and an empty file list do not prevent recording what actually happened. For a revision round of an existing submission, edit the packet and select the existing submission and round instead of recording a duplicate submission.

These navigation actions save the current window into the manuscript page's working copy. Choose **Save** on the manuscript page to keep the full workflow; **Discard** there drops its unsaved changes. Version records retain their existing submission/decision history: the same exact version can appear in separate packets for different interactions. Packet navigation shows each packet's own associations without rewriting that earlier history.

Changing a submission to a different linked journal is rejected if it conflicts with its packets. Review or reassign those packet associations first. Imported revision-round numbers above 99 are preserved when editing notes.

#### Check whether packet files changed

1. Select a file and choose **Record Fingerprint** to record a SHA-256 fingerprint of its current contents. This is optional and reads the file without changing it.
2. Choose **Check Files** to compare all files in the selected packet with their saved fingerprints. Checking never replaces a fingerprint or changes manuscript history.
3. Read the status beside each file and the selected-file details:

| Status | Meaning |
| --- | --- |
| No fingerprint | No content comparison point has been recorded. |
| Not checked | A fingerprint exists, but contents have not been checked in this open window. |
| Unchanged | Contents matched the fingerprint at the last check. |
| Changed | Contents differed from the fingerprint at the last check. |
| Missing | No file was found at its recorded path. |
| Unavailable | PaperRoute could not read the file, for example because it was locked or access was denied. |
| Metadata only | This entry has no file contents to compare. |

Results reflect the last observation, not continuous monitoring. Choose **Check Files** again after editing or moving files. File size and modification date alone do not establish that contents are unchanged. Hashing runs in the background; Cancel closes the dialog without adopting pending results.

**Replace Fingerprint...** explicitly replaces an existing comparison point after confirmation. To preserve an earlier submitted file, retain its packet record and add a new file record instead. A fingerprint detects differences; it cannot reconstruct an old external file. Choose a managed copy when you need PaperRoute to retain the actual bytes.

Choose **Save & Close** in the vault and then **Save** on the manuscript page to keep newly recorded fingerprints and packet edits. **Discard** on the page drops those unsaved changes. Managed-file copies and portable backup/restore preserve the saved fingerprints; they do not silently record a new baseline. A packet-linked version or submission must be unlinked from the packet, retargeted where appropriate, or have the packet removed before that referenced record can be deleted.

#### Export a packet

Select a packet in the vault and choose **Export Packet...** to make one .zip of its files, to send to a coauthor or a repository, or to keep. **Export Submission Packet** first reads each file to show what the package will hold. Nothing is written until you choose **Export...** and where to save the .zip.

The .zip holds:

- `files/`: the files you include, copied byte for byte;
- `manifest-sha256.txt`: a SHA-256 checksum for each file;
- `ro-crate-preview.html`: a summary page that opens in any browser;
- `ro-crate-metadata.json`: the same description as RO-Crate 1.3 metadata, which research tools and repositories can read.

Each file in the packet is one row:

- **Include** chooses whether the file goes in. Manuscripts, title pages, figures, tables, supplements, highlights, graphical abstracts, reporting checklists, and data availability statements start checked. A cover letter (it can name the editor or suggested reviewers), a response to reviewers (it names reviewers and quotes their comments), a file with the role Other, and a file that changed since its fingerprint was recorded start unchecked; you can check any of them. A missing file, or one that can't be read, can't be included. A metadata-only entry has no file, so the package lists it by role only.
- **Name in package** and **Label** can be edited. Names are cleaned so they work on any computer: characters such as `:` and `?` become `_`, and a second file with the same name becomes, for example, "Figure 1 (2).png". The label describes the file in the package.
- **Fingerprint** compares the file with its recorded fingerprint: Unchanged, Changed since recorded, Not recorded, Missing, Can't be read, or No file. The package records each file's status, and for a changed file the fingerprint that was recorded.
- **Hidden information** lists what is stored inside the file and travels with it: a document's author and last-saved-by name, company, template path, comment and tracked-change authors (including those in footnotes, headers, and footers, and the people behind Excel and PowerPoint comments), and names or email addresses in its custom properties, and a photo's camera details and location. "None found" means PaperRoute looked and found none. Plain text, CSV, and Markdown files show "No hidden fields for this file type". "Not checked" or "Couldn't be checked" means PaperRoute couldn't look inside the file, which may still hold hidden information, and the notes name each such file you include; an encrypted PDF, even one that opens without a password, shows "Couldn't be checked (encrypted)". When only part of a file can be read, the row lists what was found and adds "part of this file couldn't be checked" (or, for an encrypted PDF, "the rest couldn't be checked").

Files are copied exactly as they are; PaperRoute never removes anything from them. If any included file shows hidden information, tick **I've checked the hidden information listed above** before **Export...** becomes available. To remove it, change it in the program that made the file, save the file again, and add the cleaned file to the packet.

A packet with a blinded manuscript makes an anonymized package. It names no authors, and the manuscript with author details (the file with the role Manuscript), the title page, and the cover letter start unchecked. The notes warn when a file's name, label, or hidden information, the package name, the version label, or the journal name includes an author's family name, or a part of a compound family name with at least three letters (so "García Márquez" is also found as "Garcia"). A name is found as a whole word, with or without accents or capitals; run together with a year or other digits, as in "Carberry2026"; or at a change of capital letter (CamelCase), as in "CarberryEtAl". It isn't found run into other lowercase letters, as in "Carberryville". The check uses the manuscript's structured authors; when it has none, the notes say the names couldn't be checked. A stronger warning appears when the blinded manuscript's own hidden information names a person.

**Package name** starts as the packet's label; it titles the summary page and suggests the .zip's file name, and you can change it. **Include authors** adds the authors' names, ORCID iDs, and affiliations, and **Include the abstract and keywords** adds those. **Package details** shows the title, the exact version, the journal, and the submission or revision round. A revision is never given the first submission's date: when the packet has no round, the round comes from its version, if Version History records that version as a revision in the same submission. A version that records a revision round but isn't linked to a submission or decision counts as a revision too, so it gets no date either. The package states no license ("Rights not stated"), and its date is the day it is exported, not a publication date.

The export runs on this computer. It sends nothing, and it changes nothing in your library, fingerprints included. It uses the packet as the vault shows it, including edits you haven't saved yet. Checking the files also fingerprints each one, only to notice a change, so if a file changes after the list was checked, or changes or disappears while the .zip is being written, nothing is written: the window says so and checks the files again, and any hidden information found then needs the acknowledgment again. When the export finishes, the window says how many files it exported and stays open.

A recipient can check the files with `sha256sum -c manifest-sha256.txt` in the unzipped folder, or in Windows PowerShell with `Get-FileHash -Algorithm SHA256 -LiteralPath .\files\NAME`, comparing the result with `manifest-sha256.txt`. The summary page explains both.

### Legacy co-author text

Older or imported records may still contain free-text co-author information. PaperRoute preserves that text rather than silently parsing or replacing it.

Structured authors are the preferred workflow for reusable people, affiliations, ordering, and ORCID information.

---

## Reusable Authors and Affiliations

Open **Library** in the left rail and choose **Authors & Affiliations** to manage reusable people and institutions.

An author record can contain:

- given, middle, and family names;
- suffix;
- preferred/display name;
- ORCID iD;
- notes; and
- the **Me** mark (check **This is me** when you edit the author).

Affiliations are a list of their own, on the **Affiliations** tab. An author record does not hold them: you choose each author's affiliations on the manuscript, so the same person can have different affiliations on different papers.

A manuscript stores its own author order. Reordering authors on one manuscript does not reorder them everywhere else.

A manuscript can also designate a corresponding author independently of reusable author identity.

### Why use the reusable author library?

It avoids retyping the same collaborator information across manuscripts and gives DOI/Crossref, ORCID, bibliography import, and publication export a structured author model to work with.

---

## DOI and Crossref Metadata

Open a manuscript's metadata workflow and use DOI/Crossref when you have a DOI or doi.org link.

PaperRoute can:

- normalize DOI input;
- retrieve public metadata from Crossref;
- preview the returned information;
- apply only the fields you choose;
- match structured authors by ORCID or name;
- create missing reusable authors/affiliations when approved; and
- record provenance for applied Crossref metadata.

Crossref enrichment does **not** silently change manuscript stage, shelf/location, or target journal.

External metadata should help fill a record, not take control of the research workflow.

### Check for publications

Papers are sometimes published before you update PaperRoute. Choose **Check for Publications...** on the **Import & Export** page, or **⋯ > Check for Publication...** on a manuscript page, to ask whether work you are tracking has appeared.

Manuscripts that have gone to a journal are checked by default; check or uncheck any others. PaperRoute then looks, one manuscript at a time:

1. by the manuscript's **DOI**, when it now resolves to a published article;
2. by its **preprint DOI**, when Crossref links the preprint to its published version;
3. by **title**, in Crossref, allowing for case, punctuation, and an added subtitle; and
4. optionally, in an **ORCID record**: the iD of the author marked "This is me" is filled in for you.

Each result reads "A publication matching this manuscript may have appeared" with **Review Match** (opens the article's page), **Mark Published...**, and **Ignore**. Results you leave stay on the **Deadlines** page under **No date** until you choose.

- **Mark Published...** shows exactly what will change, then moves the manuscript to the Published shelf with the stage Published from the publication date, adds a history entry naming the journal and DOI, updates the journal if it differs, and fills empty publication fields. Fields that have a value, and your recorded submissions and decisions, are left as they are.
- **Ignore** remembers the answer, so later checks never show that match again.

Nothing is checked in the background. If you are offline or Crossref asks PaperRoute to slow down, the check says which manuscripts it could not check and changes nothing.

### Fill blanks from Crossref

**Fill Blanks from Crossref...** on the **Import & Export** page looks up every manuscript that has a DOI and lists the empty fields Crossref can fill: journal, publisher, date, volume, issue, pages, URL, abstract, and keywords. Uncheck anything you do not want, then choose **Fill**. A field that already has a value is never listed or changed.

---

## ORCID Public-Profile Import

Open **Library > Authors & Affiliations**, select an author, and use the ORCID workflow. **Import & Export > ORCID Works...** and the welcome's **ORCID works** open the same place.

PaperRoute can read public ORCID information for a user-supplied ORCID iD, including public identity information, public employment/affiliation data, and public works.

Important boundaries:

- the lookup is user initiated;
- PaperRoute stores no ORCID password;
- PaperRoute stores no ORCID OAuth token or client secret;
- a successful public lookup confirms that the iD exists in the public registry, not that the record holder authenticated to PaperRoute.

When importing public works, dated works can be placed directly on the Published shelf only when you explicitly choose that behavior. Undated works remain Ideas. Duplicate protection uses DOI first and exact title second.

---

## BibTeX and RIS

Choose **Import & Export > Import BibTeX / RIS...** to bring bibliography records into PaperRoute.

PaperRoute maps common scholarly metadata such as:

- title;
- authors;
- DOI;
- journal/outlet;
- publication date;
- volume;
- issue;
- pages;
- publisher;
- URL;
- abstract; and
- keywords.

Unsupported or ambiguous fields are shown as warnings instead of being silently discarded.

Importing publication metadata does not fabricate journal-submission history.

### Exporting bibliography records

Use:

- **Import & Export > Export Library as BibTeX...**
- **Import & Export > Export Library as RIS...**

You choose which manuscripts to export.

---

## Journal Library, Portals, Preprints, and Project Links

Open **Journals** in the left rail to maintain reusable journal information. Changes there are saved as you make them.

Journal records can include:

- journal name;
- publisher;
- ISSNs;
- journal homepage;
- aims and scope, author instructions, and editorial board links;
- submission portal;
- facts and metrics (see **Journal Facts and Metrics**);
- notes;
- **Favorite** (★) and **Watch list** marks, which keep a journal near the top of the list and are separate from a manuscript's journal shortlist (see **Choosing a Journal**); and
- a reusable readiness checklist.

A manuscript can link its target journal to one of these reusable records while retaining the free-text target-journal field for backward compatibility.

### Journal checklist templates

Add or edit a journal and open its **Readiness Checklist** tab. Use **Add Requirement** to give a requirement a title, instructions, category, and required/optional designation. You can edit, remove, or reorder requirements before saving the journal. With the optional AI assistant on, **Read Author Instructions...** proposes requirements from instructions you paste (see **AI Assistant**); the list it gives can be incomplete, so compare it with the journal's instructions.

Apply this template from a manuscript's **Submission Readiness...** window. Each readiness profile keeps its own copied requirements and completion history, so changing the reusable journal template does not silently rewrite earlier preparations.

### Publisher portals

PaperRoute stores portal **links**, not publisher credentials.

Do not store publisher passwords in PaperRoute notes or fields. PaperRoute intentionally does not provide a password vault.

### Manuscript-specific URLs

A manuscript may also have a manuscript-specific URL, such as a deep link into a publisher portal or other workflow page. This is separate from the journal's general submission portal.

### Preprints

The manuscript Links workflow supports:

- preprint DOI;
- preprint URL.

### Related web links

You can save labeled web links such as:

- OSF Project;
- Preregistration;
- Data Repository;
- Materials;
- Publisher Page; or
- another project destination.

For safety, PaperRoute opens only valid `http://` or `https://` URLs.

For a study kept on OSF, see **If your studies were on OSF**.

---

## If your studies were on OSF

The Center for Open Science (COS), which runs OSF, is changing what OSF does. If you kept a study's plan, materials, or data in an OSF project beside a manuscript, this section says what changes and what PaperRoute 1.0 can hold for you now.

### What changes on OSF

- From November 16, 2026, no new OSF projects or components can be created ([COS: OSF is changing](https://www.cos.io/osf-changes)).
- On February 19, 2027, every OSF project, public or private, becomes read-only ([COS: OSF is changing](https://www.cos.io/osf-changes); [OSF Support: projects transition](https://help.osf.io/article/727-osf-projects-transition)). Its files, wiki, and metadata can then no longer be edited. COS's FAQ says in places that projects can be changed until February 18, so finish your edits by then ([OSF FAQ](https://help.osf.io/article/725-faqs)).
- Public projects stay online, and their links and DOIs keep working. A finished public project can stay where it is ([COS: OSF is changing](https://www.cos.io/osf-changes); [COS webinar slides](https://www.cos.io/hubfs/Emails/Webinar%20Resources/OSF%20Transition%20Webinar.pdf)).
- COS expects to remove private projects later, and says it intends to give 12 months' notice first ([COS: OSF is changing](https://www.cos.io/osf-changes); [COS webinar slides](https://www.cos.io/hubfs/Emails/Webinar%20Resources/OSF%20Transition%20Webinar.pdf)).
- From February 19, 2027, no new view-only link can be made for a project. Existing view-only links keep working while a private project remains on OSF, read-only ([OSF Support: projects transition](https://help.osf.io/article/727-osf-projects-transition); [OSF FAQ](https://help.osf.io/article/725-faqs)).
- OSF registrations and preprints are not affected, so you can still preregister a study on OSF ([OSF Support: details of the transition](https://help.osf.io/article/759-details-of-osf-projects-transition); [OSF Support: registrations](https://help.osf.io/article/770-registrations)).
- OSF is no longer a home for new data, materials, or code. COS suggests your institution's repository, or a general repository such as Dataverse, Figshare, Zenodo, or Dryad ([COS: transition use cases](https://www.cos.io/osf-transition-use-cases); [OSF Support: choosing a repository](https://help.osf.io/article/735-choosing-a-repository)).

### What PaperRoute 1.0 holds for a study

PaperRoute 1.0 tracks manuscripts. It has no record for a study, but a manuscript can hold the study's links and the files that went to a journal with it.

- **Links.** On the manuscript page's **Overview** tab, choose **Journal, Preprint & Links...**. Under **Related Web Links**, choose **Add Link** for each place the study lives: the OSF project, the preregistration, the data deposit, the materials. You choose the label, and the list shows it beside the URL, so a label such as `OSF Project (read-only)` or `Data (Zenodo)` tells the links apart. **Notes** holds the rest, such as the day you downloaded the project. Choose **Save & Close**, then **Save** on the manuscript page.
- **A preprint.** Enter its DOI or URL under **Preprint** in the same window.
- **Files.** A Version History entry, a packet file, or a correspondence item can be a managed copy: PaperRoute keeps the file in your PaperRoute Library folder, and **Backup Library...** includes it. Files sent to a journal with the manuscript, such as a supplement or a data availability statement, belong in that submission's packet (see **Submission Readiness and Packets**). A packet file can be any kind of file.
- **A copy to share.** **Export Packet...** makes one .zip of a packet's files, with a checksum for each and RO-Crate metadata (see **Export a packet**). You can upload it to a repository as ordinary files. PaperRoute does not send it anywhere.
- **A reminder.** On the **Deadlines** page, **Add Reminder** sets a dated reminder for a manuscript, such as "Download the OSF project" on February 18, 2027.

PaperRoute 1.0 has no place for a whole study's data. Keep it in a folder you back up, or in a repository, and record its link on the manuscript.

### Before February 19, 2027

1. Add the link of each OSF project behind a manuscript to that manuscript, if it is not there yet.
2. Download each project you want to keep, private projects first. OSF's guide to [downloading files from OSF projects](https://help.osf.io/article/736-download-osf-content) shows how. A project's .zip holds only its own files: download each component and each storage add-on separately, and copy the wiki yourself.
3. Move ongoing work, such as data still being collected or materials still changing, to a repository. Add its link beside the OSF link, and keep the OSF link for the record.
4. If a manuscript under review links to a private OSF project through a view-only link, ask the journal how to replace that link.
5. Choose **Settings > Backup Library...**. A backup holds PaperRoute's managed copies, but only the paths of files linked from elsewhere; keep those originals yourself.

A registration already on OSF needs nothing: COS says registrations are not affected ([OSF Support: details of the transition](https://help.osf.io/article/759-details-of-osf-projects-transition)).

### Later

PaperRoute's roadmap plans to add studies, with their preregistration, materials, and data, in v1.2 (Open Science Studies). Plans can change and no date is set, so the steps above are the ones to take now.

---

## Journal Facts and Metrics

The **Journals** page shows the selected journal beside the list: its facts, links, and metrics, each with where it came from.

### Looking up a journal

Choose **Look Up Facts...** to look the journal up in two open indexes:

- **DOAJ** (the Directory of Open Access Journals, doaj.org), which lists fully open-access journals: the publication fee (the highest it lists), license and copyright, peer review type, typical weeks from submission to publication, plagiarism screening, and links to the journal's homepage, aims and scope, author instructions, and editorial board.
- **OpenAlex** (openalex.org), an open index of scholarly works that covers most journals, open access or not: publisher, homepage, ISSNs, whether the journal is fully open access, its main topics, and three open citation metrics. When both give a publisher or homepage, DOAJ's is used, and OpenAlex never replaces a homepage DOAJ gave.

PaperRoute sends the journal's ISSNs (the ones you saved, and any other ISSN OpenAlex lists for the same journal), and nothing else. A journal without an ISSN is first found by name: type the name, choose **Find**, and pick the journal from the list; PaperRoute then sends that journal's ISSNs, or its OpenAlex id if it has none. You see everything that was found before anything is saved:

- a blank field is filled;
- a field you typed is never replaced (**Yours is kept**);
- a fact from an index is updated when the index changed it; and
- a fact an index no longer gives is offered for removal, unchecked.

Choose **Refresh Facts...** later to check again. Facts checked more than a year ago are marked as possibly out of date. While **Work offline** is on, or Journal facts is turned off in Online services, the page shows what was saved last time, with its date.

A subscription journal isn't listed in DOAJ, which is expected. For such a journal, a fee from OpenAlex is shown as optional, for making an article open access.

The facts are data from DOAJ and OpenAlex, both public domain (CC0). OpenAlex asks to be cited as: Priem, J., Piwowar, H., & Orr, R. (2022). OpenAlex: A fully-open index of scholarly works, authors, venues, institutions, and concepts. ArXiv. https://arxiv.org/abs/2205.01833. PaperRoute isn't affiliated with or endorsed by either index.

### Links and sharing policies

The card links to the journal's homepage, aims and scope, author instructions, editorial board, and submission portal, and to its sharing policy in **Open Policy Finder** (openpolicyfinder.jisc.ac.uk), which says whether and where you may share a preprint or accepted manuscript. Links open in your web browser; PaperRoute itself reads nothing from those pages. Editors and detailed submission requirements change often, so record what you need in the journal's notes or its checklist.

### Journal metrics

Metrics appear in two groups, always with their name and source. Metrics you enter show their year; OpenAlex's are as of the date the card says they were checked.

- **From open data (OpenAlex):** 2-year mean citedness (citations received last year by works the journal published in the two years before, divided by the number of those works; similar in idea to the Journal Impact Factor, but not the same number), and the journal's h-index and i10-index across all years.
- **Entered by you:** metrics that have no open source, such as the Journal Impact Factor, CiteScore, SJR, SNIP, or h5-index, and acceptance rates or decision times a journal publishes. Open **Edit... > Facts and Metrics** and choose **Add Metric...**; each metric shows its definition and where it is published. PaperRoute doesn't look these up.

| Metric | Published by | What it measures |
| --- | --- | --- |
| Journal Impact Factor | Clarivate, Journal Citation Reports | Citations in one year to items from the two years before, per item |
| 5-year Journal Impact Factor | Clarivate, Journal Citation Reports | The same over five years |
| CiteScore | Elsevier, Scopus | Citations over four years to documents from those four years, per document |
| SJR | SCImago | Weighted citations in one year to documents from the three years before, per document |
| SNIP | CWTS, Leiden University | Citations per paper over three years, weighted for how much each field cites |
| h5-index | Google Scholar Metrics | The largest h with h articles from the last five years cited h times each |

Journal metrics describe a journal as a whole, not the quality of any single article or the work of any author, as the San Francisco Declaration on Research Assessment (https://sfdora.org/read/) explains. PaperRoute never combines metrics into one score, and never sorts or colors journals by them.

---

## Choosing a Journal

Each manuscript keeps a **journal shortlist** on its Overview: the journals you are considering, in your order of preference, with your reasons.

### Your shortlist

- **Add Journal...** asks for the journal (suggested from your Journal Library and past submissions), its status (**Considering**, **Preferred**, **Backup**, or **Ruled out**), and why you are considering it. Your own history with the journal, from the Insights page, appears as you choose it.
- Use **⋯** beside a journal to move it up or down, make it the target journal, or remove it. The number beside each status is its place in your order.
- Each journal shows whether you have submitted to it and how that ended, read from the manuscript's own submissions.
- When a submission is rejected or withdrawn while the manuscript is still in the Pipeline, the shortlist offers the next journal: your first **Preferred** journal not yet tried, then **Considering**, then **Backup**. **Make It the Target Journal** changes only the target journal; nothing else changes until you record the next submission.

The shortlist is saved with the rest of the manuscript page, and like any change it waits for **Save**.

### Is it a trusted journal?

Before submitting, check that the journal is one you can trust. These questions are adapted from the Think. Check. Submit. checklist for journals, a cross-industry initiative (https://thinkchecksubmit.org/journals/), licensed CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/):

- Do you or your colleagues know the journal, and have you read its articles?
- Can you easily identify and contact the publisher?
- Is the journal clear about the type of peer review it uses?
- Are its articles indexed and archived in services you use?
- Is it clear what fees will be charged, and for what?
- Does it give clear guidelines for authors?
- Does the publisher belong to recognized industry initiatives, such as COPE, DOAJ, or OASPA?

Think. Check. Submit. suggests submitting only if you can answer yes to most of these questions.

### Is it a good fit for this manuscript?

Then ask whether the journal suits this manuscript. These questions are PaperRoute's own:

- Do its aims and scope cover this work?
- Does it publish this type of article, within its length limits?
- Does it reach the readers you want to reach?
- Do its open-access options and fees work for you and any funder requirement?
- Does its preprint and sharing policy suit your plans?
- Does its time to decision and publication suit your timeline? Your own history with the journal, on the Insights page, helps here.

Each shortlisted journal keeps your answers as checks, so the reasons for your choice stay with the manuscript and carry over if it is rerouted. PaperRoute never scores or ranks journals for you; the judgment stays yours.

### Finding journals that publish work like this

Not sure where to start? **Find Journals...** on the shortlist looks for journals that recently published articles like this one, using OpenAlex, an open index of published research.

1. **Review the keywords.** PaperRoute proposes the manuscript's keywords (checked) and phrases from its title (unchecked). Check the ones that describe the work, or add your own. Choose whether articles must match every keyword or any keyword, and how many years back to look.
2. **See what will be sent.** Before searching, the window shows the exact request: the keywords you checked and a start date, and nothing else. A phrase from the title is sent only if you check it; the abstract, notes, and files are never sent. **Show the exact web address** shows the address itself.
3. **Read the evidence.** Each journal found shows its publisher, how many matching articles it published, out of all its articles in those years, whether it is open access and its listed fee, your own history with it, and up to three recent matching articles, linked by DOI.
4. **Add the ones worth a look.** **Add Checked to Shortlist** adds them as **Considering**, with the evidence, including the journal's publisher, main topics, and homepage from OpenAlex, and nothing else changes. Journals already on the shortlist can't be added twice. Save the manuscript page to keep them.

OpenAlex searches the titles, abstracts, and full text of articles, so a match means an article mentions your keywords, not that it is about the same topic. Counts favor large journals, and they are evidence to read, never a ranking of quality or of your chances. PaperRoute never scores journals or labels any as predatory; the questions above are there for that judgment.

Without a key, OpenAlex allows a small amount of use each day and sometimes asks keyword searches to wait when it is busy. PaperRoute says how long, and a free OpenAlex key, added in **Settings > Preferences... > Online services**, raises the allowance.

While **Work offline** is on, or Find journals is turned off in Online services, **Find Journals...** is unavailable and the shortlist says why.

When a shortlisted journal has facts on the **Journals** page, its row shows them in one line, and the questions show what's known beside them, such as its peer review type beside the peer review question, its main topics and homepage beside the aims and scope question, and links to its aims and scope, author instructions, and sharing policy. For a journal added by **Find Journals...**, what OpenAlex gave fills in where the Journals page has nothing: its main topics and homepage beside the aims and scope question, and its publisher beside the publisher question, each marked with its source. The questions are never answered for you.

## Journal Submissions

A manuscript can have multiple journal submissions over time.

Each submission can contain:

- journal name;
- optional reusable journal link;
- Journal manuscript ID;
- submission date;
- publisher portal URL;
- optional follow-up date; and
- notes.

The follow-up date appears on the **Deadlines** page whenever it is explicitly set. PaperRoute treats it as a user-owned reminder, so recording an editorial decision does not silently remove it; clear or change the follow-up date when it is no longer useful.

### Reusing the Journal Library

When recording a submission, choose **Use Library...** to select a reusable journal. PaperRoute can populate the journal and standard portal URL.

A submission can still retain its own deeper or manuscript-specific portal URL.

---

## Editorial Decisions and Revision Deadlines

Inside a journal submission, record editorial decisions as they arrive.

Decision records preserve the journal-specific history rather than reducing everything to a single current status.

Revision decisions can include a revision deadline. When the manuscript is in the Revision stage, that deadline appears in the reminder workflow.

PaperRoute's reminder view is derived from the stored editorial-decision deadline; it does not create a second hidden copy of the revision date.

For discoverability, the manuscript's **Overview** tab also shows a **Revision deadline** row. **Set / Edit...** opens the latest submission's editorial decision so you can record or change the deadline without hunting through the submission tabs. If the manuscript has no journal submission yet, PaperRoute explains that a submission must be recorded first.

---

## Reviewer Response Matrix

On the manuscript's **Submissions** tab, the list of journal submissions sits beside the selected submission. Its **Editorial History**, **Reviewer Responses**, and **Correspondence & Files** tabs show everything that belongs to it. Record the editorial decision under **Editorial History**, then track the reviewers' requests under **Reviewer Responses**. Keep a normal revision within the existing journal submission; use **Record Submission...** only when you actually send the manuscript to a journal again.

### Record and track comments

Choose **Add Comment...** and select the recorded **Editorial decision**. Enter the positive **Revision round** number explicitly; PaperRoute does not infer historical rounds from the order of decisions.

Each item stores a reviewer/editor label, comment or action, status, draft response, manuscript location, and working notes. A reviewer label and either a comment or an action are required. Use separate items for separate requests and consistent labels such as "Reviewer 1" or "Editor".

| Status | Meaning |
| --- | --- |
| Unresolved | You have not yet resolved this request. |
| In progress | You are working on the revision or response. |
| Addressed | You consider this request addressed. |
| Not applicable | You have decided the request does not apply; explain why in the response or notes. |

These statuses describe response work. They do not change manuscript stage, record a submission, or complete a reminder. The workflow works without AI or an online account. If you turn on the optional AI assistant, **Add from Letter...** can propose the comments from a decision letter for you to check (see **AI Assistant**).

Choose **Save Comment** to accept an item into the matrix. Use **Show status** to focus the list. Choose **All statuses** before using **Move Up** or **Move Down**; ordering applies to the complete sequence of items. A decision linked to response items cannot be deleted until you reassign or remove those items.

### Save the complete workflow

1. Choose **Save Comment** in the item editor. The comment joins the manuscript's unsaved changes.
2. Choose **Save** in the manuscript page's **Unsaved changes** bar (or press **Ctrl+S**) to store the manuscript permanently.

**Cancel** in the item editor discards that comment's edits. **Discard** on the manuscript page drops all its unsaved changes, including added, edited, removed, and reordered comments.

### Export an editable response draft

Choose **Export Markdown...**, review or edit the preview, then choose **Save Markdown...** to save a file. The preview opens with the cursor at the start, so typing never replaces the draft. The Markdown reads as plain text: only characters that would change how it renders, such as a leading "#" or "-", or asterisks, are escaped with a backslash. The export includes the submission context, decision and revision round, reviewer labels, comments, actions, statuses, responses, locations, and working notes in stored order. The status filter does not limit the export: it includes the complete matrix. Review the notes before sharing the draft with a journal.

Preview edits and the exported file are independent of the matrix. Exporting does not save matrix edits or change item status or manuscript history. An export can therefore include work that you later cancel in PaperRoute. Subsequent matrix changes do not update a previously exported file.

---

## Correspondence and Files

Submission history can include correspondence and related files such as:

- decision letters;
- reviewer comments;
- editor emails;
- cover letters;
- response-to-reviewers letters;
- revised manuscripts;
- acceptance letters; and
- other supporting material.

PaperRoute can maintain managed local copies or intentional external file links depending on the workflow.

Externally linked files remain references to their original paths. If those files are moved outside PaperRoute, the external link may no longer resolve.

---

## Deadlines

Open **Deadlines** in the left rail, press **Ctrl+4**, or choose **View in Deadlines →** beside Needs Attention on the Board. The rail shows how many items are overdue or due today.

Deadlines lists everything that needs action, grouped by when:

- **Overdue**, **Today**, **Next 7 days** (counted from today), and **Later** for dated items;
- **No date** for work that is under way without a date, such as a revision whose decision records no deadline, a submission packet whose checklist still has required items open, or a possible publication from a publication check;
- **Done in the last 30 days**, folded away until you choose **Show**.

Five kinds of item appear, each from the record that owns it:

1. **Revisions**: the deadline on the latest editorial decision. A revision with reviewer comments shows how many are addressed.
2. **Follow-ups**: follow-up dates recorded on journal submissions. They remain until you clear or change them; recording a decision does not remove them.
3. **Reminders**: your own reminders.
4. **Preparation**: a submission packet not yet linked to a submission whose readiness checklist has required items open.
5. **Publications**: a possible publication found by a publication check that you have not yet marked published or ignored (see **Check for publications** under DOI and Crossref Metadata). Its chip appears only while there are some.

The counts across the top ignore the filters. Use the chips to show one kind, or type in the filter box to narrow by manuscript, journal, or title. Clicking the active chip shows everything again.

### Acting on an item

Each row has its main action as a button and the rest under **⋯**. With a row selected, **Enter** runs its first action and **Up**/**Down** move between rows.

| Item | Actions |
| --- | --- |
| Revision | **Open** (lands on the submission's reviewer responses), **Postpone...**; without a deadline, **Set Deadline...** |
| Follow-up | **Open** (lands on the submission), **Postpone...**, **Clear Follow-up...** |
| Reminder | **Done**, **Postpone...**, **Edit Reminder...**, **Open Manuscript** |
| Preparation | **Open Readiness** (the manuscript's Readiness & Packets tab) |
| Publication | **Review Match** (opens the article's page), **Mark Published...**, **Ignore Match**, **Open Manuscript** |

**Postpone** offers tomorrow, one week, two weeks, or any date, and its button says exactly what will happen, for example **Postpone to Oct 4**. It changes the date on the record that owns the item (the editorial decision, the journal submission, or the reminder) and saves, so the manuscript page always shows the same date. Nothing is copied: Deadlines is a view of your records, not a second list to keep in sync.

**Add Reminder** creates a manuscript-specific reminder.

### Calendar export

Choose **Export Calendar...** to save the dated items as a portable iCalendar (`.ics`) file. Undated work has no calendar date and is left out.

The `.ics` file can be imported into calendar software that supports iCalendar, including Outlook, Google Calendar, and Apple Calendar. Export does not change your library.

### Windows notifications

Windows reminder notifications are optional and disabled by default.

Enable them in **Settings > Preferences...**.

When enabled, PaperRoute checks active reminders when the application starts and can show a Windows notification for overdue, due-today, and near-term reminders.

You can configure how many days ahead count as near-term.

Important limitations:

- PaperRoute does not run a hidden cloud reminder service.
- If PaperRoute is not running, it cannot perform its startup reminder check.
- Windows may suppress or change how notification balloons are displayed.
- A Windows notification failure never prevents PaperRoute from opening or using the Deadlines page.

The Deadlines page is the authoritative view.

---

## Work Types and Tags

Every manuscript can have a **type** and any number of **tags**, on the **Type and tags** card of its Overview tab.

- **Type** says what kind of work it is: journal article, preprint, conference paper, conference abstract, poster, book chapter, thesis or dissertation, or other. A new manuscript has no type until you choose one; PaperRoute never guesses. Imports set the type when the source says it (a BibTeX entry type, an RIS `TY` line, an ORCID work type, or a Crossref record), and Crossref never replaces a type you chose.
- **Tags** are your own words, such as a grant, a lab project, or a student. Type a tag and press **Enter** (or a comma); tags already used in the library are suggested. Remove one with its **×**, or select it and press **Delete**. Right-click a tag to choose its color; otherwise its color comes from its name, so the same tag always looks the same.

Tags appear on board cards beside the journal, and in the Library's **Type** and **Tags** columns. Search the board or filter the Library by a tag or type; clicking a card's tags searches the board for the first one. **Publication & CV Export** can **Group by type**, with sections such as Journal articles and Conference papers. The Excel workbook keeps both in its **WorkType** and **Tags** columns.

Types and tags never change a manuscript's stage, shelf, or route.

## Insights and Reports

Open **Insights** in the left rail (Ctrl+5) to see how your work has moved through journals. Everything is calculated on this computer from your own PaperRoute records, each time you open the page, and nothing is changed. Nothing is sent anywhere, except when you choose **Update from OpenAlex...** on **Your Citations**.

Across the top: how many manuscripts and submissions you have, the median time to a first decision, and the median time from first submission to acceptance. Each median says how many records it is based on.

**Your Journals** lists every journal you have submitted to, with submissions, acceptances, requests to revise, rejections after review, desk rejections, the median days to a first decision, the median days in review (leaving out desk rejections), and when you last submitted. Press **Enter** or double-click a journal to see the manuscripts you sent there. A journal selected on the **Journals** page shows the same history in one line.

**Your Routes** lists every manuscript that has been submitted: its route, how many journals and revision rounds it took, and the days from first submission to acceptance and to publication. Press **Enter** or double-click to open the manuscript.

**Route Map** lines up every published route at day 0 on one scale, shortest first, colored as in a manuscript's route map. Above it: the median days from first submission to publication, and the share of all those days spent with a journal, with you (revising or rerouting), and in production. **Include work not yet published** adds manuscripts still under way (drawn to today, with a dotted end and a + on their day count) and filed ones (drawn to their last decision). Click a route, or select it with the arrow keys and press **Enter**, to open its route map. With a journal chosen on **Your Journals**, the map shows only the manuscripts sent there.

**Your Citations** shows how your published work has been cited, from OpenAlex, an open index of scholarly works. It needs your ORCID iD: in **Library > Authors & Affiliations**, edit your own record, check **This is me**, and add your iD. Opening the tab sends nothing; it shows the figures you saved last time and when they are from.

**Update from OpenAlex...** first says what will be sent. It reads the works on your public ORCID record from ORCID and looks their DOIs up in OpenAlex, with the DOIs of your published manuscripts. Titles and abstracts are never sent. The option to also ask OpenAlex which other works it links to your iD sends your iD to OpenAlex too; it can find works missing from your ORCID record, but some may be someone else's. Before anything is saved, you check the works that are yours, and the figures update as you check. Versions of one work on your ORCID record count once, and a work you leave unchecked stays unchecked next time.

Each figure is shown on its own, with its definition, and never combined into a score:

- **Citations**: the sum of your checked works' citations in OpenAlex.
- **h-index**: you have h works cited at least h times each.
- **i10-index**: the number of your works cited at least 10 times.
- **g-index**: your most-cited g works together have at least g² citations.
- **m-quotient**: your h-index divided by the years since your first publication, counting the first year.
- **Citations by year**: the last ten years, with this year marked "so far". OpenAlex counts citations by year from 2012.
- For each of your manuscripts in PaperRoute with a DOI: its citations, its field-weighted citation impact (FWCI; 1.0 is average for work of the same type, year, and field, and it is provisional for work under four years old), its citation percentile, and how many journals it went to. Press **Enter** or double-click to open the manuscript.

Citation counts differ between databases: OpenAlex, Scopus, Web of Science, and Google Scholar will not agree. They count citations; they don't measure the quality of the work. Your saved citations are kept in citations.json in PaperRoute's data folder and included in portable backups.

How the numbers work:

- Days are calendar days between dates recorded in PaperRoute. A first decision is the earliest decision recorded for a submission.
- A missing or inconsistent date (a decision dated before its submission, for example) leaves that value out. Nothing is estimated.
- A date PaperRoute had to fill in during a spreadsheet import (a missing submission date becomes the day of the import, and a missing decision date the submission date) is noted on the record and counts here as written, so figures that include imported records are approximate to that extent.
- A Crossref, ORCID, BibTeX, or RIS import that gives a publication date as only a year, or a year and month, stores it as the first day of that year or month. It counts here as written, like the spreadsheet dates above.
- On the route maps, time with you after a revision request ends at the next recorded Submitted or Under Review history entry. Without one, that stretch is drawn as not recorded.
- Submissions count under a Journal Library record when they are linked to it or use exactly its name (ignoring capitals and spacing). A different spelling is shown on its own line rather than merged by guess.

### Reports to share

- **Pipeline Report...** on the Insights page makes a read-only summary for a supervisor, mentor, or coauthor: each chosen manuscript's title, stage, journal, route, time in stage, and next deadline. Choose the manuscripts (pipeline work is chosen by default), preview the report, and save it.
- **Route Report...** in a manuscript page's **⋯** menu shows one manuscript's full route: every submission, its decisions and dates, and the durations between them, with the definitions used.

Reports are saved as a single web page that opens in any browser, where you can print it or save it as PDF. They never include notes, correspondence, reviewer comments or responses, file paths, or contact details, and a reminder appears only as "Reminder", never by its title.

## Teaching with PaperRoute

PaperRoute includes an **example library**: the fictional Example Lab's manuscripts, covering the routes a new researcher needs to see. Open it from the empty-library welcome (**Explore an example library**), from **Import & Export → Explore an Example Library...**, or from **Explore an Example Library...** at the bottom of **Help**, which stays open beside it for the walk below.

The example opens in a separate window with a banner across the top. It has its own temporary storage: your own library is never opened, anything you change in the example is discarded when its window closes, and it never checks for updates or shows notifications. **Return to My Library** closes it. Its dates are relative to today, so Deadlines always has something overdue, due today, and coming up.

### A 15-minute walk through the route

1. **The board (2 minutes).** Three shelves, and **Needs Attention**: a revision due soon, a review waiting more than 90 days, a recent rejection. Each card's footer is its route so far.
2. **One whole route (3 minutes).** Open *Example: anchoring effects in clinical risk estimates* and choose **View Route**. The route map shows 264 days from first submission to publication: a desk rejection after 7 days, 48 days of rerouting, two rounds of revision, and 28 days in production. Ask: how much of it was waiting on journals (105 days), and how much was the authors' own work (131 days)? On its **Readiness & Packets** tab, **Submission Packets...** shows the packet sent with the second submission: the version, the journal, and each file's role, as records only, since the example has no files.
3. **Responding to reviewers (3 minutes).** Open *Example: retrieval practice in an introductory statistics course*, then its submission's reviewer responses: four comments at four stages of response, and a revision deadline ahead.
4. **After a rejection (2 minutes).** Open *Example: measurement invariance of a short grit scale*. Its journal shortlist offers the next journal, with the trust and fit questions answered for each. **How to choose a journal** explains them.
5. **What needs action (2 minutes).** The **Deadlines** page: an overdue follow-up, a reminder due today, and the revision deadline.
6. **The patterns (2 minutes).** **Insights**: turnaround with each journal, and the **Route Map** of every published route.
7. **The File Drawer (1 minute).** *Example: a null result on priming and choice*: three rejections and a reason for setting it aside. Setbacks are part of every researcher's record.

## Publication and CV Export

Choose **Import & Export > Publication & CV Export...**.

You can filter the source records to:

- Published only;
- Accepted / In Press / Published; or
- All manuscripts.

You can then select individual records.

Output formats include:

- Plain text
- Markdown
- HTML

Output styles include a general publication list and a CV-oriented section.

PaperRoute uses structured authors when available and falls back to legacy author text when needed. Publication metadata such as year, journal, volume, issue, pages, DOI, publication URL, and preprint information is included when available.

Export never changes manuscript data.

---

## Spreadsheet Import and Export

Choose **Import & Export > Import Spreadsheet...**.

PaperRoute supports three broad import paths.

### Standard PaperRoute workbook

Use **Import & Export > Get Import Template...** for the supported workbook structure.

The workbook includes:

- Manuscripts
- Submissions
- Decisions
- Correspondence

This format exchanges the supported manuscript, submission, decision, and correspondence fields. It does not preserve the complete library: Version History, readiness profiles, submission packets, their fingerprints, and reviewer-response matrices are not included. Use a portable ZIP backup for complete library preservation.

### Legacy tracker

PaperRoute can recognize the original development tracker format when expected legacy columns are present.

### Map your spreadsheet

If the workbook is not recognized, PaperRoute can open a column-mapping workflow so you can map your own headings to PaperRoute fields.

Only Title is required.

### Exporting the library to Excel

Use **Import & Export > Export Library to Excel...** to create a workbook from the current library.

An Excel cell holds at most 32,767 characters. Longer text, such as a decision's notes that hold a whole letter, is cut short in the workbook with a note saying so; your library and portable backups keep the full text.

---

## Backup and Restore

Choose **Settings > Backup Library...**, or **Backup Library...** on the Import & Export page, to create a portable ZIP backup.

A backup can contain:

```text
backup-info.txt
backup.json
manuscripts.json
authors.json
citations.json
library.xlsx
files\
```

`backup.json` records when the backup was made, the PaperRoute version that made it, and its storage schema; the restore preview shows the date and version. Backups made before v0.9.2 have no `backup.json` and restore as before.

Depending on the library, `authors.json` contains reusable authors, affiliations, and journals, including journal checklist templates, and `citations.json` your saved citation figures (see **Your Citations** under Insights). `manuscripts.json` preserves manuscript histories, readiness profiles, packet associations, saved fingerprints, and reviewer-response items with their decisions, revision rounds, statuses, drafts, and order.

Managed document copies, including version and packet snapshots, are included. Externally linked files remain references; retain those originals separately. The included Excel workbook is a partial human-readable export, not a replacement for the native JSON and managed files in the ZIP.

### Restore safety

**Settings > Restore Backup...** (also on the Import & Export page):

1. validates the selected archive, and refuses one made by a newer PaperRoute;
2. previews record/file counts, and when and with which version the backup was made;
3. asks for confirmation;
4. creates an emergency backup of the current library;
5. restores the selected backup; and
6. then restarts PaperRoute on the restored library.

Restoring a backup that includes `citations.json` replaces your saved citation figures; a backup without it leaves them as they are.

PaperRoute is intentionally conservative about restore operations because the manuscript library is the primary research-workflow record.

PaperRoute v0.9 uses **Schema 9**, and v0.8 uses Schema 8. An older version refuses to open a newer library. From v0.9.2 its restore also refuses a backup from a newer PaperRoute; before v0.9.2 a restore could ignore data it did not know, so restore a backup with the version that made it or a later one. To go back to an earlier version, restore the backup you made with that version before upgrading; changes made since then are not in it. See the [upgrade notes](../UPGRADE_NOTES.md).

---

## File Drawer

The File Drawer is for work you are not currently pursuing.

PaperRoute can suggest the File Drawer after a configurable number of rejections, but it does not automatically file the manuscript.

A filed manuscript can later be restored to the active Pipeline.

---

## Preferences, Updates, and Diagnostics

Choose **Settings > Preferences...** to configure:

- Light / Dark / Follow Windows appearance;
- Needs Attention thresholds;
- File Drawer suggestion threshold;
- reminder notification preferences;
- Stable or Preview update channel;
- automatic update checking;
- online services, Work offline, and an optional OpenAlex key (see **Online Services and Working Offline**); and
- the optional AI assistant (see **AI Assistant**).

Theme changes currently take effect after restarting PaperRoute.

### Updates

Installed builds can check GitHub Releases for PaperRoute updates.

A new installation starts on the Stable channel, including one made with a Preview release's Setup, and a reinstall keeps the channel you chose (see **Updates and the Preview channel** under Installing). To opt into Preview, choose **Settings > Preferences... > Update channel**. Use **Settings > Check for Updates...** to check immediately.

Developer builds, including the CI smoke-test artifact, are intended for development and smoke testing and do not behave exactly like an installed updater-enabled build.

### Diagnostics

Use **Settings > Diagnostics...** when troubleshooting storage, environment, or application-state problems.

## Online Services and Working Offline

PaperRoute keeps your library on this computer and works without the internet. The one request PaperRoute makes by itself is the update check when it starts: it reads the list of PaperRoute releases and sends nothing about you or your library. Every other feature that contacts an online service does so only when you use it. Choose **Settings > Preferences... > Online services** to see each service, what it sends, and when, and to turn any of them off; **Check for updates when PaperRoute starts**, under **Updates** on the same page, turns off the startup check.

- **Work offline** stops every online service, update checks included, until you turn it off. Choose **Settings > Work Offline**, or check it in Online services.
- Above **Settings**, the rail shows **Online** in green, or **Working offline** in blue. Choose it to review Online services.
- Turning off one service stops only its feature, which then explains why it didn't go online. Your choices for each service are kept while Work offline is on.
- If PaperRoute can't read its settings file, it works offline until you review Online services and choose **Save**.
- A service added in a later version starts on, and appears in Online services with what it sends. The AI assistant is the exception: it is off until you turn it on (see **AI Assistant**).
- Requests identify PaperRoute and its version, and nothing about you. Beyond what the table below lists, PaperRoute sends nothing: not your library, your files, or your notes.
- Links you choose to open, such as a journal's website, open in your web browser. They aren't PaperRoute requests, so Work offline doesn't stop them.

### OpenAlex key

OpenAlex, an open catalog of scholarly works and journals, gives everyone a small free daily allowance, and a free personal key raises it. To add one, sign in at openalex.org, copy your key from its API settings, and choose **Add Key...** under Online services.

PaperRoute keeps the key encrypted for your Windows account on this computer, sends it only to api.openalex.org, in a request header, and never puts it in backups, exports, or Diagnostics. PaperRoute doesn't include a key of its own. After moving to another computer, add your key again.

### What PaperRoute sends, and when

| Service | Contacts | Sends | When |
| --- | --- | --- | --- |
| Update check | api.github.com, github.com, objects.githubusercontent.com, release-assets.githubusercontent.com | Nothing about you or your library; it reads the list of PaperRoute releases. | At startup, if automatic checks are on, and Check for Updates. |
| DOI lookup (Crossref) | api.crossref.org | A DOI. | DOI & Crossref Metadata on a manuscript page, and Fill Blanks from Crossref. |
| Publication check | api.crossref.org, orcid.org, pub.orcid.org | The DOIs and titles of the manuscripts you check, and your ORCID iD if you include it. | Check for Publications. |
| ORCID import | orcid.org, pub.orcid.org | An ORCID iD. | ORCID... in Library > Authors & Affiliations. |
| Journal facts (DOAJ and OpenAlex) | doaj.org, api.openalex.org | A journal's ISSNs, or a name you type to find a journal and the id of the one you pick. | Look Up Facts... on the Journals page. |
| Find journals (OpenAlex) | api.openalex.org | The keywords you review, a start date, and the ids of the journals found. | Find Journals... on a manuscript's journal shortlist. |
| Your citations (ORCID and OpenAlex) | pub.orcid.org, api.openalex.org | Your ORCID iD to ORCID, and the DOIs of your works to OpenAlex; your iD to OpenAlex only if you choose. | Update from OpenAlex... on Insights > Your Citations. |
| AI assistant: Claude (Anthropic) | api.anthropic.com | Only what an AI assistant window shows you before sending: a decision letter you paste; a journal's author instructions you paste, with the article type you enter; one reviewer comment with its reviewer label and your planned action; or a manuscript's title, abstract, keywords, type of work, and target journal with its Journal Library facts. Test Connection in Preferences sends only the key, if you added one, to list the models and check the one you chose. | Read Decision Letter..., Add from Letter..., Read Author Instructions..., Suggest a Starting Point..., Draft Cover Letter..., and Test Connection, after you turn on the AI assistant in Preferences. |
| AI assistant: another server or a model on this computer | The address you set in Preferences: http only on this computer, https elsewhere | Only what an AI assistant window shows you before sending: a decision letter you paste; a journal's author instructions you paste, with the article type you enter; one reviewer comment with its reviewer label and your planned action; or a manuscript's title, abstract, keywords, type of work, and target journal with its Journal Library facts. Test Connection in Preferences sends only the key, if you added one, to list the models and check the one you chose. | Read Decision Letter..., Add from Letter..., Read Author Instructions..., Suggest a Starting Point..., Draft Cover Letter..., and Test Connection, after you turn on the AI assistant in Preferences. |

---

## AI Assistant

PaperRoute is complete without AI. An optional assistant can save time on four tasks, using Claude with your own Anthropic key, or a model on your own computer. It is off until you turn it on, it shows what it will send before sending, and nothing in your library changes until you accept a suggestion.

### Turn it on

1. Choose **Settings > Preferences... > AI assistant** and check **Turn on the AI assistant**.
2. Choose a service:
   - **Claude (Anthropic), with your own key.** Choose **Add Claude Key...** and paste a key from your Anthropic account (**Get a key from Anthropic** opens the page). The default model is claude-opus-5-5. Anthropic charges your account for what the assistant sends and receives.
   - **Another server, or a model on this computer (OpenAI-compatible).** Enter the server's address and model, such as `http://localhost:11434/v1` and `llama3.1` for Ollama, or `http://localhost:1234/v1` for LM Studio. http works only for a server on this computer; a server elsewhere must use https. A key is optional.
3. Optionally, choose **Test Connection** to check the setup before saving. For Claude, once you have added your key, it sends only the key to api.anthropic.com, checks that your account can use the model, and fills the **Model** list with the models your account can use. For another server, it asks the address you set for its models, with the server key if you added one. It says if the key, the model, or the address is wrong, or if the server isn't running. The line below the button says what it sends, and testing saves nothing.
4. Choose **Save**. The assistant's buttons appear once it is on.

**Work offline** turns the assistant off too, a model on this computer included, and stops **Test Connection**.

### What it does

- **Read Decision Letter...** in a submission's **Editorial History**. Paste the decision letter and choose **Read Letter**. The assistant proposes the decision, the letter's date, any revision deadline, and each reviewer's and editor's comment. Every comment is checked against the letter: one PaperRoute can't find there word for word is marked "Not found in the letter: check it" and starts unchecked. A deadline given as a period, such as "within 60 days", is worked out by PaperRoute from the letter's date, not by the model, and follows the decision date if you correct it in **Add Decision**. The pasted letter becomes the decision's notes. Choose **Add Decision & N Comments...** to confirm the decision in **Add Decision**; the comments you kept then join **Reviewer Responses** for that decision and the revision round you chose. **Add from Letter...** in **Reviewer Responses** adds comments to a decision you have already recorded.
- **Read Author Instructions...** on a journal's **Readiness Checklist** tab. PaperRoute never fetches the journal's page: **Open the author instructions** opens it in your browser, and you copy and paste one section at a time, up to 20,000 characters. Give the article type if you like, so requirements for other types are left out. The assistant proposes checklist requirements, each with the sentence it came from. A requirement whose sentence PaperRoute can't find in the text word for word is marked "Not in the text", one with a number that isn't in its sentence "Numbers differ", and one already in the checklist "Already listed"; these start unchecked. Edit a requirement's wording, category, or whether it is required, then choose **Add N Requirements**. They join the checklist, with the sentence as their instructions, and are kept when you save the journal. The assistant can miss requirements, including ones on other pages, so read the journal's instructions too.
- **Suggest a Starting Point...** on a comment's **Draft response** tab. The assistant writes a first draft of your reply, with [bracketed] placeholders where only you know the answer. **Use as Draft**, **Replace Draft**, or **Add Below** puts it in the response box; it is saved with **Save Comment** and then the page's **Save**, like anything you type.
- **Draft Cover Letter...** in a manuscript's readiness section. The assistant writes a starting point from the title, abstract, keywords, type of work, and target journal you see in the window, with that journal's facts from your Journal Library. Copy it, or save it as a text or Markdown file; nothing is stored in your library.

### What is sent, and when you're asked

Each window shows what it will send, and to whom, before sending. Only that text goes, with PaperRoute's instructions for the task: the letter or author instructions you paste, one comment with your planned action, or the manuscript details shown. Your notes, files, author names, and the rest of your library are never sent.

Before a feature sends to a service elsewhere, PaperRoute shows the exact text and asks first, every time, until you choose not to be asked again for that feature and that service; **Forget Don't Ask Again Choices** in Preferences undoes it. A model on this computer is never asked about, because nothing leaves the computer. **Test Connection** sends none of your text, so it doesn't ask; the line below it says what it sends.

Your keys are kept encrypted for your Windows account on this computer. The Claude key goes only to api.anthropic.com, and a server key only to the address it was added for, in a request header. Neither is ever in backups, exports, or Diagnostics. Requests carry only what the service needs, and nothing about your computer.

### Suggestions stay suggestions

Every result is labeled as an AI suggestion, with the service and model. A decision, comment, response draft, or checklist requirement you accept records that it began as an AI suggestion, with the service, the model, the date, and the text it came from. **Editorial History** shows this for a decision, **Reviewer Responses** for a comment or a response draft, and a journal's **Readiness Checklist** and **Submission Readiness...** for a requirement, which notes after a year that the journal may have changed its instructions. **Submission Readiness...** also says when a profile includes requirements the assistant found, since it can miss some. Check each suggestion before you use it: a model can misread a letter or invent details.

---

## Accessibility

PaperRoute can be used from the keyboard alone and with a screen reader such as Windows Narrator.

### Keyboard shortcuts

Anywhere in the main window:

| Shortcut | What it does |
| --- | --- |
| **Ctrl+1** | Open the Board |
| **Ctrl+2** | Open the Library |
| **Ctrl+3** | Open Journals |
| **Ctrl+4** | Open Deadlines |
| **Ctrl+5** | Open Insights |
| **Ctrl+6** | Open Import & Export |
| **Ctrl+F** | Search the Board |
| **Ctrl+S** | Save the open manuscript |
| **Alt+Left** | Go back |
| **Alt+Right** | Go forward |
| **Browser Back** | Go back, with a keyboard's Back key |
| **Browser Forward** | Go forward, with a keyboard's Forward key |
| **F1** | Open this guide |

The number keys on the number pad work as well as the ones above the letters.

In windows, pages, and lists:

- **Tab** and **Shift+Tab** move from one control to the next. **Enter** chooses the window's main button, and **Esc** closes a window as its **Cancel** or **Close** button does. In **Fill Blanks from Crossref** and **Check for Publications**, **Esc** stops a lookup that is running, as **Stop** does. The window that shows an update installing has nothing to cancel.
- On the Board, **Tab** moves through each card in turn: its title, its **⋯** button, and **View route**. **Enter** or **Space** on the title opens the manuscript, and the keyboard's context-menu key opens the card's **⋯** menu.
- On a chip, such as the Board's Needs Attention filters or the Deadlines page's filters, **Enter** or **Space** presses it.
- In the Library table, the Insights tables, and Your Citations, **Enter** opens the selected row.
- On the Deadlines page, **Up** and **Down** move from item to item, **Left** and **Right** move across the items and the **Done** line, and **Enter** does the item's main action.
- In the Insights route chart, **Up** and **Down** choose a route, and **Enter** opens it.
- In **Route View**, **Tab** moves from waypoint to waypoint in route order, and **Enter** opens the one you are on in the manuscript page.
- In a manuscript's tag box, **Enter**, a comma, or a semicolon adds the tag, and **Backspace** in the empty box removes the last tag. On a tag, **Delete** or **Backspace** removes it.
- On a **?** help button, **Space** or **F1** shows its help.
- In this guide's window, **Ctrl+F** goes to **Find**, and **Enter** in **Find** finds the next match. In **Look Up Journal Facts**, **Enter** in the search box searches.

### Screen readers

Every field, list, and table has a name that a screen reader reads, and every button that shows a symbol rather than words, such as **⋯** or **«**, says what it does. A **?** help button names what it helps with. Status and progress messages, such as the line at the bottom of the main window, a lookup's progress, and an update's progress, are read out as they change, without moving you from where you are. A screen reader presses chips and **?** help buttons as it presses any button.

On a large library, the Board fills in its cards during the first seconds after PaperRoute opens. Until it finishes, Tab reaches every card, but a screen reader's object navigation and Shift+Tab into the shelf stop at the last card shown so far.

### Contrast themes

PaperRoute supports the Windows contrast themes (**Settings > Accessibility > Contrast themes** in Windows). While one is on, PaperRoute's windows, route maps, and tag colors use the theme's colors in place of PaperRoute's Light or Dark appearance. If you turn a contrast theme on or off while PaperRoute is open, restart PaperRoute: until then, some of its colors stay as they were.

### What Windows draws

Message boxes, the Open and Save dialogs, and the folder picker are drawn by Windows, not PaperRoute, so how they work with the keyboard and a screen reader is Windows' own, and so are their colors. Only their title bar follows PaperRoute's appearance.

In PaperRoute's Dark appearance, these keep the colors Windows gives them, or PaperRoute's Light ones, for 1.0. None of them hides anything you need to read:

- The report preview, a web page that Windows draws.
- The borders of number boxes, in Windows' own greys.
- On a route map, the journal and author segments and the numbered events, which keep their Light colors; their white labels stay easy to read.
- The links in this guide's window, in the color Windows gives links.
- The outlines of text boxes, lists and drop-down lists, which are fainter than accessibility guidelines ask of an input's outline.

### What was tested

PaperRoute's automated tests check, in every window and page:

- that every field, list, and table has a name, and every symbol button an accessible name;
- that every dialog, except the update's progress window, has a **Cancel** or **Close** button that **Esc** presses;
- that **Route View** can be used from the keyboard;
- that status and progress messages are set to be read out as they change;
- that a screen reader's press reaches chips, tags, and **?** help buttons as a click does; and
- that the shortcuts listed here are the ones PaperRoute handles.

Each release is also checked by hand, on its published build, with Narrator on its six pages and its five most-used windows, and under one dark and one light Windows contrast theme.

---

# How Do I...?

## How do I add a manuscript I am currently writing?

1. Choose **Add Manuscript**.
2. Enter the title, or choose **Paste a Title Page...** (see below).
3. Use Draft as the stage if active writing has begun.
4. Optionally check **Remind me** and name a first deadline. It becomes an ordinary reminder on the **Deadlines** page.
5. Choose **Add Manuscript**, then open the manuscript to add or adjust structured authors and a target journal.

### Paste a title page

**Paste a Title Page...** reads a title page copied from Word or from LaTeX source (including the apa7, authblk, and REVTeX author commands) and proposes the title, authors in order with affiliations and the corresponding author, the abstract, and keywords. Superscript affiliation numbers that paste as plain digits, such as `Whitfield1,2*`, are recognized.

- Parsing happens on this computer. Nothing is sent anywhere.
- Review and edit everything before choosing **Use These Details**. Clear **Use** to leave an author out; separate an author's affiliations with semicolons.
- The **Library** column shows whether each author already exists in your reusable author library. Existing authors and affiliations are reused; new ones are created only when you add the manuscript.
- **Not placed** lists lines PaperRoute could not assign, such as a running head or an email address, along with anything to check, such as an affiliation number with no matching line. These lines are shown for review and are not saved.
- A pasted abstract and keywords only fill fields that are still empty.

## How do I add an already-published article?

You can add it manually, import it from ORCID, import it from BibTeX/RIS, or create it and enrich it with DOI/Crossref metadata.

For a manual record:

1. Add the manuscript.
2. Set the stage to Published.
3. Enter publication metadata.
4. Add structured authors if desired.
5. Save.

## How do I record a new journal submission?

1. Open the manuscript.
2. On the **Submissions** tab, choose **Record Submission...**.
3. Enter the journal or choose **Use Library...**.
4. Enter the submission date and Journal manuscript ID if known.
5. Save the publisher portal URL if useful.
6. Optionally enable a follow-up date.
7. Save the submission, then choose **Save** on the manuscript page.

If you already prepared an unlinked packet, use its **Save & Go To... > Record Submission...** action instead to associate the packet with the new submission. For another revision round at the same journal, retain the existing submission and select that submission and round in the packet editor.

## How do I prepare a packet before submitting?

1. Open the manuscript, go to the **Versions** tab, and record the exact manuscript snapshot.
2. On the **Readiness & Packets** tab, open **Submission Readiness...**, choose **New from Journal...**, and review the copied requirements.
3. Use **Save & Go To... > Save & View Packets**, then create a packet linked to the intended version.
4. Add file records as managed copies, external links, or metadata only.
5. Optionally **Record Fingerprint** for each local file and use **Check Files** to compare contents before sending them.
6. Save the vault, then choose **Save** on the manuscript page.

This records preparation only. Record the journal submission after it actually occurs. A managed copy retains bytes when the manuscript is saved; a linked original can change independently of PaperRoute.

## How do I share a packet's files or keep a copy?

1. Open the manuscript and, on the **Readiness & Packets** tab, open **Submission Packets...**.
2. Select the packet and choose **Export Packet...**.
3. Check which files are included, their names, and the hidden information listed for each. If asked, tick the box to confirm you've checked the hidden information.
4. Choose **Export...** and where to save the .zip.
5. Send or keep the .zip. Its `ro-crate-preview.html` shows what it holds and how to check the files.

Nothing is sent, and nothing in your library changes. See [Export a packet](#export-a-packet) for what starts unchecked and why.

A backup is for moving your own library to another computer, not for sharing: it holds your whole library, including notes, correspondence, and reviewer comments.

## How do I remind myself to check on a journal?

Use either method:

- Edit the journal submission and set a follow-up date; or
- open **Deadlines** and choose **Add Reminder**.

An explicitly saved submission follow-up remains active until you clear or change it, even if an editorial decision is later recorded.

## How do I record an R&R or revision request?

1. Open the relevant journal submission.
2. Add the editorial decision.
3. Choose the appropriate revision decision.
4. Record the decision date and revision deadline if one exists.
5. Save.
6. Confirm the manuscript is in the Revision stage.

The deadline will then appear on the Deadlines page and in the Needs Attention workflow as appropriate.

## How do I record reviewer comments and my response?

1. Select the journal submission on the manuscript's **Submissions** tab and record the relevant editorial decision under **Editorial History**.
2. Open its **Reviewer Responses** tab and choose **Add Comment...**.
3. Select that decision, enter the revision round and reviewer label, and record a comment or action.
4. Add a draft response, manuscript location, notes, and the appropriate status, then choose **Save Comment**.
5. Choose **Save** on the manuscript page.

Use **Export Markdown...** on the Reviewer Responses tab for an editable response draft. Keep the original reviewer/editor letters and revised manuscript files as correspondence under the same submission. See [Reviewer Response Matrix](#reviewer-response-matrix) for ordering, export, and save behavior.

## How do I move a rejected paper to another journal?

1. Record the rejection under the old journal submission.
2. Keep the manuscript in the active Pipeline if you intend to reroute it.
3. Change the target journal.
4. Add a new journal submission when you resubmit.

Do not overwrite the old submission. The old submission is part of the manuscript's route.

## How do I put a manuscript in the File Drawer?

Choose **Move to File Drawer...** in the manuscript card's **⋯** menu.

The File Drawer is reversible; it is not deletion.

## How do I attach an OSF project?

1. Open the manuscript.
2. Choose **Journal, Preprint & Links...**.
3. Under Related Web Links, choose **Add Link**.
4. Use a label such as `OSF Project`.
5. Enter the `https://` URL.
6. Save.

For what is changing on OSF, see **If your studies were on OSF**.

## How do I save a preprint?

Open **Journal, Preprint & Links...** and enter the preprint DOI and/or preprint URL.

## How do I make a CV publication list?

1. Choose **Import & Export > Publication & CV Export...**.
2. Select Published only, or Accepted / In Press / Published if desired.
3. Choose the manuscripts to include.
4. Select CV section.
5. Choose Plain text, Markdown, or HTML.
6. Copy the preview or save the export.

## How do I move PaperRoute to another computer?

The safest approach is:

1. create a portable backup with **Settings > Backup Library...**;
2. install PaperRoute on the destination computer;
3. use **Settings > Restore Backup...**;
4. confirm manuscript counts and managed files before retiring the old installation.

Backups hold your library and its files, not your preferences or OpenAlex key. On the new computer, review **Settings > Preferences...** and add the key again.

Where the library's files are, and which copies PaperRoute keeps of them, is in [Recovering your library](https://github.com/JUhalt/PaperRoute-Tracker/blob/master/docs/USER_GUIDE.md#recovering-your-library).

## How do I start fresh with an empty library?

PaperRoute has no command that empties the library. To start again with an empty one, set your library aside and keep it. If you are reading this in PaperRoute's Help, choose **Open Guide on GitHub** first, so these steps stay open once PaperRoute is closed.

1. Create a portable backup with **Settings > Backup Library...**.
2. Close PaperRoute.
3. In File Explorer, rename PaperRoute's two folders, for example by adding `.old` to each name: the data folder, `%LocalAppData%\PaperRoute`, and the PaperRoute Library folder, `Documents\PaperRoute Library`. Rename them; do not delete them. If `%LocalAppData%\ManuscriptPipeline` or `Documents\ManuscriptPipeline Library` is there too, left by a build from before PaperRoute had its name, rename it as well: when PaperRoute's own folders are missing, it copies those in. Leave `%LocalAppData%\JUhalt.PaperRouteTracker`, where PaperRoute itself is installed, as it is.
4. Start PaperRoute. It opens an empty library on the welcome, as on a first start.
5. To go back, close PaperRoute, rename the new `PaperRoute` folder, and the new `PaperRoute Library` folder if there is one, out of the way (for example, add `.new`), and rename the `.old` folders back. Or restore the backup from step 1 with **Settings > Restore Backup...**.

Your preferences and any keys you added are in the data folder too, so PaperRoute starts with the default preferences and no keys: the Stable update channel, Work offline off, and every online service on except the AI assistant, so an installed PaperRoute checks for updates when it starts. Renaming the folders back brings your preferences and keys back; a backup does not hold them.

If your Documents folder is in OneDrive, the PaperRoute Library folder is in it too, and OneDrive syncs the rename.

Externally linked files are outside both folders, and nothing here touches them.

## Recovering your library

Your library is two files in PaperRoute's data folder: `manuscripts.json`, the record of your manuscripts, and `authors.json`, your reusable authors, affiliations, and journals. The files PaperRoute manages for you, version snapshots, packet files, and correspondence copies, are in the PaperRoute Library folder in your Documents. **Settings > Diagnostics...** prints every path named here, and its **Open Data Folder** opens the data folder. A library belongs to one computer: to move it, use backup and restore as in **How do I move PaperRoute to another computer?**, not a copy of the folders.

PaperRoute keeps these copies on its own:

- `manuscripts.bak` and `authors.bak`, beside the two files, are the previous save of each; every save makes them. If PaperRoute cannot read a file when it starts, it loads this copy, tells you so, and keeps the unreadable file in the `recovery` folder, renamed with the time, so nothing is lost. There is nothing to do unless the window that opens says the copy could not be read either; then the files in the data folder and in `recovery` are what a bug report needs.
- Before every spreadsheet or bibliography import, and before an ORCID import that adds manuscripts, a copy of both files goes into the `backups` folder, named manuscripts_pre-import_ and authors_pre-import_ followed by the time; the import's final message names the folder. To undo an import, close PaperRoute, copy the two files from `backups` over `manuscripts.json` and `authors.json` in the data folder, and start PaperRoute again. There is no undo button for an import.
- Before **Restore Backup...** replaces your library, a ZIP of the whole library, PaperRoute_PreRestore_ followed by the time, goes into the same `backups` folder, and after the restore PaperRoute restarts on the restored library. If the restored library was not what you wanted, restore that ZIP like any other backup.

If PaperRoute cannot start, the window that opens names the file it could not read and its folder, links here, and its **Copy Details** gives a bug report what it needs. Where the library itself is damaged, the window can also put it right, and PaperRoute then opens the recovered library, restarting if it needs to:

- **Use the Previous Save** appears when `manuscripts.json` cannot be read but `manuscripts.bak` can. It puts the previous save in place and keeps the replaced file in `recovery`, as a start does on its own; changes made in the last save are not in it.
- **Restore From Backup...** asks for a backup ZIP, shows what it holds, and asks before it replaces your library. A ZIP of the files as they were, PaperRoute_PreRestore_ followed by the time, goes into `backups` first. Unlike the one Restore Backup... makes, it is a plain copy, damage included, so Restore Backup... may refuse it: to go back to it, close PaperRoute and unzip it by hand, its data files into the data folder and the contents of its files folder into the PaperRoute Library folder.

Neither is offered for a file another program is using, or for a library from a newer version of PaperRoute; update PaperRoute instead. Do not delete or edit the data folder while troubleshooting.

### Removed files

When you delete a manuscript, a version, or a packet file and save, PaperRoute does not delete the copies it manages. It moves them into the `removed` folder inside your PaperRoute Library folder, under a folder named for the day, keeping each file's manuscript, version, and packet folders; **Settings > Diagnostics...** shows the path. Nothing empties that folder: the files stay on disk, and in a synced Documents folder, until you delete them. Backups leave it out. To put a file back, add it again as a version or packet file of the manuscript it belongs to (create the manuscript again first if you deleted it); PaperRoute makes a fresh managed copy.

---

## Privacy and Data Locations

PaperRoute's core workflow is local-first.

Installed application data is stored under:

```text
%LocalAppData%\PaperRoute\
```

The copies PaperRoute manages of your files, such as version snapshots, packet files, and correspondence copies, are stored under:

```text
Documents\PaperRoute Library\
```

Visual Studio debugger sessions use the isolated development profile:

```text
%LocalAppData%\PaperRoute-Dev\
```

Its managed-file copies are stored separately from the stable managed library, under:

```text
Documents\PaperRoute Dev Library\
```

External services are used only for the features listed in **What PaperRoute sends, and when**, and for links you choose to open. You can turn each service off, or work offline; see **Online Services and Working Offline**. The optional AI assistant is off until you turn it on, and sends only what its windows show; see **AI Assistant**. A publication check sends Crossref the titles and DOIs of the manuscripts you check, and nothing else.

**Export Packet...** writes a .zip only where you choose, and sends nothing. The summary and metadata it writes leave out notes, correspondence, reviewer names and comments, manuscript numbers, portal links, and where files are kept on your computer. The files themselves travel exactly as they are, so check the hidden information the export lists, such as a document's author, before you share the .zip.

PaperRoute does not require a PaperRoute account for the core manuscript library.

The [privacy policy](https://github.com/JUhalt/PaperRoute-Tracker/blob/master/PRIVACY.md) sums up what PaperRoute keeps on your computer, what it sends, and what it never sends.

---

## Troubleshooting

### A window looks clipped or unusable

PaperRoute includes high-DPI and responsive-dialog support, but Windows display scaling can expose edge cases.

PaperRoute 1.0 is certified at 1920x1080 up to 150% display scaling and at 1366x768 up to 125%. 1366x768 at 150% is not certified: there, **Add Metric**'s buttons sit below the bottom of the screen, and two of **Paste a Title Page**'s boxes are slightly too short for two lines.

Try:

1. resize the dialog;
2. look for a scrollbar in content-heavy dialogs;
3. verify Windows display scaling;
4. capture a screenshot; and
5. report the window name and scaling level on GitHub.

Do not work around clipping by deleting or manually editing data files.

### A publisher or project link will not open

PaperRoute opens only valid `http://` or `https://` URLs.

Check that the stored link includes the full scheme, for example:

```text
https://example.org/path
```

### A reminder notification did not appear

Open **Deadlines** first. If the reminder is present there, the stored reminder data is working.

Then check:

- notifications are enabled in PaperRoute Preferences;
- Windows has not suppressed application notifications;
- the reminder falls within the configured notification window.

Normal PaperRoute use does not depend on system notification delivery.

### The local User Guide did not load

PaperRoute ships a local copy of this guide. Open it with **Help** at the bottom of the left rail, or press **F1**. If the local file cannot be read, the in-app Help window falls back to a short built-in Quick Start and can link to the GitHub copy when internet access is available.

---

## What Comes Next?

The Route, Version History, readiness profiles, submission packets, reviewer responses, and Deadlines form one connected manuscript record. Later releases build on that record:

- **v1.1 — macOS and Linux:** one cross-platform interface, so PaperRoute is the same calm, trustworthy app on Windows, macOS, and Linux.
- **v1.2 — Open Science Studies:** studies, preregistration, materials and data, shared on the open-science site you choose.

Planned releases are directional and may change; see the [roadmap](https://github.com/JUhalt/PaperRoute-Tracker/blob/master/ROADMAP.md).

A guided tutorial may follow after 1.0, reusing the in-app `?` guidance so that it teaches the same concepts in the same words.

---

## Getting Help and Contributing

The repository is:

https://github.com/JUhalt/PaperRoute-Tracker

Bug reports, usability feedback, importer edge cases, and pull requests are welcome.

When reporting a problem, include:

- PaperRoute version;
- Windows version;
- display scaling if the issue is visual;
- whether you are using Stable, Preview, or a development build;
- the window/workflow involved; and
- screenshots or exact error text when possible.

Avoid posting manuscript content or private correspondence publicly unless you intentionally choose to share it.

Report a suspected security vulnerability privately, not in a public issue, as the [security policy](https://github.com/JUhalt/PaperRoute-Tracker/blob/master/.github/SECURITY.md) describes.
