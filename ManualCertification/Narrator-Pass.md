# Narrator pass

The scripted screen-reader check for a release (#139), run once during certification and recorded on the certification issue (for 1.0, #313). The automated tests already prove names, Esc, live regions, default actions, focus events, and the shortcut list; this pass checks what Narrator actually says. It names the windows of PaperRoute 1.0.x; for 1.1, the screen-reader lines are V18, V19, L14 and M14 of [its checklist](v1.1-Certification-Checklist.md). Each item names the issue or pull request that asked for it.

## Before you start

- [ ] The installed build, on the standing certification fixture (never your own library), at 100% or 125%, in Light.
- [ ] Windows' **Animation effects** on (**Settings > Accessibility > Visual effects**), so page switches fade (#142).
- [ ] Narrator on (**Ctrl+Win+Enter**), with its default voice and verbosity. The Narrator key is **Caps Lock** or **Insert**.
- [ ] Note the date, the PaperRoute version, the Windows build, and the Narrator version (Narrator settings).
- [ ] Run this after the certification's last collector report (for 1.0, E2.7 of the checklist): the status-line items below add, move and delete a manuscript of their own, `ZZZ-CERT-v1.0-Narrator`. Its `ZZZ-CERT-` name keeps the collector from rejecting the library, but the collector would report it as a fifth fixture manuscript, so a report taken after it would not compare with one taken before.

## For every page and window below

- [ ] **Tab** through every control once. Each one Narrator reaches says its name and its role; no field is read as just "edit", "list", or "combo box", and none takes the name of a hint, a count, or a link (#137).
- [ ] A button that shows a symbol (**⋯**, **«**, **»**) is read by what it does.
- [ ] A **?** help button is read as "Help: " and what it helps with (a field's label, or the button or badge beside it), and **Narrator+Enter** on it shows its help.
- [ ] Record what Narrator said for anything that was wrong, word for word.

## The six pages

- [ ] **Board** (**Ctrl+1**): **Tab** reaches each card in turn: its title, read by name, then its **⋯** button, then **View route**. **Enter** or **Space** on a title opens that manuscript (#192). A Needs Attention chip is read as a button, and **Narrator+Enter** applies it. Then press **Ctrl+F**: Narrator lands on the search box by name.
- [ ] **Opening a page from the Board** (#213, PR #220): **Enter** on a card's title opens the manuscript, and Narrator reads the page's **Overview** tab, not the Board's search box. **Alt+Left** returns to the Board and Narrator reads that card's title. From the search box, **Ctrl+2** reads the Library's filter box, and **Alt+Left** reads the search box again. On each way back, Narrator says nothing of **Collapse navigation**: since #276 the keyboard goes straight from the page left to the Board's control (`KeyboardAccessTests` pins a single focus change, and every focus event of a switch, with fades on and off). If Narrator announces it, record its words on #213 and #276.
- [ ] **Page fades** (#142, PR #220, #276): with Animation effects on, switch between the pages with **Ctrl+1** to **Ctrl+6**, **Alt+Left** and **Alt+Right**. Narrator reads only the page arrived at and its focused control, once the fade has ended. Nothing new is announced during a fade: no unnamed window or pane, and the keyboard never lands on the fade. With fades on, as with them off: **Ctrl+3** reads the journal selected in the Journals list; **Alt+Left** back to a card reads its title; **Ctrl+F** on a manuscript opened from a card's title reads the search box; **Enter** on a Library row reads **Overview**, and **Alt+Left** reads the Library's filter box. **Tab** during a fade reads only the control Tab moved to, and **Ctrl+3** then **Ctrl+4** within a fade reads only the Deadlines filter box. On a manuscript with unsaved changes, **Tab** to **Discard** and press **Space**: Narrator reads **Overview**; record whether it says anything of Collapse navigation first (the page reloads hidden, and the keyboard waits there).
- [ ] **Library** (**Ctrl+2**): the table and its filter box are named; **Enter** on a row opens it. On Authors & Affiliations, both lists are named.
- [ ] **Journals** (**Ctrl+3**): the journal list is read as "Journals", not as its count.
- [ ] **Deadlines** (**Ctrl+4**), a drawn list (PR #195): each heading and each item is read in order; **Up** and **Down** move between items and each is read; a filter chip is pressed with **Narrator+Enter**; **Narrator+Enter** on a row's button and on the **Done** line's **Show** presses it.
- [ ] **Insights** (**Ctrl+5**): each table is named. In the route chart (#193, PR #238), **Tab** onto it, then **Up** and **Down**: each route is read once, by its title, brief and summary, as the selection lands on it, and nothing is read past either end; **Enter** opens the selected route, and a click on a route is read once, as that route. The chart raises focus events only: record whether Narrator also wants it to say the route is selected. A route has no default action, so Narrator's own "do default action" on it does nothing: record whether that is a problem.
- [ ] **Import & Export** (**Ctrl+6**), drawn around its buttons (PR #195): every button is read by what it does, and Narrator's scan mode reads each heading, then each button and its description, in order.

## The manuscript page

- [ ] **Journal shortlist**, a drawn list (PR #215), on `ZZZ-CERT-v0.9.2-04 Draft with a shortlist`: on the Overview, **Tab** reaches each shortlisted journal's **Edit...** and **⋯** in turn, read as "Edit <journal>" and "More actions for <journal>". Narrator's scan mode reads each journal's name, status, details, facts and evidence in order. **Enter** or **Space** on **⋯**, or the context-menu key, opens that journal's menu. After **Make Target Journal** on another journal, Narrator hears the change.

## The five most-used windows

- [ ] **Add Manuscript**: each field by its label; **Esc** closes it without adding.
- [ ] **Add Submission**: "Journal manuscript ID" and its "Help: Journal manuscript ID"; the Submitted and Follow-up date pickers by name; **Esc** closes it.
- [ ] **Add Decision**: the Decision date and Revision deadline pickers by name; **Esc** closes it.
- [ ] **Route View** (#136): **Tab** reads "Open in Manuscript: <waypoint>, <date>" for each waypoint in route order; **Enter** opens that waypoint in the manuscript page.
- [ ] **Settings > Preferences**: each number box and list by its label; **Esc** closes it without saving.

## Announcements

- [ ] On a manuscript page, change a field and press **Ctrl+S**: Narrator reads "Saved locally" from the status line without moving focus (#139).
- [ ] **What just happened** (#225, PR #236), each read from the status line without moving focus: add a manuscript named `ZZZ-CERT-v1.0-Narrator` ('Added "ZZZ-CERT-v1.0-Narrator".'); move it to the File Drawer ('Moved "…" to the File Drawer.'); restore it ('Restored "…" to the Pipeline.'); delete it, typing DELETE ('Deleted "…".').
- [ ] In **Check for Publications**, check one fixture manuscript (this sends its title to Crossref): the progress line is read as it changes; **Esc** stops the check and the window stays open.
- [ ] **Shortcuts in tips** (#240, PR #247): point at **Save** on a manuscript page with unsaved changes, and reach the Board's search box with **Tab** and with **Alt+Left** (from the Library, as above). Narrator reads the shortcut in the name, "Save manuscript (Ctrl+S)" and "Search the board (Ctrl+F)", and once more when the tip opens, as it does for the rail's "Board (Ctrl+1)". Record its words.
- [ ] **The author just added** (#242, PR #247), optional: in the Library's **Authors & Affiliations**, add an author. Focus does not move when the dialog closes, so nothing new is announced then; press **Shift+Tab** to the list, and Narrator reads the new author's name with it.

## Record

Post on the certification issue: the date, the versions noted above, each checked item, and for anything that failed, the window, the control, and what Narrator said. Post the **Collapse navigation** answer on #213 as well, and the route chart's two answers (selection, default action) where #238 can find them, on #147.
