## Your library and its files

PaperRoute keeps your library on this computer, in the same form on Windows, Linux and macOS. This topic says where it is, which copies PaperRoute makes by itself, and how to move to another computer.

### Where it is

| | Your library | PaperRoute's copies of your files |
| --- | --- | --- |
| Windows | `%LocalAppData%\PaperRoute\` | `Documents\PaperRoute Library\` |
| Linux | `~/.local/share/PaperRoute/` | `PaperRoute Library` in your Documents folder |
| Mac | `~/Library/Application Support/PaperRoute/` | `~/Documents/PaperRoute Library/` |

**Settings > General > Diagnostics** shows these folders, and its **Open Data Folder** opens the `data` folder in the first of them. There, `manuscripts.json` holds your manuscripts, and `authors.json` your people, affiliations and journals. Leave both to PaperRoute: do not edit them, and do not keep them in a folder that is synced between computers.

### The copies PaperRoute makes

- **The previous save.** Each save keeps the one before it, as `manuscripts.bak` and `authors.bak`. If PaperRoute cannot read a file when it starts, it opens this copy instead and says so. The file it could not read is kept in the `recovery` folder of the `data` folder, with `corrupt` in its name.
- **Before a new version's first save.** Each 1.1 version makes one backup of your library before it saves to it for the first time. Its name starts with "Before PaperRoute".
- **Before a restore.** **Restore Backup...** first makes a backup of the library it replaces, and so does **Restore From Backup...** in the window that says PaperRoute could not start (see [When something goes wrong](troubleshooting.md)). Its name starts with `PaperRoute_PreRestore`.
- **Before an import.** An import of a spreadsheet, of a BibTeX or RIS file, or of works from ORCID, first copies both files; the copies' names start with `manuscripts_pre-import_` and `authors_pre-import_`, followed by the date and time. To undo an import, close PaperRoute, put the two copies in the `data` folder in place of `manuscripts.json` and `authors.json`, under those names, and start PaperRoute again. Whatever you saved after the import is undone with it.

The last three are in the `backups` folder of the `data` folder. They are on the same disk as your library, so they do not help if the disk fails: choose **Backup Library...** now and then, and keep that ZIP somewhere else.

### Files you removed

When you delete a manuscript, a version or a packet file and save, PaperRoute does not delete its own copy of the file. It moves the copy to the `removed` folder in `PaperRoute Library`, under the day's date. Nothing empties that folder, and backups leave it out. To use such a file again, add it to a manuscript as you would any other file. To free the space, delete what you no longer need there.

### Move to another computer

The other computer may run another system: a backup made on Windows opens on Linux and on a Mac, and the other way round.

1. On the old computer, choose **Import & Export > Backup Library...**, and copy the ZIP to the new one.
2. [Install PaperRoute](installing.md) on the new computer and open it.
3. Choose **Import & Export > Restore Backup...** and pick the ZIP.
4. Check that your manuscripts are there, and open a file or two, before you remove PaperRoute from the old computer.

Two things do not travel in a backup:

- your settings and any keys, so choose and add those again;
- files that are linked and not copied into the PaperRoute Library. The backup remembers where they were on the old computer. Copy them yourself and choose them again.
