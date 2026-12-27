## Settings

Choose **Settings** at the foot of the rail to change how PaperRoute looks and works. Settings is a page with four tabs:

- **General**: appearance, the File Drawer suggestion, updates, and Backup and Restore;
- **Attention & reminders**: the Needs Attention thresholds and startup reminders;
- **Online services**: Work offline, each online service, and the optional OpenAlex key; and
- **AI assistant**: the optional assistant, its keys, and **Test Connection**.

To go straight to **Online services**, choose **Online** above **Settings** in the rail, then **Online Services...**.

On a Mac, **Settings...** in the **PaperRoute Tracker** menu, or **Command-Comma (,)**, opens the page too, and **About PaperRoute Tracker** in that menu opens it at **About PaperRoute**.

To move between tabs, click a tab, press **Ctrl+Tab** for the next tab or **Ctrl+Shift+Tab** for the one before, or hold **Alt** (**Option** on a Mac) and press the tab's underlined letter: **G**eneral, **A**ttention & reminders, **O**nline services, A**I** assistant. In the row of tabs, the arrow keys move from tab to tab as well.

One **Save** at the foot of the page saves every tab at once; **Ctrl+S** (**Command-S** on a Mac) saves too. **Cancel** drops your changes and returns to the page you came from. If you try to leave Settings any other way, from the rail or with **Back**, while changes are not saved, Settings stays open and the notice under the page offers **Save** and **Discard**; choose one, then go where you were going.

A number typed above or below a box's range is brought into the range. If a box holds something PaperRoute can't save, such as a box left empty, Save selects that box's tab, says what to enter beside the box, and saves nothing until you correct it.

### General

**Appearance**: choose **Follow Windows** (**Follow the system** on macOS and Linux), **Light**, or **Dark**. The new appearance shows as soon as you choose **Save**; there is no need to restart PaperRoute. For contrast themes and larger text, see **Contrast themes and text size**, below.

**File Drawer**: **Suggest the File Drawer after** a number of rejections, from 1 to 20 (3 at first). Once a manuscript has been rejected that many times, PaperRoute suggests the File Drawer; it never moves a manuscript there by itself.

**Updates**:

- **Update channel**: **Stable**, or **Preview** to receive preview releases. On a computer where PaperRoute has never saved its settings, a Preview starts on **Preview** and a release on **Stable**; a channel already saved, 1.0.x's included, is kept. See **Updates** on the Installing page.
- **Automatic checks**: **Check for updates when PaperRoute starts**, on at first.
- **Check for Updates** checks now, on the channel you last saved, and the line under it says what it found. If you change the channel, choose **Save** first. See **When an update is ready**, below.

**About PaperRoute** and **Diagnostics** come next. Each is a line with a **Show** button that opens it (and **Hide** to close it again); neither is saved with **Save**.

- **About PaperRoute** shows the version, the licence and a short description. **Copy Version Info** copies the version, the .NET version and your system's name and version, to paste into a bug report.
- **Diagnostics** shows a report of safe technical facts for troubleshooting: the version, the update channel, the online services turned off, whether keys are added (never the keys themselves), the storage version, your system, PaperRoute's folders, and the time and file name of the last error report. It holds no manuscript titles, notes, reviewer comments or document contents, and your user name, your computer's name and your home folder are replaced by `<user>`, `<computer>` and `<home>`. **Copy Report** copies it, **Save Report...** saves it as a text file where you choose, and **Open Data Folder** opens the folder that holds your library's data.

A line by the buttons says what the last one did, or why it could not.

**Keep it safe** closes the General tab, under About and Diagnostics; scroll down to it if the window does not show it. Its **Backup Library...** and **Restore Backup...** are the same commands as on the **Import & Export** page, with the same questions and the same confirmation (see **Backup Library** and **Restore Backup** there). Each is dimmed when it cannot run, and a line under the buttons says why. A restore restarts PaperRoute, so while changes on this page are not saved, **Restore Backup...** does not start: the notice under the page offers **Save** and **Discard**; choose one, then choose **Restore Backup...** again.

### Contrast themes and text size

**On Windows**, PaperRoute follows the contrast themes (**Settings > Accessibility > Contrast themes** in Windows). While one is on, PaperRoute uses the theme's colors in place of its own Light or Dark, and stages and tags are told apart by their words and outlines, not by color. Turn a theme on or off, or change to another, while PaperRoute is open: there is no need to restart it. Your choice under **Appearance** comes back when the theme goes off.

**On a Mac**, turn on **Increase contrast** (**System Settings > Accessibility > Display**) and PaperRoute shows its high contrast colors, dark in Dark and light in Light. If you chose **Light** or **Dark** under **Appearance**, your choice decides which. After you turn **Increase contrast** on or off, the change shows when you go back to the PaperRoute window.

**On Linux**, PaperRoute keeps its own colors, and the high contrast setting of the desktop changes nothing in it. Choose **Light** or **Dark** under **Appearance**, whichever you read best.

