Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Services

' The files that ask before they open (#117), moved into the core (core
' stage 2, step 10). The list is PaperRoute 1.0.x's, written out here as
' literals: a type added or dropped changes which files ask, on Windows
' too, and must change this test on purpose.
<TestClass>
Public Class ProgramFileRuleTests

    Private Shared ReadOnly ReleasedTypes As String() = {
        ".exe", ".com", ".scr", ".pif", ".msi", ".msp",
        ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe",
        ".js", ".jse", ".wsf", ".wsh", ".hta", ".reg",
        ".lnk", ".url", ".cpl", ".jar", ".appx", ".msix"
    }


    <TestMethod>
    Public Sub TheTypesAreExactlyTheTwentyFourOf101()

        Dim types As String() = ProgramFileRule.Extensions()

        Assert.AreEqual(24, types.Length)
        CollectionAssert.AreEquivalent(ReleasedTypes, types)

    End Sub


    <TestMethod>
    Public Sub EachTypeIsAProgramInAnyCaseAndWithTrailingDotsOrSpaces()

        For Each extension As String In ReleasedTypes

            Assert.IsTrue(ProgramFileRule.IsProgramOrScript("C:\PaperRoute Library\letter" & extension), extension)
            Assert.IsTrue(ProgramFileRule.IsProgramOrScript("C:\PaperRoute Library\letter" & extension.ToUpperInvariant()), extension)
            Assert.IsTrue(ProgramFileRule.IsProgramOrScript("C:\PaperRoute Library\letter" & extension & " ."), extension)

        Next

        For Each other As String In {".docx", ".pdf", ".html", ".txt", ".xlsx", ""}
            Assert.IsFalse(ProgramFileRule.IsProgramOrScript("C:\PaperRoute Library\letter" & other), other)
        Next

        Assert.IsFalse(ProgramFileRule.IsProgramOrScript(Nothing))
        Assert.IsFalse(ProgramFileRule.IsProgramOrScript("   "))

    End Sub


    <TestMethod>
    Public Sub OpenAsksBeforeAProgramAndNotBeforeADocument()

        Dim asked As New List(Of String)()
        Dim started As New List(Of String)()

        ProgramFileRule.Open("letter.exe", Function(candidate) Answer(asked, candidate, False), AddressOf started.Add)
        CollectionAssert.AreEqual({"letter.exe"}, asked)
        Assert.AreEqual(0, started.Count, "No leaves it closed.")

        ProgramFileRule.Open("letter.exe", Function(candidate) Answer(asked, candidate, True), AddressOf started.Add)
        CollectionAssert.AreEqual({"letter.exe"}, started, "Yes opens it.")

        asked.Clear()
        started.Clear()
        ProgramFileRule.Open("letter.docx", Function(candidate) Answer(asked, candidate, False), AddressOf started.Add)
        Assert.AreEqual(0, asked.Count, "A document opens without a question.")
        CollectionAssert.AreEqual({"letter.docx"}, started)

    End Sub


    ' Each system's own types, in any case, ask there and leave Windows as it
    ' was; the Windows types ask on every system.
    <TestMethod>
    <DataRow(CInt(ProgramFileSystem.Linux), ".desktop .AppImage .run .bin .jnlp .sh .bash .csh .ksh .zsh .deb .rpm .snap .flatpak .flatpakref .flatpakrepo")>
    <DataRow(CInt(ProgramFileSystem.MacOS), ".app .command .tool .terminal .jnlp .sh .bash .csh .ksh .zsh .py .pyw .pyc .pyo .pkg .mpkg .dmg .mobileconfig .prefPane .saver .workflow .action .scpt .scptd .applescript .fileloc .inetloc .webloc")>
    Public Sub EachSystemAsksForItsOwnTypes(system As Integer, types As String)

        For Each extension As String In types.Split(" "c)
            Assert.IsTrue(Asks("/home/me/letter" & extension, CType(system, ProgramFileSystem)), extension)
            Assert.IsTrue(Asks("/home/me/letter" & extension.ToUpperInvariant(), CType(system, ProgramFileSystem)), extension)
            Assert.IsFalse(Asks("C:\Papers\letter" & extension, ProgramFileSystem.Windows), extension & " asks on Windows, which it does not in 1.0.x.")
        Next

        For Each extension As String In ReleasedTypes
            Assert.IsTrue(Asks("/home/me/letter" & extension, CType(system, ProgramFileSystem)), extension)
            Assert.IsTrue(Asks("C:\Papers\letter" & extension, ProgramFileSystem.Windows), extension)
        Next

    End Sub


    ' A document opens with no question on every system, with an execute
    ' permission too: FAT and shared drives give one to every file.
    <TestMethod>
    <DataRow(CInt(ProgramFileSystem.Windows))>
    <DataRow(CInt(ProgramFileSystem.Linux))>
    <DataRow(CInt(ProgramFileSystem.MacOS))>
    Public Sub ADocumentNeverAsksWhateverItsPermissions(system As Integer)

        Dim documents As New Dictionary(Of String, String) From {
            {"letter.pdf", "%PDF-1.7" & vbLf},
            {"letter.docx", "PK" & ChrW(3) & ChrW(4) & ChrW(20) & ChrW(0)},
            {"letter.doc", ChrW(&HD0) & ChrW(&HCF) & ChrW(&H11) & ChrW(&HE0) & ChrW(0)},
            {"paper.tex", "\documentclass{article}" & vbLf},
            {"references.bib", "@article{a," & vbLf},
            {"notes.txt", "Notes" & vbLf},
            {"figure.png", ChrW(&H89) & "PNG" & vbCrLf},
            {"data.sav", "$FL2@(#) SPSS DATA FILE" & ChrW(2) & ChrW(0)},
            {"empty", ""}
        }
        For Each document As KeyValuePair(Of String, String) In documents
            Assert.IsFalse(Asks("/media/usb/" & document.Key, CType(system, ProgramFileSystem)), document.Key & " with no execute permission")
            Assert.IsFalse(Asks("/media/usb/" & document.Key, CType(system, ProgramFileSystem), document.Value), document.Key & " with an execute permission")
        Next

        Assert.IsFalse(Asks(Nothing, CType(system, ProgramFileSystem)))
        Assert.IsFalse(Asks("   ", CType(system, ProgramFileSystem)))

    End Sub


    ' A file of no known type asks when it has an execute permission and the
    ' system would run it: a script or compiled program on both, and any
    ' text on macOS, which opens it in Terminal.
    <TestMethod>
    Public Sub AFileWithAnExecutePermissionAsksWhereItRuns()

        Dim elf As String = ChrW(&H7F) & "ELF" & ChrW(2) & ChrW(0)
        Dim machO As String = ChrW(&HCF) & ChrW(&HFA) & ChrW(&HED) & ChrW(&HFE) & ChrW(7) & ChrW(0)
        For Each name As String In {"/home/me/setup", "/home/me/setup.9"}
            Assert.IsTrue(Asks(name, ProgramFileSystem.Linux, "#!/bin/sh" & vbLf))
            Assert.IsTrue(Asks(name, ProgramFileSystem.MacOS, "#!/bin/sh" & vbLf))
            Assert.IsTrue(Asks(name, ProgramFileSystem.Linux, elf))
            Assert.IsTrue(Asks(name, ProgramFileSystem.MacOS, machO))
            Assert.IsTrue(Asks(name, ProgramFileSystem.MacOS, "rm letter" & vbLf))
            Assert.IsFalse(Asks(name, ProgramFileSystem.Linux, "rm letter" & vbLf), "Linux's openers show a text as a text.")
            Assert.IsFalse(Asks(name, ProgramFileSystem.Windows, "#!/bin/sh" & vbLf))
            Assert.IsFalse(Asks(name, ProgramFileSystem.Linux), "No execute permission.")
            Assert.IsFalse(Asks(name, ProgramFileSystem.MacOS), "No execute permission.")
        Next

        ' A program or script under a document's name.
        For Each name As String In {"/home/me/references.bib", "/home/me/paper.tex"}
            Assert.IsTrue(Asks(name, ProgramFileSystem.Linux, "#!/bin/sh" & vbLf), name)
            Assert.IsTrue(Asks(name, ProgramFileSystem.MacOS, "#!/bin/sh" & vbLf), name)
            Assert.IsTrue(Asks(name, ProgramFileSystem.Linux, elf), name)
            Assert.IsTrue(Asks(name, ProgramFileSystem.MacOS, machO), name)
            Assert.IsFalse(Asks(name, ProgramFileSystem.MacOS), name & " with no execute permission")
        Next

    End Sub


    ' A symbolic link is judged by the file it leads to, and a file that
    ' cannot be looked at asks.
    <TestMethod>
    Public Sub ALinkIsJudgedByItsTargetAndAnUnreadableFileAsks()

        Dim none As Func(Of String, Byte()) = Function(filePath) Nothing
        Assert.IsTrue(ProgramFileRule.AsksBeforeOpening("/home/me/letter.pdf", ProgramFileSystem.MacOS, Function(filePath) "/tmp/letter.command", none))
        Assert.IsFalse(ProgramFileRule.AsksBeforeOpening("/home/me/letter.pdf", ProgramFileSystem.MacOS, Function(filePath) "/tmp/other.pdf", none))

        Dim refused As Func(Of String, Byte()) = Function(filePath) As Byte()
                                                     Throw New UnauthorizedAccessException()
                                                 End Function
        Assert.IsTrue(ProgramFileRule.AsksBeforeOpening("/home/me/setup", ProgramFileSystem.Linux, Function(filePath) Nothing, refused))

    End Sub


    ' The rule as the 1.1 interface asks it, on real files of this system.
    <TestMethod>
    Public Sub ThisSystemsFilesAreReadForTheirPermissions()

        Dim folder As String = Directory.CreateTempSubdirectory("PaperRoute-ProgramRule-").FullName
        Try

            Dim script As String = Path.Combine(folder, "setup")
            Dim document As String = Path.Combine(folder, "letter.pdf")
            File.WriteAllText(script, "#!/bin/sh" & vbLf)
            File.WriteAllText(document, "%PDF-1.7" & vbLf)

            Assert.IsFalse(ProgramFileRule.AsksBeforeOpening(script), "It has no execute permission.")
            If Not OperatingSystem.IsWindows() Then
                File.SetUnixFileMode(script, UnixFileMode.UserRead Or UnixFileMode.UserWrite Or UnixFileMode.UserExecute)
                File.SetUnixFileMode(document, UnixFileMode.UserRead Or UnixFileMode.UserWrite Or UnixFileMode.UserExecute)
                File.CreateSymbolicLink(Path.Combine(folder, "link.pdf"), script)
                Assert.IsTrue(ProgramFileRule.AsksBeforeOpening(Path.Combine(folder, "link.pdf")), "The link leads to a script.")
            End If

            Assert.AreEqual(Not OperatingSystem.IsWindows(), ProgramFileRule.AsksBeforeOpening(script))
            Assert.IsFalse(ProgramFileRule.AsksBeforeOpening(document))
            Assert.IsTrue(ProgramFileRule.AsksBeforeOpening(Path.Combine(folder, "letter.exe")))

        Finally
            Directory.Delete(folder, recursive:=True)
        End Try

    End Sub


    ' The rule for a system named; start is the file's start when it has an
    ' execute permission, one character for each byte.
    Private Shared Function Asks(filePath As String, system As ProgramFileSystem, Optional start As String = Nothing) As Boolean
        Return ProgramFileRule.AsksBeforeOpening(
            filePath,
            system,
            Function(candidate) Nothing,
            Function(candidate) If(start Is Nothing, Nothing, Encoding.Latin1.GetBytes(start)))
    End Function


    Private Shared Function Answer(asked As List(Of String), filePath As String, yes As Boolean) As Boolean
        asked.Add(filePath)
        Return yes
    End Function

End Class
