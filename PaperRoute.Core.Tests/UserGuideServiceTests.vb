Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

<TestClass>
<DoNotParallelize>
Public Class UserGuideServiceTests

    <TestMethod>
    Public Sub ToPlainText_ConvertsHeadingsAndBullets()

        Dim markdown As String =
            "# Guide" & vbLf &
            "## Quick Start" & vbLf &
            "- Add a manuscript" & vbLf &
            "- Save it"

        Dim plain As String =
            UserGuideService.ToPlainText(
                markdown
            )

        StringAssert.Contains(
            plain,
            "GUIDE"
        )

        StringAssert.Contains(
            plain,
            "Quick Start"
        )

        StringAssert.Contains(
            plain,
            "• Add a manuscript"
        )

    End Sub


    <TestMethod>
    Public Sub ToPlainText_ExpandsMarkdownLinks()

        Dim plain As String =
            UserGuideService.ToPlainText(
                "[PaperRoute](https://github.com/JUhalt/PaperRoute-Tracker)"
            )

        StringAssert.Contains(
            plain,
            "PaperRoute — https://github.com/JUhalt/PaperRoute-Tracker"
        )

    End Sub


    <TestMethod>
    Public Sub ToPlainText_EmptyInput_ReturnsBlank()

        Assert.AreEqual(
            String.Empty,
            UserGuideService.ToPlainText(
                String.Empty
            )
        )

    End Sub


    ' #129: a Markdown table reaches Help as "Header: value" lines, one
    ' row per paragraph, never as raw pipe rows.
    <TestMethod>
    Public Sub ToPlainText_WritesTableRowsAsHeaderValueLines()

        Dim markdown As String =
            "| Service | Sends |" & vbLf &
            "| --- | --- |" & vbLf &
            "| Update check | Nothing about you. |" & vbLf &
            "| DOI lookup (**Crossref**) | A DOI. |"

        Assert.AreEqual(
            "Service: Update check" & Environment.NewLine &
            "Sends: Nothing about you." & Environment.NewLine &
            Environment.NewLine &
            "Service: DOI lookup (Crossref)" & Environment.NewLine &
            "Sends: A DOI.",
            UserGuideService.ToPlainText(
                markdown
            )
        )

    End Sub


    <TestMethod>
    Public Sub ToPlainText_OverTheRealGuide_LeavesNoRawTableRow()

        Dim plain As String =
            UserGuideService.ToPlainText(
                File.ReadAllText(
                    UserGuideService.GuideFilePath()
                )
            )

        Dim raw As List(Of String) =
            plain.Replace(
                vbCrLf,
                vbLf
            ).Split(
                ChrW(10)
            ).Where(
                Function(line) line.TrimStart().StartsWith(
                    "|",
                    StringComparison.Ordinal
                )
            ).ToList()

        Assert.AreEqual(
            0,
            raw.Count,
            "Raw table rows reached Help, such as: " &
            String.Join(
                " / ",
                raw.Take(2)
            )
        )

    End Sub


    ' #129: the built-in fallback, shown when the shipped guide can't be
    ' read, names no surface that v0.6 removed, and the ones that replaced
    ' them.
    <TestMethod>
    Public Sub BuiltInFallback_NamesNoRemovedSurface()

        Dim fallback As String =
            UserGuideService.BuiltInFallback()

        For Each removed As String In {
            "Use Data",
            "Manuscript Details"
        }

            Assert.IsFalse(
                fallback.Contains(
                    removed,
                    StringComparison.Ordinal
                ),
                "The fallback names a removed surface: " & removed
            )

        Next

        For Each current As String In {
            "Import & Export",
            "Library page",
            "Journals page",
            "Settings > Backup Library"
        }

            StringAssert.Contains(
                fallback,
                current
            )

        Next

    End Sub


    ' #129: Open Guide on GitHub shows the running version's guide, from
    ' its release tag; a copy Setup did not install, which no tag need
    ' match, shows master's.
    <TestMethod>
    Public Sub GitHubGuideUrl_IsTheRunningVersionsTag()

        StringAssert.EndsWith(
            UserGuideService.GitHubGuideUrlFor(
                "0.9.2",
                developmentBuild:=False
            ),
            "/blob/v0.9.2/docs/USER_GUIDE.md"
        )

        StringAssert.EndsWith(
            UserGuideService.GitHubGuideUrlFor(
                "1.0.0-rc.1",
                developmentBuild:=False
            ),
            "/blob/v1.0.0-rc.1/docs/USER_GUIDE.md",
            "A Preview release has its own tag."
        )

        StringAssert.EndsWith(
            UserGuideService.GitHubGuideUrlFor(
                "0.9.2",
                developmentBuild:=True
            ),
            "/blob/master/docs/USER_GUIDE.md"
        )

        StringAssert.EndsWith(
            UserGuideService.GitHubGuideUrlFor(
                String.Empty,
                developmentBuild:=False
            ),
            "/blob/master/docs/USER_GUIDE.md",
            "No version, no tag."
        )

    End Sub


    ' #122: every file and folder the "Recovering your library" section names
    ' in backticks is one the core really writes, so a reader can find it. The
    ' section therefore puts only file and folder names in backticks.
    <TestMethod>
    Public Sub RecoveringYourLibrary_NamesOnlyFilesAndFoldersPaperRouteWrites()

        Dim guide As String =
            File.ReadAllText(
                UserGuideService.GuideFilePath()
            ).Replace(
                vbCrLf,
                vbLf
            )

        Dim start As Integer =
            guide.IndexOf(
                vbLf & "## Recovering your library" & vbLf,
                StringComparison.Ordinal
            )

        Assert.IsTrue(
            start >= 0,
            "The guide has a Recovering your library section."
        )

        Dim finish As Integer =
            guide.IndexOf(
                vbLf & "## ",
                start + 1,
                StringComparison.Ordinal
            )

        Dim section As String =
            guide.Substring(
                start,
                If(finish < 0, guide.Length, finish) - start
            )

        Dim named As List(Of String) =
            Regex.Matches(
                section,
                "`([^`]+)`"
            ).Cast(Of Match)().
            Select(Function(match) match.Groups(1).Value).
            Distinct().
            ToList()

        CollectionAssert.Contains(
            named,
            "removed",
            "The section names the removed folder."
        )

        ' #122: the copies PaperRoute makes on its own, each one findable.
        For Each expected As String In {"manuscripts.bak", "authors.bak", "backups", "recovery"}

            CollectionAssert.Contains(
                named,
                expected,
                "The section names " & expected & "."
            )

        Next

        Dim root As String =
            CreateTemporaryRoot()

        Try

            Dim manuscripts As New ManuscriptRepository(
                Path.Combine(root, "data"),
                Path.Combine(root, "library")
            )

            Dim authors As New AuthorLibraryRepository(
                Path.Combine(root, "data")
            )

            ' The folders by the names the core's own tests hold: a recovered
            ' file (PersistenceTests), the copy a restore makes first
            ' (BackupRestoreTests) and a file no longer needed
            ' (RemovedCopyOf in CoreTestSupport).
            Dim written As String() = {
                Path.GetFileName(manuscripts.DataFilePath),
                Path.GetFileName(manuscripts.BackupFilePath),
                Path.GetFileName(authors.DataFilePath),
                Path.GetFileName(authors.BackupFilePath),
                "recovery",
                "backups",
                ManagedLibraryService.RemovedFolderName
            }

            For Each name As String In named
                CollectionAssert.Contains(
                    written,
                    name,
                    "PaperRoute writes what the guide names: " & name
                )
            Next

        Finally

            DeleteTemporaryRoot(
                root
            )

        End Try

    End Sub

    ' #127: the guide has Installing and Uninstalling sections, and the
    ' README's own Installing section points at both. What they say about
    ' the Windows prompt and uninstalling is matched against the release
    ' certification record by hand (#147); it is not pinned here.
    <TestMethod>
    Public Sub TheGuideHasInstallingAndUninstallingSections()

        Dim guide As String =
            File.ReadAllText(
                UserGuideService.GuideFilePath()
            ).Replace(
                vbCrLf,
                vbLf
            )

        Dim readme As String =
            File.ReadAllText(
                Path.Combine(
                    TestRepository.Root(),
                    "README.md"
                )
            )

        For Each section As String In {
            "Installing",
            "Uninstalling"
        }

            StringAssert.Contains(
                guide,
                vbLf & "## " & section & vbLf,
                "The guide has a section: " & section
            )

            StringAssert.Contains(
                readme,
                "docs/USER_GUIDE.md#" & section.ToLowerInvariant(),
                "The README points at the guide's section: " & section
            )

        Next

        Dim installing As String =
            SectionText(
                guide,
                "Installing"
            )

        For Each named As String In {
            "SHA256SUMS.txt",
            "Get-FileHash",
            "Install Partially Succeeded",
            "Windows 11",
            "Preview"
        }

            StringAssert.Contains(
                installing,
                named,
                "Installing covers: " & named
            )

        Next

        Dim uninstalling As String =
            SectionText(
                guide,
                "Uninstalling"
            )

        For Each kept As String In {
            "%LocalAppData%\PaperRoute\",
            "Documents\PaperRoute Library"
        }

            StringAssert.Contains(
                uninstalling,
                kept,
                "Uninstalling names what stays: " & kept
            )

        Next

    End Sub


    ' #344: every bullet under "What changes on OSF" states an OSF fact,
    ' and each links to COS's own page. No link in the section goes
    ' anywhere but COS's two sites, so no third party stands in for COS.
    <TestMethod>
    Public Sub IfYourStudiesWereOnOsf_LinksEachOsfFactToCos()

        Dim section As String =
            SectionText(
                ReadGuide(),
                OsfHeading
            )

        Dim start As Integer =
            section.IndexOf(
                vbLf & "### What changes on OSF" & vbLf,
                StringComparison.Ordinal
            )

        Assert.IsTrue(
            start >= 0,
            "The section has a What changes on OSF part."
        )

        Dim finish As Integer =
            section.IndexOf(
                vbLf & "### ",
                start + 1,
                StringComparison.Ordinal
            )

        Dim facts As List(Of String) =
            section.Substring(
                start,
                If(finish < 0, section.Length, finish) - start
            ).Split(
                ChrW(10)
            ).Where(
                Function(line) line.StartsWith(
                    "- ",
                    StringComparison.Ordinal
                )
            ).ToList()

        ' The check has teeth: it reads the bullets, not none.
        Assert.IsTrue(
            facts.Count >= 6,
            "The OSF facts are read: " & facts.Count.ToString()
        )

        For Each fact As String In facts

            Assert.IsTrue(
                Regex.IsMatch(
                    fact,
                    "\]\(https://(www\.cos\.io|help\.osf\.io)/"
                ),
                "The fact links to COS's own page: " & fact
            )

        Next

        Dim links As List(Of String) =
            Regex.Matches(
                section,
                "https?://[^)\s]+"
            ).Select(
                Function(found) found.Value
            ).ToList()

        For Each link As String In links

            Assert.IsTrue(
                link.StartsWith("https://www.cos.io/", StringComparison.Ordinal) OrElse
                link.StartsWith("https://help.osf.io/", StringComparison.Ordinal),
                "The section links only to COS: " & link
            )

        Next

    End Sub


    ' #344: a sentence on v1.2 says what the roadmap plans, and neither it
    ' nor any sentence under "### Later" promises anything: no "will", no
    ' month, no year.
    <TestMethod>
    Public Sub IfYourStudiesWereOnOsf_PromisesNoLaterReleaseOrDate()

        Dim section As String =
            SectionText(
                ReadGuide(),
                OsfHeading
            )

        Const SentenceBreak As String = "(?<=[.!?])\s+|\n"

        Dim namesV12 As List(Of String) =
            Regex.Split(
                section,
                SentenceBreak
            ).Where(
                Function(sentence) sentence.Contains("v1.2", StringComparison.Ordinal) OrElse
                                   sentence.Contains("Open Science Studies", StringComparison.Ordinal)
            ).ToList()

        Assert.IsTrue(
            namesV12.Count >= 1,
            "The section has a sentence on v1.2."
        )

        For Each sentence As String In namesV12

            StringAssert.Contains(
                sentence,
                "plan",
                "The sentence says what is planned: " & sentence
            )

        Next

        Dim laterStart As Integer =
            section.IndexOf(
                vbLf & "### Later" & vbLf,
                StringComparison.Ordinal
            )

        Assert.IsTrue(
            laterStart >= 0,
            "The section has a Later part."
        )

        Dim checkedSentences As List(Of String) =
            namesV12.Concat(
                Regex.Split(
                    section.Substring(laterStart),
                    SentenceBreak
                ).Where(
                    Function(sentence) sentence.Trim().Length > 0
                )
            ).ToList()

        For Each sentence As String In checkedSentences

            Assert.IsFalse(
                Regex.IsMatch(
                    sentence,
                    "\bwill\b",
                    RegexOptions.IgnoreCase
                ),
                "The sentence promises nothing: " & sentence
            )

            Assert.IsFalse(
                Regex.IsMatch(
                    sentence,
                    "\b(January|February|March|April|May|June|July|August|September|October|November|December)\b"
                ),
                "The sentence names no month: " & sentence
            )

            Assert.IsFalse(
                Regex.IsMatch(
                    sentence,
                    "\b\d{4}\b"
                ),
                "The sentence names no year: " & sentence
            )

        Next

    End Sub


    ' #344: the controls the section names, by the captions they have in the
    ' 1.0.x app this guide describes (release/v1.0.x).
    <TestMethod>
    Public Sub IfYourStudiesWereOnOsf_NamesTheControlsByTheirCaptions()

        Dim section As String =
            SectionText(
                ReadGuide(),
                OsfHeading
            )

        For Each caption As String In {
            "Overview",
            "Journal, Preprint & Links...",
            "Related Web Links",
            "Add Link",
            "Preprint",
            "Save & Close",
            "Notes",
            "Add Reminder",
            "Export Packet...",
            "Backup Library..."
        }

            StringAssert.Contains(
                section,
                "**" & caption & "**",
                "The section names the control: " & caption
            )

        Next

    End Sub

    Private Const OsfHeading As String =
        "If your studies were on OSF"


    ' The shipped guide, with Unix line ends.
    Private Shared Function ReadGuide() As String

        Return File.ReadAllText(
            UserGuideService.GuideFilePath()
        ).Replace(
            vbCrLf,
            vbLf
        )

    End Function


    ' One "## " section of the guide, heading to the next "## ".
    Private Shared Function SectionText(
        guide As String,
        heading As String
    ) As String

        Dim start As Integer =
            guide.IndexOf(
                vbLf & "## " & heading & vbLf,
                StringComparison.Ordinal
            )

        Assert.IsTrue(
            start >= 0,
            "The guide has a section: " & heading
        )

        Dim finish As Integer =
            guide.IndexOf(
                vbLf & "## ",
                start + 1,
                StringComparison.Ordinal
            )

        Return guide.Substring(
            start,
            If(finish < 0, guide.Length, finish) - start
        )

    End Function


    ' #122: the move-to-another-computer answer links to the section that
    ' says where the files are.
    <TestMethod>
    Public Sub MoveToAnotherComputer_LinksToRecoveringYourLibrary()

        Dim guide As String =
            File.ReadAllText(
                UserGuideService.GuideFilePath()
            ).Replace(
                vbCrLf,
                vbLf
            )

        Dim start As Integer =
            guide.IndexOf(
                vbLf & "## How do I move PaperRoute to another computer?" & vbLf,
                StringComparison.Ordinal
            )

        Assert.IsTrue(
            start >= 0,
            "The guide answers how to move to another computer."
        )

        Dim finish As Integer =
            guide.IndexOf(
                vbLf & "## ",
                start + 1,
                StringComparison.Ordinal
            )

        Dim answer As String =
            guide.Substring(
                start,
                finish - start
            )

        StringAssert.Contains(
            answer,
            "[Recovering your library](",
            "The answer links to the section."
        )

        StringAssert.Contains(
            answer,
            "#recovering-your-library)",
            "The link goes to the section's heading."
        )

    End Sub


    ' #155: for 1.0, a packet or a report is what you share; a backup
    ' holds the whole library and moves it between your own computers.
    ' The sharing answer says so, beside Export Packet. It says the whole
    ' library, not everything: linked originals stay references, and a
    ' backup leaves out `removed` and the preferences.
    <TestMethod>
    Public Sub ShareAPacket_SaysABackupIsNotForSharing()

        Dim answer As String =
            SectionText(
                File.ReadAllText(
                    UserGuideService.GuideFilePath()
                ).Replace(
                    vbCrLf,
                    vbLf
                ),
                "How do I share a packet's files or keep a copy?"
            )

        For Each expected As String In {
            "A backup is for moving your own library",
            "not for sharing",
            "it holds your whole library"
        }

            StringAssert.Contains(
                answer,
                expected,
                "The sharing answer says: " & expected
            )

        Next

    End Sub


    ' #230: the guide's manuscript-page paragraph names what the page's ⋯ menu
    ' holds in 1.0.x (release/v1.0.x, Form1.ManuscriptPage.vb). Copy Citation
    ' and View Route are buttons beside the menu, and its sentence leaves them
    ' out.
    <TestMethod>
    Public Sub TheManuscriptPageParagraphNamesTheMoreMenu()

        Dim captions As String() = {
            "Route Report...",
            "Check for Publication...",
            "Delete Manuscript..."
        }

        Dim more As String =
            ChrW(&H22EF)

        Dim paragraph As String =
            SectionText(
                File.ReadAllText(
                    UserGuideService.GuideFilePath()
                ).Replace(
                    vbCrLf,
                    vbLf
                ),
                "The manuscript page"
            ).Split(
                ChrW(10)
            ).Single(
                Function(line) line.Contains("**" & more & "**", StringComparison.Ordinal)
            )

        ' The sentence or semicolon clause that names the menu.
        Dim menuClause As String =
            Regex.Split(
                paragraph,
                "(?<=[.;])\s+"
            ).Single(
                Function(clause) clause.Contains(more, StringComparison.Ordinal)
            )

        Dim afterMenu As String =
            menuClause.Substring(
                menuClause.IndexOf(more, StringComparison.Ordinal)
            )

        For Each caption As String In captions

            StringAssert.Contains(
                afterMenu,
                "**" & caption & "**",
                "The guide names " & caption & " after the menu: " & menuClause
            )

        Next

        For Each button As String In {
            "Copy Citation",
            "View Route"
        }

            Assert.IsFalse(
                menuClause.Contains(button, StringComparison.Ordinal),
                button & " is beside the menu, not in it: " & menuClause
            )

        Next

    End Sub


    ' #139: the guide's Accessibility section lists every keyboard shortcut of
    ' 1.0.x: its table of window-wide shortcuts is exactly the keys
    ' Form1.ProcessCmdKey acts on there (release/v1.0.x), and every key another
    ' of its key handlers acts on is named in the section. The lists were read
    ' from that source. The new guide's shortcuts are held to the key map by
    ' GuideTests.TheShortcutsOfTheGuideAreTheKeyMap, in
    ' PaperRoute.Desktop.Tests.
    <TestMethod>
    Public Sub TheAccessibilitySectionListsEveryShortcut()

        Dim section As String =
            SectionText(
                File.ReadAllText(
                    UserGuideService.GuideFilePath()
                ).Replace(
                    vbCrLf,
                    vbLf
                ),
                "Accessibility"
            )

        Dim commands As String() = {
            "Ctrl+S", "Ctrl+F", "Ctrl+1", "Ctrl+2", "Ctrl+3", "Ctrl+4", "Ctrl+5", "Ctrl+6",
            "Alt+Left", "Browser Back", "Alt+Right", "Browser Forward", "F1"
        }

        Dim listed As New HashSet(Of String)(
            section.Split(ChrW(10)).
                Select(Function(line) Regex.Match(line, "^\|\s*\*\*([^*]+)\*\*\s*\|")).
                Where(Function(match) match.Success).
                Select(Function(match) match.Groups(1).Value),
            StringComparer.Ordinal
        )

        CollectionAssert.AreEquivalent(
            commands.OrderBy(Function(item) item, StringComparer.Ordinal).ToList(),
            listed.OrderBy(Function(item) item, StringComparer.Ordinal).ToList(),
            "The table lists " & String.Join(", ", listed) & "; 1.0.x handles " & String.Join(", ", commands)
        )

        For Each key As String In {
            "Enter", "Space", "Tab", "Up", "Down", "Left", "Right", "Backspace", "Delete", "F1", "Ctrl+F"
        }

            StringAssert.Contains(
                section,
                "**" & key & "**",
                "The Accessibility section names " & key & "."
            )

        Next

    End Sub

End Class
