## Import & Export

Choose **Import & Export** in the rail, or press **Ctrl+6** (**Command-6** on a Mac), to see every way of bringing work into PaperRoute or taking it out, and what each one keeps. The page has five sections:

- **Bring work in**: Import Spreadsheet, Import BibTeX / RIS, ORCID Works, Add Manuscript, and Get Import Template;
- **Take work out**: Export Library to Excel, as BibTeX, or as RIS, and Publication & CV Export;
- **Keep records current**: Check for Publications and Fill Blanks from Crossref;
- **Learn and teach**: Explore an Example Library (not shown in the example's own window); and
- **Keep it safe**: Backup Library and Restore Backup.

Beside each command, the page says what it does and what it keeps.

### Bring work in

#### Import a spreadsheet

If you keep your manuscripts in an Excel workbook (`.xlsx` or `.xlsm`), bring them in here with their submissions and decisions. You review the manuscripts first. PaperRoute only reads the workbook: nothing is sent anywhere, and the workbook is not changed.

1. Choose **Import Spreadsheet...**, or the **Spreadsheet** chip on the welcome of an empty library, and then the workbook, in your system's own open window.
2. PaperRoute looks at what kind of workbook it is:
   - PaperRoute's own template, filled in ([Get Import Template](#get-import-template)), or a workbook made by **Export Library to Excel...**, goes straight to the review;
   - so does the legacy tracker, a sheet whose first row has the headings Submission, Submitted, Title, Journal, Response and Status; and
   - for any other workbook, you say first what its columns are. See [Map your columns](#map-your-columns).
3. Go through **Manuscripts to import**. Each line shows a title with its stage and how many submissions, decisions and letters or files come with it. A manuscript whose exact title is already in your library starts with **[Duplicate]** and is unchecked; check it only if you want a second manuscript. **Select All New** checks every other one, and **Select None** clears them all. The line under the list names the format and counts what you checked. What PaperRoute could not read, or had to assume, is above the list under **Import warnings:**, with the row it is about.
4. Choose **Import Selected**, or press **Enter**. PaperRoute first keeps a copy of your library as it was, unless nothing was ever saved in it, then adds the manuscripts and saves once. It says how many it imported and where the copy is. **Cancel**, or **Esc**, imports nothing.

Author names are not imported from a workbook: add the authors on each manuscript's page. Sheets and columns PaperRoute does not know are left out, and so are rows without a title and dates it cannot read. A spreadsheet carries less than a backup does; to move a whole library, use [Backup Library](#backup-library).

If PaperRoute cannot read the workbook, for example because it is damaged, has a password, or another program holds it, the panel says "PaperRoute could not read this workbook." with the reason, and nothing is changed. **Back**, and then **Read the File Again**, reads it once more. If the copy cannot be made or the library cannot be saved, nothing is imported, PaperRoute says why, and you can choose **Import Selected** again.

You can go to another page during the review: it waits on Import & Export as you left it. There is no undo button for an import; [Your library and its files](library-files.md#the-copies-paperroute-makes) says how to go back to the copy. The command is dimmed, with the reason beside it, while PaperRoute is saving and in a library you can only look at.

#### Map your columns

1. Choose the **Worksheet** with your manuscripts, and set **Header row** to the number of the row that has the headings, from 1 to 100.
2. PaperRoute lists that row's columns, each with up to three example values, and suggests a field for each heading it knows. Change a field under **Map to PaperRoute**, or leave a column out with **Ignore this column**. Only **Title** is required, and a field can be given to one column only. **Auto-map** suggests the fields again, and **Clear mappings** ignores every column.
3. The line under the list says how many columns are mapped and whether the workbook is ready to import. Choose **Import Mapped Data** to go to the review. Nothing is imported yet, and **Back** in the review leads to your mapping again.

Rows with the same title become one manuscript with several submissions. A row without a title is left out. If you map no stage, PaperRoute works it out from the submissions and decisions. A submission without a date gets today's date, and a decision without a date gets the submission's date; the warnings and the record's notes say so. A decision date or a revision deadline is read only in a row that has an editorial decision.

#### Import BibTeX or RIS

If your published work is in a reference manager, export it from there as a BibTeX (`.bib`) or RIS (`.ris`) file and bring it in here. You review every record first. PaperRoute only reads the file: nothing is sent anywhere.

1. Choose **Import BibTeX / RIS...**, or the **BibTeX or RIS** chip on the welcome of an empty library, and then the file, in your system's own open window.
2. PaperRoute reads the file and lists its records under **Records to import**, in place of the list of commands. Each line shows the year, the title and the DOI, and under them the number of authors, the journal or outlet, the publication date, and the source type. A date the file gives only as a year is shown, and kept, as January 1 of that year. A line that ends in ⚠ has warnings under it: they name what PaperRoute could not map safely. What PaperRoute noticed about the file as a whole is above the list, under **File-level warnings:**.
3. A record whose DOI or exact title is already in your library is a likely duplicate. Its line starts with **[Duplicate]**, says which of the two it is, and starts unchecked. Check it only if you want a second manuscript. **Select All New** checks every record that is not a likely duplicate, and **Select None** clears them all.
4. Leave **Import records with publication metadata as Published** checked to bring a record that has a publication date and a journal, DOI or publisher in at the stage **Published**, on the Published shelf. Clear it to bring every record in at the stage **Idea**, in the Pipeline. A record without those details comes in as an Idea either way.
5. Choose **Import Selected**, or press **Enter**. PaperRoute first keeps a copy of your library as it was, unless nothing was ever saved in it, then adds the manuscripts and saves once. It says how many it imported, how many duplicates it skipped, how many people it added to your author library, and where the copy is. **Cancel**, or **Esc**, imports nothing.

An author named in the file is matched by name to a person in your library; one who is not there yet is added. An import does not make up a submission history: an imported manuscript has no submissions or decisions.

If the file is empty, holds no records, or is neither BibTeX nor RIS, the panel says so and nothing is changed. If the library cannot be saved, nothing is imported, PaperRoute says why, and you can choose **Import Selected** again. **Back**, shown with the records and when the file could not be read, leads to **Read the File Again**, which reads the file once more, for example after you corrected it.

You can go to another page during the review: the records wait on Import & Export as you left them until you import or cancel. PaperRoute does not take another file until then.

There is no undo button for an import. The copy made before it is in the `backups` folder of the `data` folder; [Your library and its files](library-files.md#the-copies-paperroute-makes) says how to go back to it.

The command is dimmed, with the reason beside it, while PaperRoute is saving and in a library you can only look at.

With the keyboard, **Tab** reaches the list once: **Up**, **Down**, **Home** and **End** move along it, and **Space** checks or clears a record. When the panel closes, the keyboard is back on **Import BibTeX / RIS...**.

### Take your work out

You can make a formatted list of your work for a CV or a report, give your manuscripts to a reference manager as BibTeX or RIS, save the whole library as an Excel workbook, and get a blank workbook to fill in for an import. An export only reads your library: it never changes a manuscript, and it works in any library, including one you can only look at. While PaperRoute is saving, the exports wait and say so.

Each export is saved where you choose, through your system's own save window, which asks before it replaces a file. If PaperRoute cannot write the file, it says why, and the file you chose is left as it was.

With the keyboard, **Tab** reaches an export's list of records once: **Up**, **Down**, **Home** and **End** move along the list, **Space** checks or clears a record, and **Tab** moves on to the buttons.

#### Publication & CV Export

1. Choose **Publication & CV Export...**. The export opens on the page, in place of the list of commands.
2. Choose the records with **Scope**: **Published only** (the first choice), **Accepted / In Press / Published**, or **All manuscripts**. Every record of the scope starts checked; clear the ones you do not want, or use **Select All** and **Select None**.
3. Choose the **Style**, **CV section** (with a "Publications" heading) or **Publication list**, and the **Format**: **Plain text**, **Markdown** or **HTML**. Check **Group by type** for sections such as Journal articles and Conference papers.
4. The preview shows exactly what will be saved. Choose **Save Export...** to save it (PaperRoute suggests `PaperRoute-Publications.txt`, `.md` or `.html`), or **Copy to Clipboard**.
5. Choose **Close**, or press **Esc**, to go back to the commands.

If no record is checked, PaperRoute says "Select at least one manuscript first." and saves nothing.

#### Export Library as BibTeX or RIS

1. Choose **Export Library as BibTeX...** or **Export Library as RIS...**. Every manuscript is listed by title with its shelf, and all are checked.
2. Clear the ones you do not want, or use **Select All**, **Published Only** (only the manuscripts on the Published shelf) or **Select None**.
3. Choose **Export Selected**, or press **Enter** in the list, and then where to save the `.bib` or `.ris` file. PaperRoute says how many manuscripts it exported and goes back to the commands. **Cancel** or **Esc** exports nothing.

If no manuscript is checked, PaperRoute says "Select at least one manuscript to export."

#### Export Library to Excel

Choose **Export Library to Excel...** and where to save the workbook; PaperRoute suggests a name such as `PaperRoute_Export_2026-10-16.xlsx`. The workbook holds every manuscript with its submissions, decisions and correspondence, and the paths of its files, not the files themselves. It is a partial format: a backup keeps everything. An Excel cell holds at most 32,767 characters; longer text is cut short in the workbook with a note saying so. In a library with no manuscripts, the command is dimmed and says "There are no manuscripts to export."

#### Get Import Template

Choose **Get Import Template...** and where to save `PaperRoute_Import_Template.xlsx`: a blank workbook with the standard columns (Manuscripts, Submissions, Decisions, Correspondence) and instructions, ready to fill in. When it is filled in, save it and choose **Import Spreadsheet...**: PaperRoute knows its own template and asks for no mapping. Keep the names of its four sheets and the headings in their first rows. A row in Submissions names its manuscript by the **ManuscriptID** you gave it in Manuscripts, and a row in Decisions or Correspondence names its submission by the **SubmissionID**.

### Keep records current

#### Check for Publications

PaperRoute can ask Crossref, the public register of DOIs, whether manuscripts you are tracking have been published, and read an ORCID record too if you like. It looks only when you ask, and nothing about a manuscript changes until you choose Mark Published.

1. Choose **Check for Publications...**. The panel opens on the page, in place of the list of commands. **Manuscripts to check** lists every manuscript that is not published yet, and checks those in the Pipeline that have gone to a journal. A manuscript left unchecked says why (it has not gone to a journal yet, or it is in the File Drawer), and you can check it all the same. **Select all** and **Select none** set every box, and a line says how many are selected.
2. To look in an ORCID record as well, check **Also look in the ORCID record** and type the iD. If the author marked "This is me" has an ORCID iD, it is filled in and checked for you.
3. **What Check will send** shows exactly what leaves your computer: to Crossref, each checked manuscript's DOI and preprint DOI, the DOI of any published version Crossref names for it, and its title when no DOI gave the answer; to ORCID, the iD, to read that record's public works; and with each question PaperRoute's name, version, and web address. Nothing is sent before you start.
4. Choose **Check 3 Manuscripts** (the button counts what you checked). The panel says which manuscript it is checking. **Stop**, or **Esc**, ends the check at any moment and keeps what was found so far.
5. Go through the possible publications. Each line names the manuscript, the work that was found (its title, journal, date and DOI) and why PaperRoute thinks it is the same work: the manuscript's DOI now resolves to the article, its preprint links to a published version, or Crossref or the ORCID record lists a work with the same title. Under that, the line says exactly what Mark Published will change. With a line selected, **Review Match** opens the article's page in your browser, when the match has a DOI or a web address, and **Ignore** saves at once that this is not the same work, and later checks leave it out. A manuscript that could not be checked is listed under **Not checked** with the reason.
6. Check the matches you accept and choose **Mark 1 Published and Save the Library** (the button counts them). Each accepted manuscript moves to the Published shelf with the stage Published, gets a line in its history, takes the article's journal, and has its empty publication fields filled. A field that has a value keeps it, and recorded submissions and decisions are left as they are. PaperRoute saves your library once and says what it marked.

Every possible publication is saved with its manuscript when the check ends, before you choose anything. Those you leave unanswered wait on the [Deadlines](deadlines.md) page, under No date, where you can review, mark or ignore them later, and **Close** keeps them. A later check does not show a work it has found before.

If a manuscript changed while the results waited (it was published another way or deleted, or its match was answered on the Deadlines page), it is left as it is, and PaperRoute says how many were left. A value you typed in the meantime stays. If the library cannot be saved, nothing is changed, PaperRoute says why, and you can try again.

You can go to another page while a check runs. PaperRoute tells you when it has finished, and its results wait on Import & Export.

The command is dimmed, with the reason beside it, while **Work offline** is on, when Publication check is turned off in Settings, while PaperRoute is saving, and in a library you can only look at. Turning on Work offline during a check stops it and keeps what was found.

To check one manuscript, open its page and choose **Check for Publication...** in the More menu, the three dots at the top right. Import & Export opens with that manuscript listed first and alone checked, and when you close the panel its page comes back. If the page shows changes you have not saved, PaperRoute asks you to save or discard them first.

#### Fill Blanks from Crossref

For manuscripts that have a DOI, PaperRoute can look the published work up in Crossref, the public register of DOIs, and fill in what you left empty: the journal, publisher, publication date, volume, issue, pages, publication URL, abstract, and keywords. You see every change first, and a field that has a value is never changed.

1. Choose **Fill Blanks from Crossref...**. The panel opens on the page, in place of the list of commands. It lists the manuscripts with a DOI, and checks those with an empty journal, date, volume, pages, or abstract. A line under the list says how many manuscripts have no DOI, and names any whose DOI is not a valid one.
2. Check the manuscripts you want. **What Look Up will send** shows exactly what goes to Crossref: the DOIs, one at a time, each with PaperRoute's name, version, and web address. Nothing about you, and nothing else from your library, is sent, and nothing at all is sent before you start.
3. Choose **Look Up 3 Manuscripts** (the button counts what you checked). The panel says which manuscript it is looking up. **Stop**, or **Esc**, ends the lookup at any moment and keeps what was found so far.
4. Go through **Changes to make**. Each line names the manuscript, the field, that it is empty now, and the value from Crossref. Clear the ones you do not want. A manuscript that could not be looked up is listed under **Not looked up:** with the reason.
5. Choose **Fill 6 Fields and Save the Library**. PaperRoute fills the fields, saves your library once, and says how many it filled. **Cancel** changes nothing.

You can go to another page while a lookup runs. PaperRoute tells you when it has finished, and its results wait on Import & Export until you fill or cancel. If you gave a field a value in the meantime, your value stays, and PaperRoute says how many fields it left alone. If the library cannot be saved, nothing is changed, PaperRoute says why, and you can try again.

The command is dimmed, with the reason beside it, while **Work offline** is on, when DOI lookup (Crossref) is turned off in Settings, while PaperRoute is saving, and in a library you can only look at. Turning on Work offline during a lookup stops it. A DOI and the publication details cannot be typed on the manuscript page in this preview yet, so this works for manuscripts that have their DOI already.

With the keyboard, **Tab** reaches a list once: **Up**, **Down**, **Home** and **End** move along it, and **Space** checks or clears a line. **Enter** presses the main button, and **Esc** closes the panel.

### Backup Library

A backup is a ZIP of the complete library, including the files PaperRoute manages. It is the only format that keeps everything. To move to another computer with one, see [Your library and its files](library-files.md#move-to-another-computer).

1. Choose **Backup Library...**. If the manuscript page shows changes you have not saved, PaperRoute asks whether to save them first; choose **No** to back up the last saved version.
2. Choose where to save the backup. PaperRoute suggests a name such as `PaperRoute_Backup_2026-10-16_140509.zip`.
3. PaperRoute says "Backing up your library..." while it works, and then where the backup is.

A backup only reads your library, so you can back up any library that has manuscripts, including one you can only look at. **Backup Library...** is dimmed while PaperRoute is saving, and in a library with no manuscripts.

### Restore Backup

**Restore Backup...** replaces the current library with a backup, after showing what the backup contains.

1. Choose **Restore Backup...**. If the manuscript page shows changes you have not saved, PaperRoute asks whether to save them first; choose **No** to let the restore replace them.
2. Choose the backup. PaperRoute reads it and checks that it can be restored.
3. The confirmation shows where the backup came from, what it holds (manuscripts, submissions, editorial decisions, correspondence, managed files, archive entries and its expanded size), and how many manuscripts your library has now. If the backup has fewer manuscripts than your library, it says so.
4. Type **RESTORE** in the box and choose **Yes**. If the box holds anything else, the confirmation says so and stays open. **No** or **Esc** changes nothing.

Before anything is replaced, PaperRoute saves an emergency backup of your current library in the backups folder of its data folder; if it cannot, it restores nothing and says why. If your library has no manuscripts yet, that backup is a plain copy of the files it has (people and journals, saved citations, or only the documents in the `PaperRoute Library` folder), named "Before Restore" with the date and time, which Restore Backup does not take: to take a file back, close PaperRoute, open the ZIP and copy the file into the data folder (a document from its `files` folder goes back into the `PaperRoute Library` folder). If the restore fails while it replaces your library, PaperRoute puts your library back, names anything it could not put back, and says where that backup is; if it fails before that, nothing in your library was changed. When the restore is done, PaperRoute says how many manuscripts it restored and where the emergency backup is, and then restarts to open the restored library. If it cannot restart, close PaperRoute and start it again; until then, Backup Library and Restore Backup stay dimmed. In the example's own window, the restart opens a fresh example, as it always has.

If PaperRoute is saving when you confirm, the restore waits until the save has finished. A read-only snapshot cannot be restored over.

### Explore an Example Library

**Explore an Example Library...** opens a fictional research group's manuscripts in a separate window: desk rejections and rerouting, revisions, a publication, a preprint, and the File Drawer. Change anything there; your own library is never opened.
