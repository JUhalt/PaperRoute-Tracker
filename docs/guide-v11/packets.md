## Submission packets

A submission packet gathers the files you prepare for one submission, tied to the exact version of the manuscript they belong to. You make a packet, add its files (as copies kept in the PaperRoute Library, as links to files elsewhere, or as a note that a file exists), and open, edit or remove them later. You can check whether the files changed since you prepared them, and export the packet as one .zip to send or keep. Preparing a packet does not record a submission.

Open a manuscript and choose its **Readiness & Packets** section. The packets are in the **Submission Packets** card, under the checklist, the newest first; each row names the packet and its journal. Select one to read its version, journal, readiness profile, submission, revision round, number of files and notes, and to see its files.

### Make a packet

1. Choose **New Packet...**. The manuscript needs at least one version first: a packet always names the exact version being prepared.
2. Give it a **Packet name**, or keep "Submission packet", and choose the **Exact manuscript version**. The current version is chosen for you.
3. If you like, link a **Readiness profile**, and a **Real journal submission** with its **Revision round**. A round of 0 means none. The round is on only when a submission is chosen.
4. Choose **Create Packet**, or press **Enter**. **Cancel**, or **Esc**, makes nothing.

The packet's journal comes from the readiness profile, else from the submission, else from the manuscript's target journal. A profile and a submission of two different journals cannot be linked to one packet, and PaperRoute says so.

**Edit** opens the same fields for the selected packet, and so does a double-click on it. **Delete** removes the packet after asking; **No** is the default.

### Add files

Select the packet and choose **Add File...**:

- **File role** says what the file is: a manuscript, a title page, a cover letter, and so on.
- **Storage** says how PaperRoute keeps it. **Metadata only** records that the file exists. **Link external file** points to the file where it is. **Copy to PaperRoute Library** makes a separate copy when you save the manuscript.
- **Label** is the name shown in the list. If you leave it empty, the file's name is used, or the role's.
- **Browse...** chooses the file, once the storage is a link or a copy.

Or drop files on the file list. PaperRoute asks whether to copy them into the PaperRoute Library or to link them. They join the packet with the role Other; choose **Edit** to give each its role.

The files are listed by role, then by label, so a file moves in the list when you change either one. Each row says how the file is kept and what PaperRoute knows of it. **Managed (pending)** is a copy that the page's **Save** will make. **Missing** means no file was found at the recorded path.

**Edit** changes a file's role, label and notes. Its storage and the file itself stay as they were added; to use another file, add it. **Remove** takes the file out of the packet after asking. **Open** opens the file in the program your system uses for it.

### Check whether packet files changed

1. Select a file and choose **Record Fingerprint**. PaperRoute reads the file and records a SHA-256 fingerprint of its current contents. This is optional and never changes the file.
2. Later, choose **Check Files** to compare every file of the packet with its fingerprint. The line under the buttons counts what was found.
3. Read the status at the start of each file's row, and the selected file's details:

| Status | Meaning |
| --- | --- |
| No fingerprint | Nothing was recorded to compare the contents with. |
| Not checked | A fingerprint exists, but the contents have not been checked since you opened the page. |
| Unchanged | The contents matched the fingerprint at the last check. |
| Changed | The contents differed from the fingerprint at the last check. |
| Missing | No file was found at its recorded path. |
| Unavailable | PaperRoute could not read the file, for example because another program holds it or access was denied. |
| Metadata only | This entry has no file to compare. |

The results are what PaperRoute saw at the last check. Choose **Check Files** again after you edit or move a file. A check changes nothing in your library.

A long check or recording can be ended with **Stop**, which answers at once: nothing it had read so far is kept. The lists and the other editors wait while files are read. Leaving the page also stops it.

A recorded fingerprint waits for the page's **Save**, like every other change, and **Discard** drops it. For a file that has one, the button reads **Replace Fingerprint...** and asks first, because the earlier comparison point is lost when you save. To keep a record of the earlier file, leave it in its packet and add the new one as another file. A fingerprint shows that a file changed; it cannot bring the old contents back. Use a copy in the PaperRoute Library when PaperRoute should keep the file itself.

### Export a packet

1. Select the packet and choose **Export Packet...**. The **Export Submission Packet** panel opens in place of the packet's files and reads each file to show what the package will hold.
2. Choose what goes in, and change names or labels if you like.
3. Choose **Export...** and where to save the .zip. The panel then says how many files it exported and where the .zip is, and stays open. **Cancel**, or **Esc**, closes it.