**Text size** differs too, and PaperRoute has no text size of its own:

- On Windows and macOS, the system's text size changes nothing in PaperRoute. To make PaperRoute larger, make everything on the screen larger: on Windows, raise **Scale** in the display settings; on a Mac, choose a larger size in the **Displays** settings.
- On Ubuntu, a larger text size makes everything in PaperRoute larger, the buttons as well as the words.

### When an update is ready

When a check finds a newer version on your channel, a notice opens at the bottom of the window: **A new PaperRoute update is ready**, with your version, the new one and the channel. It stays while you work, and nothing is downloaded until you choose:

- **What's new** shows what changed. From there, **Download & Restart** goes on, and **Close** leaves the notice where it was.
- **Download & Restart** first asks about changes you have not saved. Then it downloads the update, with the progress in the same notice, installs it and starts PaperRoute again. You cannot use the window while it downloads.
- **Later** puts the notice away until the next check.

If the update cannot be finished, the notice says why, and **Dismiss** closes it. You go on with the version you have.

The check at the start is silent when there is nothing new or when it cannot reach GitHub. **Check for Updates** always gives an answer.

### Attention & reminders

**Needs Attention** sets when the Board flags a manuscript:

- **Flag a long review after** a number of days under review, from 1 to 730 (90 at first);
- **Warn about revision deadlines** a number of days early, from 1 to 180 (14 at first); and
- **Treat a rejection as recent for** a number of days, from 1 to 365 (30 at first).

**Reminders & Windows Notifications** (on Linux and macOS, **Reminders**):

- **Show a Windows reminder notification when PaperRoute starts** (on Linux and macOS, **Show a reminder notice when PaperRoute starts**), off at first; and
- **Include upcoming reminders** a number of days ahead, from 0 to 30 (3 at first).

