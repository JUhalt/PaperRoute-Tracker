using System.Text.RegularExpressions;

namespace PaperRoute.Desktop.Tests.Release;

// The words a v1.1 release promises (release design 5.1, 6.2 and 6.7, build
// 22 / GD1, the item NOTES): each v1.1 note in docs/releases, the install page
// docs/guide-v11/installing.md, and the supported systems, the privacy policy
// and the code signing policy, which name Windows, Linux and macOS together.
// The download names come from packaging/release-matrix.json, as the release
// names its files (Get-ExpectedAssets in .github/scripts/ReleaseRules.psm1),
// so a renamed channel or identity fails here before a note points at a file
// the release never makes. Each test reads repository files only, so it runs
// the same on every system and is skipped on none, and each rule is run once
// more on a doctored copy held in memory that must report the fault (its
// teeth). The supported-systems test was RepositoryDocsTests'
// TheUpgradeNotesAndSecurityPolicyNameTheSupportedVersions (PaperRoute.Tests,
// Windows only), moved here when the systems became three.
[TestClass]
public sealed partial class ReleaseNotesRuleTests
{
    private const string NotesFolder = "docs/releases";
    private const string FirstPreview = "1.1.0-preview.1";
    private const string InstallPage = "docs/guide-v11/installing.md";
    private const string InfoPlistTemplate = "packaging/macos/Info.plist.template";
    private const string RepositoryUrl = "https://github.com/JUhalt/PaperRoute-Tracker/";

    // The slogan, kept word for word at the head of every note.
    private const string Slogan =
        "**Local-first, privacy-focused app for tracking academic manuscripts from draft through submission, revision, and publication.**";

    // The supported systems of 1.1 (the maintainer's answer R6 (b)); the macOS
    // number is checked against the bundle's LSMinimumSystemVersion.
    private const string SupportedSystems =
        "PaperRoute 1.1 supports Windows 11 on x64 computers; Ubuntu 24.04 or later on x64 computers; and macOS 15 Sequoia or later on Macs with Apple silicon or an Intel processor.";

    private const string WindowsUntested = "Windows 10 and Windows on ARM may work, but they are not tested.";

    private const string LinuxUntested = "Other Linux distributions may work, but they are not tested.";

    // 1.0.x stays on Windows only, and #153's update path to 1.0 stands.
    private const string OneZeroSystems = "PaperRoute 1.0.x supports Windows 11 on x64 computers only.";

    private const string UpdatePath =
        "Only the 0.9 releases are supported for updating straight to 1.0. An older version's update check offers 1.0 as well: the migration tests cover that update, but no release certification does, so create a backup with **Settings → Backup Library...** first.";

    private const string PreviewBeside =
        "A 1.1 Preview installs on Windows beside 1.0.x and reads and writes the same Schema 9 library, so make a backup with 1.0.x before you try one.";

    public TestContext TestContext { get; set; } = null!;

