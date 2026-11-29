Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting

' The repository's own documents, read as files: what they promise about
' supported versions, security updates and 1.0. Each check names the
' words it looks for, so a failure doesn't print a whole file.
<TestClass>
Public Class RepositoryDocsTests

    ' #153: only the 0.9 releases update straight to 1.0, and Windows 11
    ' on x64 is the one Windows that is tested. The upgrade notes and the
    ' security policy each say so under "Supported versions", in the
    ' guide's words for Windows, so the three cannot drift apart.
    ' The guide's sentence is a guard: it predates #153, so only the other
    ' two documents could fail before it.
    <TestMethod>
    Public Sub TheUpgradeNotesAndSecurityPolicyNameTheSupportedVersions()

        Const untested As String =
            "Windows 10 and Windows on ARM may work, but they are not tested."

        ' #153's decision, worded for what the update check does: an older
        ' version is offered 1.0 too, so the documents say which path is
        ' supported and what to do before taking the other one.
        Const updatePath As String =
            "Only the 0.9 releases are supported for updating straight to 1.0. An older version's update check offers 1.0 as well: the migration tests cover that update, but no release certification does, so create a backup with **Settings → Backup Library...** first."

        StringAssert.Contains(
            Section(
                ReadDocument(
                    Path.Combine("docs", "USER_GUIDE.md")
                ),
                "## Installing"
            ),
            untested,
            "The guide's Installing section says which Windows versions are not tested."
        )

        For Each document As String In {
            "UPGRADE_NOTES.md",
            Path.Combine(".github", "SECURITY.md")
        }

            Dim supported As String =
                Section(
                    ReadDocument(
                        document
                    ),
                    "## Supported versions"
                )

            Assert.IsFalse(
                supported.Contains(
                    "certified",
                    StringComparison.Ordinal
                ),
                document & " promises nothing about certification under Supported versions."
            )

            For Each expected As String In {
                "Windows 11",
                "x64",
                untested,
                updatePath
            }

                StringAssert.Contains(
                    supported,
                    expected,
                    document & " says under Supported versions: " & expected
                )

            Next

        Next

    End Sub


    ' #154: PaperRoute bundles the .NET runtime, so a runtime security fix
    ' reaches users only in a PaperRoute release. The security policy
    ' states the best-effort target in one paragraph: what affects
    ' PaperRoute, how the fix arrives, and the issue that gives the signal.
    <TestMethod>
    Public Sub TheSecurityPolicyStatesTheRuntimeUpdateTarget()

        Dim paragraph As String =
            Section(
                ReadDocument(
                    Path.Combine(".github", "SECURITY.md")
                ),
                "## Supported versions"
            ).Split(
                ChrW(10)
            ).FirstOrDefault(
                Function(line) line.Contains(
                    "30 days",
                    StringComparison.Ordinal
                )
            )

        Assert.IsNotNull(
            paragraph,
            "Supported versions has a paragraph with the 30-day target."
        )

        For Each expected As String In {
            ".NET runtime",
            "best-effort",
            "component PaperRoute ships",
            "update check",
            "/issues/144)"
        }

            StringAssert.Contains(
                paragraph,
                expected,
                "The runtime paragraph says: " & expected
            )

        Next

    End Sub


    ' #148: each decision 1.0 needed (#152 to #156), and each default
    ' adopted without a decision issue (onboarding, #130; Portable.zip,
    ' #149), has a dated paragraph in the roadmap linking the issue that
    ' does the work.
    <TestMethod>
    Public Sub TheRoadmapRecordsEachDispositionWithItsDate()

        Dim paragraphs As String() =
            Section(
                ReadDocument(
                    "ROADMAP.md"
                ),
                "## Decisions and deferrals"
            ).Split(
                ChrW(10)
            ).Where(
                Function(line) line.StartsWith(
                    "**",
                    StringComparison.Ordinal
                )
            ).ToArray()

        Dim dated As New Regex(
            "(January|February|March|April|May|June|July|August|September|October|November|December) \d{1,2}, \d{4}"
        )

        For Each issue As Integer In {152, 153, 154, 155, 156, 130, 149}

            Dim paragraph As String =
                paragraphs.FirstOrDefault(
                    Function(line) line.Contains(
                        "/issues/" & issue.ToString() & ")",
                        StringComparison.Ordinal
                    )
                )

            Assert.IsNotNull(
                paragraph,
                "A paragraph under Decisions and deferrals links #" & issue.ToString() & "."
            )

            Assert.IsTrue(
                dated.IsMatch(paragraph),
                "The paragraph for #" & issue.ToString() & " is dated: " & paragraph
            )

        Next

    End Sub


    ' #148: what 1.0 knowingly leaves as it is, in one list #44 can cite.
    ' The scaling entry is #93's not-converted list as it stood when
    ' written; it is updated when #93 lands. It is not counted against the
    ' code, so a #93 conversion doesn't fail a roadmap test.
    <TestMethod>
    Public Sub TheResidualLimitationsAreListedInOnePlace()

        Dim limitations As String =
            Section(
                ReadDocument(
                    "ROADMAP.md"
                ),
                "## Residual limitations"
            )

        For Each expected As String In {
            "Schema 10",
            "Crossref, ORCID, BibTeX and RIS imports",
            "/issues/93)",
            "docs/USER_GUIDE.md#what-windows-draws",
            "contrast theme",
            "`removed`",
            "recovery draft",
            "CODE_SIGNING.md",
            "docs/USER_GUIDE.md#screen-readers"
        }

            StringAssert.Contains(
                limitations,
                expected,
                "The list covers: " & expected
            )

        Next

    End Sub


    ' #148: onboarding for 1.0 is the welcome, the example library and the
    ' welcome's Quick Start link (#130); the guided tutorial comes after
    ' 1.0. No sentence in the roadmap or the guide promises one sooner.
    <TestMethod>
    Public Sub NothingPromisesATutorialBeforeVersion1()

        For Each document As String In {
            "ROADMAP.md",
            Path.Combine("docs", "USER_GUIDE.md")
        }

            Dim promises As List(Of String) =
                Regex.Split(
                    ReadDocument(
                        document
                    ),
                    "(?<=[.!?])\s+|\n"
                ).Where(
                    Function(sentence) Regex.IsMatch(
                        sentence,
                        "tutorial|guided onboarding",
                        RegexOptions.IgnoreCase
                    ) AndAlso Not sentence.Contains(
                        "after 1.0",
                        StringComparison.Ordinal
                    )
                ).ToList()

            Assert.AreEqual(
                0,
                promises.Count,
                document & " promises a tutorial before 1.0: " & String.Join(" | ", promises)
            )

        Next

    End Sub


    ' #148: the README's build badge is captioned with the name the
    ' workflow runs under, as the Actions page shows it.
    <TestMethod>
    Public Sub TheReadmeBadgeIsCaptionedWithTheWorkflowsName()

        Dim workflow As String =
            ReadDocument(
                Path.Combine(".github", "workflows", "build.yml")
            ).Split(
                ChrW(10)
            ).First(
                Function(line) line.StartsWith(
                    "name:",
                    StringComparison.Ordinal
                )
            ).Substring(
                "name:".Length
            ).Trim()

        Dim badge As Match =
            Regex.Match(
                ReadDocument(
                    "README.md"
                ),
                "\[!\[([^\]]+)\]\([^)]+/actions/workflows/build\.yml/badge\.svg\)\]"
            )

        Assert.IsTrue(
            badge.Success,
            "The README shows the build workflow's badge."
        )

        Assert.AreEqual(
            workflow,
            badge.Groups(1).Value,
            "The badge is captioned with the workflow's name."
        )

    End Sub


    ' #44, the maintainer's decision 5 of November 2, 2026: release.yml
    ' refuses a tag whose commit is not on master, before it sets up,
    ' builds, packs, uploads or publishes anything. Their decision of
    ' November 21 lets a 1.0 patch come from release/v1.0.x, and no other
    ' branch is named. Pull requests never run release.yml, and a
    ' release tag can be neither moved nor deleted, so a check dropped or
    ' moved later would otherwise show only on a real tag. CI runs the
    ' script's own tests (Test-ReleaseTagChecks.ps1).
    <TestMethod>
    Public Sub TheReleaseWorkflowRefusesATagNotOnMasterBeforeItBuilds()

        Const stepPrefix As String =
            "      - name: "

        Dim lines As String() =
            ReadDocument(
                Path.Combine(".github", "workflows", "release.yml")
            ).Split(
                ChrW(10)
            )

        Dim steps As List(Of Integer) =
            Enumerable.Range(
                0,
                lines.Length
            ).Where(
                Function(index) lines(index).StartsWith(
                    stepPrefix,
                    StringComparison.Ordinal
                )
            ).ToList()

        Assert.IsTrue(
            steps.Count > 2,
            "release.yml has a step after the tag check."
        )

        Assert.AreEqual(
            "Check out repository",
            lines(steps(0)).Substring(stepPrefix.Length).Trim(),
            "The checkout is release.yml's first step."
        )

        Assert.AreEqual(
            "Reject a tag whose commit is not on master or its release branch",
            lines(steps(1)).Substring(stepPrefix.Length).Trim(),
            "The tag check comes right after the checkout, before any other step."
        )

        Dim check As String =
            String.Join(
                vbLf,
                lines.Skip(steps(1)).Take(steps(2) - steps(1))
            )

        StringAssert.Contains(
            check,
            "./.github/scripts/Assert-ReleaseTagBranch.ps1 -Tag $env:GITHUB_REF_NAME -Commit $env:GITHUB_SHA",
            "The tag check runs the script on the pushed tag."
        )

        Dim script As String =
            ReadDocument(
                Path.Combine(".github", "scripts", "Assert-ReleaseTagBranch.ps1")
            )

        For Each expected As String In {
            "$releaseBranches = @{ '1.0' = 'release/v1.0.x' }",
            "foreach ($branch in $branches)",
            "git merge-base --is-ancestor $sha ""refs/remotes/$Remote/$branch""",
            "Release tag '$Tag' is at $sha, which is not on $($branches -join ' or ')."
        }

            StringAssert.Contains(
                script,
                expected,
                "The tag check runs or says: " & expected
            )

        Next

        StringAssert.Contains(
            ReadDocument(
                Path.Combine(".github", "workflows", "build.yml")
            ),
            "run: ./ManualCertification/Test-ReleaseTagChecks.ps1 -RunName ci",
            "CI runs the tag check's tests."
        )

    End Sub


    ' #437, the release design's RW0: release.yml can be started by hand,
    ' which the rehearsals will use, and until they exist such a run must
    ' do nothing. So every job runs only for a pushed v tag, whatever
    ' started the run and from whichever branch. Like the tag check above,
    ' a condition dropped or loosened later would otherwise show only on a
    ' real tag, or in a run nobody meant to start.
    <TestMethod>
    Public Sub TheReleaseWorkflowsJobsRunOnlyForAPushedVersionTag()

        Const condition As String =
            ReleaseJobCondition & vbLf

        Dim workflow As String =
            ReadDocument(
                Path.Combine(".github", "workflows", "release.yml")
            )

        Dim jobs As New List(Of String)

        Dim problems As List(Of String) =
            ReleaseJobConditionProblems(
                workflow,
                jobs
            )

        Assert.AreEqual(
            String.Empty,
            String.Join(" ", problems),
            "No job of release.yml can run for anything but a pushed v tag."
        )

        Assert.IsTrue(
            jobs.Count > 0,
            "release.yml's jobs were read."
        )

        ' Teeth: each of these lets a job run for something else, or hides
        ' the rule from this test, and each must be reported.
        StringAssert.Contains(
            workflow,
            condition,
            "release.yml has the condition to doctor."
        )

        Dim doctored As New Dictionary(Of String, String) From {
            {"no condition", workflow.Replace(condition, String.Empty)},
            {"either half is enough", workflow.Replace(condition, condition.Replace("&&", "||"))},
            {"any push", workflow.Replace(condition, "    if: github.event_name == 'push'" & vbLf)},
            {"any tag", workflow.Replace(condition, condition.Replace("refs/tags/v", "refs/tags/"))},
            {"a run started by hand too", workflow.Replace(condition, condition.Replace(vbLf, " || github.event_name == 'workflow_dispatch'" & vbLf))},
            {"the condition on a step", workflow.Replace(condition, "    " & condition)},
            {"two conditions", workflow.Replace(condition, condition & "    if: always()" & vbLf)},
            {"a second job without it", workflow.TrimEnd() & vbLf & "  another:" & vbLf & "    runs-on: windows-latest" & vbLf & "    steps:" & vbLf & "      - run: echo" & vbLf},
            {"a second job whose name line is not plain", workflow.TrimEnd() & vbLf & "  another: # as a rehearsal" & vbLf & "    runs-on: windows-latest" & vbLf & "    steps:" & vbLf & "      - run: echo" & vbLf}
        }

        For Each pair As KeyValuePair(Of String, String) In doctored

            Assert.AreNotEqual(
                workflow,
                pair.Value,
                "The file was doctored: " & pair.Key
            )

            Assert.IsTrue(
                ReleaseJobConditionProblems(
                    pair.Value,
                    New List(Of String)
                ).Count > 0,
                "Not reported: " & pair.Key
            )

        Next

    End Sub


    ' #437, RW0, the release design's part 2.6: the hand-started trigger
    ' carries the three inputs the rehearsals will read, with the choices
    ' the design names, and each defaults to the careful one: Preview, the
    ' rehearsal's own identity, and no draft kept. The tag trigger stays as
    ' it was. Comments and the inputs' descriptions are set aside; every
    ' other line of the triggers is pinned, so an input or a trigger added
    ' later is a change someone has to make here too.
    <TestMethod>
    Public Sub TheReleaseWorkflowsHandStartedInputsAreTheDesigns()

        Dim lines As String() =
            ReadDocument(
                Path.Combine(".github", "workflows", "release.yml")
            ).Split(
                ChrW(10)
            )

        Dim start As Integer =
            Array.IndexOf(
                lines,
                "on:"
            )

        Assert.IsTrue(
            start >= 0,
            "release.yml has its triggers under ""on:""."
        )

        Dim triggers As New List(Of String)

        Dim described As Integer = 0

        For index As Integer = start + 1 To lines.Length - 1

            Dim line As String =
                lines(index)

            Dim text As String =
                line.Trim()

            If line.Length > 0 AndAlso
                Not Char.IsWhiteSpace(line.Chars(0)) AndAlso
                Not text.StartsWith("#", StringComparison.Ordinal) Then

                Exit For

            End If

            If text.Length = 0 OrElse
                text.StartsWith("#", StringComparison.Ordinal) Then

                Continue For

            End If

            If text.StartsWith("description:", StringComparison.Ordinal) Then

                If text.Substring("description:".Length).Trim().Trim("'"c, """"c).Trim().Length > 0 Then

                    described += 1

                End If

                Continue For

            End If

            triggers.Add(
                line.TrimEnd()
            )

        Next

        Dim expected As String() = {
            "  push:",
            "    tags:",
            "      - 'v*'",
            "  workflow_dispatch:",
            "    inputs:",
            "      track:",
            "        type: choice",
            "        options:",
            "          - preview",
            "          - stable",
            "        default: preview",
            "      identity:",
            "        type: choice",
            "        options:",
            "          - rehearsal",
            "          - release",
            "        default: rehearsal",
            "      keep_draft:",
            "        type: boolean",
            "        default: false"
        }

        Assert.AreEqual(
            String.Join(vbLf, expected),
            String.Join(vbLf, triggers),
            "release.yml starts for a pushed v tag, or by hand with the design's three inputs, their choices and their defaults."
        )

        Assert.AreEqual(
            3,
            described,
            "Each of the three inputs says what it is for."
        )

    End Sub


    ' The one condition a job of release.yml carries, as its line reads.
    Private Const ReleaseJobCondition As String =
        "    if: github.event_name == 'push' && startsWith(github.ref, 'refs/tags/v')"


    ' What lets a job of release.yml run for anything but a pushed v tag: a
    ' job without the one condition, with another, or with more than one.
    ' A job is a key two spaces in under "jobs:", and its own condition is
    ' an "if:" four spaces in; a step's condition sits deeper and does not
    ' count. Each job's name is added to jobs.
    Private Shared Function ReleaseJobConditionProblems(
        workflow As String,
        jobs As List(Of String)
    ) As List(Of String)

        Const expected As String =
            ReleaseJobCondition

        Dim problems As New List(Of String)

        Dim lines As String() =
            workflow.Split(
                ChrW(10)
            )

        Dim start As Integer =
            Array.IndexOf(
                lines,
                "jobs:"
            )

        If start < 0 Then

            problems.Add(
                "release.yml has no ""jobs:"" line."
            )

            Return problems

        End If

        Dim jobKey As New Regex(
            "^  ([A-Za-z_][A-Za-z0-9_-]*):\s*$"
        )

        Dim current As String = Nothing

        Dim conditions As New List(Of String)

        ' One line past the end closes the last job.
        For index As Integer = start + 1 To lines.Length

            Dim line As String =
                If(
                    index < lines.Length,
                    lines(index),
                    "end:"
                )

            Dim key As Match =
                jobKey.Match(
                    line
                )

            Dim topLevel As Boolean =
                line.Length > 0 AndAlso
                Not Char.IsWhiteSpace(line.Chars(0)) AndAlso
                Not line.StartsWith("#", StringComparison.Ordinal)

            If key.Success OrElse topLevel Then

                If current IsNot Nothing AndAlso
                    (conditions.Count <> 1 OrElse
                    Not String.Equals(conditions(0), expected, StringComparison.Ordinal)) Then

                    problems.Add(
                        "The job '" & current & "' has " &
                        If(
                            conditions.Count = 0,
                            "no condition of its own",
                            "the condition " & String.Join(" and ", conditions.Select(Function(found) "'" & found.Trim() & "'"))
                        ) &
                        ", not '" & expected.Trim() & "'."
                    )

                End If

                conditions.Clear()

                current = Nothing

                If topLevel Then

                    Exit For

                End If

                current =
                    key.Groups(1).Value

                jobs.Add(
                    current
                )

            ElseIf line.Length > 2 AndAlso
                line.StartsWith("  ", StringComparison.Ordinal) AndAlso
                Not Char.IsWhiteSpace(line.Chars(2)) AndAlso
                line.Chars(2) <> "#"c Then

                ' A job's name written another way (with a comment after
                ' it, in quotes, as an alias) would otherwise be read as a
                ' line of the job before it, and its job never judged.
                problems.Add(
                    "The line '" & line.Trim() & "' sits where a job's name does and is not a plain name."
                )

            ElseIf current IsNot Nothing AndAlso
                line.StartsWith("    if:", StringComparison.Ordinal) Then

                conditions.Add(
                    line.TrimEnd()
                )

            End If

        Next

        If jobs.Count = 0 Then

            problems.Add(
                "release.yml has no job under ""jobs:""."
            )

        End If

        Return problems

    End Function


    ' #156, recorded with #148: the 1.0 bar's accessibility claim is the
    ' one the maintainer decided, and it points at what was tested.
    <TestMethod>
    Public Sub TheOneZeroBarSaysWhatAccessibleMeans()

        Dim bar As String =
            Section(
                ReadDocument(
                    "ROADMAP.md"
                ),
                "## COMPLETE — v1.0 Trusted Research Workflow"
            )

        Assert.IsFalse(
            bar.Contains(
                "accessible keyboard-first UI",
                StringComparison.Ordinal
            ),
            "The 1.0 bar no longer leaves accessible undefined."
        )

        For Each expected As String In {
            "keyboard-complete",
            "Narrator",
            "contrast themes",
            "docs/USER_GUIDE.md#accessibility",
            "/issues/156)"
        }

            StringAssert.Contains(
                bar,
                expected,
                "The 1.0 bar says: " & expected
            )

        Next

    End Sub


    ' #343: WinGet knows an installed PaperRoute by the Apps entry that
    ' Velopack's Setup writes. Its key is release.yml's --packId, its name
    ' --packTitle and its publisher --packAuthors. Each manifest version
    ' in packaging\winget names the same three, so a rename on either side
    ' fails here instead of in "winget upgrade".
    <TestMethod>
    Public Sub TheWinGetManifestMatchesTheVelopackPackMetadata()

        Dim workflow As String =
            ReadDocument(
                Path.Combine(".github", "workflows", "release.yml")
            )

        Dim packId As String =
            PackOption(workflow, "packId")

        Dim packTitle As String =
            PackOption(workflow, "packTitle")

        Dim packAuthors As String =
            PackOption(workflow, "packAuthors")

        For Each version As String In WinGetManifestVersions()

            For Each manifestFile As String In WinGetManifestFiles

                Assert.AreEqual(
                    packId,
                    ManifestValue(
                        ReadWinGetManifest(version, manifestFile),
                        "PackageIdentifier"
                    ),
                    version & "\" & manifestFile & " is for release.yml's --packId."
                )

            Next

            Dim installer As String =
                ReadWinGetManifest(version, WinGetManifestFiles(1))

            Dim locale As String =
                ReadWinGetManifest(version, WinGetManifestFiles(2))

            Assert.AreEqual(
                packId,
                ManifestValue(installer, "ProductCode"),
                version & ": the installer's ProductCode is the Apps entry's key, --packId."
            )

            Assert.AreEqual(
                packTitle,
                ManifestValue(locale, "PackageName"),
                version & ": PackageName is the Apps entry's name, --packTitle."
            )

            Assert.AreEqual(
                packAuthors,
                ManifestValue(locale, "Publisher"),
                version & ": Publisher is the Apps entry's publisher, --packAuthors."
            )

        Next

    End Sub


    ' #343: each manifest version folder is wholly for that version's
    ' Stable Setup, as the release publishes it, so a copy made for the
    ' next version cannot keep the last one's URL, links or hash. Each
    ' release builds its own Setup, so no two versions share a hash; a
    ' wrong new hash can't be caught offline: only its form is checked.
    <TestMethod>
    Public Sub TheWinGetManifestPointsAtThatVersionsStableSetup()

        Dim manifestTypes As String() =
            {"version", "installer", "defaultLocale"}

        Dim hashes As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

        For Each version As String In WinGetManifestVersions()

            Dim manifestVersion As String =
                ManifestValue(
                    ReadWinGetManifest(version, WinGetManifestFiles(0)),
                    "ManifestVersion"
                )

            For index As Integer = 0 To WinGetManifestFiles.Length - 1

                Dim manifest As String =
                    ReadWinGetManifest(version, WinGetManifestFiles(index))

                Dim name As String =
                    version & "\" & WinGetManifestFiles(index)

                Assert.AreEqual(
                    version,
                    ManifestValue(manifest, "PackageVersion"),
                    name & " carries its folder's version."
                )

                Assert.AreEqual(
                    manifestVersion,
                    ManifestValue(manifest, "ManifestVersion"),
                    name & " has the same ManifestVersion as the version file."
                )

                Assert.AreEqual(
                    manifestTypes(index),
                    ManifestValue(manifest, "ManifestType"),
                    name & " has its ManifestType."
                )

            Next

            Dim installer As String =
                ReadWinGetManifest(version, WinGetManifestFiles(1))

            Assert.AreEqual(
                "https://github.com/JUhalt/PaperRoute-Tracker/releases/download/v" & version & "/JUhalt.PaperRouteTracker-stable-Setup.exe",
                ManifestValue(installer, "InstallerUrl"),
                version & ": InstallerUrl is that release's Stable Setup."
            )

            Dim hash As String =
                ManifestValue(installer, "InstallerSha256")

            Assert.IsTrue(
                Regex.IsMatch(hash, "^[0-9A-F]{64}$"),
                version & ": InstallerSha256 is 64 upper-case hex digits: " & hash
            )

            Assert.IsFalse(
                hashes.ContainsKey(hash),
                version & ": InstallerSha256 is " & If(hashes.ContainsKey(hash), hashes(hash), "") & "'s too; each release's Setup has its own hash."
            )

            hashes(hash) = version

            For Each expected As KeyValuePair(Of String, String) In {
                New KeyValuePair(Of String, String)("InstallerType", "exe"),
                New KeyValuePair(Of String, String)("Scope", "user"),
                New KeyValuePair(Of String, String)("Silent", "--silent"),
                New KeyValuePair(Of String, String)("SilentWithProgress", "--silent")
            }

                Assert.AreEqual(
                    expected.Value,
                    ManifestValue(installer, expected.Key),
                    version & ": the installer's " & expected.Key & "."
                )

            Next

            Dim locale As String =
                ReadWinGetManifest(version, WinGetManifestFiles(2))

            For Each key As String In {"PrivacyUrl", "LicenseUrl", "DocumentUrl"}

                StringAssert.Contains(
                    ManifestValue(locale, key),
                    "/blob/v" & version & "/",
                    version & ": " & key & " points at that version's tag."
                )

            Next

            Assert.AreEqual(
                "https://github.com/JUhalt/PaperRoute-Tracker/releases/tag/v" & version,
                ManifestValue(locale, "ReleaseNotesUrl"),
                version & ": ReleaseNotesUrl is that version's release."
            )

        Next

    End Sub


    ' The three files of a WinGet manifest version, in the order the tests
    ' use: the version file, the installer and the default locale.
    Private Shared ReadOnly WinGetManifestFiles As String() = {
        "JUhalt.PaperRouteTracker.yaml",
        "JUhalt.PaperRouteTracker.installer.yaml",
        "JUhalt.PaperRouteTracker.locale.en-US.yaml"
    }


    ' The folder that holds one folder per manifest version, on the path
    ' microsoft/winget-pkgs uses.
    Private Shared ReadOnly WinGetPackageFolder As String =
        Path.Combine("packaging", "winget", "manifests", "j", "JUhalt", "PaperRouteTracker")


    ' The versions packaging\winget has a manifest for: at least one.
    Private Shared Function WinGetManifestVersions() As String()

        Dim folder As String =
            Path.Combine(
                TestRepository.Root(),
                WinGetPackageFolder
            )

        Assert.IsTrue(
            Directory.Exists(folder),
            "The repository has " & WinGetPackageFolder & "."
        )

        Dim versions As String() =
            Directory.GetDirectories(
                folder
            ).Select(
                Function(versionFolder) Path.GetFileName(versionFolder)
            ).ToArray()

        Assert.IsTrue(
            versions.Length > 0,
            WinGetPackageFolder & " has a version folder."
        )

        Return versions

    End Function


    ' One file of a WinGet manifest version.
    Private Shared Function ReadWinGetManifest(
        version As String,
        manifestFile As String
    ) As String

        Return ReadDocument(
            Path.Combine(
                WinGetPackageFolder,
                version,
                manifestFile
            )
        )

    End Function


    ' A WinGet manifest's value for a key: the first line that, after its
    ' indent and any list dash, starts with the key and a colon. The
    ' manifests are flat, and no key appears twice in one file, so no YAML
    ' reader is needed. Quotes around a value are taken off.
    Private Shared Function ManifestValue(
        manifest As String,
        key As String
    ) As String

        Dim entry As String =
            manifest.Split(
                ChrW(10)
            ).Select(
                Function(line) line.TrimStart(" "c, "-"c)
            ).FirstOrDefault(
                Function(line) line.StartsWith(
                    key & ":",
                    StringComparison.Ordinal
                )
            )

        Assert.IsNotNull(
            entry,
            "The manifest has a value for " & key & "."
        )

        Return entry.Substring(
            key.Length + 1
        ).Trim().Trim(
            "'"c,
            """"c
        )

    End Function


    ' The value release.yml's vpk pack step gives an option, without its
    ' quotes.
    Private Shared Function PackOption(
        workflow As String,
        name As String
    ) As String

        Dim found As Match =
            Regex.Match(
                workflow,
                "--" & name & " +(""[^""]*""|\S+)"
            )

        Assert.IsTrue(
            found.Success,
            "release.yml's pack step sets --" & name & "."
        )

        Return found.Groups(1).Value.Trim(
            """"c
        )

    End Function


    ' A file in the repository, with its line endings made plain.
    Private Shared Function ReadDocument(
        relativePath As String
    ) As String

        Return File.ReadAllText(
            Path.Combine(
                TestRepository.Root(),
                relativePath
            )
        ).Replace(
            vbCrLf,
            vbLf
        )

    End Function


    ' A Markdown section: its heading line, up to the next heading of the
    ' same level or higher.
    Private Shared Function Section(
        document As String,
        heading As String
    ) As String

        Dim lines As String() =
            document.Split(
                ChrW(10)
            )

        Dim start As Integer =
            Array.IndexOf(
                lines,
                heading
            )

        Assert.IsTrue(
            start >= 0,
            "The document has a section: " & heading
        )

        Dim higher As New Regex(
            "^#{1," & heading.IndexOf(" "c).ToString() & "} "
        )

        Dim finish As Integer =
            start + 1

        While finish < lines.Length AndAlso
              Not higher.IsMatch(lines(finish))

            finish += 1

        End While

        Return String.Join(
            vbLf,
            lines.Skip(start).Take(finish - start)
        )

    End Function

End Class
