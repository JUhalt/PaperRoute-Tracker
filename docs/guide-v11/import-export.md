## Import & Export

Choose **Import & Export** in the rail, or press **Ctrl+6** (**Command-6** on a Mac), to see every way of bringing work into PaperRoute or taking it out, and what each one keeps. The page has five sections:

- **Bring work in**: Import Spreadsheet, Import BibTeX / RIS, ORCID Works, Add Manuscript, and Get Import Template;
- **Take work out**: Export Library to Excel, as BibTeX, or as RIS, and Publication & CV Export;
- **Keep records current**: Check for Publications and Fill Blanks from Crossref;
- **Learn and teach**: Explore an Example Library (not shown in the example's own window); and
- **Keep it safe**: Backup Library and Restore Backup.

Beside each command, the page says what it does and what it keeps. In this preview, a command that is still being built is shown in its place, dimmed, with the issue that builds it.

### Backup Library

A backup is a ZIP of the complete library, including the files PaperRoute manages. It is the only format that keeps everything.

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
