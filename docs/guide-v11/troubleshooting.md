## When something goes wrong

PaperRoute is built to stop before it harms your library. This topic says what its warnings mean and what to do.

### The computer warns when you first open PaperRoute

PaperRoute is not code-signed, so Windows and macOS warn the first time. [Installing](installing.md) says what each one shows and how to open PaperRoute anyway. It also says what to do when nothing happens on Linux.

### PaperRoute could not start

A window names the file it could not read. Your files are still there, and PaperRoute changes none of them until you choose. It offers only what can help:

- **Use the Previous Save** opens your library as it was one save earlier. What you changed in the last save is not in it.
- **Restore From Backup...** opens a backup you choose, after showing when the backup was made and what it holds.
- **Copy Details** copies what a bug report needs, and **Open Data Folder** opens the folder with your library.

**Enter** and **Esc** choose **Close**, which changes nothing. You can also hold **Alt** (**Option** on a Mac) and press a button's underlined letter: **U**, **R**, **D** and **F** for the four above, **G** for the link to this guide, and **C** for **Close** (**O** once it reads **Open PaperRoute**).

After either of the first two, the window says what it did and **Close** reads **Open PaperRoute**: choose it to go on with the library that is now in place. The file that could not be read is kept. The previous save keeps it in the `recovery` folder of the `data` folder, with `corrupt` in its name. A restore keeps the files it replaced as a ZIP in the `backups` folder there, with a name that starts with `PaperRoute_PreRestore`. If a backup cannot be used, the window says so and your files stay as they were.

If the previous save can be read, PaperRoute often opens it by itself, with no window. A notice at the bottom of the main window then says so, and says where the file it could not read was kept. It stays until you choose **Dismiss**. Check your most recent changes before you go on: what you changed in the last save is not there.

If the window says that another program is using a library file, nothing is damaged. Close that program, then start PaperRoute again. A program that syncs or backs up your files can be the one.

If the window says that a newer PaperRoute wrote this library, nothing is damaged. Install the newest PaperRoute, then start it again. An older one does not change a library it does not understand.

The same message can come while you work. It then covers the main window until you answer it, and **Close** gives the window back. This happens when PaperRoute cannot read your people, affiliations and journals as a page opens. Nothing is offered then: close PaperRoute and start it again, and the window at start offers what can help. If the message says that another program is using the file, close that program and open the page again. A read-only snapshot whose library cannot be read shows the message too. It says that PaperRoute puts no previous save or backup in place there, and **Close** closes PaperRoute.

### PaperRoute ran into a problem

A window says so and keeps what you were doing. **Keep Working** goes back, so that you can save. **Close PaperRoute** closes it, and asks about unsaved changes first. **Copy Details** copies the report, and **Open Log Folder** opens the folder it is kept in. The report stays on this computer; nothing is sent. **Enter** and **Esc** choose **Keep Working**. With **Alt** (**Option** on a Mac) held, the letters are **K**, **C**, **D** and **F**, in the order above.

### Your changes were not saved

If an error or the computer's shutdown closed PaperRoute before you saved a manuscript, PaperRoute keeps your changes. The next time it starts, it says that it closed before they were saved. Open them from there, look them over and choose **Save**; or discard them. A new manuscript that was never saved is not offered.

If a save does not finish, for example because the disk is full, your changes stay on the page. Put right what the message names, then choose **Save** again.

### A link does not open

PaperRoute opens only web addresses that start with `http://` or `https://`. Check that the whole address is there.

### A reminder did not appear

Look at the [Deadlines](deadlines.md) page first: if the reminder is there, it is kept. The reminder is off until you switch it on under **Settings > Attention & reminders**. It shows only when PaperRoute starts, at most once a day, and only when something is overdue or due within the days you chose there.

It is a notice at the bottom of PaperRoute's window. Only on Windows is there a system notification as well, and Windows may hold that one back, for example while do not disturb is on. On Linux and macOS there is none, so nothing is wrong when you see only the notice.

### An online lookup finds nothing

Check that **Work Offline** is off and that the service is switched on under **Settings > Online services**. A lookup that cannot reach its service says so; your library works without any of them.

### PaperRoute is slow

Version 1.1.0 is slower than we want in three places. Your library is not at fault, and nothing is lost while you wait. We plan to make each one faster in an update.

- **The Board in a very large library.** The search waits 0.2 seconds for you to stop typing, and then puts the matching cards in place. With 500 manuscripts on our development PC, that second part took about 0.1 seconds; our goal is 0.05. It can take longer on an older or busy computer.
- **The first time you open Published.** In a large library, the first opening after each start of PaperRoute can take a moment while the cards are made. With 500 manuscripts on the same PC it took 0.16 to 0.3 seconds; our goal is 0.1.
- **The start on an Intel Mac of about 2015.** On a 13-inch MacBook Pro of early 2015, the window came 4 to 5 seconds after PaperRoute was opened, and after about 7 seconds the first time. Our goal is 1.5 seconds. Once it was open, the Board of the example library was quick there.

The first save after you install a new version also takes longer, because PaperRoute first makes a backup of your library (see [Your library and its files](library-files.md#the-copies-paperroute-makes)).

If something else is slow, please [report it](#report-a-problem). Say how many manuscripts you have and what computer you use.

### Report a problem

Open an issue on [PaperRoute's GitHub page](https://github.com/JUhalt/PaperRoute-Tracker/issues). Say what you did, what you expected and what happened, and add the text from **Copy Details** or from **Settings > General > Diagnostics**. Issues are public, so leave out titles, names and reviewers' words that should stay private.