The .zip holds:

- `files/`: the files you include, copied byte for byte;
- `manifest-sha256.txt`: a SHA-256 checksum for each file;
- `ro-crate-preview.html`: a summary page that opens in any browser;
- `ro-crate-metadata.json`: the same description as RO-Crate 1.3 metadata, which research tools and repositories can read.

For each file:

- **Include** chooses whether it goes in. Cover letters, responses to reviewers, files with the role Other, and files that changed since their fingerprint was recorded start unchecked; you can check any of them. A missing file, or one that can't be read, can't be included. An entry kept as metadata has no file, so the package lists it by role only. The **Notes** say why a file starts unchecked.
- **Name in package** and **Label** can be changed. Names are cleaned so that they work on any computer: characters such as `:` and `?` become `_`, and a second file with the same name becomes, for example, "Figure 1 (2).png".
- **Fingerprint** compares the file with its recorded fingerprint.
- **Hidden information** lists what is stored inside the file and travels with it, such as a document's author, the people behind its comments, or a photo's location. When PaperRoute can't look inside a file, the notes name it.

Files are copied exactly as they are; PaperRoute removes nothing from them. If a file you include holds hidden information, tick **I've checked the hidden information listed above** before you can export. To remove it, use the program that made the file, then add the cleaned file to the packet.

A packet with a blinded manuscript makes an anonymized package. It names no authors, and the manuscript with author details, the title page and the cover letter start unchecked. The notes warn when a name, a label or hidden information includes an author's family name, and a stronger warning appears when the blinded manuscript itself names a person.

**Package name** titles the summary page and suggests the .zip's file name. **Include authors** adds the authors' names, ORCID iDs and affiliations, and **Include the abstract and keywords** adds those. The package states no license.

The export runs on this computer. It sends nothing and changes nothing in your library. It uses the packet as the page showed it when you opened the panel, with changes you haven't saved yet. If a file changes or disappears before the .zip is finished, nothing is written: the panel says so and checks the files again. **Stop** ends an export at once and leaves no unfinished file; a .zip that was there before stays as it was. Saving the page closes the panel.

A recipient can check the files with `sha256sum -c manifest-sha256.txt` in the unzipped folder. The summary page explains how, on Windows too.

### Move between related records

- **View Packets**, over the checklist, shows the packets linked to the selected readiness profile.
- **Submission Packets...** in the **Versions** section shows the packets of the selected version.
- **View Submission Packets...** in the **Submissions** section shows the packets of the selected submission.

The card says which packets it is showing, and **Show all packets** shows the rest. A new packet starts with the version, profile or submission you came from.

Under a packet's details, **Exact Version**, **Readiness** and **Actual Submission** go to the records it is linked to. **Record Submission...** is for a packet that has no submission yet: it opens the new submission in the **Submissions** section with the packet's journal filled in, and **Add Submission** links the packet to it. **Cancel** there returns to the packet and records nothing.

A version, a submission or a readiness profile that a packet uses cannot be deleted. Link the packet to another one, or delete the packet, first.

### Saving

Everything you do here joins the manuscript's unsaved changes. Choose the page's **Save** to keep it, or **Discard** to drop it. Files are copied into the PaperRoute Library only by **Save**, so **Cancel**, **Discard** or a save that fails leaves no copy behind.

When you delete a packet or remove a file that has a copy in the PaperRoute Library, that copy moves to the library's **removed** folder after a successful save. If another record, of this manuscript or of another one, uses the same copy, PaperRoute says which one and keeps the file. A linked file is never moved or deleted, and neither is the original of a copied one.

If you choose **Save** while a packet or a file is typed but not kept, PaperRoute stops and asks you to keep or cancel it first. It also stops while files are being read or exported. One editor is open at a time: while a packet or a file is open for editing, or the export panel is open, the requirement notes, the editors of the **Submissions** section, and the revision deadline and journal shortlist editors of the **Overview** wait, and these wait for them.

In a library that is read only, or while PaperRoute is saving or doing other library work, the buttons that change a packet are off, and their tooltip says why. **Open** and the ways to other records stay on. **Check Files** and **Export Packet...** also work in a library that is read only, as they write nothing in it; they wait only while PaperRoute does other library work.
