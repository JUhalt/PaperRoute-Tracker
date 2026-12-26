## Installing

PaperRoute 1.1 runs on Windows, Linux and macOS. It is published only on this repository's [Releases page](https://github.com/JUhalt/PaperRoute-Tracker/releases), with one download for each system and a `SHA256SUMS.txt` that lists every file's SHA-256 hash.

### Which file is yours

- **Windows 11 (x64)**: the file ending in `-Setup.exe`, such as `JUhalt.PaperRouteTracker-stable-Setup.exe` (a Preview's is `JUhalt.PaperRouteTracker.Preview-win-x64-preview-Setup.exe`).
- **Linux (x64)**: the file ending in `.AppImage`, such as `JUhalt.PaperRouteTracker-linux-x64-stable.AppImage`.
- **Mac with Apple silicon**: the zip with `osx-arm64` in its name, such as `JUhalt.PaperRouteTracker-osx-arm64-stable-Portable.zip`.
- **Mac with an Intel processor**: the zip with `osx-x64` in its name, such as `JUhalt.PaperRouteTracker-osx-x64-stable-Portable.zip`.

The `.nupkg` and `.json` files are for updates; you do not need them. On a Mac, **Apple menu > About This Mac** says which you have: a "Chip" named Apple M1 or later is Apple silicon, a "Processor" named Intel is an Intel Mac. An Intel build also runs on Apple silicon, more slowly, and keeps updating as an Intel build.

### Windows

Download the Setup file and run it. PaperRoute is installed for your Windows account, under `%LocalAppData%\JUhalt.PaperRouteTracker`, with a Start menu entry and a Desktop shortcut; no administrator password is needed. A Preview or a release candidate installs beside a Stable PaperRoute, as a separate app named **PaperRoute Tracker Preview**, under `%LocalAppData%\JUhalt.PaperRouteTracker.Preview`.

Setup is not code-signed, so your browser and Windows may warn before it runs. In Microsoft Edge, the download says the file "isn't commonly downloaded": choose **More actions**, then **Keep**. Edge then asks you to make sure you trust the file, and shows its name and "Publisher: Unknown"; check the name, open the menu on **Delete**, and choose **Keep anyway**. Other browsers may only offer to delete the file; keep it. When you open the file, Microsoft Defender SmartScreen may show **Windows protected your PC** ("Microsoft Defender SmartScreen prevented an unrecognized app from starting"). If it does, choose **More info** (press Tab to reach it), check the app's name and that the publisher is unknown, and choose **Run anyway**. On Windows 11 with Edge, once Edge had kept the file, Setup opened without that window.

Setup's last step starts PaperRoute once, briefly, and waits 30 seconds for it. On a slow or busy computer that first start can take longer, and Setup then reports **Install Partially Succeeded**. It stopped waiting; nothing failed. PaperRoute is installed: open it from the Start menu.

### Linux

1. Download the AppImage. Keep it in a folder of your own, for example `~/Applications`: updates replace the file in place.
2. Make it executable. In Files, select it, press **Alt+Enter** (or right-click and choose **Properties**) and switch on **Executable as Program**. Or, in a terminal: `chmod +x JUhalt.PaperRouteTracker-linux-x64-stable.AppImage`.
3. Open it with a double-click or Enter. Linux shows no warning: AppImages are not signed, so check the file against `SHA256SUMS.txt` first.
4. If nothing happens, run it from a terminal to see why. "Cannot mount AppImage, please check your FUSE setup." means the system lacks FUSE; Ubuntu 24.04 has it.

No menu entry is made. To add one, save a file named `PaperRoute.desktop` in `~/.local/share/applications/` with these lines, using the AppImage's full path; the icon may stay generic:

```ini
[Desktop Entry]
Type=Application
Name=PaperRoute Tracker
Exec=/home/you/Applications/JUhalt.PaperRouteTracker-linux-x64-stable.AppImage
StartupWMClass=JUhalt.PaperRouteTracker
```

### macOS

1. Download the zip for your Mac. Safari unzips it and leaves **PaperRoute Tracker** in Downloads; with another browser, double-click the zip.
2. **Move PaperRoute Tracker to Applications first**, then open it. An app opened from Downloads runs from a hidden read-only copy and cannot update itself.
3. The first time, macOS says it could not verify "PaperRoute Tracker", with **Done** and **Move to Trash**. Choose **Done**. PaperRoute is signed only ad hoc and is not notarised by Apple.
4. Open **Apple menu > System Settings > Privacy & Security** (or press Command-Space, type "Privacy & Security" and press Return), scroll to **Security**, and choose **Open Anyway** beside the line about PaperRoute Tracker. It is offered for about an hour after you tried to open the app. Confirm **Open** and enter your login password.
5. The first time PaperRoute keeps a key, macOS asks whether it may use your keychain; choose **Always Allow**. After an update it may ask once more.

The words in steps 3 and 4 are those of Apple's documentation for macOS 15 and later. No step here turns off Gatekeeper, and none is needed.

### Checking a download

Download `SHA256SUMS.txt` from the same release into the folder that holds your download.

- Windows, in PowerShell: `Get-FileHash -Algorithm SHA256 -LiteralPath .\JUhalt.PaperRouteTracker-stable-Setup.exe`
- Linux, in a terminal: `sha256sum -c --ignore-missing SHA256SUMS.txt`, which says `OK` beside the AppImage.
- macOS, in Terminal: `shasum -a 256 JUhalt.PaperRouteTracker-osx-arm64-stable-Portable.zip`

On Windows and macOS, compare the hash with your file's line in `SHA256SUMS.txt`. The two must match; case doesn't matter.

### Updates

An installed PaperRoute checks GitHub Releases for a newer version when it starts, and **Settings > General > Check for Updates** checks now. It asks for its own system's channel, the one under **Settings > General > Update channel**. On a computer where PaperRoute has never saved its settings, a Preview or a release candidate starts on **Preview**, so it is offered the next one, and a release starts on **Stable**; otherwise the channel saved is kept, 1.0.x's included, until you choose another there. A reinstall keeps the channel you chose, since removing PaperRoute keeps your settings. While the channel is Preview, PaperRoute is not offered the Stable release that follows. Once that release is out, on Linux and macOS switch back to **Stable** there and choose **Save**; on Windows, where a Preview is an app of its own, first uninstall **PaperRoute Tracker Preview** (below), then choose **Stable** in the PaperRoute that stays, or run the release's Setup. On Windows, **PaperRoute Tracker Preview** is a separate app and is not offered a Stable release: install that with its own Setup. On Linux the AppImage replaces itself, so keep it in a folder you can write to; in one you cannot, the system asks for an administrator password. On macOS the app replaces itself in Applications. [Settings](settings.md#when-an-update-is-ready) says what the notice's buttons do.

### Going back

Your library stays when you go back, and PaperRoute 1.1 keeps it on Schema 9, which 1.0.x reads. At its next start, the older copy offers the newer version again; decline it. Before its first save to your library, each 1.1 version keeps one backup of it, named "Before PaperRoute" with that version and the date, in the `backups` folder of the data folder; to have the library back as it was then, choose **Import & Export > Restore Backup...** (in 1.0.x, **Settings > Restore Backup...**) and pick that backup. If your library had no manuscripts yet, or a file it keeps in the `PaperRoute Library` folder was missing, that backup is a plain copy of the files that were there, which Restore Backup... does not take: to take a file back, close PaperRoute, open the ZIP and copy the file back into the data folder (a document from its `files` folder goes back into the `PaperRoute Library` folder).

- Windows: uninstall PaperRoute (below), then run the older version's Setup. To stop using a Preview, uninstall it; the Stable PaperRoute beside it stays. What you saved in the Preview stays in your library after you uninstall it, and 1.0.x shows those changes. To have your library back as it was before the Preview first saved to it, choose **Settings > Restore Backup...** in 1.0.x and pick the oldest "Before PaperRoute 1.1.0" backup: each Preview and release candidate you used made one of its own.
- Linux: open the older AppImage instead.
- macOS: replace PaperRoute Tracker in Applications with the app from the older zip.

### Removing PaperRoute

- Windows: **Settings > Apps > Installed apps**, then **PaperRoute Tracker** (or **PaperRoute Tracker Preview**), **Uninstall**. That removes the app, its shortcuts and its install folder.
- Linux: delete the AppImage, and the `PaperRoute.desktop` file if you made one.
- macOS: drag PaperRoute Tracker from Applications to the Bin.

What stays, so a reinstall finds it again:

- Windows: `%LocalAppData%\PaperRoute\` (the library, its automatic backup, your settings and any keys) and `Documents\PaperRoute Library` (the managed copies of your files, including the `removed` folder). The updater's log is outside the install folder too, in `%LocalAppData%\velopack`.
- Linux: `~/.local/share/PaperRoute` and `PaperRoute Library` in your Documents folder; the updater's cache `/var/tmp/velopack/JUhalt.PaperRouteTracker` and its log `/tmp/velopack_JUhalt.PaperRouteTracker.log`; any key in your keyring.
- macOS: `~/Library/Application Support/PaperRoute` and `~/Documents/PaperRoute Library`; the updater's cache `~/Library/Caches/velopack/JUhalt.PaperRouteTracker` and its log in `~/Library/Logs`; any key in your login keychain.

To remove everything, delete those folders after removing the app. If you may want the library back, make a backup first (**Import & Export > Backup Library...**); a backup holds the library and its files, not your preferences or keys.

### Supported systems

PaperRoute 1.1 supports Windows 11 on x64 computers; Ubuntu 24.04 or later on x64 computers; and macOS 15 Sequoia or later on Macs with Apple silicon or an Intel processor. Windows 10 and Windows on ARM may work, but they are not tested. Other Linux distributions may work, but they are not tested. macOS 14 and earlier cannot open PaperRoute 1.1. An Intel Mac of about 2015 takes several seconds to start it; [When something goes wrong](troubleshooting.md#paperroute-is-slow) says more.