    // Fails when a docs/releases/1.1*.md lacks a "Which file to download"
    // list naming every row's file for its track, the slogan, the Windows
    // not-code-signed sentence with #216, the macOS "not notarised" sentence,
    // the Linux AppImage sentence or the three checksum commands; or has a
    // table, an HTML comment, a relative link, or a repository link not pinned
    // to its own tag (rule A4 of the 1.0.1 checklist, which GitHub's release
    // page and the update offer both show as they are).
    [TestMethod]
    public void EachV11NoteNamesEveryDownloadAndTheUnsignedSentences()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        string[] notes = [.. Directory.GetFiles(Path.Combine(ReleaseMatrix.RepositoryRoot(), NotesFolder), "1.1*.md")
            .Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal)];
        CollectionAssert.Contains(notes, FirstPreview, $"{NotesFolder} has no {FirstPreview}.md.");

        foreach (string version in notes)
        {
            List<string> problems = NoteProblems(ReadNote(version), version, Downloads(matrix, version));
            Assert.IsEmpty(problems, $"{NotesFolder}/{version}.md breaks the v1.1 note rule: " + string.Join(" ", problems));
        }

        TestContext.WriteLine($"Checked {notes.Length} note(s): {string.Join(", ", notes)}.");

        // Teeth: each fault, put into a copy of the first Preview's note, is reported.
        string note = ReadNote(FirstPreview);
        IReadOnlyList<(string Label, string Name)> downloads = Downloads(matrix, FirstPreview);
        string linux = downloads.Single(download => download.Label == "Linux").Name;
        (string What, string From, string To)[] faults =
        [
            ("the Linux file left out", $"`{linux}`", "`the AppImage`"),
            ("the slogan changed", Slogan, "**A manuscript tracker.**"),
            ("#216 left out", "/issues/216)", "/issues/1)"),
            ("the macOS sentence left out", "not notarised", "not checked"),
            ("the Linux sentence left out", "AppImages are not signed", "AppImages are plain"),
            ("a checksum command left out", "sha256sum -c", "sha256sum"),
            ("a table", "## Code signing\n", "## Code signing\n\n| System | Signed |\n| --- | --- |\n"),
            ("an HTML comment", "## Known limits\n", "## Known limits\n\n<!-- to do -->\n"),
            ("a relative link", "(https://github.com/JUhalt/PaperRoute-Tracker/blob/v1.1.0-preview.1/CODE_SIGNING.md)", "(CODE_SIGNING.md)"),
            ("a link to master", "/blob/v1.1.0-preview.1/CODE_SIGNING.md", "/blob/master/CODE_SIGNING.md"),
        ];
        foreach ((string what, string from, string to) in faults)
        {
            StringAssert.Contains(note, from, $"The first Preview's note has no \"{from}\" to doctor for {what}.");
            Assert.IsNotEmpty(NoteProblems(note.Replace(from, to, StringComparison.Ordinal), FirstPreview, downloads),
                $"A note with {what} is not reported.");
        }
    }

    // Fails when the matrix does not hold exactly the four rows of 1.1, or
    // when the first Preview's list does not name each row's Preview file on
    // the line for its system: the Windows Setup under the row's own Preview
    // identity, the AppImage, the Apple-silicon zip and the Intel zip.
    [TestMethod]
    public void ThePreviewNotesNameAllFourDownloads()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        CollectionAssert.AreEquivalent(new[] { "win-x64", "linux-x64", "osx-arm64", "osx-x64" }, matrix.Rows.Select(row => row.Rid).ToArray(),
            $"{ReleaseMatrix.RelativePath} no longer holds the four rows the first Preview's note names.");
        ReleaseMatrixRow windows = matrix.Rows.Single(row => row.Rid == "win-x64");
        Assert.IsNotNull(windows.PreviewIdentity, "The Windows row has no Preview identity of its own, which the note says the Preview installs under.");

        IReadOnlyList<(string Label, string Name)> downloads = Downloads(matrix, FirstPreview);
        StringAssert.StartsWith(downloads.Single(download => download.Label == "Windows").Name, windows.PreviewIdentity.PackId + "-",
            "The Windows Preview's Setup is not named with the Preview identity.");
        string note = ReadNote(FirstPreview);
        List<string> problems = DownloadLineProblems(note, downloads);
        Assert.IsEmpty(problems, $"{NotesFolder}/{FirstPreview}.md: " + string.Join(" ", problems));
        TestContext.WriteLine("The first Preview names: " + string.Join("; ", downloads.Select(download => $"{download.Label}: {download.Name}")));

        // Teeth: the two Mac files named on each other's lines are reported.
        string arm = downloads.Single(download => download.Label == "Apple silicon").Name;
        string intel = downloads.Single(download => download.Label == "Intel").Name;
        string swapped = note.Replace(arm, "\u0001", StringComparison.Ordinal).Replace(intel, arm, StringComparison.Ordinal).Replace("\u0001", intel, StringComparison.Ordinal);
        Assert.IsNotEmpty(DownloadLineProblems(swapped, downloads), "A note naming the Apple-silicon zip on the Intel line is not reported.");
    }

    // Fails when the first Preview's "Before you install" does not say to
    // back up with 1.0.x first, that the Preview reads and writes 1.0.x's
    // Schema 9 library, and that on Windows it installs beside 1.0.x under
    // the Preview identity's name and folder; when "Updates" does not say
    // that 1.0.x on the Preview channel misses the next Stable release and
    // to choose Stable again; when a stand-in under "What
    // does not work yet" names no issue; or when the note's head states a
    // date (the Preview's date is the release page's).
    [TestMethod]
    public void ThePreviewNotesSayItInstallsBesideAndSharesTheLibrary()
    {
        ReleaseIdentity preview = ReleaseMatrix.Load().Rows.Single(row => row.Rid == "win-x64").PreviewIdentity
            ?? throw new AssertFailedException("The Windows row has no Preview identity.");
        string note = ReadNote(FirstPreview);
        List<string> problems = PreviewProblems(note, preview);
        Assert.IsEmpty(problems, $"{NotesFolder}/{FirstPreview}.md: " + string.Join(" ", problems));

        // Teeth.
        (string What, string From, string To)[] faults =
        [
            ("no backup with 1.0.x", "Make a backup with 1.0.x first", "Make a backup"),
            ("no shared library", "the same library as 1.0.x", "a library"),
            ("no beside", "installs beside 1.0.x", "installs"),
            ("another install folder", $"%LocalAppData%\\{preview.PackId}`", "%LocalAppData%\\JUhalt.PaperRouteTracker`"),
            ("no word that 1.0.x leaves Stable", "is not offered the next Stable release", "is offered the next Stable release"),
            ("a stand-in with no issue", "the page is a stand-in ([#433](https://github.com/JUhalt/PaperRoute-Tracker/issues/433))", "the page is a stand-in"),
            ("a date", "This is the first Preview of PaperRoute 1.1.", "This is the first Preview of PaperRoute 1.1, published on December 24, 2026."),
        ];
        foreach ((string what, string from, string to) in faults)
        {
            StringAssert.Contains(note, from, $"The first Preview's note has no \"{from}\" to doctor for {what}.");
            Assert.IsNotEmpty(PreviewProblems(note.Replace(from, to, StringComparison.Ordinal), preview), $"A note with {what} is not reported.");
        }
    }

    // Fails when the install page lacks a heading per system and the other
    // sections of the design's order, a row's Stable download, the folders
    // that stay after removal on each system, a going-back and a removal step
    // per system, or contains a step that turns off Gatekeeper or removes a
    // quarantine mark (only the system's own Open Anyway route is given).
    [TestMethod]
    public void TheInstallPagesNameEveryDownload()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        IReadOnlyList<(string Label, string Name)> downloads = Downloads(matrix, "1.1.0");
        string page = ReleaseMatrix.ReadRepositoryFile(InstallPage);
        List<string> problems = InstallPageProblems(page, downloads);
        Assert.IsEmpty(problems, $"{InstallPage}: " + string.Join(" ", problems));

        // Teeth.
        (string What, string From, string To)[] faults =
        [
            ("no Linux heading", "### Linux\n", "### Other systems\n"),
            ("the Intel zip left out", downloads.Single(download => download.Label == "Intel").Name, "the other zip"),
            ("a folder that stays left out", "~/Library/Application Support/PaperRoute", "the support folder"),
            ("no going back on Linux", "- Linux: open the older AppImage instead.", "- Open the older AppImage instead."),
            ("a step that turns off Gatekeeper", "Confirm **Open**", "Or run `sudo spctl --master-disable`. Confirm **Open**"),
            ("a step that removes the quarantine mark", "Confirm **Open**", "Or run `xattr -d com.apple.quarantine`. Confirm **Open**"),
        ];
        foreach ((string what, string from, string to) in faults)
        {
            StringAssert.Contains(page, from, $"{InstallPage} has no \"{from}\" to doctor for {what}.");
            Assert.IsNotEmpty(InstallPageProblems(page.Replace(from, to, StringComparison.Ordinal), downloads), $"An install page with {what} is not reported.");
        }
    }

    // #153 and the answer R6 (b): the upgrade notes and the security policy
    // each say under "Supported versions", and the install page under
    // "Supported systems", which systems 1.1 supports, in the same words; the
    // first two also keep 1.0.x's system and update path and the Preview's
    // backup sentence, and promise nothing about certification. The macOS
    // version in the sentence is the bundle's LSMinimumSystemVersion, the
    // oldest that both .NET 10 (macOS 15) and Avalonia 12.1.6 (macOS 14)
    // support, so the documents cannot promise a macOS the app refuses.
    [TestMethod]
    public void TheSupportedSystemsAreTheSameInEveryDocument()
    {
        Match minimum = MinimumSystemVersion().Match(ReleaseMatrix.ReadRepositoryFile(InfoPlistTemplate));
        Assert.IsTrue(minimum.Success, $"{InfoPlistTemplate} states no LSMinimumSystemVersion.");
        string macOS = "macOS " + minimum.Groups["major"].Value + " ";

        (string Path, string Heading, bool OneZero)[] documents =
        [
            ("UPGRADE_NOTES.md", "## Supported versions", true),
            (".github/SECURITY.md", "## Supported versions", true),
            (InstallPage, "### Supported systems", false),
        ];
        foreach ((string path, string heading, bool oneZero) in documents)
        {
            string section = Section(ReleaseMatrix.ReadRepositoryFile(path), heading);
            Assert.IsNotEmpty(section, $"{path} has no section {heading}.");
            List<string> problems = SupportedProblems(section, macOS, oneZero);
            Assert.IsEmpty(problems, $"{path}, {heading}: " + string.Join(" ", problems));
        }

        // Teeth: another macOS, a dropped Linux sentence and a promise of
        // certification are each reported.
        string notes = Section(ReleaseMatrix.ReadRepositoryFile("UPGRADE_NOTES.md"), "## Supported versions");
        Assert.IsNotEmpty(SupportedProblems(notes.Replace("macOS 15 Sequoia", "macOS 14 Sonoma", StringComparison.Ordinal), macOS, true), "A section naming macOS 14 is not reported.");
        Assert.IsNotEmpty(SupportedProblems(notes.Replace(LinuxUntested, string.Empty, StringComparison.Ordinal), macOS, true), "A section without the Linux sentence is not reported.");
        Assert.IsNotEmpty(SupportedProblems(notes + "\nEach system is certified.", macOS, true), "A section promising certification is not reported.");
        Assert.IsNotEmpty(SupportedProblems(notes, "macOS 16 ", true), "A section behind the bundle's minimum is not reported.");
    }

    // Fails when the privacy policy does not say Windows, Linux and macOS,
    // the data folder of each, where each keeps keys, and where Velopack's
    // log is on each (on Windows as CI showed it: velopack_<package id>.log
    // and Setup's velopack.log under %LocalAppData%\velopack), with the
    // package ids from the matrix.
    [TestMethod]
    public void ThePrivacyPolicyNamesEachSystemsFoldersKeysAndUpdaterLog()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        string[] packIds = [matrix.Release.PackId, .. matrix.Rows.Select(row => row.PreviewIdentity?.PackId).OfType<string>()];
        string privacy = ReleaseMatrix.ReadRepositoryFile("PRIVACY.md");
        List<string> problems = PrivacyProblems(privacy, packIds);
        Assert.IsEmpty(problems, "PRIVACY.md: " + string.Join(" ", problems));

        // Teeth.
        Assert.IsNotEmpty(PrivacyProblems(privacy.Replace("for Windows, Linux and macOS", "for Windows", StringComparison.Ordinal), packIds), "A policy for Windows alone is not reported.");
        Assert.IsNotEmpty(PrivacyProblems(privacy.Replace("~/Library/Logs", "the logs", StringComparison.Ordinal), packIds), "A policy without the Mac log's place is not reported.");
        Assert.IsNotEmpty(PrivacyProblems(privacy, [.. packIds, "JUhalt.Other"]), "A package id the policy does not name is not reported.");
    }

    // Fails when the code signing policy, under the NOTES anchor, does not say
    // that Linux AppImages are not signed (with the checksums as the check),
    // that macOS builds carry an ad hoc signature that is not a Developer ID
    // and not notarised, and that Windows stays unsigned under #216.
    [TestMethod]
    public void TheCodeSigningPolicySaysWhatLinuxAndMacOSCarry()
    {
        string policy = ReleaseMatrix.ReadRepositoryFile("CODE_SIGNING.md");
        List<string> problems = SigningProblems(policy);
        Assert.IsEmpty(problems, "CODE_SIGNING.md: " + string.Join(" ", problems));

        // Teeth.
        Assert.IsNotEmpty(SigningProblems(policy.Replace("not notarised", "notarised", StringComparison.Ordinal)), "A policy without \"not notarised\" is not reported.");
        Assert.IsNotEmpty(SigningProblems(policy.Replace("<!-- == What 1.1's packages", "<!-- == Gone", StringComparison.Ordinal)), "A policy without the anchor is not reported.");
    }

    // The four files a version's release offers a person, with the label of
    // the line that names each: Get-ExpectedAssets' names, with the row's own
    // Preview identity on the Preview track when it has one.
    internal static IReadOnlyList<(string Label, string Name)> Downloads(ReleaseMatrix matrix, string version)
    {
        bool preview = version.Contains('-', StringComparison.Ordinal);
        List<(string Label, string Name)> downloads = [];
        foreach (ReleaseMatrixRow row in matrix.Rows)
        {
            ReleaseIdentity identity = preview && row.PreviewIdentity is { } own ? own : matrix.Release;
            string channel = preview ? row.Preview : row.Stable;
            (string label, string name) = row.Rid switch
            {
                "win-x64" => ("Windows", $"{identity.PackId}-{channel}-Setup.exe"),
                "linux-x64" => ("Linux", $"{identity.PackId}-{channel}.AppImage"),
                "osx-arm64" => ("Apple silicon", $"{identity.PackId}-{channel}-Portable.zip"),
                "osx-x64" => ("Intel", $"{identity.PackId}-{channel}-Portable.zip"),
                _ => throw new AssertFailedException($"The note rule knows no label for the row {row.Rid}."),
            };
            Assert.IsTrue(name.EndsWith(row.Download.TrimStart('*'), StringComparison.Ordinal),
                $"{row.Rid}: '{name}' is not the row's download '{row.Download}'.");
            downloads.Add((label, name));
        }

        return downloads;
    }

    private static string ReadNote(string version) => ReleaseMatrix.ReadRepositoryFile($"{NotesFolder}/{version}.md");

    private static List<string> NoteProblems(string note, string version, IReadOnlyList<(string Label, string Name)> downloads)
    {
        List<string> problems = DownloadLineProblems(note, downloads);
        string[] lines = note.Split('\n');
        if (!lines.Contains(Slogan, StringComparer.Ordinal))
        {
            problems.Add("The slogan is not a line of its own, word for word.");
        }

        foreach ((string what, string words) in new[]
        {
            ("the Windows sentence", "is not code-signed on Windows."),
            ("#216", "/issues/216)"),
            ("the macOS sentence", "is signed only ad hoc and is not notarised by Apple, so macOS asks you to confirm the first time you open it."),
            ("the Linux sentence", "AppImages are not signed; check the file against `SHA256SUMS.txt`."),
            ("the Windows checksum command", "Get-FileHash -Algorithm SHA256 -LiteralPath"),
            ("the Linux checksum command", "sha256sum -c --ignore-missing SHA256SUMS.txt"),
            ("the macOS checksum command", "shasum -a 256"),
        })
        {
            if (!note.Contains(words, StringComparison.Ordinal))
            {
                problems.Add($"It lacks {what}: \"{words}\".");
            }
        }

        if (lines.Any(line => line.TrimStart().StartsWith('|')))
        {
            problems.Add("It has a table.");
        }

        if (note.Contains("<!--", StringComparison.Ordinal))
        {
            problems.Add("It has an HTML comment.");
        }

        foreach (Match link in LinkTarget().Matches(note))
        {
            string target = link.Groups["target"].Value;
            if (!target.StartsWith("https://", StringComparison.Ordinal))
            {
                problems.Add($"It has a relative link: ({target}).");
            }
            else if (target.StartsWith(RepositoryUrl, StringComparison.Ordinal) &&
                PinnedPart().Match(target) is { Success: true } pinned &&
                pinned.Groups["ref"].Value != "v" + version)
            {
                problems.Add($"It links {target}, not pinned to v{version}.");
            }
        }

        return problems;
    }

    // Each file is named on a line of the "Which file to download" list that
    // begins with its system's label.
    private static List<string> DownloadLineProblems(string note, IReadOnlyList<(string Label, string Name)> downloads)
    {
        List<string> problems = [];
        string[] list = [.. Section(note, "## Which file to download").Split('\n').Where(line => line.StartsWith("- ", StringComparison.Ordinal))];
        if (list.Length == 0)
        {
            problems.Add("It has no \"Which file to download\" list.");
            return problems;
        }

        foreach ((string label, string name) in downloads)
        {
            string? line = list.FirstOrDefault(candidate => candidate.Contains($"`{name}`", StringComparison.Ordinal));
            if (line is null)
            {
                problems.Add($"The list does not name {name}.");
            }
            else if (!line.Contains(label, StringComparison.Ordinal))
            {
                problems.Add($"The list names {name} on a line that does not say {label}: {line}");
            }
        }

        return problems;
    }

    private static List<string> PreviewProblems(string note, ReleaseIdentity preview)
    {
        List<string> problems = [];
        string before = Section(note, "## Before you install");
        foreach (string words in new[]
        {
            "Make a backup with 1.0.x first",
            "the same library as 1.0.x",
            "**Schema 9**",
            "installs beside 1.0.x",
            $"**{preview.Title}**",
            $"`%LocalAppData%\\{preview.PackId}`",
        })
        {
            if (!before.Contains(words, StringComparison.Ordinal))
            {
                problems.Add($"\"Before you install\" lacks \"{words}\".");
            }
        }

        // 1.0.x reads the same update channel on Windows, so a person who
        // chooses Preview for the Preview also keeps 1.0.x off the next
        // Stable release until they choose Stable again (UPGRADE_NOTES and
        // the 1.0.1 note say the same of 1.0.x's own Previews).
        string updates = Section(note, "## Updates");
        foreach (string words in new[] { "is not offered the next Stable release", "choose **Stable** again" })
        {
            if (!updates.Contains(words, StringComparison.Ordinal))
            {
                problems.Add($"\"Updates\" lacks \"{words}\".");
            }
        }

        string[] standIns = [.. Section(note, "## What does not work yet").Split('\n').Where(line => line.StartsWith("- ", StringComparison.Ordinal))];
        if (standIns.Length == 0)
        {
            problems.Add("It has no list under \"What does not work yet\".");
        }

        foreach (string line in standIns.Where(line => !IssueLink().IsMatch(line)))
        {
            problems.Add($"A stand-in names no issue: {line}");
        }

        string head = string.Join('\n', note.Split('\n').TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal)));
        if (DateWords().IsMatch(head))
        {
            problems.Add("The note's head states a date.");
        }

        return problems;
    }

    private static List<string> InstallPageProblems(string page, IReadOnlyList<(string Label, string Name)> downloads)
    {
        List<string> problems = [];
        string[] lines = page.Split('\n');
        foreach (string heading in new[] { "### Which file is yours", "### Windows", "### Linux", "### macOS", "### Checking a download", "### Updates", "### Going back", "### Removing PaperRoute", "### Supported systems" })
        {
            if (!lines.Contains(heading, StringComparer.Ordinal))
            {
                problems.Add($"It has no heading {heading}.");
            }
        }

        foreach (string name in downloads.Select(download => download.Name).Where(name => !page.Contains(name, StringComparison.Ordinal)))
        {
            problems.Add($"It does not name {name}.");
        }

        foreach (string folder in new[] { "%LocalAppData%\\PaperRoute\\", "Documents\\PaperRoute Library", "~/.local/share/PaperRoute", "~/Library/Application Support/PaperRoute", "~/Documents/PaperRoute Library" })
        {
            if (!Section(page, "### Removing PaperRoute").Contains($"`{folder}`", StringComparison.Ordinal))
            {
                problems.Add($"Removing PaperRoute does not say that {folder} stays.");
            }
        }

        foreach (string heading in new[] { "### Going back", "### Removing PaperRoute" })
        {
            string section = Section(page, heading);
            foreach (string system in new[] { "Windows", "Linux", "macOS" })
            {
                if (!section.Split('\n').Any(line => line.StartsWith($"- {system}:", StringComparison.Ordinal)))
                {
                    problems.Add($"{heading} has no step for {system}.");
                }
            }
        }

        foreach (string forbidden in new[] { "spctl", "xattr", "quarantine", "Anywhere" })
        {
            if (page.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"It has a step that turns off Gatekeeper or removes a quarantine mark: \"{forbidden}\".");
            }
        }

        return problems;
    }

    private static List<string> SupportedProblems(string section, string macOS, bool oneZero)
    {
        List<string> problems = [];
        List<string> expected = [SupportedSystems, WindowsUntested, LinuxUntested];
        if (oneZero)
        {
            expected.AddRange([OneZeroSystems, UpdatePath, PreviewBeside]);
        }

        problems.AddRange(expected.Where(words => !section.Contains(words, StringComparison.Ordinal)).Select(words => $"It lacks: {words}"));
        if (!section.Contains(macOS, StringComparison.Ordinal) || !SupportedSystems.Contains(macOS, StringComparison.Ordinal))
        {
            problems.Add($"It does not name the bundle's oldest macOS, \"{macOS.Trim()}\".");
        }

        if (section.Contains("certified", StringComparison.Ordinal))
        {
            problems.Add("It promises something about certification.");
        }

        return problems;
    }

    private static List<string> PrivacyProblems(string privacy, IEnumerable<string> packIds)
    {
        List<string> expected =
        [
            "a desktop app for Windows, Linux and macOS",
            "`%LocalAppData%\\PaperRoute\\`",
            "`~/.local/share/PaperRoute/`",
            "`~/Library/Application Support/PaperRoute/`",
            "encrypted for your Windows account on Windows",
            "in your login keychain on macOS",
            "(the Secret Service) on Linux",
            "## The updater's log",
            "`%LocalAppData%\\velopack\\velopack_<package id>.log`",
            "`%LocalAppData%\\velopack\\velopack.log`",
            "in the temporary folder, `/tmp`",
            "in `~/Library/Logs`",
            "nothing in it is sent",
        ];
        expected.AddRange(packIds.Select(id => $"`{id}`"));
        return [.. expected.Where(words => !privacy.Contains(words, StringComparison.Ordinal)).Select(words => $"It lacks: {words}")];
    }

    private static List<string> SigningProblems(string policy)
    {
        const string Anchor = "<!-- == What 1.1's packages for Linux and macOS carry (#437, NOTES) == -->";
        int start = policy.IndexOf(Anchor, StringComparison.Ordinal);
        if (start < 0)
        {
            return [$"It has no anchor {Anchor}."];
        }

        int end = policy.IndexOf("<!-- ==", start + Anchor.Length, StringComparison.Ordinal);
        string section = policy[start..(end < 0 ? policy.Length : end)];
        return [.. new[]
        {
            "the AppImage is not signed",
            "`SHA256SUMS.txt`",
            "ad hoc signature",
            "not a Developer ID",
            "not notarised by Apple",
            "/issues/216)",
        }.Where(words => !section.Contains(words, StringComparison.Ordinal)).Select(words => $"Its Linux and macOS section lacks: {words}")];
    }

    // A Markdown section: its heading line, up to the next heading of the
    // same level or higher; empty when the document has no such heading.
    private static string Section(string document, string heading)
    {
        string[] lines = document.Split('\n');
        int start = Array.IndexOf(lines, heading);
        if (start < 0)
        {
            return string.Empty;
        }

        int level = HeadingLevel(heading);
        int end = start + 1;
        while (end < lines.Length && HeadingLevel(lines[end]) is var other && (other == 0 || other > level))
        {
            end++;
        }

        return string.Join('\n', lines[start..end]);
    }

    // A Markdown heading's level: its count of #, followed by a space; 0 for
    // any other line.
    private static int HeadingLevel(string line)
    {
        int marks = line.TakeWhile(c => c == '#').Count();
        return marks > 0 && line.Length > marks && line[marks] == ' ' ? marks : 0;
    }

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)")]
    private static partial Regex LinkTarget();

    [GeneratedRegex(@"^https://github\.com/JUhalt/PaperRoute-Tracker/(?:blob|tree)/(?<ref>[^/]+)/")]
    private static partial Regex PinnedPart();

    [GeneratedRegex(@"\(\[#\d+\]\(https://github\.com/JUhalt/PaperRoute-Tracker/issues/\d+\)")]
    private static partial Regex IssueLink();

    [GeneratedRegex(@"\b(?:January|February|March|April|May|June|July|August|September|October|November|December) \d{1,2}, \d{4}\b|\b\d{4}-\d{2}-\d{2}\b")]
    private static partial Regex DateWords();

    [GeneratedRegex(@"<key>LSMinimumSystemVersion</key>\s*<string>(?<major>\d+)\.\d+</string>")]
    private static partial Regex MinimumSystemVersion();
}
