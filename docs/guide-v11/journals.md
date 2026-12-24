## Journals

The Journals page keeps the journals you submit to, once, for every manuscript: their names, publishers, ISSNs, links and notes, the readiness checklist each journal asks for, and the facts and metrics you keep about it. PaperRoute stores links only, never publisher passwords or credentials. Open it from **Journals** on the rail.

Each visit begins the same way: every journal, an empty search, and none selected.

### The list

The list shows your favourites first (marked ★), then your watch list (marked [Watch list]), then every other journal by name. Under each name is its publisher. The line under the page's title says how many journals the library holds.

Type in the **Search journals** box at the top right to show only the journals whose name, publisher or ISSN contains what you typed. The list changes as you type. When nothing matches, the list says so. The Overview's journal chooser on the manuscript page lists and searches journals the same way.

### See and change a journal

Select a journal to show its fields in the panel at the right, under **Edit Journal**. The panel's first line says how many manuscripts target the journal and sums up your own submissions to it.

The fields are, in order: **Journal name**, **Publisher**, **ISSNs**, **Homepage URL**, **Aims and scope**, **Author instructions**, **Editorial board**, **Submission portal**, **List status** (**Favorite** and **Watch list**), and **Notes**.

Change what you need and choose **Save**, or press **Enter** in a one-line box, or **Ctrl+S** (**Command-S** on a Mac). Each journal is saved on its own. PaperRoute checks, in this order:

1. that the journal has a name ("Enter a journal name.");
2. that each ISSN is valid (eight characters, such as 1932-6203, the last one can be X), and that there are at most four;
3. that each of the five links is empty or a full http:// or https:// address.

The first problem found is shown under its box, and the keyboard goes there. Nothing is saved until every check passes. A name another journal already has is allowed, as it always has been.

When you change a journal's ISSNs, PaperRoute forgets the OpenAlex and DOAJ records it had found for the old ones. The journal's submission checklist and saved facts are kept.

**Cancel** drops your changes. **Esc** in the panel closes a new journal you have entered nothing in; if there are changes, PaperRoute asks you to **Save** or **Discard** them first. While a save runs, the panel waits for it to end. While the panel holds changes you have not saved, the list, the search, **Add Journal** and **Delete** wait. If you try to leave the page, PaperRoute stays and asks you to **Save** or **Discard** them first.

### The readiness checklist

Under a journal's fields, **Readiness Checklist** lets you build the list of things the journal asks for, such as a cover letter or a data availability statement, once for every manuscript you send there. New manuscript readiness profiles copy these requirements as snapshots, so changing the list later does not rewrite earlier preparations.

Each requirement is one row: **Required** or **Optional**, its category (**General** when it has none), its title, and its instructions under it ("No additional instructions." when there are none). A requirement that began as an AI suggestion says so, and says where it came from.

- **Add Requirement** opens a new row at the end with the keyboard in **Requirement title**. Fill in **Requirement title**, **Category**, **Instructions / details**, and **Importance** (**Required (otherwise optional)**, checked at first), then press **Enter** or choose **Keep**. A requirement needs a title: PaperRoute says "Enter a short requirement title, such as Anonymous manuscript or Cover letter."
- **Edit** opens a requirement's row. **Enter** or **Keep** keeps what you typed; **Esc** or **Cancel** drops it.
- **Remove** asks "Remove '...' from this reusable journal template?"; **No** is the default and changes nothing. Manuscript readiness profiles keep their saved snapshot of the requirement.
- **↑** and **↓** move a requirement up or down the list.

The rows are part of the journal: **Save** writes them with its fields, in the order shown, and **Cancel** drops every change. If a row is still open when you save, PaperRoute keeps it first, as **Enter** would; a requirement with no title stops the save there.

### Facts and metrics

Under the checklist, **Facts and Metrics** shows what PaperRoute knows about the journal, each fact with where it came from:

- **From open indexes**: facts looked up in DOAJ and OpenAlex, with the date they were checked;
- **Entered by you**: metrics you looked up yourself, such as the Journal Impact Factor or CiteScore, with their year.

Each row gives the **Fact**, its **Value**, its **Source**, and its **Year or checked** date. Hover over a metric's name to read what it measures; a screen reader reads the same description. A value shown as a link opens the page it came from in your browser, and hovering over it shows the address. The lines under the list say where the facts came from, and mark facts checked over a year ago as possibly out of date.

- **Add Metric** opens a new row. Choose the **Metric**; its definition and a **Where it's published** link appear under it, and **Source** fills in with where it is usually published unless you typed your own. Enter the **Value** exactly as its publisher reports it, the **Year** (last year at first; from 1900 to next year), and, if you like, **Where you found it**. For **Other metric**, also give its **Name**. **Keep** stays off until the metric has a value and a source; **Enter** keeps it, **Esc** drops it (while the **Metric** list is open, **Esc** only closes the list). A link that is not a full http:// or https:// address is refused with "Where you found it must be a valid http:// or https:// address."
- **Edit** opens a metric you entered; looked-up facts are not edited.
- **Remove** takes any fact off. A looked-up fact comes back with the next look-up.

Like the checklist, the facts are saved with the journal's **Save**. PaperRoute never combines metrics into one score; **About journal metrics (DORA)** explains why. Looking a journal up in DOAJ and OpenAlex (**Look Up Facts...**) comes with the online features in a later Preview.

### Add a journal

Choose **Add Journal**. The panel opens empty under **Add Journal**, with the keyboard in **Journal name**. Fill in what you know and choose **Save**. The new journal is selected in the list.

### Delete a journal

Select the journal and choose **Delete**, or press **Delete** in the list. PaperRoute asks "Delete the reusable journal '...'?"; **No** is the default and changes nothing.

A journal that a manuscript targets, or that a submission went to, is not deleted. PaperRoute says so; remove those links first.

### Open a journal's links

**Open Homepage** and **Open Portal** open the selected journal's saved homepage and submission portal in your browser. When a journal has no such address saved, the button is dimmed and its tooltip says why. If your system does not open the link, the page says "PaperRoute could not open the link."

At the top of the panel, the page also shows the other links the selected journal has: **Open aims and scope**, **Open author instructions**, **Open editorial board**, and **Open sharing policy (Open Policy Finder)**. The last one appears when the journal has an ISSN: it opens the journal's page on Open Policy Finder, or a search for its ISSN there. PaperRoute only opens these pages in your browser; it looks nothing up itself.

### Saving

Each save says "Saved locally" and the time, as every save does. If the library could not be saved, PaperRoute says why, and the journal list stays as it was on disk; your typing stays in the panel, so you can try again.

In a library you can only look at, such as a read-only snapshot, the journals are listed and shown but cannot be changed, and the page says why. While PaperRoute is saving, the page waits.

### From a manuscript

On a manuscript's Overview, the journal chooser has **Go to Journals**, which opens this page. If the manuscript has changes you have not saved, PaperRoute asks about them first.
