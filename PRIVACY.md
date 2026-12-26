# Privacy policy

PaperRoute Tracker is a desktop app for Windows, Linux and macOS. It needs no account, and your library stays on your computer: the manuscript records, settings and backups in PaperRoute's data folder, and the copies of your files in `PaperRoute Library` in your Documents folder. The project does not run a server and receives nothing from the app.

- Windows: the data folder `%LocalAppData%\PaperRoute\`, and `Documents\PaperRoute Library\`;
- Linux: the data folder `~/.local/share/PaperRoute/`, and `PaperRoute Library` in your Documents folder;
- macOS: the data folder `~/Library/Application Support/PaperRoute/`, and `~/Documents/PaperRoute Library/`.

## What PaperRoute never sends

- No usage data, analytics, telemetry or advertising identifiers.
- No crash or error reports. When something goes wrong, PaperRoute writes a report to a `logs` folder on your computer; it stays there unless you choose to share it.
- Nothing about your manuscripts, files, notes or contacts, except what an online feature you start shows you before it sends it.

## The one request PaperRoute makes by itself

When PaperRoute starts, it checks GitHub for a newer release. The check reads the list of PaperRoute releases and sends nothing about you or your library. In PaperRoute 1.1, **Check for updates when PaperRoute starts**, under **Updates** on the **General** tab of **Settings**, turns it off; in 1.0.x, **Settings > Preferences > Updates** does, and **Work offline** stops every online feature. PaperRoute 1.1 keeps that choice with its other settings, and its own state (the record of the one backup each version makes before its first save to your library, recovery drafts and error reports), in the data folder named above: `%LocalAppData%\PaperRoute\` on Windows, `~/.local/share/PaperRoute/` on Linux and `~/Library/Application Support/PaperRoute/` on macOS.

## Online features you start

Apart from the update check at startup, described above, each of these runs only when you choose it, shows what it will send first where it sends anything of yours, and stops under **Work offline**. In 1.0.x, **Settings > Preferences > Online services** lists them with the hosts each one contacts. In PaperRoute 1.1, the **Online services** tab of **Settings** does the same: **What it sends** beside each service says what it contacts, what it sends, and when. The table below covers 1.0.x and 1.1.

| Feature | Contacts | Sends | Their privacy policy |
| --- | --- | --- | --- |
| Update check | GitHub | Nothing about you or your library; it reads the list of PaperRoute releases. | [GitHub Privacy Statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement) |
| DOI lookup | Crossref | A DOI. | [Crossref privacy](https://www.crossref.org/operations-and-sustainability/privacy/) |
| Publication check | Crossref, ORCID | The DOIs and titles of the manuscripts you check, and your ORCID iD if you include it. | [Crossref privacy](https://www.crossref.org/operations-and-sustainability/privacy/); [ORCID Privacy Policy](https://info.orcid.org/privacy-policy/) |
| ORCID import | ORCID | An ORCID iD you enter. | [ORCID Privacy Policy](https://info.orcid.org/privacy-policy/) |
| Journal facts | DOAJ, OpenAlex | A journal's ISSNs, or a name you type to find a journal and the id of the one you pick. | [DOAJ privacy notice](https://doaj.org/privacy/); [OpenAlex privacy](https://openalex.org/privacy) |
| Find journals | OpenAlex | The keywords you review, a start date, and the ids of the journals found. | [OpenAlex privacy](https://openalex.org/privacy) |
| Your citations | ORCID, OpenAlex | Your ORCID iD to ORCID, and the DOIs of your works to OpenAlex; your iD to OpenAlex only if you choose. | [ORCID Privacy Policy](https://info.orcid.org/privacy-policy/); [OpenAlex privacy](https://openalex.org/privacy) |
| AI assistant: Claude | Anthropic | Only what an AI assistant window shows you before sending: a decision letter you paste; a journal's author instructions you paste, with the article type you enter; one reviewer comment with its reviewer label and your planned action; or a manuscript's title, abstract, keywords, type of work, and target journal with its Journal Library facts. Test Connection in Preferences sends only the key, if you added one, to list the models and check the one you chose. In PaperRoute 1.1 the button is on the **AI assistant** tab of **Settings**. | With your own key you are Anthropic's customer: its [Commercial Terms](https://www.anthropic.com/legal/commercial-terms) and [Data Processing Addendum](https://www.anthropic.com/legal/data-processing-addendum) apply |
| AI assistant: another server or a model on this computer | The address you set | The same, sent only to that address. | The server's operator |

The User Guide gives the exact hosts and wording for each feature: [for 1.1](docs/guide-v11/settings.md#what-paperroute-sends-and-when) and [for 1.0.x](docs/USER_GUIDE.md#what-paperroute-sends-and-when).

When PaperRoute contacts a service, that service also sees what any internet request reveals, such as your IP address, and its own privacy policy applies to what it receives.

## Keys you add

Keys for OpenAlex or the AI assistant are kept by your system for your account: encrypted for your Windows account on Windows, in your login keychain on macOS, and in your keyring (the Secret Service) on Linux. On a Linux desktop with no keyring, PaperRoute keeps no keys. Keys are never stored in PaperRoute's settings, backups, exports or diagnostic reports. Each key is sent only to the service it belongs to. PaperRoute ships with no keys of its own.

## The updater's log

From v1.1, Velopack, the updater PaperRoute is installed with, writes a short log on your computer: what it did at each start, install or update, with the paths it worked in, which include your user folder. It stays on your computer, and nothing in it is sent.

- Windows: `%LocalAppData%\velopack\velopack_<package id>.log`, and Setup's own `%LocalAppData%\velopack\velopack.log`;
- Linux: `velopack_<package id>.log` in the temporary folder, `/tmp`;
- macOS: `velopack_<package id>.log` in `~/Library/Logs`.

The package id is `JUhalt.PaperRouteTracker`, or `JUhalt.PaperRouteTracker.Preview` for a Windows Preview or release candidate.

## The updater's own folders

Velopack also keeps a folder of its own on your computer, for the updates it downloads and small files it needs. It holds nothing of your library.

- Windows: `%LocalAppData%\<package id>`, the folder PaperRoute is installed in;
- Linux: `/var/tmp/velopack/<package id>`;
- macOS: `~/Library/Caches/velopack/<package id>`.

One of these small files, `.betaId`, holds a random number that Velopack makes. PaperRoute reads its updates from GitHub's list of releases, and that request carries no such number.

On Windows, uninstalling PaperRoute removes its folder. The log is outside that folder, so delete it yourself if you find it there afterwards. On Linux and macOS you remove PaperRoute by deleting it, so these folders and the log stay until you delete them; [Removing PaperRoute](docs/guide-v11/installing.md#removing-paperroute) names each one.

## Changes and contact

Changes to this policy are noted in the release notes of the version that makes them. Questions and privacy concerns can be raised as described in the [security policy](.github/SECURITY.md).
