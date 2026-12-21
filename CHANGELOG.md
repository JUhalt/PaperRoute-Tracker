# Changelog

All notable changes to PaperRoute Tracker will be documented here.

## [Unreleased] — v1.1 macOS and Linux

### Added since Preview 1

- **Editorial decisions on the manuscript page** ([#427](https://github.com/JUhalt/PaperRoute-Tracker/issues/427), [PR #564](https://github.com/JUhalt/PaperRoute-Tracker/pull/564)): a submission's Editorial History with **+ Add Decision**, **Edit Decision** and **Delete Decision**. Saving a manuscript moved to Revision, Accepted, In Press or Published opens a decision with **Record and Save** instead of stopping, and the Overview's **Revision deadline** has **Set / Edit...**.
- **Reminders, the calendar and possible publications on the Deadlines page** ([#432](https://github.com/JUhalt/PaperRoute-Tracker/issues/432), [PR #565](https://github.com/JUhalt/PaperRoute-Tracker/pull/565)): add, edit and delete reminders in their rows, **Export Calendar...** to an `.ics` file, and **Review Match**, **Mark Published** and **Ignore Match**.
- **The start-up reminder** ([#432](https://github.com/JUhalt/PaperRoute-Tracker/issues/432), [PR #568](https://github.com/JUhalt/PaperRoute-Tracker/pull/568)): with "show reminders at start" on, what is due shows once a day as a notice at the top of the window, with **Open Deadlines** and **Dismiss**, and on Windows also as a system notification.
- **Paste a Title Page** ([#425](https://github.com/JUhalt/PaperRoute-Tracker/issues/425), [PR #566](https://github.com/JUhalt/PaperRoute-Tracker/pull/566), [PR #570](https://github.com/JUhalt/PaperRoute-Tracker/pull/570)) on the new-manuscript page. New people and affiliations are added to the library only when the manuscript is saved.
- **Backup and Restore on Settings > General** ([PR #567](https://github.com/JUhalt/PaperRoute-Tracker/pull/567)), the same commands as on Import & Export. The welcome's BibTeX or RIS and Spreadsheet chips open Import & Export.
- **On a Mac** ([#439](https://github.com/JUhalt/PaperRoute-Tracker/issues/439), [PR #563](https://github.com/JUhalt/PaperRoute-Tracker/pull/563), [PR #567](https://github.com/JUhalt/PaperRoute-Tracker/pull/567)): **Settings...** answers to Command-Comma, Hide Others to Option-Command-H, and an app opened straight from Downloads says to move it to Applications, since macOS runs it from a read-only copy that cannot update itself.

### Changed

- **The first Preview saves to your library** ([#437](https://github.com/JUhalt/PaperRoute-Tracker/issues/437)): PaperRoute 1.1.0-preview.1 saves a person's own library, which earlier trial builds of the new interface only opened to look at, and before its first save to it keeps one backup, "Before PaperRoute 1.1.0-preview.1" with the date and time, in the `backups` folder of the data folder; the library stays on Schema 9, so 1.0.x still opens it. Restore over a library with no manuscripts, which the restore's emergency ZIP leaves out, first keeps a plain copy of whatever it has (people and journals, saved citations, or only the documents in the `PaperRoute Library` folder), "Before Restore" with the date and time, in the same folder; it restores nothing when that copy cannot be written, and a restore that fails while it replaces the library says where the copy is.
- **A Preview starts on the Preview channel** ([PR #570](https://github.com/JUhalt/PaperRoute-Tracker/pull/570)): on a computer where PaperRoute has never saved its settings, a Preview or release-candidate build starts on the Preview channel, so it is offered the next Preview; a release starts on Stable, and a channel already saved, including one saved by 1.0.x, is kept. Offering Stable releases to Preview copies ([#158](https://github.com/JUhalt/PaperRoute-Tracker/issues/158)) moved to the 1.1.x updates.
- **Following a switch between light and dark** ([#365](https://github.com/JUhalt/PaperRoute-Tracker/issues/365), [PR #570](https://github.com/JUhalt/PaperRoute-Tracker/pull/570)): the number boxes on Settings' **Attention & reminders** kept plain black or white text after the system switched; they now use the page's text colour.

### Build and release

- **The .NET SDK and the runtime the app bundles** ([#509](https://github.com/JUhalt/PaperRoute-Tracker/issues/509)): `global.json` pins SDK 10.0.404 instead of 10.0.403, so the app bundles .NET runtime 10.0.15 instead of 10.0.14, and `THIRD-PARTY-NOTICES.txt` names runtime 10.0.15 and its source commit; the runtime's own notices, which the file reproduces, are the same text as 10.0.14's. 10.0.15 is a security release of .NET. It is also the first .NET 10 runtime that starts on a Linux system where only OpenSSL 4 is installed, as on Ubuntu 26.10: built with 10.0.14, the new app ended at once there with "No usable version of libssl was found". Nothing changes that a Windows user would notice.
- **SDK 10.0.405 and runtime 10.0.16** ([#533](https://github.com/JUhalt/PaperRoute-Tracker/issues/533)): `global.json` now pins SDK 10.0.405, so the app bundles .NET runtime 10.0.16, the security release of December 8, 2026, whose fixes include the size check of ZIP entries (CVE-2026-133285), which PaperRoute's backups use, and two in reading JSON, in which PaperRoute keeps its library: the cost of validating it (CVE-2026-128145) and the memory System.Text.Json spends on property names (CVE-2026-136570). `THIRD-PARTY-NOTICES.txt` names runtime 10.0.16 and its source commit and reproduces its notices, which add a notice for ICU and date Advanced Micro Devices' copyright 2008-2022. The runtime's OpenSSL code is unchanged from 10.0.15, so Linux start-up's OpenSSL check reads the same names for it.
- **The Linux check that opens the packed app in a window** ([PR #569](https://github.com/JUhalt/PaperRoute-Tracker/pull/569)): it failed now and then with every test passing. The shell, not PowerShell, now keeps the app's, Xvfb's and openbox's logs, since PowerShell could crash when a program it started wrote a line late, and Xvfb runs with `-noreset`, so the window manager is never started while the display restarts.
- **A check where only OpenSSL 4 is installed** ([#509](https://github.com/JUhalt/PaperRoute-Tracker/issues/509)): a new CI job runs the published Linux trial's self-check in an Ubuntu 26.10 container that has OpenSSL 4 and no OpenSSL 3, since GitHub's Linux runners have OpenSSL 3 and could not see the fault. It is not a required check, and it goes red when the self-check fails.
- **Anthropic .NET SDK 13.3.0 to 13.17.0** ([PR #520](https://github.com/JUhalt/PaperRoute-Tracker/pull/520), then [PR #529](https://github.com/JUhalt/PaperRoute-Tracker/pull/529)): the library for the optional AI assistant's Claude requests. The license (Apache 2.0), copyright, target frameworks and dependencies are unchanged, and the SDK still sends API version 2026-10-21 and the same headers, which the gate trims as before. By the SDK's changelog, request bodies now carry non-ASCII text as plain UTF-8 rather than `\uXXXX` escapes; the JSON means the same. From 13.17.0 the SDK's own error messages are shorter and a failed connection names the host; PaperRoute shows its own words and Claude's reason from the answer, as before. `THIRD-PARTY-NOTICES.txt` and the package table of the Windows-only API inventory name 13.17.0.

## [1.0.1] - 2026-11-15

PaperRoute v1.0.1 — **Certification Follow-ups** — was released on November 15, 2026 from [PR #371](https://github.com/JUhalt/PaperRoute-Tracker/pull/371), with the code of the v1.0.1-rc.1 Preview ([PR #369](https://github.com/JUhalt/PaperRoute-Tracker/pull/369)); an earlier preparation of that Preview ([PR #364](https://github.com/JUhalt/PaperRoute-Tracker/pull/364)) was merged but never tagged. v1.0.1 is a patch for v1.0.0 on the same Windows Forms app, with no new windows. It fixes six ways to lose people, affiliations or typed text on the manuscript page, or to have unsaved edits written early, each present since v0.9.2 or earlier. All six were found on November 14, 2026, the day v1.0.0 was released, by reading the code for the v1.1 window inventory ([#161](https://github.com/JUhalt/PaperRoute-Tracker/issues/161)) and the sweep that followed; none is new in 1.0. It also takes what 1.0's certification ([#313](https://github.com/JUhalt/PaperRoute-Tracker/issues/313)) noted. Its scope is [milestone 17](https://github.com/JUhalt/PaperRoute-Tracker/milestone/17), and certification is recorded in [#352](https://github.com/JUhalt/PaperRoute-Tracker/issues/352). v1.0.1 keeps the Schema 9 library of v0.9.0; there is no library upgrade. Setup is still not code-signed.

### Fixed

- **ORCID works imported from the manuscript page** ([#353](https://github.com/JUhalt/PaperRoute-Tracker/issues/353), [PR #355](https://github.com/JUhalt/PaperRoute-Tracker/pull/355)): on the manuscript page's Authors tab, **Manage Library** opens Authors & Affiliations with a copy of the library that holds the page's unsaved changes. An ORCID works import started there saved that copy to `manuscripts.json`, so the page's unsaved author changes were written to disk without **Save**, and **Discard** did not undo them there. The imported works went into that copy, not the main window's library, so they never appeared on the Board and the next save of the library dropped them, after "ORCID Import Complete" had said they were imported. Present since v0.2.0. Not affected: an import from **Library > Authors & Affiliations**, and an apply of only an iD, names or affiliations. To get lost works back, import them again from **Library > Authors & Affiliations**. The window now adds the works to, and saves them from, the main window's own list, which holds only saved records, and takes them back out if that save fails; the page adds them to its own copy, and the Board shows them when it is shown again. So the page's unsaved changes stay unsaved, and the imported works are kept.
- **People a Crossref lookup added on the manuscript page** ([#354](https://github.com/JUhalt/PaperRoute-Tracker/issues/354), [PR #355](https://github.com/JUhalt/PaperRoute-Tracker/pull/355)): **DOI & Crossref Metadata...** adds the people and affiliations it cannot match to the page's copy of the author library, to be written at **Save**. **Submission Readiness...**, **Manage Library** and **Journal, Preprint & Links...** (closed with **Save & Close**) each reloaded the author library from disk and dropped them, and Save then wrote an author library without them while the manuscript still named them, so its Authors tab showed "[Missing author record]". No message appeared. Present since v0.2.0, and through Submission Readiness since v0.4.0. Not affected: people the lookup matched to someone in the library, and a lookup saved before any of those windows was opened. To repair a manuscript, remove the broken author entries and run the lookup again; the names and iDs were never on disk, so no backup holds them. The three windows now read the author library from disk and carry over only what the page created and has not saved, with the tag colours chosen on the page. A person or affiliation deleted in Authors & Affiliations meanwhile stays deleted, and nothing is written early: Save writes the additions, and Discard drops them.
- **A BibTeX or RIS import after Manage Library** ([#359](https://github.com/JUhalt/PaperRoute-Tracker/issues/359), [PR #363](https://github.com/JUhalt/PaperRoute-Tracker/pull/363)): the main window keeps its own copy of the author library and read it again only after a manuscript page was saved. Authors & Affiliations, opened by **Manage Library** on the page, saves each change at once. So after people, ORCID iDs or affiliations were added or changed there and the page was left without its own Save (with nothing to save, after **Discard**, or by answering No when asked to save changes), **Import BibTeX / RIS...** matched against the older copy and saved it over `authors.json`: what was saved there was lost, and the import created those people again under new ids. Present since v0.6.0. Not affected: changes made from **Library > Authors & Affiliations**, and changes followed by the page's own Save. To recover: `authors.bak` if nothing has saved the author library since, the import's pre-import copy in `backups`, or a backup; otherwise add the people again. PR #363 makes the import read the author library from disk before it matches and saves, and import nothing if the file cannot be read.
- **Deleting from the manuscript page a person the saved manuscript names** ([#360](https://github.com/JUhalt/PaperRoute-Tracker/issues/360), [PR #363](https://github.com/JUhalt/PaperRoute-Tracker/pull/363)): opened from the page, Authors & Affiliations counted a person's or an affiliation's use on the page's unsaved working copy alone. After an unsaved **Remove** on the Authors tab, the person or affiliation could be deleted at once, and **Discard** then left the saved manuscript naming a missing record: "[Missing author record]" for a person, or an author without that affiliation. Present since v0.2.0. Not affected: a delete from **Library > Authors & Affiliations**. To recover: `authors.bak` if nothing has saved the author library since, or a backup; otherwise add the people again. With PR #363, use counts the open manuscript as whichever of its working copy and its saved record uses the record more, so such a delete is refused. When the saved record is what keeps it in use, the refusal adds one sentence: "The manuscript open on the page counts as saved until you save its changes."
- **A recovered draft after a Crossref lookup** ([#361](https://github.com/JUhalt/PaperRoute-Tracker/issues/361), [PR #366](https://github.com/JUhalt/PaperRoute-Tracker/pull/366)): when a session ended without asking, for example when Windows shut down, the recovery draft (`data\recovery\manuscript-page-draft.json`) held the manuscript page's working copy but not the people and affiliations **DOI & Crossref Metadata...** had added and not yet saved. The draft recovered at the next start then named people the author library did not have: its Authors tab showed "[Missing author record]", and the names, ORCID iDs and affiliations from the lookup were gone. Present since v0.9.2, when the recovery draft was added (#123). The draft gains one optional part, `UnsavedLibrary`, written only when the page changed the author library: the people and affiliations the page added and had not saved, and its tag colours. A recovered draft puts them back as unsaved changes; **Save** writes them, and **Discard** or answering **No** to "Recovered Changes" drops them. A draft without library changes has the keys v0.9.2 to v1.0.0 wrote. v0.9.2 to v1.0.0 skip the new part, so they recover such a draft's manuscript without the people, as before; a test shows this with a copy of v1.0.0's reader. A draft written by v1.0.0 or earlier never held the people: to repair a manuscript recovered from one, remove the broken author entries and run the lookup again.
- **A typed title, target journal or stage on the manuscript page** ([#358](https://github.com/JUhalt/PaperRoute-Tracker/issues/358), [PR #367](https://github.com/JUhalt/PaperRoute-Tracker/pull/367)): a **Title** or **Target journal** typed on the Overview, or a **Current stage** chosen and not saved, was silently replaced by the saved value whenever the page refreshed its boxes: after **DOI & Crossref Metadata...** with **Title** left unticked, after a submission or decision step, and after **Journal, Preprint & Links...** closed with **Save & Close**. Save then wrote the old value. Present since v0.2.0, and through a submission or decision step since v0.3.0. With PR #367, each of the three boxes is rewritten from the working copy only when the working copy's value for that field has changed since the box last took it. So typed text stays through a window or step that leaves the field alone, and a window or step that changes the field (a submission to another journal, a decision that moves the stage, a deleted submission that moves the target journal back) shows its value. Where the researcher chooses the value, it is set as before: a journal made the target from a shortlist; a journal picked from the library in **Journal, Preprint & Links...**, even when its name is unchanged; **DOI & Crossref Metadata...** with **Title** ticked, even when Crossref's title is the saved one; and Save's reset of the stage box when a stage change could not be completed. A step that sets the value the manuscript already had leaves typed text alone, and Save writes the typed one. Two compound cases behave as in v1.0.0 and are filed for v1.1 as [#368](https://github.com/JUhalt/PaperRoute-Tracker/issues/368): a target journal typed before or after a decision recorded or deleted in a submission's details on the Submissions tab is replaced at the next step that refreshes the boxes, since those details change the target journal without refreshing the Target journal box; and a stage chosen right after a Save that recorded a submission or decision for another stage is replaced at the next step. Typed text is never written into the working copy before Save, and Save, the Journal Library link, the recovery draft's copy, the inline submission pane and the delete guards are v1.0.0's. If a box showed the saved value again in an earlier version and Save was chosen, the old value was written, and the text has to be typed again.

### Changed

- **The Board's stage and sort filters** ([#338](https://github.com/JUhalt/PaperRoute-Tracker/issues/338), [PR #356](https://github.com/JUhalt/PaperRoute-Tracker/pull/356)): each change of the stage filter rendered the Board at once, so each arrow key through the open list rendered it again, which held the window on a 500-manuscript library in 1.0's certification (E10). The Board now renders a stage or sort choice once, when the open list closes, with the shelves' drawing held while it renders; a step on the closed box, by an arrow key or the mouse wheel, still renders at once. What the Board shows does not change. Measured in the test suite on the 500-manuscript library, three quiet runs each: three steps through the open list and then closing it took 988 to 2,227 ms before and 392 to 583 ms after; one change from All stages to Submitted took 555 to 768 ms before and 199 to 401 ms after. #338 was kept open for the release candidate's checks.
- **A read sent once more on a dead connection** ([#339](https://github.com/JUhalt/PaperRoute-Tracker/issues/339), [PR #351](https://github.com/JUhalt/PaperRoute-Tracker/pull/351)): after a virtual machine resumes from a saved state (and possibly when a network drops connections without notice), the shared connection pool can still hold a connection the network has dropped, and the first online request then failed with "couldn't reach", as an update check did after a VM state resume in 1.0's certification. The Online services gate now sends a GET or HEAD with no content once more when the first send fails with no answer at all. Nothing with content is ever sent twice. An HTTP answer, a time-out, a cancellation, a name that did not resolve or a busy answer is not tried again, and the gate's checks run again before the second try, so **Work offline** still stops it and each key still goes only to its own host. v1.0.1 does not claim that one more try is enough after a real resume; #339 was kept open for the first update check after a saved-state resume on the release candidate.

### Known limits

- **Not claimed:** that one more try is enough after a real resume ([#339](https://github.com/JUhalt/PaperRoute-Tracker/issues/339)).
- **A recovery draft opened by an older version:** v0.9.2 to v1.0.0 recover a draft written by 1.0.1 without the people it holds, as they always did; a test shows this with a copy of v1.0.0's reader.

### Documentation

- **If your studies were on OSF** ([#344](https://github.com/JUhalt/PaperRoute-Tracker/issues/344), [PR #346](https://github.com/JUhalt/PaperRoute-Tracker/pull/346)): a new User Guide section for researchers who kept a study's plan, materials or data in an OSF project beside a manuscript: what changes on OSF and when, each fact linked to the Center for Open Science's own pages; what PaperRoute can hold for a study today; and the steps to take first. "Related web links" and "How do I attach an OSF project?" point to it, and four tests hold its links, the wording of its "Later" part, its controls' names and Help's opening at it.
- **The official RO-Crate validator's run** ([#159](https://github.com/JUhalt/PaperRoute-Tracker/issues/159), [PR #348](https://github.com/JUhalt/PaperRoute-Tracker/pull/348)): roc-validator 0.12.1 found no REQUIRED failures in a packet export PaperRoute wrote, on the crate extracted to a folder. With RECOMMENDED checks too, six failed, the six the offline re-implementation had already found, each from refusing to invent data. The record is in [ManualCertification/v0.9-RO-Crate-Evaluation/README.md](ManualCertification/v0.9-RO-Crate-Evaluation/README.md).
- **Roadmap** ([PR #345](https://github.com/JUhalt/PaperRoute-Tracker/pull/345)): the roadmap and the README showed v1.0.1 as next and said how v1.1 starts; with this release they show v1.0.1 as the Stable release.
- **The test suite's README** gives the counts at 2d74209, with PR #367 merged: 160 files, 1,448 test methods and 413 data rows, which run as 1,741 results; CI ran and passed 1,739 of them. The release candidate's own count, which leaves out the `OnScreen` and `OnDemand` tests and is made by its script from the sources at the release commit, is the one the candidate is held to.

### Build and release

- **A WinGet manifest for 1.0.0** ([#343](https://github.com/JUhalt/PaperRoute-Tracker/issues/343), [PR #347](https://github.com/JUhalt/PaperRoute-Tracker/pull/347)): the three manifest files for `JUhalt.PaperRouteTracker` 1.0.0, under `packaging/winget`, point at the v1.0.0 Stable Setup and its SHA-256. Two tests hold their name, publisher and product code to `release.yml` and each version folder to its own release. Nothing is submitted, and PaperRoute is not in WinGet's catalog.
- **Tests** ([#340](https://github.com/JUhalt/PaperRoute-Tracker/issues/340), [#318](https://github.com/JUhalt/PaperRoute-Tracker/issues/318), [PR #349](https://github.com/JUhalt/PaperRoute-Tracker/pull/349); [#329](https://github.com/JUhalt/PaperRoute-Tracker/issues/329), [PR #350](https://github.com/JUhalt/PaperRoute-Tracker/pull/350)): the test project only; nothing that ships changes. The key-posting tests release the mouse buttons and modifier keys in the test thread's key state before they post a key, since Windows Forms reads that state while it handles the key; #340 and #318 were closed when the two tests passed with the PC in use (#352). A new test checks that each list that scrolls sideways measures again when its rows change, not only when its font does.
- **The two text engines** (part of [#333](https://github.com/JUhalt/PaperRoute-Tracker/issues/333), [PR #357](https://github.com/JUhalt/PaperRoute-Tracker/pull/357)): comments in `Program.vb`, `DialogScaling.vb` and `JournalSuggestionsForm.vb` record which controls draw text with GDI and which with GDI+, and one test, `DialogPolishTests.RecordOfTheTextEngineSplitAsItIsToday`, pins that split. Every changed line in the app is a comment, so nothing about how text is drawn changes; #333 stays open in v1.1 for the choice between the engines.
- **The v1.0.1 certification checklist** ([#352](https://github.com/JUhalt/PaperRoute-Tracker/issues/352)): [v1.0.1-Certification-Checklist.md](ManualCertification/v1.0.1-Certification-Checklist.md), for the rc on Preview and then Stable from the same code, with the lines 1.0.1 does not touch carried over from #313.

## [1.0.0] - 2026-11-14

PaperRoute v1.0.0 — **Trusted Research Workflow** — was released on November 14, 2026 from [PR #337](https://github.com/JUhalt/PaperRoute-Tracker/pull/337), with the code of the v1.0.0-rc.4 Preview ([PR #332](https://github.com/JUhalt/PaperRoute-Tracker/pull/332)), after the v1.0.0-rc.1 ([PR #316](https://github.com/JUhalt/PaperRoute-Tracker/pull/316)) and v1.0.0-rc.3 ([PR #327](https://github.com/JUhalt/PaperRoute-Tracker/pull/327)) Previews; v1.0.0-rc.2 ([PR #324](https://github.com/JUhalt/PaperRoute-Tracker/pull/324)) was prepared but not published. v1.0 is the release the project asks you to trust with your real publication pipeline. It adds no new workflow to v0.9.2, and it fixes what v0.9.2's certification ([#147](https://github.com/JUhalt/PaperRoute-Tracker/issues/147)) found. Certification is recorded in [#313](https://github.com/JUhalt/PaperRoute-Tracker/issues/313), and the readiness record is [#44](https://github.com/JUhalt/PaperRoute-Tracker/issues/44). v1.0 keeps the Schema 9 library of v0.9.0; there is no library upgrade. Setup is still not code-signed.

### Changed

- **Dialogs open ready to type** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #272](https://github.com/JUhalt/PaperRoute-Tracker/pull/272)): **Readiness Notes** opens with the keyboard at the end of its notes, with nothing selected, instead of in the read-only requirement above them, and the read-only notes in **Submission Details** and the technical details in **PaperRoute could not start** open with none of their text selected, as #258 did for Readiness Notes and Diagnostics in v0.9.2.
- **Plainer words** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #272](https://github.com/JUhalt/PaperRoute-Tracker/pull/272)): when the title is all **Paste a Title Page** recognizes, its summary reads "Found: title" instead of one bare word, and **Export BibTeX** and **Export RIS** mark a filed manuscript "[File Drawer]", as the Library's Shelf column names it, instead of "[FileDrawer]".
- **Framed drop-downs** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #312](https://github.com/JUhalt/PaperRoute-Tracker/pull/312)): flat drop-down lists, among them the Board's filter and sort, are framed in the theme's border color, and in its accent while focused, as text boxes are; in Light their own frame was white, which a white card hid. A drop-down you can type in, such as Settings' Claude model, changes its frame as soon as it gains or loses focus. A drop-down's value is drawn one pixel further in, where Windows draws it; at the field's edge, a focused "J" touched the selection's edge.
- **One title bar for every dialog** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #312](https://github.com/JUhalt/PaperRoute-Tracker/pull/312)): no dialog shows an icon or a Minimize button, and only a dialog you can resize shows Maximize. 46 resizable dialogs showed Windows Forms' own icon, and 30 of them Minimize; Updating PaperRoute showed Minimize and Maximize. The fixed dialogs never showed them, and the main window is unchanged.

### Fixed

- **Closing PaperRoute on a large library** ([#300](https://github.com/JUhalt/PaperRoute-Tracker/issues/300), [PR #305](https://github.com/JUhalt/PaperRoute-Tracker/pull/305)): v0.9.2 disposed each of the Board's cards while its window was still up, and each card that left its shelf laid the shelf out again, so closing the 500-manuscript test library froze the window for 18 to 30 s. It held up Restore's restart and Windows shutdown the same way. This was a v0.9.2 regression from [#133](https://github.com/JUhalt/PaperRoute-Tracker/issues/133). Closing now holds the shelves' layout and leaves the cards to go with the window once it is hidden, so it lays out no shelf and moves no card. The cards a search or a filter parks off the shelves are disposed then too; a window disposed without closing used to leak them. In the budget test that times a restore's hand-over close on that library, in a Debug build, the close took 52 s before; after, the window was up for 13 ms, and its teardown took 0.7 s once it was hidden.
- **Restoring into OneDrive** ([#295](https://github.com/JUhalt/PaperRoute-Tracker/issues/295), [PR #306](https://github.com/JUhalt/PaperRoute-Tracker/pull/306), [PR #311](https://github.com/JUhalt/PaperRoute-Tracker/pull/311)): with `Documents\PaperRoute Library` in OneDrive, OneDrive and Defender briefly hold the files a restore has just written, and **Restore Backup...** could stop with "Access to the path ... is denied". It failed safely, putting the library back, in 2 of 5 attempts during v0.9.2's certification. The swap's two folder moves now try again after waits of 250 ms to 3 s, 9.75 s in all, and the library is back in its folder during every wait. The rollback's move, and carrying the old library's `removed` folder into the restored one, each wait up to 9.75 s too; a refused move of `removed` used to leave a full copy of the old library beside the new one. The window PaperRoute shows when it cannot open the library now runs **Restore From Backup...** off its own thread, so it waits as well: while it works, its buttons are disabled, a line above them says "Reading the backup..." or "Restoring the backup...", it refuses to close from its title bar or with Alt+F4, and a Windows shutdown waits for it. The staging and rollback folders are now named after the managed folder, so the development profile's are `PaperRoute Dev Library.restore-...`.
- **Narrator with page fades on** ([#276](https://github.com/JUhalt/PaperRoute-Tracker/issues/276), [#213](https://github.com/JUhalt/PaperRoute-Tracker/issues/213), [#142](https://github.com/JUhalt/PaperRoute-Tracker/issues/142), [PR #310](https://github.com/JUhalt/PaperRoute-Tracker/pull/310)): with Windows' **Animation effects** on, Narrator read only the shortcut for Ctrl+1 to Ctrl+6, said nothing on Alt+Left, and read "Collapse navigation" on the way back to the Board. The keyboard was taken out of the page left first, so it stopped on the rail's **Collapse navigation**, and the focus event was raised while the fade's picture covered the page. A switch now shows the next page first and hands it the keyboard the page left had, and once the fade ends, the control that has the keyboard has its focus event raised again, whether the fade ends on its own or at a key or a click. A manuscript opened from a Library row, a Deadlines item or an Insights route now opens with the keyboard on its Overview tab, Alt+Left back lands on the page's first stop, such as the Library's filter box, and after a manuscript is deleted from its page the keyboard is in the Board's search box. Before, each stayed on **Collapse navigation**.
- **The page fade never showed** ([#142](https://github.com/JUhalt/PaperRoute-Tracker/issues/142), [#268](https://github.com/JUhalt/PaperRoute-Tracker/issues/268), [PR #315](https://github.com/JUhalt/PaperRoute-Tracker/pull/315)): with Windows' **Animation effects** on, a page switch was a plain cut on an ordinary laptop. The picture of the page left was handed to the fade's overlay without a size, which Windows accepts and shows nothing of, and it was rarely ready before the switch ended. The overlay is now given its size first, a switch waits at most a moment (about 60 ms) for the picture before it cuts, and the fade lasts 120 ms, not 150.
- **The empty Correspondence & Files hint** ([#278](https://github.com/JUhalt/PaperRoute-Tracker/issues/278), [PR #312](https://github.com/JUhalt/PaperRoute-Tracker/pull/312)): at 150%, Submission Details cut the hint at "…or drag files her", because the hint measured its text with one set of rules and a Label drew it with another. Empty-list hints now draw their text as they measure it, wrapped between words and centred, and every list's hint is drawn the same way. An empty grid's hint lies inside the grid's frame, below its column headings; when Read Decision Letter or Read Author Instructions found nothing, it covered the frame.
- **Frames** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #312](https://github.com/JUhalt/PaperRoute-Tracker/pull/312)): a box that scrolls is framed round its scroll bar instead of looking open on its right; grids are framed in the theme's border color instead of black in Light and white in Dark, which put a white frame round Export Submission Packet's grid in Dark; and the selected journal's details card on **Journals** keeps its bottom border while its content scrolls. A footer's default button takes the same 8-pixel gap as the buttons beside it: at 100% it stood 11 pixels from its neighbour, in footers of three buttons, such as Read Author Instructions', and of two.
- **One-window alignment** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #312](https://github.com/JUhalt/PaperRoute-Tracker/pull/312)): the labels of Edit Packet File and of the reminder, author, external link and affiliation editors sit on their fields' line; the checklist item editor's labels and Importance check box, and the cover letter's Abstract note, line up with what is beside them; the bibliography import's "as Published" check box and Submission Readiness's "?" icons are centred on the buttons beside them, and Submission Readiness's list lines up with its details box; each journal candidate question takes only the lines it wraps to; Publication & CV Export keeps Select All beside Select None at its default width; and a Deadlines row too narrow for its text ends the manuscript's title in an ellipsis before it cuts the journal's name.
- **New and Edit Submission Packet's labels** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #272](https://github.com/JUhalt/PaperRoute-Tracker/pull/272)): Packet name, Exact manuscript version, Readiness profile and Real journal submission sat 2.5 to 3.5 pixels off their fields' line at 100% and 125% and 6.5 to 7 at 150%, and Revision round 3 at 150%. Each field is now centred in its row, so it is on its label's line at every scale.
- **The bundled runtime and its notices** ([#269](https://github.com/JUhalt/PaperRoute-Tracker/issues/269), [PR #271](https://github.com/JUhalt/PaperRoute-Tracker/pull/271)): v0.9.2's release run took the newest .NET 10 SDK on the day, 10.0.403, and bundled runtime 10.0.14, while its local candidate bundled 10.0.12 and `THIRD-PARTY-NOTICES.txt` named 10.0.12. `global.json` now pins the SDK at 10.0.403 with roll-forward disabled, CI and the release run set it up from that file, and the notices name runtime 10.0.14 and its source commit. `Build-ReleaseCandidate.ps1` and the release verifier refuse notices whose runtime version, source commit or reproduced runtime notices differ from the runtime pack the publish bundles, and the candidate script requires the pinned SDK.
- **Text cut at 150%** ([#313](https://github.com/JUhalt/PaperRoute-Tracker/issues/313), [PR #323](https://github.com/JUhalt/PaperRoute-Tracker/pull/323)): v1.0.0-rc.1's certification at a real 150% display found six windows that cut text, each unchanged since v0.9.2. The main window's search fields cut the bottoms of letters ("stage" read "staqe"), at 100% by a pixel too, because each borderless box sized itself to one font height; it now fills its field. A help icon in a window Windows Forms does not scale (Submission Readiness, Record Journal Submission, Route View) showed only the hook of its "?", which is now drawn at its 100% size where the icon's circle cannot hold the display's. **Delete Manuscript** moves onto #93's `DialogScaling`, so its warning no longer ends "editorial decisions,...". **Map Spreadsheet Columns** scales its grid's column widths and heading row for the display, so its headings and Map to choices are whole. **Add Author**'s label column grows with its labels, and its Notes box no longer runs into the footer. In **Add Manuscript Author**, the affiliations list scrolls sideways to the end of its longest affiliation, including one with an "&".
- **Long rows out of reach** ([#313](https://github.com/JUhalt/PaperRoute-Tracker/issues/313), [PR #326](https://github.com/JUhalt/PaperRoute-Tracker/pull/326), [PR #328](https://github.com/JUhalt/PaperRoute-Tracker/pull/328)): the second candidate's certification at a real 150% found **Fill Blanks from Crossref** cutting a row mid-DOI at the list's edge, with no ellipsis and no scroll bar, so "10.5555/demo.grit" read "10.555"; the list now scrolls sideways to the end of its widest row. Twelve more lists showed a scroll bar but left its reach to Windows Forms, which counts an "&" as a keyboard mnemonic and, in a checked list, a 13-pixel check box, so a long row's last letters could not be scrolled into view: the checked lists in Check for Publications, Export and Import (BibTeX or RIS), ORCID Public Profile, Publication & CV Export and the reports' Include list, and the authors and versions in Manuscript Details, a journal's Readiness Checklist, Submission Readiness's requirements and the Submission Packet Vault's packets and files. All fourteen lists now share one measurement (`DialogScaling.FitListExtent`). **Delete Manuscript**'s column keeps to its padding, so its box and buttons no longer stand 12 and 16 pixels from the right edge and 40 from the left at 150%.
- **Long rows a character or two short** ([#313](https://github.com/JUhalt/PaperRoute-Tracker/issues/313), [PR #331](https://github.com/JUhalt/PaperRoute-Tracker/pull/331)): the third candidate's installed check at a real 150% found **Fill Blanks from Crossref** and **Check for Publications** still stopping 9 to 11 pixels short of a long row's end: Fill Blanks read "10.5555/zzz-cert.0", its final "3" out of reach. At a real 100% the same two rows stopped four and three characters short. `FitListExtent` measured each row with GDI, but each of the eight checked lists drew its rows with GDI+, the process's default, because `Program.Main` starts the app and nothing calls `SetCompatibleTextRenderingDefault(False)`. The two engines give a long row different widths. In these two lists GDI+ drew it wider than GDI measured it, by more at 100% than at 150%; in three others, at 100%, it drew it narrower, and they scrolled 26 to 36 pixels past the row's end. A checked list fitted there now draws its rows with GDI, as they are measured, and the extent counts the pixel between the check box's gaps and the text; the rows' text is drawn very slightly narrower or wider than before. On a real display at 100%, 125% and 150%, five of the lists now end 4 to 8 pixels clear of the frame. A plain list's row that holds a tab is now measured at the list's own tab stops, which stand 56 pixels apart in Segoe UI 9 at 100% where the measurement's stood 48, so it no longer stops 7 pixels or more short. The earlier tests drew their comparison rows with GDI on the same mistaken premise, and so passed; they now draw each row with the list's own engine.

### Documentation

- **Privacy policy** ([#152](https://github.com/JUhalt/PaperRoute-Tracker/issues/152), [PR #272](https://github.com/JUhalt/PaperRoute-Tracker/pull/272)): the [privacy policy](PRIVACY.md)'s table has one row for each online service, named as **Online services** names it, with what the service catalog says each sends, among them Journal facts' and Find journals' journal ids, everything an AI assistant window can send, and what **Test Connection** sends: only the key, if you added one. A test holds the table to the catalog. The policy now says that, apart from the update check at startup, each online feature runs only when you choose it. The [security policy](.github/SECURITY.md) now links the privacy and code signing policies.
- **User Guide** ([PR #272](https://github.com/JUhalt/PaperRoute-Tracker/pull/272)): Privacy and Data Locations names `Documents\PaperRoute Library` and links the privacy policy; Getting Help says to report a suspected vulnerability privately, as the security policy describes; **A window looks clipped or unusable** names the screens 1.0 is certified at; Insights and Reports says how Crossref, ORCID, BibTeX and RIS imports store a publication date given only as a year, or a year and month; and Accessibility says the Narrator and contrast-theme checks run on each release's published build.
- **What Windows shows** ([#152](https://github.com/JUhalt/PaperRoute-Tracker/issues/152), [PR #273](https://github.com/JUhalt/PaperRoute-Tracker/pull/273)): the User Guide now says what Edge shows for the unsigned Setup, that it "isn't commonly downloaded", then **Keep** and **Keep anyway**, and that Windows may also show **Windows protected your PC**, with what to do if it does. On Windows 11 with Edge, Setup opened without that window.
- **Deadlines** ([#61](https://github.com/JUhalt/PaperRoute-Tracker/issues/61), [PR #293](https://github.com/JUhalt/PaperRoute-Tracker/pull/293)): the User Guide says the page lists five kinds of item, possible publications from a publication check among them, and gives a Publication row's actions.
- **Starting fresh** ([#296](https://github.com/JUhalt/PaperRoute-Tracker/issues/296), [PR #307](https://github.com/JUhalt/PaperRoute-Tracker/pull/307)): a new how-to, **How do I start fresh with an empty library?**, says to back up, close PaperRoute, and rename the data folder and the PaperRoute Library folder rather than delete them, with any `ManuscriptPipeline` folders an early build left, then start again with the default preferences; renaming them back, or restoring the backup, returns to the old library. Privacy and Data Locations names the development profile's `Documents\PaperRoute Dev Library`.
- **A Preview install's channel** ([#274](https://github.com/JUhalt/PaperRoute-Tracker/issues/274), [PR #307](https://github.com/JUhalt/PaperRoute-Tracker/pull/307)): **Updates and the Preview channel** and Preferences' **Updates** now say that the update channel starts as Stable even after a Preview release's Setup, so that install is offered the next Stable release unless Preview is chosen, and that a reinstall keeps the channel you chose.
- **What Windows draws** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #312](https://github.com/JUhalt/PaperRoute-Tracker/pull/312)): the User Guide no longer lists the thin white frame around a table among what keeps Windows' colors in Dark, and names drop-down lists' outlines with those of text boxes and lists.
- **Code signing** ([#216](https://github.com/JUhalt/PaperRoute-Tracker/issues/216), [PR #270](https://github.com/JUhalt/PaperRoute-Tracker/pull/270), [PR #275](https://github.com/JUhalt/PaperRoute-Tracker/pull/275)): the [code signing policy](CODE_SIGNING.md) records the application to the SignPath Foundation of October 30, 2026, and SignPath's decline of October 31, 2026: the Foundation program looks for signs of public adoption that a young project does not yet have, and welcomes a new application later. The [roadmap](ROADMAP.md) links the work planned after 1.0 and moves code signing to v1.1, with WinGet, a Microsoft Store (MSIX) build and a new application as the routes to try next. 1.0 is not code-signed.
- **Roadmap** ([PR #294](https://github.com/JUhalt/PaperRoute-Tracker/pull/294)): v1.2, Open Science Studies ([#254](https://github.com/JUhalt/PaperRoute-Tracker/issues/254)), joins the roadmap, and the README's roadmap table lists v1.1 and v1.2.
- **Building from source** ([#269](https://github.com/JUhalt/PaperRoute-Tracker/issues/269)): README names the pinned SDK, 10.0.403, and CONTRIBUTING says why it moves only with the notices.
- **The test suite's README** ([#150](https://github.com/JUhalt/PaperRoute-Tracker/issues/150)) lists every test file again, with the counts at the release commit, and says to sign out and in after a display scale change before the on-screen tests ([PR #304](https://github.com/JUhalt/PaperRoute-Tracker/pull/304)).
- **The Narrator pass** ([#276](https://github.com/JUhalt/PaperRoute-Tracker/issues/276), [PR #310](https://github.com/JUhalt/PaperRoute-Tracker/pull/310)): `ManualCertification/Narrator-Pass.md`'s page-fade items list the routes to recheck with fades on, and no longer say that focus passes through Collapse navigation.
- **The responsiveness record** ([#147](https://github.com/JUhalt/PaperRoute-Tracker/issues/147), [PR #301](https://github.com/JUhalt/PaperRoute-Tracker/pull/301)): its after table adds E10.1's times on the 500-manuscript library with the managed folder in OneDrive.

### Build and release

- GitHub Actions: actions/checkout 6.1.0 to 7.0.1 ([PR #175](https://github.com/JUhalt/PaperRoute-Tracker/pull/175)), actions/setup-dotnet 5.4.0 to 6.0.0 ([PR #174](https://github.com/JUhalt/PaperRoute-Tracker/pull/174)) and actions/upload-artifact 6.0.0 to 7.0.2 ([PR #173](https://github.com/JUhalt/PaperRoute-Tracker/pull/173)).
- **Velopack 1.2.0 to 1.2.161** ([PR #309](https://github.com/JUhalt/PaperRoute-Tracker/pull/309), superseding [PR #179](https://github.com/JUhalt/PaperRoute-Tracker/pull/179)): the Velopack library in the app, and the vpk that builds Setup and Update.exe. `release.yml` and `Build-ReleaseCandidate.ps1` require 1.2.161, `Verify-ReleaseAssets.ps1` cites 1.2.161's sources, and `THIRD-PARTY-NOTICES.txt` names Velopack 1.2.161 and vpk 1.2.161. The launcher in the install folder is now named after the app's title, `PaperRoute Tracker.exe`; an install updated from v0.9.2 keeps its old `PaperRouteTracker.exe` beside it, both start PaperRoute, and uninstalling removes both. Shortcuts still point at `current\PaperRouteTracker.exe`.
- **The candidate records its display-scaling mode** ([#302](https://github.com/JUhalt/PaperRoute-Tracker/issues/302), [PR #309](https://github.com/JUhalt/PaperRoute-Tracker/pull/309)): `Build-ReleaseCandidate.ps1` reads the `Application.HighDpiMode` that the published `PaperRouteTracker.dll` sets, writes it as `HighDpiMode` to `candidate-verification.json`, and refuses a candidate whose mode it cannot read, or one that a branch chooses.
- **Anthropic .NET SDK 12.51.0 to 13.3.0** ([PR #308](https://github.com/JUhalt/PaperRoute-Tracker/pull/308), superseding [PR #298](https://github.com/JUhalt/PaperRoute-Tracker/pull/298)): the library for the optional AI assistant's Claude requests. From 13.0.0 the SDK is under the Apache License 2.0, and third-party contributions from before then stay under the MIT License. `NOTICE.md` and `THIRD-PARTY-NOTICES.txt` now list it under Apache 2.0. PaperRoute turns the SDK's OpenTelemetry tracing off, and a test holds the request to the fields PaperRoute sends.
- **MSTest 4.5.1 to 4.5.2** ([PR #299](https://github.com/JUhalt/PaperRoute-Tracker/pull/299)): the test project only; nothing that ships changes.
- **The release workflow refuses a tag that is not on master** ([PR #314](https://github.com/JUhalt/PaperRoute-Tracker/pull/314)), as the [code signing policy](CODE_SIGNING.md) says releases are built.
- **The on-screen fade tests** ([#268](https://github.com/JUhalt/PaperRoute-Tracker/issues/268), [PR #304](https://github.com/JUhalt/PaperRoute-Tracker/pull/304)) run SystemAware with the board in front, as PaperRoute runs its window, and leave `ScaledOverride` alone. The off-screen tests are unchanged.
- **Certification tooling** ([#266](https://github.com/JUhalt/PaperRoute-Tracker/issues/266), [PR #303](https://github.com/JUhalt/PaperRoute-Tracker/pull/303)): the harness's Board takes `--shelf pipeline|published|drawer`, so C4 can step through the Published and File Drawer shelves, and `Capture-HarnessWindow.ps1` fails the capture of a window that is minimized or smaller than its minimum size.
- **The 1.0 certification checklist** ([#313](https://github.com/JUhalt/PaperRoute-Tracker/issues/313)): [v1.0-Certification-Checklist.md](ManualCertification/v1.0-Certification-Checklist.md) copies v0.9.2's and adds to it, for the rc on Preview and then Stable from the same code.

## [0.9.2] - 2026-10-30

PaperRoute v0.9.2 — **1.0 Hardening** — was released on October 30, 2026 from [PR #251](https://github.com/JUhalt/PaperRoute-Tracker/pull/251), a Stable patch for v0.9.1 and the hardening pass before 1.0: your files and your library are harder to lose and easier to recover, the window no longer stalls on a large library, and the app can be worked from the keyboard and with a screen reader throughout. Certification is recorded in [#147](https://github.com/JUhalt/PaperRoute-Tracker/issues/147), and the fixes it asked for are in [PR #253](https://github.com/JUhalt/PaperRoute-Tracker/pull/253), [PR #260](https://github.com/JUhalt/PaperRoute-Tracker/pull/260), [PR #261](https://github.com/JUhalt/PaperRoute-Tracker/pull/261), [PR #264](https://github.com/JUhalt/PaperRoute-Tracker/pull/264) and [PR #267](https://github.com/JUhalt/PaperRoute-Tracker/pull/267). v0.9.2 keeps the Schema 9 library of v0.9.0; there is no library upgrade.

### Added

- **Removed files are moved, not deleted** ([#110](https://github.com/JUhalt/PaperRoute-Tracker/issues/110)): managed copies PaperRoute no longer needs, such as a deleted manuscript's files or a deleted version or packet file, are moved into a dated `removed` folder inside `Documents\PaperRoute Library` when you save. Nothing empties it, backups leave it out, Restore carries it across, and Diagnostics shows where it is.
- **Recovery draft** ([#123](https://github.com/JUhalt/PaperRoute-Tracker/issues/123)): if Windows shuts down while a manuscript page has unsaved edits, or an unexpected error ends the session, PaperRoute keeps the edits in a recovery draft, and the next start asks once whether to open the manuscript with them. There is no timed autosave.
- **When PaperRoute cannot start** ([#119](https://github.com/JUhalt/PaperRoute-Tracker/issues/119), [#124](https://github.com/JUhalt/PaperRoute-Tracker/issues/124), [#111](https://github.com/JUhalt/PaperRoute-Tracker/issues/111)), a window says what failed and where, with **Open Data Folder**, **Copy Details** and a link to the User Guide's **Recovering your library**. If the library file is damaged and a good copy is beside it, the window offers **Use the Previous Save** or **Restore From Backup...**, and only those. A library file another program holds open is reported as in use, not as damaged, and nothing is changed.
- **A plain error window** ([#121](https://github.com/JUhalt/PaperRoute-Tracker/issues/121), [#120](https://github.com/JUhalt/PaperRoute-Tracker/issues/120)): an unexpected error shows what happened, whether unsaved edits are waiting, **Copy Details**, **Open Log Folder**, **Keep Working** and **Close PaperRoute**, instead of the stock dialog. Each error is also written to a text report in the `logs` folder of `%LocalAppData%\PaperRoute\`, which keeps the newest ten. Nothing is sent anywhere.
- **Backups say which PaperRoute made them** ([#115](https://github.com/JUhalt/PaperRoute-Tracker/issues/115)): each backup records its PaperRoute version, its date and its storage schema in `backup.json`. Restore refuses a backup from a newer storage schema or backup format before anything changes, and its question shows the backup's date and version. Backups made by v0.9.1 and earlier restore as before.
- **Micro-motion** ([#142](https://github.com/JUhalt/PaperRoute-Tracker/issues/142)): pages cross-fade in at most 150 ms, and buttons, cards, filter chips and the rail ease into their hover color; a press shows at once. Any key or click ends a fade and reaches the new page, and opening a manuscript stays an instant cut. Nothing animates when Windows' **Animation effects** setting is off or a contrast theme is on, and turning the setting off takes effect at once.
- **The Windows 11 frame on every window** ([#143](https://github.com/JUhalt/PaperRoute-Tracker/issues/143), [#188](https://github.com/JUhalt/PaperRoute-Tracker/issues/188)): rounded corners and a title bar that matches the theme, dark in Dark, on every window, message boxes and file dialogs included. Under a contrast theme the title bar stays Windows' own.
- **Read the Quick Start** ([#130](https://github.com/JUhalt/PaperRoute-Tracker/issues/130)) on the welcome opens Help at the Quick Start, which now mentions the example library.

### Changed

- **Delete questions** ([#221](https://github.com/JUhalt/PaperRoute-Tracker/issues/221), [#222](https://github.com/JUhalt/PaperRoute-Tracker/issues/222), [#223](https://github.com/JUhalt/PaperRoute-Tracker/issues/223)): deleting a manuscript from its own page now asks you to type DELETE, as deleting from a card already did. **Delete Journal Submission** says in plain words what goes with it (its decisions, correspondence and reviewer comments) and that the stage may change. No is the default on every delete and remove question, and the questions about files say that the files move to the `removed` folder when you save; they are not deleted.
- **Restore restarts PaperRoute** ([#116](https://github.com/JUhalt/PaperRoute-Tracker/issues/116), [#226](https://github.com/JUhalt/PaperRoute-Tracker/issues/226)): instead of reloading the window in place, Restore swaps the files, shows one notice with the restored count (and the emergency ZIP's path when one was made), and restarts PaperRoute into the restored library. If any step fails, the previous library is put back and the message says which emergency ZIP holds it. The question now also shows your current library, and says when the backup holds fewer manuscripts than it.
- **Unsaved edits come first** ([#112](https://github.com/JUhalt/PaperRoute-Tracker/issues/112), [#113](https://github.com/JUhalt/PaperRoute-Tracker/issues/113)): Backup, Restore and installing an update ask about unsaved manuscript-page edits first. The update prompt comes from the installed version, so this applies to updates offered from v0.9.2 on; save before updating from v0.9.1 or earlier. A save that fails keeps the **Unsaved changes** bar showing ("Your last save did not finish. Save tries again."), and closing PaperRoute then asks whether to save again, close without saving, or stay.
- **Leaving the File Drawer keeps why a manuscript was filed** ([#202](https://github.com/JUhalt/PaperRoute-Tracker/issues/202), [#203](https://github.com/JUhalt/PaperRoute-Tracker/issues/203), [#207](https://github.com/JUhalt/PaperRoute-Tracker/issues/207)): Restore to Pipeline, Mark Published, a new submission and a decision each keep when and why it was filed in its history note. The card no longer suggests filing while a submission is open or after a revival, and opening a page no longer moves a manuscript into or out of the File Drawer on its own.
- **The status line says what just happened** ([#225](https://github.com/JUhalt/PaperRoute-Tracker/issues/225)): Added, Deleted, Moved to the File Drawer or Restored to the Pipeline, with the title, and only once the save has succeeded. Narrator reads it, so a card leaving or joining a shelf is announced. When the save leaves a folder in place because a file in it is in use, the line says so after what was done ([#239](https://github.com/JUhalt/PaperRoute-Tracker/issues/239)). Startup says "Loaded 12 manuscripts", not "manuscript(s)".
- **Dialogs follow the display's scale** ([#93](https://github.com/JUhalt/PaperRoute-Tracker/issues/93)): 16 windows now scale on one rule, and the main window's first size fits the screen, so on a 1366x768 laptop it no longer opens taller than the screen. PaperRoute 1.0 is checked at 1920x1080 up to 150% and at 1366x768 up to 125%. What you will see: the error window is wider, Manuscript Links' buttons sit below its body, and the version editor's body scrolls when the window is short.
- **Better starting points** ([#204](https://github.com/JUhalt/PaperRoute-Tracker/issues/204), [#229](https://github.com/JUhalt/PaperRoute-Tracker/issues/229), [#231](https://github.com/JUhalt/PaperRoute-Tracker/issues/231)): **Record Submission...** starts at the manuscript's target journal, **+ Add Reminder** on Deadlines starts on the selected row's manuscript, and choosing a file in **Add Manuscript Version** fills a blank label with the file's name, without its extension.
- **Empty shelves say what belongs on them** ([#228](https://github.com/JUhalt/PaperRoute-Tracker/issues/228)): "Nothing in progress. Choose + Add Manuscript to start one.", "Manuscripts move here when their stage is Published." and "Work you set aside waits here until you restore it."
- **Changing Appearance** ([#178](https://github.com/JUhalt/PaperRoute-Tracker/issues/178)) asks about unsaved edits and a failed save first, then restarts into one window, as a restore does.
- **Dates PaperRoute had to make up on import** ([#126](https://github.com/JUhalt/PaperRoute-Tracker/issues/126)), for a spreadsheet row with no submission or decision date, are noted in the record's Notes, and the User Guide's Insights section says such dates are approximate.
- **What a release ships** ([#149](https://github.com/JUhalt/PaperRoute-Tracker/issues/149), [#92](https://github.com/JUhalt/PaperRoute-Tracker/issues/92)): releases no longer include a Portable.zip, and `THIRD-PARTY-NOTICES.txt` ships beside the app with every bundled library's license. The app ships English resources only, 52 fewer files to install, so the few texts Windows Forms supplies itself are in English on a Windows set to another language.
- **A file open in another program** ([#244](https://github.com/JUhalt/PaperRoute-Tracker/issues/244)): when an export cannot write its file because another program has it open, as Excel holds a workbook, the message names the file and says to close it there and try again, instead of .NET's own sentence. The library and template exports, BibTeX and RIS, the calendar file, Publication & CV Export, the Pipeline and Route reports, reviewer responses, the diagnostic report and the cover letter's Save all do this; a packet's .zip keeps its own message, and other errors keep their own words.
- **Packet files and dates** ([#241](https://github.com/JUhalt/PaperRoute-Tracker/issues/241)): **Edit Packet File** says that a file already in the packet keeps the storage and local file it was added with, and to choose **Add File...** to use a different file or storage. The packet windows write dates as Version History does, "Aug 10, 2026", and a file's times as "Aug 10, 2026 1:04 PM".
- **Shortcuts in tooltips** ([#240](https://github.com/JUhalt/PaperRoute-Tracker/issues/240)): the Board's search box, **View in Deadlines**, the manuscript page's back link and **Save** show their keyboard shortcut when you point at them, as the rail does; before, only a screen reader announced it.
- **Counts in plain words** ([#245](https://github.com/JUhalt/PaperRoute-Tracker/issues/245)): no message, label or list writes "(s)" after a count, and a count of one is singular: "1 day", "1 rejection". Once, **Refresh Facts...** offers to rewrite a journal's saved "About 1 weeks" time to publication; applying it changes only the wording.

### Fixed

- **A save moves only files the loaded library knew about** ([#109](https://github.com/JUhalt/PaperRoute-Tracker/issues/109)), so a library recovered from `manuscripts.bak`, or saved without a load, can no longer remove another manuscript's newer files; this closes the recovered-library case v0.9.1 left open. A folder holding a file another program has open no longer fails the save: the status line names it and the next save tries again.
- **Library files are read and written more safely** ([#111](https://github.com/JUhalt/PaperRoute-Tracker/issues/111), [#114](https://github.com/JUhalt/PaperRoute-Tracker/issues/114), [#125](https://github.com/JUhalt/PaperRoute-Tracker/issues/125)): a library file another program holds open is no longer treated as damaged, and an `authors.json` that fails its checks now tries `authors.bak`. A failed backup no longer destroys the previous backup file. Settings, citations, the author library and the schema marker are written the same safe way as the library.
- **Calendar dates stay put** ([#118](https://github.com/JUhalt/PaperRoute-Tracker/issues/118)): a date no longer moves by a day when the computer's time zone changes, including in a backup restored in another zone.
- **A retry after a failed save saves what it reports** ([#184](https://github.com/JUhalt/PaperRoute-Tracker/issues/184), [#227](https://github.com/JUhalt/PaperRoute-Tracker/issues/227)): Fill Blanks, Mark Published and Ignore now save what they say they saved, and Check for Publications says new matches were not kept when they could not be saved. A BibTeX or RIS import now saves like every other save and takes its records back out if the save fails.
- **The File Drawer and recording a submission** ([#205](https://github.com/JUhalt/PaperRoute-Tracker/issues/205), [#224](https://github.com/JUhalt/PaperRoute-Tracker/issues/224)): Cancel on **Move to File Drawer** leaves the manuscript where it was; one dialog asks once, with an optional reason. An edit to a filed manuscript's File Drawer reason is no longer lost when another tab is showing ([PR #215](https://github.com/JUhalt/PaperRoute-Tracker/pull/215)). Recording a submission keeps the target journal's Journal Library link and portal.
- **Dark** ([#106](https://github.com/JUhalt/PaperRoute-Tracker/issues/106)): list and grid check marks, buttons and date fields no longer keep light colors, and two pieces of text too faint to read, a selected submission's third line and the Addressed pill, can be read. In **Update Your Citations**, no column line runs through the headings that group the works it found ([#258](https://github.com/JUhalt/PaperRoute-Tracker/issues/258)). The Board's stray hairline and shaved tag chips are gone ([#141](https://github.com/JUhalt/PaperRoute-Tracker/issues/141)), and About draws a sharp logo ([#169](https://github.com/JUhalt/PaperRoute-Tracker/issues/169)).
- **Windows that did not fit their display** ([#93](https://github.com/JUhalt/PaperRoute-Tracker/issues/93), [#217](https://github.com/JUhalt/PaperRoute-Tracker/issues/217)): the error window's **Keep Working** button was cut on every display, as were the service names **Journal facts (DOAJ and OpenAlex)** and **Your citations (ORCID and OpenAlex)** in Preferences' **Online services** ([#256](https://github.com/JUhalt/PaperRoute-Tracker/issues/256)). At 100%, Manuscript Links' buttons were out of view until you scrolled its body, and the main window opened 947 pixels tall instead of 840 and could not be made shorter than 765 ([#259](https://github.com/JUhalt/PaperRoute-Tracker/issues/259)). At 125% and 150%, Add Metric's Year box was squeezed to under a third of its width ([#255](https://github.com/JUhalt/PaperRoute-Tracker/issues/255)), and Before Sending's heading and note wrapped far short of the window's edge ([#258](https://github.com/JUhalt/PaperRoute-Tracker/issues/258)). At 150%, Edit Journal's tab caption, long checklist rows and List status row, Submission Details' summary, captions and portal address, and Crossref Lookup's preview were cut, as was the help beside **Journal manuscript ID** in Record Journal Submission ([#263](https://github.com/JUhalt/PaperRoute-Tracker/issues/263)). Submission Details' Close row sat behind the taskbar on a 1366x768 screen, the editor's Revision deadline button left its row, and the Correspondence & Files page was cramped at the main window's smallest size. All of these are fixed.
- **Dialogs and pages** ([#257](https://github.com/JUhalt/PaperRoute-Tracker/issues/257), [#258](https://github.com/JUhalt/PaperRoute-Tracker/issues/258)): in a dozen dialogs, among them Deadlines' **Postpone...**, **Check for Publications** and **Look Up Journal Facts**, the default button sat a little lower than the buttons beside it, and in **Add Manuscript** and in the windows that add or edit correspondence, journal submissions, versions and packet files, field labels sat lower than their fields. Both now line up. Long names in the drop-down lists of **New Submission Packet**, **Edit Submission Packet** and **Submission Readiness** end in an ellipsis instead of being cut mid-letter, Look Up Journal Facts and **Journals That Publish Work Like This** no longer scroll sideways for a few pixels, titles get the wider column in **Insights > Your Citations**, and the selected journal's details on **Journals** no longer run into the card's bottom edge. **Readiness Notes** and **PaperRoute Diagnostics** open with none of their text selected, **Paste a Title Page**'s summary names the title it found, and the **Reviewer Response Matrix** says only once that it has nothing to show.
- **Help** ([#129](https://github.com/JUhalt/PaperRoute-Tracker/issues/129)): its fallback text points at today's Import & Export, Library, Journals and Settings pages, its tables read as plain lines, and **Open on GitHub** goes to the running version's guide.
- **An import whose save fails is taken back out** ([#243](https://github.com/JUhalt/PaperRoute-Tracker/issues/243)): when the author library cannot be saved after a BibTeX or RIS import, the manuscripts and authors it added are removed, as the manuscripts already were when the library itself could not be saved. An ORCID import whose save fails changes nothing; if its works were saved but the author library was not, the works stay, the ORCID iD and affiliations are not kept, and **ORCID Import Incomplete** says what was saved. Before, a later save could write what the message said had not been saved.
- **The record you just added stays selected** ([#242](https://github.com/JUhalt/PaperRoute-Tracker/issues/242)): after you add or edit an author or an affiliation, it stays selected and in view, so **Edit**, **Delete** and **ORCID...** work on it at once; before, both lists lost their selection. **Add Journal** selects the new journal and shows its facts.

### Accessibility

- **The keyboard reaches everything** ([#136](https://github.com/JUhalt/PaperRoute-Tracker/issues/136), [#192](https://github.com/JUhalt/PaperRoute-Tracker/issues/192), [#213](https://github.com/JUhalt/PaperRoute-Tracker/issues/213)): Route View has one link per waypoint and a visible first focus, Esc cancels every dialog, a Board card's title opens with Enter or Space, and opening a page by keyboard puts focus on that page instead of the hidden Board's search box.
- **Screen readers** ([#137](https://github.com/JUhalt/PaperRoute-Tracker/issues/137), [#139](https://github.com/JUhalt/PaperRoute-Tracker/issues/139), [#193](https://github.com/JUhalt/PaperRoute-Tracker/issues/193)): every input has a name a screen reader reads (49 controls had none, or a wrong one; none do now), status and progress lines are read by Narrator without moving focus, and chips and help buttons can be pressed from a screen reader. The Insights route chart now announces each route as Up and Down move through it.
- **Contrast themes** ([#138](https://github.com/JUhalt/PaperRoute-Tracker/issues/138), [#191](https://github.com/JUhalt/PaperRoute-Tracker/issues/191), [#140](https://github.com/JUhalt/PaperRoute-Tracker/issues/140)): under a Windows contrast theme every color PaperRoute draws is one of the theme's own; chips and pills keep an outline, and menus use the menu colors. Route maps tell author time and production time from journal time by pattern as well as color.
- **Enter and access keys** ([#151](https://github.com/JUhalt/PaperRoute-Tracker/issues/151)): Export and Import BibTeX/RIS and Paste a Title Page now have a default button for Enter, and Add Reviewer Comment and Find Journals give every field an access key.

### Speed

- **Long work runs in the background** ([#132](https://github.com/JUhalt/PaperRoute-Tracker/issues/132)): Backup, Restore, the save and Insights' figures no longer freeze the window, which keeps painting while the status line says what is happening. On a 500-manuscript test library, Backup's freeze went from 31 s to under a tenth of a second, and a save's from 2.5 s to 71 ms.
- **Page switches and the Board** ([#131](https://github.com/JUhalt/PaperRoute-Tracker/issues/131), [#133](https://github.com/JUhalt/PaperRoute-Tracker/issues/133)): on the same library, the Board's redraw went from 12.4 s to 13 ms, warm startup from 4.4 s to about 1 s (the Board shows its first screen at once and fills in the rest while idle), Board to Deadlines from 4.6 s to 42 ms, a Deadlines filter keystroke from 6.6 s to 1 ms, the Library filter from 410 ms to 1 ms, and opening a manuscript from 2.9 s to under 0.1 s on a quiet computer. The Library is now kept and prepared while the window is idle, as the manuscript page, Journals and Insights are, so Board to Library takes 7 to 13 ms instead of 27 to 49. A test times each of them on every build and holds every page switch and manuscript open to its budget but one: opening a manuscript with shortlisted journals and tags read up to 86 ms on a quiet computer and up to 135 ms on a busy one, so it is timed and reported.
- **Publication & CV Export** ([#232](https://github.com/JUhalt/PaperRoute-Tracker/issues/232)): the preview is rebuilt once per change instead of once per checked manuscript, so Select All no longer freezes the dialog on a large library.

### Security and privacy

- **Links and files from a library open safely** ([#117](https://github.com/JUhalt/PaperRoute-Tracker/issues/117)): a link opens only if it is a web link (http or https), and opening a recorded file that is a program or script asks first.
- **A privacy policy and a code signing policy** ([#152](https://github.com/JUhalt/PaperRoute-Tracker/issues/152)): the [privacy policy](PRIVACY.md) says what PaperRoute can contact, what it sends and what it never sends, and the [code signing policy](CODE_SIGNING.md) says what will be signed and how; the README links both. Setup is still not code-signed, so Windows warns before it runs. The application for free open-source code signing from the SignPath Foundation follows this release ([#216](https://github.com/JUhalt/PaperRoute-Tracker/issues/216)).
- **The automatic update check is said plainly** ([#128](https://github.com/JUhalt/PaperRoute-Tracker/issues/128)): the documents and the rail's **Online** tooltip now say that PaperRoute checks for updates by itself when it starts, sending nothing about you or your library; **Check for updates when PaperRoute starts**, under **Updates** in Preferences, turns it off.
- **Security fixes in what PaperRoute ships** ([#144](https://github.com/JUhalt/PaperRoute-Tracker/issues/144), [#154](https://github.com/JUhalt/PaperRoute-Tracker/issues/154)): the project now hears of security fixes in its libraries and in the bundled .NET runtime (dependency alerts, a vulnerable-package check in every build, and the runtime version recorded for each release), and the [security policy](.github/SECURITY.md) sets a best-effort target of a patch release within 30 days of a .NET security fix to a part of the runtime PaperRoute ships.

### Documentation

- **Installing and Uninstalling** ([#127](https://github.com/JUhalt/PaperRoute-Tracker/issues/127), [#92](https://github.com/JUhalt/PaperRoute-Tracker/issues/92)): new User Guide sections cover the supported Windows (11, x64), what Windows shows for an unsigned Setup, checking the download against `SHA256SUMS.txt`, what "Install Partially Succeeded" means, and what uninstalling removes and keeps.
- **Recovering your library** ([#122](https://github.com/JUhalt/PaperRoute-Tracker/issues/122), [#124](https://github.com/JUhalt/PaperRoute-Tracker/issues/124), [#116](https://github.com/JUhalt/PaperRoute-Tracker/issues/116)): a new section says where the library and each automatic copy are, what the startup window offers, and that PaperRoute restarts after a restore; the manuscript page section describes the recovery draft ([#123](https://github.com/JUhalt/PaperRoute-Tracker/issues/123)). The copy made before an import now includes `authors.json` too.
- **Accessibility** ([#139](https://github.com/JUhalt/PaperRoute-Tracker/issues/139), [#156](https://github.com/JUhalt/PaperRoute-Tracker/issues/156), [#148](https://github.com/JUhalt/PaperRoute-Tracker/issues/148)): a new section lists every keyboard shortcut (a test checks the list), describes screen-reader and contrast-theme support, says what Windows still draws itself in Dark, and says what was tested by hand. It also says to restart PaperRoute after switching a contrast theme, and why the Board seems short to a screen reader in its first seconds on a large library.
- **Supported versions and 1.0's decisions** ([#153](https://github.com/JUhalt/PaperRoute-Tracker/issues/153), [#155](https://github.com/JUhalt/PaperRoute-Tracker/issues/155), [#148](https://github.com/JUhalt/PaperRoute-Tracker/issues/148), [#230](https://github.com/JUhalt/PaperRoute-Tracker/issues/230)): the [upgrade notes](UPGRADE_NOTES.md) and the security policy name the supported versions (Windows 11 x64; the 0.9 releases update straight to 1.0), the User Guide says a backup is for moving your own library, not for sharing, and the [roadmap](ROADMAP.md) records each 1.0 decision and the residual limitations. The guide's description of the manuscript page header is corrected.

### Storage

- **Schema 9 is kept.** v0.9.2 changes no library file's layout, so v0.9.1 can still open a library v0.9.2 has used. Calendar dates are now written without a time-zone offset ([#118](https://github.com/JUhalt/PaperRoute-Tracker/issues/118)), a form v0.9 already reads.
- **New beside your library:** `backup.json` in each backup ([#115](https://github.com/JUhalt/PaperRoute-Tracker/issues/115)); the dated `removed` folder inside `Documents\PaperRoute Library` ([#110](https://github.com/JUhalt/PaperRoute-Tracker/issues/110)); the `logs` folder of error reports in `%LocalAppData%\PaperRoute\` ([#120](https://github.com/JUhalt/PaperRoute-Tracker/issues/120)); and, in the data folder beside `manuscripts.json`, the recovery draft, `recovery\manuscript-page-draft.json` ([#123](https://github.com/JUhalt/PaperRoute-Tracker/issues/123)).

### Testing and certification

- **No test is skipped** ([#196](https://github.com/JUhalt/PaperRoute-Tracker/issues/196), [#150](https://github.com/JUhalt/PaperRoute-Tracker/issues/150)): every pull request and the release build must pass every test, with none skipped; the few that need a real screen are run by hand during certification. The suite was audited once for duplication, and nothing was removed.
- **A written certification procedure** ([#146](https://github.com/JUhalt/PaperRoute-Tracker/issues/146), [#145](https://github.com/JUhalt/PaperRoute-Tracker/issues/145), [#134](https://github.com/JUhalt/PaperRoute-Tracker/issues/134), [#135](https://github.com/JUhalt/PaperRoute-Tracker/issues/135), [#93](https://github.com/JUhalt/PaperRoute-Tracker/issues/93)): [how a release is certified](ManualCertification/Release-Certification.md), with a fictional test library and tools that check every window at a real display.

## [0.9.1] - 2026-10-09

PaperRoute v0.9.1 — **Packet File Safety** — was released on October 9, 2026 from [PR #163](https://github.com/JUhalt/PaperRoute-Tracker/pull/163), a Stable patch for v0.9.0. Certification is recorded in [#108](https://github.com/JUhalt/PaperRoute-Tracker/issues/108). v0.9.1 keeps the Schema 9 library of v0.9.0.

### Fixed

- Saving no longer deletes the packet snapshots of manuscripts the open library does not contain ([#107](https://github.com/JUhalt/PaperRoute-Tracker/issues/107)). The library lives in your Windows profile and the managed copies of your files in `Documents\PaperRoute Library`; when the two disagreed, as on a second computer that shares Documents, after a reinstall that started with an empty library before **Restore Backup...**, or after a library was recovered from its older safety copy, the first save deleted every packet snapshot the library did not reference, including those of manuscripts it did not contain. The save-time sweep now looks only inside the folders of manuscripts in the library, as the version sweep already did, and startup recovery, for packets and for versions, puts back a file of such a manuscript that an interrupted save had set aside instead of deleting it. The managed packet files of a manuscript that is not in the saved library now stay on disk, as its version files already did, including a manuscript you delete. Present since v0.4.0. Not covered, and tracked for v0.9.2: a library recovered from an older copy that still contains a manuscript loses that manuscript's newer packet files on the next save; **Restore Backup...** replaces the whole managed folder with the backup's files; and a computer still on v0.9.0 or earlier that shares Documents keeps deleting until it is updated.

## [0.9.0] - 2026-10-09

PaperRoute v0.9.0 — **Journal Choice & Guidance** — was released on October 9, 2026 from [PR #94](https://github.com/JUhalt/PaperRoute-Tracker/pull/94), [PR #99](https://github.com/JUhalt/PaperRoute-Tracker/pull/99), [PR #100](https://github.com/JUhalt/PaperRoute-Tracker/pull/100), [PR #102](https://github.com/JUhalt/PaperRoute-Tracker/pull/102), [PR #103](https://github.com/JUhalt/PaperRoute-Tracker/pull/103), and [PR #105](https://github.com/JUhalt/PaperRoute-Tracker/pull/105), after the v0.9.0-rc.1 Preview ([PR #104](https://github.com/JUhalt/PaperRoute-Tracker/pull/104)). Certification is recorded in [#97](https://github.com/JUhalt/PaperRoute-Tracker/issues/97). v0.9 upgrades the library to Schema 9.

### Added

- **Journal shortlist** ([#65](https://github.com/JUhalt/PaperRoute-Tracker/issues/65)) on each manuscript's Overview: the journals you are considering, in your order of preference, each with a status (Considering, Preferred, Backup, Ruled out), your reasons, and whether and how a submission to it ended. After a rejection or withdrawal, the shortlist offers the next journal as the target, an offer that changes nothing until you accept it.
- **Choosing a journal** ([#89](https://github.com/JUhalt/PaperRoute-Tracker/issues/89)): each shortlisted journal has trust questions, adapted with attribution from the Think. Check. Submit. checklist (CC BY 4.0), and PaperRoute's own fit questions for the manuscript, with your own history with the journal beside them. The window links to the checklist and its license, and marks the fit questions as PaperRoute's own ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)). The User Guide's new **Choosing a Journal** section explains both, and **How to choose a journal** opens Help at that section.

- **Example library for teaching** ([#83](https://github.com/JUhalt/PaperRoute-Tracker/issues/83)): the fictional Example Lab's manuscripts, opened in a separate window from the welcome, Import & Export, or Help ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)). It covers a desk rejection and rerouting, revision rounds with reviewer comments at every stage, a submission packet (records only; the example has no files), a publication, a preprint, and the File Drawer, with dates relative to today. The example has its own temporary storage: your library is never opened, and the example is discarded when its window closes. A test opens, edits, and closes the example and checks that your own PaperRoute folders are unchanged, byte for byte ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)). The User Guide's **Teaching with PaperRoute** section suggests a 15-minute walk through it.

- **Online services and Work offline** ([#86](https://github.com/JUhalt/PaperRoute-Tracker/issues/86)): **Settings > Preferences... > Online services** lists every service PaperRoute can contact, with the hosts it contacts, what it sends, and when, and lets you turn each off. **Work offline** (also **Settings > Work Offline**) stops them all, update checks included. The rail shows **Online** in green or **Working offline** in blue, and either opens Online services. Every request passes one gate that refuses it before anything is sent, follows redirects itself so each hop is checked, and reaches only the hosts listed for its service. The User Guide's **What PaperRoute sends, and when** table is checked against the app by the tests.
- **Optional OpenAlex key** ([#86](https://github.com/JUhalt/PaperRoute-Tracker/issues/86)): paste a free personal key to raise OpenAlex's daily allowance for PaperRoute's OpenAlex features. It is encrypted for your Windows account, kept out of backups, exports, and Diagnostics, and sent only to api.openalex.org in a header. PaperRoute includes no key of its own.

- **Journal facts and metrics** ([#87](https://github.com/JUhalt/PaperRoute-Tracker/issues/87)): the Journals page shows the selected journal's facts, links, and metrics beside the list. **Look Up Facts...** looks the journal up by ISSN, or finds it by name, in DOAJ and OpenAlex, two open indexes (both CC0): publication fee, license and copyright, peer review, typical time to publication, plagiarism screening, open-access status, topics, and links to its homepage, aims and scope, author instructions, editorial board, and sharing policy in Open Policy Finder (linked, never fetched). OpenAlex gives the homepage when DOAJ doesn't, and never replaces one DOAJ gave ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)). A preview shows everything found first; only blank fields are filled, and nothing you typed is replaced. Facts carry their source and the date checked, and older than a year they are marked as possibly out of date.
- **Journal metrics** ([#87](https://github.com/JUhalt/PaperRoute-Tracker/issues/87)): OpenAlex's open metrics (2-year mean citedness, h-index, i10-index), and metrics you enter with their source and year, such as the Journal Impact Factor, CiteScore, SJR, SNIP, h5-index, or an acceptance rate. Each shows its definition and where it is published. Metrics are never combined into a score or used to sort journals, and a note explains why (DORA).
- **Journals that publish work like yours** ([#88](https://github.com/JUhalt/PaperRoute-Tracker/issues/88)): **Find Journals...** on a manuscript's shortlist proposes keywords from its title and keywords, shows the exact request before anything is sent (never the abstract, notes, or files), and finds journals in OpenAlex that recently published articles mentioning them. Each journal shows its evidence: its publisher, matching articles out of all its articles, open access and listed fee, your own history with it, and recent example articles linked by DOI. Checked journals join the shortlist as Considering with their evidence, which keeps OpenAlex's publisher, main topics, and homepage for the journal ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)); nothing is scored or ranked. When OpenAlex asks PaperRoute to wait, it says how long. While working offline, or with Find journals turned off, **Find Journals...** is unavailable and the shortlist says why ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)).
- Shortlisted journals show their facts in one line, and the journal-choice questions show what's known beside them, with links. A journal's main topics and homepage appear beside the aims and scope question, and for a journal found by Find Journals, what OpenAlex gave fills in where the Journals page has nothing, including its publisher beside the publisher question, each with its source ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)). Nothing is ticked for you.
- **Optional AI assistant** ([#84](https://github.com/JUhalt/PaperRoute-Tracker/issues/84), with [#29](https://github.com/JUhalt/PaperRoute-Tracker/issues/29)): off until turned on in **Settings > Preferences... > AI assistant**, with Claude and your own Anthropic key, or any OpenAI-compatible server, such as a model on this computer (Ollama, LM Studio). **Read Decision Letter...** proposes the decision, its date, a revision deadline, and each reviewer's and editor's comment, every comment checked word for word against the letter and a deadline period worked out locally; **Add from Letter...** adds comments to a recorded decision; **Suggest a Starting Point...** drafts a reply to one comment; **Draft Cover Letter...** drafts a cover letter to copy or save. Each window shows what it sends and to whom, asks before sending to a service elsewhere until you choose not to be asked again, and changes nothing until you accept. Accepted decisions, comments, and response drafts record that they began as an AI suggestion. Claude is called through Anthropic's official SDK, routed through the Online services gate.
- **Test Connection** in **Settings > Preferences... > AI assistant** ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)) checks the assistant's setup before you save, a key you just added included. For Claude it sends only your key to api.anthropic.com, checks that your account can use the model, and fills the Model list with your account's models; for another server it asks the address you set for its models, with the server key if you added one. A wrong key, a model the service doesn't have, a wrong address, or a server that isn't running is explained in plain words. The line below the button says what it sends, Work offline stops it, and testing stores and saves nothing.
- **Read Author Instructions...** ([#95](https://github.com/JUhalt/PaperRoute-Tracker/issues/95)) on a journal's Readiness Checklist tab, with the AI assistant on: paste a section of the journal's instructions for authors (PaperRoute never fetches the page; a link opens it in your browser), optionally with the article type, and review proposed requirements, each shown in the text it came from. A requirement whose sentence isn't in the text word for word, whose numbers differ from its sentence, or that is already in the checklist starts unchecked. Accepted requirements keep the sentence as their instructions and record that they began as an AI suggestion, which the journal's checklist and Submission Readiness show, noting after a year that the journal may have changed its instructions. Submission Readiness also says when a profile includes such requirements, since the assistant can miss some.
- **Your citations** ([#91](https://github.com/JUhalt/PaperRoute-Tracker/issues/91)): a **Your Citations** tab on Insights shows how your published work has been cited, from OpenAlex: citations, h-index, i10-index, g-index, and m-quotient, citations by year, and, for each of your published manuscripts with a DOI, its citations, field-weighted citation impact, and percentile. **Update from OpenAlex...** reads the works on your public ORCID record and looks up their DOIs, with your published manuscripts' DOIs; your iD goes to OpenAlex only if you choose. You check which works are yours before anything is saved. Opening the tab sends nothing. Each figure shows its definition, and a note says why databases disagree and what citations don't measure.
- **Export Packet...** ([#45](https://github.com/JUhalt/PaperRoute-Tracker/issues/45)) in the Submission Packet vault: a preview of the packet's files, with which to include, their names, fingerprints, and the hidden information inside each (document authors, last-saved-by, comment and tracked-change authors, template paths, photo location), then one local .zip holding the files byte for byte, a SHA-256 checksum list, a summary page, and RO-Crate 1.3 metadata. Cover letters, responses to reviewers, other files, and files changed since their fingerprint start unchecked; an anonymized packet names no authors and starts without its title page or the manuscript with author details; hidden information must be acknowledged before export, a file changed after it was checked is refused until it is checked again, and nothing is removed from the files. It sends nothing and changes nothing in the library.

### Changed

- The Online services gate also covers the AI assistant: both of its services are off until turned on, Work offline stops them, a compatible server is reached only at the address set for it (http only on this computer), each key goes only to its own service in a header, and assistant requests carry no headers beyond what the service needs ([#84](https://github.com/JUhalt/PaperRoute-Tracker/issues/84)).
- Excel export cuts text longer than a cell can hold (32,767 characters) short, with a note saying so, so one very long note can't stop an export or a portable backup. The library and the backup keep the full text.
- Settings are saved by writing a new file and swapping it in, keeping the previous one as settings.bak. If the settings can't be read, PaperRoute works offline until you review Online services ([#86](https://github.com/JUhalt/PaperRoute-Tracker/issues/86)).
- Network problems are explained in plain words (no connection, a timeout, a busy service) instead of the system's message, and a publication check or Fill Blanks run stops once, with the reason, when a service is turned off.
- The Journal Library's **Shortlist** mark is now called **Watch list**, so "shortlist" means only a manuscript's journal shortlist. Journals you marked keep their mark ([#96](https://github.com/JUhalt/PaperRoute-Tracker/issues/96)).

### Fixed

- At 150% display scaling, buttons drawn larger than their text (such as Save and Cancel in Look Up Journal Facts) no longer overlap one another or get cut off: layouts now place them at the size they are drawn. Before Sending now scales with the display, and every new v0.9 window, Find Journals included, stays inside the screen, so its buttons never sit behind the taskbar ([PR #99](https://github.com/JUhalt/PaperRoute-Tracker/pull/99)).
- In the Dark theme, the group headings in **Update Your Citations** and in a journal's **Facts and Metrics** can be read. Windows drew them in dark navy on the dark list, and one of them carries an instruction (found during v0.9.0 certification, [#97](https://github.com/JUhalt/PaperRoute-Tracker/issues/97)).
- In the Dark theme, the caption of an unavailable check box, option, or button is a muted grey instead of near-black on the dark window: for example **Include authors** when exporting an anonymized packet, and **Add Key** before a key is typed. An unavailable button no longer looks available (found during v0.9.0 certification, [#97](https://github.com/JUhalt/PaperRoute-Tracker/issues/97)).
- The figures on **Insights > Your Citations** sit inside their card instead of over its border (found during v0.9.0 certification, [#97](https://github.com/JUhalt/PaperRoute-Tracker/issues/97)).

### Storage

- **Schema 9** adds journal shortlists (with the evidence behind a suggested journal), and journal ISSNs, links, facts, and metrics. As with Schemas 7 and 8, the upgrade validates the library and changes only the schema marker.
- **Schema 9** also records where an accepted AI assistant suggestion came from, on decisions, reviewer comments, and response drafts ([#84](https://github.com/JUhalt/PaperRoute-Tracker/issues/84)), and on journal checklist requirements and the readiness requirements copied from them ([#95](https://github.com/JUhalt/PaperRoute-Tracker/issues/95)). AI assistant settings live in settings.json, and its keys, encrypted, in the keys folder; neither is in backups.
- **citations.json** holds your saved citation figures, written only when you save an update and kept with the previous copy as citations.bak. Portable backups include it, and restoring a backup that has it replaces yours.

## [0.8.0] - 2026-09-28

PaperRoute v0.8.0 — **Route Analytics & Reports** — was released on September 28, 2026 from [PR #80](https://github.com/JUhalt/PaperRoute-Tracker/pull/80) and [PR #90](https://github.com/JUhalt/PaperRoute-Tracker/pull/90), after the v0.8.0-rc.1 Preview. Certification is recorded in [#85](https://github.com/JUhalt/PaperRoute-Tracker/issues/85). v0.8 upgrades the library to Schema 8.

### Added

- An **Insights** page (Ctrl+5) with route statistics from your own records ([#30](https://github.com/JUhalt/PaperRoute-Tracker/issues/30)): median time to a first decision and from first submission to acceptance, each with its sample size, and **Your Routes**: journals, revision rounds, and days to acceptance and publication for every submitted manuscript. Missing dates are left out, never estimated.
- **Your Journals** ([#62](https://github.com/JUhalt/PaperRoute-Tracker/issues/62)): submissions, outcomes, and median days to a first decision and in review for each journal you have used, grouped by Journal Library record or exact name, never by guess. The Journals page shows the same history for the selected journal.
- **Pipeline Report...** and **Route Report...** ([#63](https://github.com/JUhalt/PaperRoute-Tracker/issues/63), [#30](https://github.com/JUhalt/PaperRoute-Tracker/issues/30)): self-contained web pages to print or save as PDF, previewed before saving. They never include notes, correspondence, reviewer comments, file paths, or contact details.

- **Route maps** ([#82](https://github.com/JUhalt/PaperRoute-Tracker/issues/82)): a manuscript's Route opens on its whole route drawn to scale, each stretch colored by who held it (the journal, you, or production), journals named above, and every event numbered and explained ("after 48 days of rerouting"). Insights gains **Route Map**, every published route lined up at day 0 with the median time to publication and the share spent waiting on journals versus revising; work not yet published can be included, drawn to today. Time the record does not assign is hatched as not recorded, never estimated.
- **Work types and tags** ([#64](https://github.com/JUhalt/PaperRoute-Tracker/issues/64)): a type (journal article, preprint, conference paper or abstract, poster, book chapter, thesis, other) and your own colored tags on each manuscript's Overview. Tags show on board cards and in the Library, and both are searchable. Imports set the type when the source states it; nothing is inferred. CV export can group by type, and the Excel workbook keeps both.

### Changed

- Import & Export moves to **Ctrl+6**; Insights takes Ctrl+5.

### Fixed

- A second launch of PaperRoute brings the open window forward instead of opening another window on the same library, where a save in one could overwrite the other ([#77](https://github.com/JUhalt/PaperRoute-Tracker/issues/77)).
- The update prompt and its progress window scale with the display, so **Download & Restart** shows its full label at 125% and 150% (found during v0.8.0-rc.1 certification, [#85](https://github.com/JUhalt/PaperRoute-Tracker/issues/85)). The prompt comes from the installed version, so the fix applies to updates offered from v0.8 onward.

### Storage

- **Schema 8** adds work types, tags, and tag colors. As with Schema 7, the upgrade validates the library and changes only the schema marker; records start with no type and no tags.

## [0.7.0] - 2026-09-28

PaperRoute v0.7.0 — **Deadline Center** — was released on September 28, 2026 from [PR #78](https://github.com/JUhalt/PaperRoute-Tracker/pull/78), after the v0.7.0-rc.1 Preview. Certification is recorded in [#79](https://github.com/JUhalt/PaperRoute-Tracker/issues/79). v0.7 upgrades the library to Schema 7.

### Added

- The **Deadlines** page replaces Reminders ([#28](https://github.com/JUhalt/PaperRoute-Tracker/issues/28)): one list of what needs action, grouped as Overdue, Today, Next 7 days, Later, No date, and Done (folded away). Counts across the top; chips for Revisions, Follow-ups, Reminders, and Preparation; and a filter box. Revisions show progress from the reviewer comments on their decision. Work without a date stays visible: a revision with no deadline, and an unsubmitted packet whose checklist has required items open.
- Each row acts on the record that owns it: **Open** lands on the submission (at its reviewer responses for a revision), **Postpone...** offers tomorrow, a week, two weeks, or any date, **Done** completes a reminder, **Clear Follow-up...** removes only the follow-up date, and **Open Readiness** opens Readiness & Packets. Enter runs a row's first action. Nothing is copied, so Deadlines and the manuscript page always agree.
- The rail's Deadlines badge counts what is overdue or due today, and **View in Deadlines →** sits beside Needs Attention on the Board. **Ctrl+4** opens Deadlines.
- **Check for Publications...** ([#61](https://github.com/JUhalt/PaperRoute-Tracker/issues/61)) asks Crossref, only when you choose, whether manuscripts you are tracking have been published: by DOI, by a preprint's link to its published version, by title, and optionally in an ORCID record. Each possible match offers **Review Match**, **Mark Published...**, and **Ignore**; unreviewed matches wait on the Deadlines page. From Import & Export, or a manuscript page's **⋯** menu.
- **Mark Published...** lists exactly what it will change, then records a normal lifecycle event: the Published shelf and stage from the publication date, a history entry with the journal and DOI, and empty publication fields filled. Submissions and decisions are left as recorded.
- **Fill Blanks from Crossref...** fills empty publication fields for manuscripts with a DOI after a preview of every change. It never replaces a value.

### Storage

- **Schema 7** remembers publication matches, so an ignored match stays ignored. The upgrade validates the library and changes only the schema marker; manuscript data, managed files, and backups are left byte-for-byte. v0.6 cannot open a library after v0.7 has used it; keep a backup made before upgrading.

### Fixed

- Revision deadlines now name their journal on the Deadlines page and in calendar exports.
- The **First deadline** date in Add Manuscript shows in full at 150% display scaling ([#76](https://github.com/JUhalt/PaperRoute-Tracker/issues/76)).
- The update prompt opens on **Download & Restart** instead of with its release notes selected.
- About PaperRoute scales with the display instead of clipping its text at 150%, and describes PaperRoute in its one-line description.
- Check for Publications says there is nothing to check yet when the library is empty, instead of that everything is already published.

## [0.6.0] - 2026-09-27

PaperRoute v0.6.0 — **Workspace** — was released on September 27, 2026 from [PR #69](https://github.com/JUhalt/PaperRoute-Tracker/pull/69), after the v0.6.0-rc.1 Preview. Certification is recorded in [#74](https://github.com/JUhalt/PaperRoute-Tracker/issues/74). v0.6 uses the same Schema 6 library as v0.5 and migrates no data.

### Added

- **Paste a Title Page...** in Add Manuscript reads Word or LaTeX title pages on this computer and proposes the title, ordered authors with affiliations, abstract, and keywords, plus an optional first deadline ([#60](https://github.com/JUhalt/PaperRoute-Tracker/issues/60)).
- Board shelves are tabs with counts over one scroll area, and cards fill as many columns as the window fits ([#57](https://github.com/JUhalt/PaperRoute-Tracker/issues/57)).
- Cards open on click, with Move, Restore, and Delete in a **⋯** menu. They show the stage, what needs attention or time in stage, and the route so far as dots and a short summary such as "2nd journal · major revision", from recorded submissions and decisions only.
- Needs Attention items are chips that filter the board and can be used from the keyboard. **Ctrl+F** jumps to search.
- A shared visual system: rounded controls, one filled primary action per window, and quiet outlines for the rest, in Light and Dark.
- One main window with a left rail of pages: **Board**, **Library** (every manuscript in a sortable table, plus Authors & Affiliations), **Journals**, **Reminders**, and **Import & Export**, with Settings and Help at the bottom. **Ctrl+1** to **Ctrl+5** open the pages, **Alt+Left** and **Alt+Right** go back and forward, and **F1** opens the User Guide ([#54](https://github.com/JUhalt/PaperRoute-Tracker/issues/54)).
- The rail can collapse to icons for more room and remembers that choice. The PaperRoute logo and the "Track • Submit • Publish" tagline head the rail; double-click the logo for About.
- The **Import & Export** page lists every way of bringing work in or taking it out, with a sentence on what each keeps. **ORCID Works...** opens the author the works belong to ([#58](https://github.com/JUhalt/PaperRoute-Tracker/issues/58)).
- An empty library opens on a welcome instead of empty shelves: **+ Add Manuscript**, **Import Existing Work**, the four ways in (a pasted title page, ORCID works, BibTeX or RIS, a spreadsheet), and a plain statement that the library stays on this computer. It never adds sample data ([#59](https://github.com/JUhalt/PaperRoute-Tracker/issues/59)).
- Empty lists and tables say what belongs there and how to add the first item, and disappear with it.
- The Library filters as you type by title, journal, stage, or route, and says when nothing matches.

- A manuscript opens as a page in the main window, with **Overview**, **Authors**, **Versions**, **Submissions**, and **Readiness & Packets** tabs. The header shows the stage, journal, and route, with **Copy Citation**, **View Route**, and **Delete Manuscript...**. Overview shows the linked journal's notes and checklist from the Journal Library ([#55](https://github.com/JUhalt/PaperRoute-Tracker/issues/55)).

- The **Submissions** tab lists each journal submission (journal, submitted date, and latest decision) beside the selected one, whose **Editorial History**, **Reviewer Responses**, and **Correspondence & Files** tabs are edited in place. **Record Submission...** and **Add Decision** remain explicit actions ([#56](https://github.com/JUhalt/PaperRoute-Tracker/issues/56)).

### Changed

- Sections in dialogs and on the manuscript page are cards, tabs are underlined text like the board's, and text boxes and lists have a quiet border that turns to the accent color while focused ([#57](https://github.com/JUhalt/PaperRoute-Tracker/issues/57)).
- Reviewer comments are listed with a status pill, the reviewer and round, and the start of the comment; the whole comment is in the details.
- **Export Markdown...** opens with the caret at the start instead of the whole draft selected, and the Markdown escapes only what would change the rendered result, so plain-text readers see `p. 6, lines 112-118` rather than `p\. 6, lines 112\-118`. The raw file differs from v0.5; the rendered result is the same ([#73](https://github.com/JUhalt/PaperRoute-Tracker/issues/73)).
- Reviewer comments are edited on the Submissions tab and join the manuscript's unsaved changes, so the Save Comment, Save & Close, Close, and Save & Close chain is now Save Comment, then Save. Export output is unchanged.
- One save step per manuscript: an **Unsaved changes** bar with **Save** (Ctrl+S) and **Discard** replaces Manuscript Details' Save & Close and Cancel. Leaving the page, opening another manuscript, or closing PaperRoute with unsaved changes asks to save, discard, or stay. What a save stores, including managed-file copies and deletions, is unchanged.
- The **Data** menu is gone and its commands have moved to pages; **Backup Library** and **Restore Backup** are under **Settings** in the rail and on the Import & Export page. The User Guide has a relocation table.

### Fixed

- Two-word field labels such as *Revision deadline* no longer lose their second line at 150% scaling.
- A stale border line no longer remains inside a manuscript card after the window is widened or maximized.
- Muted text such as counts, card metadata, and the status line meets 4.5:1 contrast on the board and on cards, in Light and Dark.
- Names that contain an ampersand, such as *Memory & Cognition*, keep it in every dialog, including Route View and Submission Details. Deliberate keyboard accelerators such as **Show &status** still work ([#71](https://github.com/JUhalt/PaperRoute-Tracker/issues/71)).
- Version History no longer refers to Save & Close or to Journal Submissions "below".
- Text-box borders now use the theme color on screen, not only in printed or captured images (found in v0.6.0-rc.1).
- The update prompt's **Download & Restart** keeps its ampersand.

## [0.5.0] - 2026-09-26

### Added

- Manual Reviewer Response Matrix within each journal submission: comments/actions, reviewer labels, four work statuses, response drafts, manuscript locations, and notes. Each item references an existing editorial decision and an explicit revision round.
- Status filtering, stored item ordering, and an editable Markdown export preview. Drafting and exporting do not record submissions or change manuscript lifecycle state.
- Working-copy save/cancel support and conservative Schema 5 to 6 migration, with decision-reference validation and portable backup/restore coverage.

PaperRoute v0.5.0 — **Reviewer Response Workflow** — was released on September 26, 2026 from the certified v0.5.0-rc.2 source. Scope was owned by [#27](https://github.com/JUhalt/PaperRoute-Tracker/issues/27); release certification was recorded in [#52](https://github.com/JUhalt/PaperRoute-Tracker/issues/52).

The September 20 [development checkpoint](ManualCertification/v0.5-Development-Evidence-2026-09-20.md) records the initial 531-test response increment. The combined response and shelf implementation passed **539 tests, 0 failed, 0 skipped** on September 22, 2026; with the ampersand fix, the rc.2 source passes **541 tests**. Final package and installed checks are recorded in #52.

### Fixed

- Manuscript shelves now reconcile stale horizontal scroll extents after wide-to-narrow resizing, maximize/restore, and card replacement. The board keeps genuine vertical scrolling and card actions reachable. Native 100%, 125%, and 150% checks passed; [PR #51](https://github.com/JUhalt/PaperRoute-Tracker/pull/51) completed [#37](https://github.com/JUhalt/PaperRoute-Tracker/issues/37).
- Literal ampersands no longer disappear from **Save & Close**, **DOI & Crossref Metadata...**, the **Data** menu items, the Version History summary, and related help labels ([#67](https://github.com/JUhalt/PaperRoute-Tracker/issues/67), [PR #68](https://github.com/JUhalt/PaperRoute-Tracker/pull/68)).

## [0.4.0] - 2026-09-13

PaperRoute v0.4.0 — **Submission Readiness** — was released on September 13, 2026. It adds journal-specific readiness, exact submission packets, local file-integrity checks, connected preparation/submission navigation, and Schema 5 persistence.

### Added

- Reusable journal checklist templates and manuscript-specific readiness with unresolved, complete, and not-applicable states. Readiness is advisory and does not change manuscript history.
- Submission Packet Vault with exact version, optional readiness/submission/round associations, file roles, managed copies, external links, and metadata-only records.
- Explicit local SHA-256 fingerprint recording and background checks, with clear changed, unchanged, missing, unavailable, and unchecked states. Replacing a fingerprint requires confirmation; checks never write source files.
- Connected navigation between Manuscript Details, readiness, Version History, packets, and actual submissions. Recording a submission remains an explicit action, and child-dialog saves remain pending until Manuscript Details is saved.
- Disposable demos for reviewing real dialogs and exercising save/reload without using an existing manuscript library.
- Schema 5 migration for readiness profiles, submission packets, saved fingerprints, and reusable journal checklist templates. Existing libraries do not require invented preparation or submission history.

### Fixed

- Long notes no longer crowd out readiness and packet lists when windows are resized. Submission Details reserves space for its portal and editorial history.
- Packet save, deletion, recovery, and portable restore preserve exact references and managed contents while leaving linked external originals untouched.
- Invalid packet/version/submission associations are rejected before file operations. Valid imported revision rounds above 99 are preserved.
- Failed schema replacement preserves prior recovery metadata. Conflicting staged versions remain recoverable, and independent packet recovery still runs.
- Light-theme action/link text and dark-theme destructive-action hover text have improved contrast.

### Compatibility and release status

- Portable ZIP backup/restore preserves readiness, journal templates, packet/version/submission references, fingerprints, and managed snapshots. Excel remains a partial interchange format.
- The [v0.4 user guide](docs/USER_GUIDE.md) describes the preparation workflow and its explicit save boundaries; [upgrade notes](UPGRADE_NOTES.md) describe the schema-4-to-5 transition.
- Release gate [#42](https://github.com/JUhalt/PaperRoute-Tracker/issues/42) closed after installed-upgrade, clean-install, native display/keyboard, updater, and artifact certification. See the [release closure record](ManualCertification/v0.4-Release-Closure.md) for the tagged build and published-asset evidence.

## [0.3.0] - 2026-08-27

### Added

- **Visual Route View** derived deterministically from stored manuscript history, showing submissions, editorial decisions, reroutes, lifecycle state, manuscript versions, and File Drawer outcomes without inventing missing workflow events.
- **Manuscript Version History** with working, submitted, and revised snapshots; current-version identity; notes; submission/decision associations; and revision-round metadata.
- Immutable **PaperRoute-managed manuscript-version snapshots**, alongside linked-file and metadata-only version histories.
- **Current State** and **Current Version** route semantics so workflow position and active manuscript snapshot remain distinct.
- Direct Route drill-down into the authoritative **Manuscript Details** record.
- Reusable contextual `?` help for Current State, Current Version, Journal manuscript ID, version dates, submission associations, decision associations, and revision rounds.
- Reusable manual-certification fixtures using the `ZZZ-CERT-v0.3-*` naming convention for repeatable Route and Version History validation.
- Managed-library recovery warning behavior that allows a valid manuscript database to continue loading when internal staged-deletion recovery encounters an access or I/O problem.

### Changed

- Route chronology now uses canonical workflow events so submission and editorial-decision cards explain lifecycle state without redundant Submitted, Revision, Draft, or Accepted stage cards.
- Rejection is presented as a **reroute** when the manuscript later moves to another journal rather than as a dead-end state.
- Real-world event chronology is kept separate from `RecordedAtUtc` and `LastModifiedAtUtc`, preventing later metadata edits from silently reordering manuscript history.
- Manuscript Details, Submission Details, Version History, Correspondence & Files, and related workflow surfaces received responsive/high-DPI layout improvements.
- Main-dashboard manuscript actions reflow more reliably at narrow widths, keeping Open, Move/Restore, Delete, and View Route reachable.
- In-app updater release notes now convert common Markdown headings, bullets, links, and paragraphs into cleaner readable text.
- Journal submission terminology now uses **Journal manuscript ID** rather than the ambiguous Manuscript number label.

### Compatibility and safety

- Existing manuscripts without Version History remain valid and load without requiring synthetic historical records.
- Schema 3 adds manuscript-version history; Schema 4 adds chronology/audit provenance while preserving legacy real-world event dates.
- Historical PaperRoute-managed manuscript snapshots remain immutable after commit.
- Deleting a PaperRoute Version History record never deletes an externally linked original file.
- Managed manuscript-version deletion is transactional: PaperRoute stages owned snapshots reversibly and removes them only after authoritative manuscript JSON saves successfully.
- Interrupted managed-version deletion can be recovered on startup without corrupting valid manuscript metadata.
- Canceling Manuscript Details discards unsaved version additions, edits, and deletions.
- Portable backup/restore preserves manuscript versions and PaperRoute-managed snapshot content.

### Testing and certification

- Automated regression suite contains **299 passing tests**.
- Manual certification passed for Route chronology, same-day ordering, rejection/reroute behavior, withdrawal behavior, Current State vs. Current Version semantics, contextual help, and Version History persistence.
- Linked-file deletion certification confirmed that deleting a PaperRoute version record leaves the external source file present and SHA-256-identical.
- Managed-copy deletion certification confirmed that both the version metadata and PaperRoute-owned snapshot are removed together after Save & Close.
- Managed-library recovery resilience was certified with a deliberately inaccessible/missing staged-deletion path; PaperRoute warned the user, loaded the valid library, and remained usable.
- Main-board and affected workflow UI passed release smoke testing at **100%, 125%, and 150% Windows display scaling**.
- Installed **v0.2 → v0.3** upgrade, updater presentation, portable backup/restore, clean-install/first-launch, release packaging, and SHA-256 checksum workflows were certified before release.

### Known cosmetic issue

- At some narrow/high-DPI main-window sizes, manuscript shelves may display an unnecessary horizontal scrollbar even when all controls fit and remain reachable. This is cosmetic and deferred to a later hardening release.

## [0.2.0] - 2026-08-22

### Added

- Storage schema 2 metadata foundation with explicit schema-1 to schema-2 migration.
- Reusable structured authors and affiliations with manuscript-specific order, affiliation assignments, corresponding-author designation, and ORCID-ready identities.
- DOI normalization and Crossref lookup with selective preview-before-apply metadata enrichment.
- ORCID public-profile lookup and one-way import for identity, affiliations, and works.
- BibTeX and RIS import/export with DOI/title duplicate protection, structured-author reuse, and visible warnings for unsupported or ambiguous fields.
- Reusable Journal Library with publisher/homepage/submission-portal metadata, favorites, shortlist status, and manuscript target-journal linkage.
- Preprint DOI/URL and labeled project/source links such as OSF destinations.
- Publication and CV export to plain text, Markdown, and HTML.
- Deterministic reminder engine for revision deadlines, submission follow-ups, and custom manuscript reminders.
- Reminders & Calendar view with overdue/due/upcoming filters and portable `.ics` calendar export.
- Optional Windows startup reminder notifications with configurable lead time.
- Canonical `docs/USER_GUIDE.md` plus searchable local/offline in-app Help.
- Isolated Visual Studio development storage and stage-count filtering.

### Changed

- External metadata integrations remain preview-first and user controlled; they do not silently change manuscript lifecycle state.
- Dated ORCID/bibliography works enter Published only when the user explicitly chooses that placement.
- Manuscript cloning, persistence normalization, and portable restore preserve schema-2 metadata, reusable identities, links, reminders, and follow-up dates.
- Explicit submission follow-up dates remain user-owned reminders until changed or cleared.
- Revision reminders derive from the latest editorial-decision deadline, with the legacy manuscript-level field retained only as a compatibility fallback.
- Main dashboard, Manuscript Details, submission controls, reminder UI, and secondary dialogs received responsive/high-DPI layout polish.

### Compatibility and safety

- Existing schema-1 manuscript data is validated before schema metadata is upgraded.
- The previous schema metadata is preserved as `schema.v1.bak` during migration.
- Invalid schema-1 manuscript JSON blocks migration rather than being silently rewritten.
- Future unsupported schema versions continue to fail closed.
- Existing free-text co-author values remain preserved as legacy text.
- PaperRoute does not store publisher portal passwords or credentials.

### Testing

- Automated regression suite contains **159 passing tests**.
- GitHub Actions builds and tests the Windows Release configuration and publishes a Windows x64 CI artifact.
- Historical release gate: final v0.2.0 publication required upgrade, backup/restore, clean-install, updater, UI, and packaging certification. See the [published v0.2.0 release](https://github.com/JUhalt/PaperRoute-Tracker/releases/tag/v0.2.0) and [release tracking issue #22](https://github.com/JUhalt/PaperRoute-Tracker/issues/22). The test total above is the historical v0.2 checkpoint.

## [0.1.0] - 2026-08-20

### Added

- Fresh installations now default to the **Stable** update channel while existing users retain their persisted channel selection.
- Regression coverage verifies Stable defaults and preservation of existing Preview settings.
- Release workflows now generate and publish SHA-256 checksums for packaged release artifacts.
- File Drawer metadata is now visible from Manuscript Details, including the filed date and an editable File Drawer reason.
- Updating a File Drawer reason records the change in manuscript history for traceability.

### Changed

- GitHub Actions used by CI and release workflows are pinned to immutable commit SHAs.
- Main-dashboard layout now scales more reliably at high Windows display scaling, including 150%, 175%, and 200%.
- Manuscript cards, shelf heights, toolbar rows, and action buttons now size more responsively from rendered content instead of relying on fixed pixel geometry.
- Manuscript Details and submission controls have improved spacing and DPI-safe sizing.
- Zero-count Needs Attention indicators remain readable in Dark mode without appearing active.
- Header controls have cleaner labels and more restrained menu chevrons.
- The PaperRoute wordmark aligns with its subtitle and opens About PaperRoute on double-click.

### Fixed

- Single-item Published and File Drawer shelves no longer show unnecessary internal scrolling when enough space is available.
- High-DPI layouts no longer clip the Add Manuscript label, Add Submission control, or Manuscript Details footer actions under the tested scaling range.
- README local-storage documentation no longer contains stale rebrand wording or accidental Markdown fencing.

### Testing

- Automated regression suite now contains **51 passing tests**, including Stable/Preview update-channel persistence coverage.
- Keyboard-only navigation and focus behavior passed the RC accessibility smoke test.
- Main UI and affected dialogs passed display-scaling review at **100%, 125%, 150%, 175%, and 200%**.

## [0.1.0-rc.1] - 2026-08-19

### Added

- Automatic recovery from a valid `manuscripts.bak` when the primary manuscript data file is missing, blank, or corrupt.
- Preservation of damaged primary manuscript files for recovery and diagnostics when automatic backup recovery succeeds.
- Fail-closed startup behavior when neither the primary manuscript database nor its safety backup can be loaded safely.
- Dedicated, testable manuscript attention service for overdue revisions, upcoming revision deadlines, long reviews, missing target journals, and recent rejections.
- Regression tests for complex manuscript/submission/decision import relationships.
- Regression tests for missing linked files and missing managed-copy import sources.
- Regression coverage proving managed-copy batch failures roll back newly created copies without deleting source files.
- Strict storage-schema validation for malformed, missing, nonnumeric, zero, and future schema versions.
- Graceful startup error reporting when PaperRoute cannot safely validate or migrate its local storage.
- Release workflow verification that Git tags, compiled ProductVersion values, and Velopack package versions agree.

### Changed

- Manuscript recovery now restores a valid safety backup rather than treating unreadable primary storage as an empty library.
- PaperRoute now closes instead of continuing with an artificial empty manuscript library after an unrecoverable load failure.
- Invalid `schema.json` files are preserved and rejected rather than silently being rewritten as the current schema.
- Missing schema metadata can still be adopted safely for valid pre-schema PaperRoute data.
- Needs Attention rules now use deterministic business logic separated from the main WinForms interface.
- Preview and Stable release builds now receive their compiled application version directly from the release tag.
- Release builds verify the published binary version before Velopack packaging.
- Current PaperRoute storage documentation now reflects the post-rebrand `PaperRoute` data and managed-library locations.

### Compatibility

- Storage schema remains **1**. RC.1 does not introduce a new data schema.
- Existing schema-1 libraries remain compatible.
- Legacy ManuscriptPipeline data is still preserved after migration.
- The legacy manuscript-level `RevisionDeadline` property remains available for compatibility; active route-aware deadline logic uses the deadline attached to the relevant editorial decision.

### Testing

- Automated regression suite expanded to **48 tests**.
- Release builds must pass the full automated test suite before packaging.
- Developer/portable builds correctly decline in-place automatic update checks.
- Installed Preview builds correctly identify themselves as installed and can query the GitHub release feed.
- Installed `0.1.0-alpha.3` has been confirmed to report itself as current on the Preview channel before RC.1 publication.

### RC.1 validation focus

- Prove that an installed `0.1.0-alpha.3` Preview build detects `0.1.0-rc.1`.
- Download and apply the RC.1 update through PaperRoute itself.
- Confirm PaperRoute restarts into `0.1.0-rc.1`.
- Confirm manuscript data, settings, schema metadata, managed files, and linked external files remain intact across the update.
- Compare pre-update and post-update SHA-256 manifests.
- Complete updater/recovery, diagnostics/encoding, accessibility/UI, documentation, and clean-machine validation before declaring `0.1.0` stable.

## [0.1.0-alpha.3] - 2026-08-19

### Added

- Safe migration from legacy ManuscriptPipeline storage into PaperRoute storage with schema versioning and rollback retention.
- Local diagnostics report with storage paths, runtime information, and privacy-safe troubleshooting details.
- Automated regression coverage for persistence, migration, backup/restore, and spreadsheet import workflows.
- **Copy Version Info** action in About PaperRoute for faster troubleshooting.

### Changed

- Preferences and Diagnostics dialogs now resize and reflow more reliably across display sizes and DPI settings.
- GitHub Actions runs now use concise CI and Release names.
- Superseded CI runs on the same ref are automatically canceled.
- CI workflow permissions are explicitly read-only unless a release needs write access.

### Testing focus

- Prove that an installed `0.1.0-alpha.2` Preview build detects, downloads, applies, and restarts into `0.1.0-alpha.3`.
- Verify all manuscript data, settings, and managed-library paths survive the update unchanged.

## [0.1.0-alpha.2] - 2026-08-19

### Added

- Velopack-based Windows installer and update packaging.
- In-app update checks from GitHub Releases.
- Stable and Preview update channels.
- Optional automatic update checks on startup.
- Manual update checks from the application.
- Release-note preview and download progress before restart.
- Public `ROADMAP.md` summarizing the route to RC and 1.0.

### Changed

- GitHub tag releases now package Velopack installer/update assets rather than only a portable ZIP.
- Installer builds use multi-file self-contained output so future delta updates can avoid repeatedly replacing the bundled .NET runtime.

### Testing focus

- Install alpha.2 with the generated Setup program.
- Use the next prerelease to prove the alpha.2 → alpha.3 automatic-update path before RC.

## [0.1.0-alpha.1] - 2026-08-19

### Added

- Rebrand from the development name ManuscriptPipeline to **PaperRoute Tracker**.
- PaperRoute application icon and refreshed teal/navy visual palette.
- Pipeline, Published, and File Drawer manuscript shelves.
- Manuscript, submission, decision, and correspondence tracking.
- Search, stage filters, sorting, and Needs Attention indicators.
- Light, Dark, and Follow Windows appearance modes.
- Configurable review/revision/File Drawer attention thresholds.
- Standard PaperRoute Excel import template and library export.
- Legacy spreadsheet importer.
- **Mapped spreadsheet importer** for arbitrary Excel column layouts.
- Portable ZIP backups and validated restore workflow.
- GitHub Actions CI for Windows x64 builds.
- Tag-driven GitHub release workflow.

### Compatibility

- Legacy local data and managed-library folders are preserved during migration so existing alpha data remains recoverable.