With the first box checked, PaperRoute shows a notice in its own window when it starts and something is due, at most once a day. On Windows, a Windows notification says the same. On Linux and macOS there is no system notification, only the notice in the window. See **The reminder when PaperRoute starts** in [Deadlines](deadlines.md#the-reminder-when-paperroute-starts). The Deadlines page shows everything whether this is on or off.

<!-- == Online services and AI assistant (#435, build 20, SETTINGSONLINE) == -->

### Online services

You can work without the internet at all, choose which online services PaperRoute may use, and add an OpenAlex key of your own. The update check at startup is the only request PaperRoute makes by itself; every other service is used only when you choose its command.

- To stop every online service, update checks included, check **Work offline** and choose **Save**. The rail then shows **Working offline**. The services' own switches are dimmed and keep their choices for when you turn it off. **Work Offline** on the rail's **Online** button is the same setting; it takes effect at once, and this tab follows it.
- To turn off one service, clear its check box and choose **Save**. Before you decide, choose **What it sends** beside its name to read what it contacts, what it sends, and when; **Hide** closes the lines again. With the update check turned off, or while Work offline is on, **Check for updates when PaperRoute starts** on the General tab is dimmed.
- The AI assistant's two services are listed with what they send, but have no check box here: you turn the assistant on under **AI assistant**.

A service added in a later version starts on and appears here, with what it sends. If PaperRoute can't read its settings file, it works offline and a line above the tabs says so, until you review your choices and choose **Save**.

The table at the end of this part, **What PaperRoute sends, and when**, puts all the services side by side.

**OpenAlex key** (optional): a free key raises OpenAlex's daily allowance.

1. Choose **Add Key...**. A panel opens under the button; its link opens the page at openalex.org where you copy your key.
2. Paste the key. It shows as dots; check **Show** to read it while the panel is open. If the text can't be a key, such as two words, the panel says so and **Add Key** stays dimmed.
3. Choose **Add Key**, or press **Enter**. The line beside the button now says **Will be added when you save**. **Cancel** or **Escape** closes the panel without adding anything. If you choose **Save** with a key still in the box, Save adds it too; if the text can't be added, Save selects the box and saves nothing.
4. Choose **Save**. The line says **Added**.

**Replace Key...** and **Remove Key** work the same way and also wait for **Save**; **Cancel** at the foot of the page, or **Discard**, drops the change. Once added, a key is never shown again.

PaperRoute keeps each key encrypted on this computer: for your Windows account on Windows, and with a key held in your login keychain on a Mac or in your desktop's keyring on Linux. If the key can't be kept, for instance because the keyring is locked, PaperRoute says so and saves the rest of your settings; the key still waits, so you can choose **Save** again once the keyring is unlocked. A key is never written to the settings file, your library, backups, exports, or Diagnostics. After moving to another computer, add your keys again.

#### What PaperRoute sends, and when

| Service | Contacts | Sends | When |
| --- | --- | --- | --- |
| Update check | api.github.com, github.com, objects.githubusercontent.com, release-assets.githubusercontent.com | Nothing about you or your library; it reads the list of PaperRoute releases. | At startup, if automatic checks are on, and Check for Updates. |
| DOI lookup (Crossref) | api.crossref.org | A DOI. | DOI & Crossref Metadata on a manuscript page, and Fill Blanks from Crossref. |
| Publication check | api.crossref.org, orcid.org, pub.orcid.org | The DOIs and titles of the manuscripts you check, and your ORCID iD if you include it. | Check for Publications. |
| ORCID import | orcid.org, pub.orcid.org | An ORCID iD. | ORCID... in Library > Authors & Affiliations. |
| Journal facts (DOAJ and OpenAlex) | doaj.org, api.openalex.org | A journal's ISSNs, or a name you type to find a journal and the id of the one you pick. | Look Up Facts... on the Journals page. |
| Find journals (OpenAlex) | api.openalex.org | The keywords you review, a start date, and the ids of the journals found. | Find Journals... on a manuscript's journal shortlist. |
| Your citations (ORCID and OpenAlex) | pub.orcid.org, api.openalex.org | Your ORCID iD to ORCID, and the DOIs of your works to OpenAlex; your iD to OpenAlex only if you choose. | Update from OpenAlex... on Insights > Your Citations. |
| AI assistant: Claude (Anthropic) | api.anthropic.com | Only what an AI assistant window shows you before sending: a decision letter you paste; a journal's author instructions you paste, with the article type you enter; one reviewer comment with its reviewer label and your planned action; or a manuscript's title, abstract, keywords, type of work, and target journal with its Journal Library facts. Test Connection in Settings sends only the key, if you added one, to list the models and check the one you chose. | Read Decision Letter..., Add from Letter..., Read Author Instructions..., Suggest a Starting Point..., Draft Cover Letter..., and Test Connection, after you turn on the AI assistant in Settings. |
| AI assistant: another server or a model on this computer | The address you set in Settings: http only on this computer, https elsewhere | Only what an AI assistant window shows you before sending: a decision letter you paste; a journal's author instructions you paste, with the article type you enter; one reviewer comment with its reviewer label and your planned action; or a manuscript's title, abstract, keywords, type of work, and target journal with its Journal Library facts. Test Connection in Settings sends only the key, if you added one, to list the models and check the one you chose. | Read Decision Letter..., Add from Letter..., Read Author Instructions..., Suggest a Starting Point..., Draft Cover Letter..., and Test Connection, after you turn on the AI assistant in Settings. |

The two AI assistant rows apply only once you turn the assistant on. Each request also gives PaperRoute's name, version and web address. A key you added goes only to the service it belongs to. PaperRoute sends nothing beyond this: it never sends your files or your library as a whole. As with any visit to a web address, the service can see your internet address.

A link you choose to open, such as a journal's homepage, opens in your web browser. That is your browser's visit and not a request of PaperRoute's, so **Work offline** does not stop it.

The [privacy policy](https://github.com/JUhalt/PaperRoute-Tracker/blob/master/PRIVACY.md) says what PaperRoute keeps on your computer, and links to each service's own policy.

### AI assistant

You can turn on the optional AI assistant, choose where it runs, add its key, and test the connection before you save. It is off until you turn it on. [AI assistant](assistant.md) says what its commands do and what they send. PaperRoute 1.0 uses the same settings.

1. Check **Turn on the AI assistant**. The line under it says what that means: each window shows what it will send before sending, and nothing changes until you accept a suggestion.
2. Choose where it runs:
   - **Claude (Anthropic), with your own key.** Type a **Model**, or pick one from the list beside the box, then choose **Add Claude Key...** and paste your key in the panel, as for the OpenAlex key. **Get a key from Anthropic** opens the page that gives one. Anthropic charges your account for what the assistant uses.
   - **Another server, or a model on this computer (OpenAI-compatible).** Enter its **Address**, such as `http://localhost:11434/v1`, and its **Model**, such as `llama3.1`. The line under the address says whether anything leaves this computer. http works only for a server on this computer; use https for a server elsewhere. The **Server key** is optional and is sent only to the address you added it for: if you change the address, **Save** removes the key.
3. To check the setup before saving, choose **Test Connection**. The line under the button says what a test sends, which is never your text, and the line under that says what it found: whether the key was accepted, and whether the service has your model. For Claude it also fills the list of models with the ones your account can use. A test saves nothing.
4. Choose **Save**. If the assistant is on but its address or model is missing or can't be used, Save selects this tab, says what to enter, and saves nothing.

While Work offline is on, the assistant can't be used and **Test Connection** is dimmed, a model on this computer included. You can still change the setup.

**Forget Don't Ask Again Choices** makes PaperRoute ask again before each feature sends to a service elsewhere. The line under it says how many choices are saved. It takes effect when you choose **Save**.

The last two tabs each have a link that opens their part of this topic beside the page: **What PaperRoute sends, and when** on **Online services**, and **What the AI assistant sends** on **AI assistant**.

In a read-only snapshot, both tabs say that nothing changed here is saved, and keys can't be added or removed.
