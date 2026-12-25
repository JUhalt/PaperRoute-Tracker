## Authors & Affiliations

Keep the people you write with, and the institutions they belong to, once for every manuscript. Here you can see each person with their ORCID iD and how many manuscripts name them, add a person or an affiliation, change one, mark which person is you, and delete one that nothing uses. Each change is saved as you make it.

Open **Library** on the rail and choose the **Authors & Affiliations** tab. The view has two tabs of its own, **Authors** and **Affiliations**. Each time you open the view it begins on **Authors**, with nothing selected.

### The lists

**Authors** lists every reusable person by the name they are shown with, A to Z. The person marked as you has "• Me" after their name. Under each name are their ORCID iD (when they have one), the affiliations your manuscripts give them, and how many manuscripts name them.

**Affiliations** lists every institution by its full name (department, institution, then city, state or region, and country), A to Z. Under each one is how many manuscript authors are assigned it.

An empty list says how to begin.

### Add or change a person

Choose **Add Author**, or select a person and choose **Edit** (or double-click the person). The panel beside the list opens under **Add Author** or **Edit Author**, with the keyboard in its first box. The fields are, in order: **Given name**, **Middle name**, **Family name**, **Suffix**, **Display override**, **ORCID iD**, **Identity** (**This is me**), and **Notes**. Under them, the panel shows the person's affiliations; each manuscript chooses those in its own Authors section.

Choose **Save**, or press **Enter** in a one-line box, or **Ctrl+S** (**Command-S** on a Mac). PaperRoute checks, in this order:

1. that the person has a given name, a family name or a display override ("Enter a name or a display-name override.");
2. that an ORCID iD, when you type one, is valid with its checksum ("Enter a valid ORCID iD, including its checksum. Example: 0000-0002-1825-0097."). You can paste the iD with its orcid.org address; PaperRoute keeps the iD alone.

The problem is shown under its box, and the keyboard goes there. Only one person can be you: saving a person with **This is me** takes the mark from whoever had it.

The person you saved stays selected. The next time you open a manuscript, its Authors section shows the person as you saved them.

**Cancel**, or **Esc** in the panel, drops your changes. While the panel holds changes you have not saved, the list, the other tab, the Library's views and **Delete** wait. If you try to leave the page, PaperRoute stays and asks you to **Save** or **Discard** them first.

### Add or change an affiliation

On **Affiliations**, choose **Add Affiliation**, or select one and choose **Edit** (or double-click it). The fields are **Institution**, **Department**, **City**, **State / region**, **Country** and **Notes**. An affiliation needs an institution ("Please enter the institution or organization."). Saving works as it does for a person.

### Delete

Select a person or an affiliation and choose **Delete**. PaperRoute asks "Delete the reusable author '...'?" (or "...affiliation..."); **No** is the default and changes nothing.

A person that a manuscript names is not deleted, and PaperRoute says how many manuscripts name them: remove the person from those manuscripts first. An affiliation that a manuscript author is assigned is not deleted either: remove those assignments first.

### Saving

Each save says "Saved locally" and the time, as every save does. If the library could not be saved, PaperRoute says why and the lists stay as they are on disk; what you typed stays in the panel, so you can choose **Save** again.

In a library you can only look at, such as a read-only snapshot, the people and affiliations are listed and **Edit** shows their fields, but nothing can be changed, and the view says why. While PaperRoute is saving, the commands wait and say so.

### Read a person's public ORCID record

You can look at what a person has made public at ORCID and choose what PaperRoute keeps of it: their name, their affiliations, and their works as new manuscripts. PaperRoute only reads ORCID's public data. A lookup that succeeds shows that the iD exists; it does not show that the person owns it, and PaperRoute never writes to ORCID.

1. On **Authors**, select the person and choose **ORCID...**. The **ORCID Public Profile** panel opens beside the list, where the person's fields are shown, with the keyboard in the **ORCID iD** box. The box starts with the person's iD when they have one.
2. Type or paste the iD; you can paste it with its orcid.org address. The panel says what **Look Up** will send: the iD, with PaperRoute's name, version and web address, and nothing else from your library. An iD that is not valid is said under the box ("Enter a valid ORCID iD, such as 0000-0002-1825-0097."), and **Look Up** waits.
3. Choose **Look Up**. Nothing is sent before you do. While PaperRoute reads the record you can choose **Stop**, or press **Esc**: "The lookup was stopped. No ORCID changes have been applied."
4. Review what was found. Under **Profile** are **Apply public name**, **Apply credit/display name** and **Add public employment affiliations to reusable library**, each with what ORCID gave; a choice ORCID has nothing public for cannot be checked, and says so. Under **Works** is each public work, newest first, with its year, title and DOI. No work starts checked. **Select All** and **Select None** check and clear the works only. **Import selected works with a publication date as Published** starts checked: clear it to bring every checked work in as an Idea. A work without a date always comes in as an Idea. **Public profile details** shows the rest of what was found, and **Open Profile** opens the record's page at orcid.org in your browser.
5. Choose **Apply Selected**. PaperRoute keeps the iD on the person and the time it was checked, even with nothing checked, and applies what you checked: the name replaces the person's given and family names, the credit name becomes their display override, the affiliations not already in your library are added to it, and each checked work becomes a new manuscript with the person as its author. A work whose DOI or title is already in your library is skipped and counted.

The changes are saved at once, and PaperRoute says what it did: "ORCID changes applied. Affiliations added: 2. Works imported as Idea manuscripts: 1." When works were imported, PaperRoute first makes a copy of your library as it was, and says which folder the copy is in. Anything you did not check stays as it was.

**Back** returns to the iD box to look up another iD. **Cancel**, or **Esc**, closes the panel and applies nothing; the keyboard returns to **ORCID...**. While the panel is open, the list, the **Affiliations** tab, **Add Author**, **Edit** and **Delete** wait. You can open another page, or the Library's Manuscripts view: the panel is as you left it when you come back.

If the lookup fails, the panel says why and keeps the iD you typed, so you can choose **Look Up** again: for example "ORCID did not find a public record for that iD.", "PaperRoute couldn't reach ORCID. Check your internet connection, then try again.", or "ORCID didn't answer in time. Try again later." If the changes could not be saved, the panel says so, the person is as they were, and you can choose **Apply Selected** again. Works are saved first: if they were saved and the rest was not, the panel says that, the works stay in your library, and the next **Apply Selected** skips them as duplicates.

**ORCID...** waits until a person is selected, while **Add Author** is open, while the panel holds changes to a person you have not saved, in a library you can only look at, and while PaperRoute is saving. It is also off, and the view says why, while **Work offline** is on or **ORCID import** is turned off in **Settings > Online services**. Turning **Work offline** on during a lookup stops it. The public record needs no key and no sign-in.

**ORCID Works...** on the [Import & Export](import-export.md) page, and **ORCID works** on the welcome of an empty library, open this view: select the person, then choose **ORCID...**.
