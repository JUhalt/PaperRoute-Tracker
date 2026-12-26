Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports System.Xml.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting

' PaperRoute has two test projects: this one for the core and the platform
' library, and PaperRoute.Desktop.Tests for the interface. Each is built and
' run by name on every system, so a test in any other project would never
' run, and a test file linked into both would run twice.
<TestClass>
Public Class TestProjectLayoutTests

    Private Shared ReadOnly TestProjects As String() = {
        "PaperRoute.Core.Tests\PaperRoute.Core.Tests.vbproj",
        "PaperRoute.Desktop.Tests\PaperRoute.Desktop.Tests.csproj"
    }

    ' The projects a build of the solution makes that hold no tests:
    ' PaperRoute.TestFixtures is data both test projects share.
    Private Shared ReadOnly OtherProjects As String() = {
        "PaperRoute.Core\PaperRoute.Core.vbproj",
        "PaperRoute.Desktop\PaperRoute.Desktop.csproj",
        "PaperRoute.Platform\PaperRoute.Platform.vbproj",
        "PaperRoute.TestFixtures\PaperRoute.TestFixtures.vbproj",
        "PaperRoute.ViewModels\PaperRoute.ViewModels.csproj"
    }


    <TestMethod>
    Public Sub TheSolutionHoldsBothTestProjectsAndNothingUnknown()

        Dim solution As XDocument = XDocument.Load(Path.Combine(TestRepository.Root(), "PaperRoute.Desktop.slnx"))
        Dim projects As List(Of String) =
            solution.Descendants("Project").Select(Function(item) item.Attribute("Path").Value.Replace("/"c, "\"c)).ToList()

        CollectionAssert.AreEquivalent(TestProjects.Concat(OtherProjects).ToList(), projects, String.Join(", ", projects))

    End Sub


    <TestMethod>
    Public Sub NoTestIsWhereNothingRunsItOrWhereItRunsTwice()

        Dim root As String = TestRepository.Root()
        Dim problems As New List(Of String)()

        For Each project As String In OtherProjects
            For Each source As String In SourceFiles(Path.GetDirectoryName(PathOf(root, project)))
                If HoldsTests(File.ReadAllText(source)) Then
                    problems.Add(Path.GetRelativePath(root, source) & " holds tests; " & Path.GetFileNameWithoutExtension(project) & " is no test project.")
                End If
            Next
        Next

        For Each project As String In TestProjects

            Dim folder As String = Path.GetDirectoryName(PathOf(root, project))
            Assert.IsTrue(SourceFiles(folder).Any(Function(source) HoldsTests(File.ReadAllText(source))), project & " holds tests.")

            For Each linked As String In LinkedFiles(PathOf(root, project))
                If HoldsTests(File.ReadAllText(linked)) Then
                    problems.Add(project & " links " & Path.GetRelativePath(root, linked) & ", which holds tests: they would run in both projects.")
                End If
            Next

        Next

        Assert.AreEqual(0, problems.Count, String.Join(Environment.NewLine, problems))

    End Sub


    Private Shared Function PathOf(root As String, project As String) As String
        Return Path.Combine(root, project.Replace("\"c, Path.DirectorySeparatorChar))
    End Function


    ' Whether the code, without its whole-line comments, declares a test
    ' class or a test method, in VB or in C#.
    Private Shared Function HoldsTests(code As String) As Boolean

        Return code.Split({vbCrLf, vbLf}, StringSplitOptions.None).
            Select(Function(line) line.TrimStart()).
            Where(Function(line) Not line.StartsWith("'"c) AndAlso Not line.StartsWith("//", StringComparison.Ordinal)).
            Any(Function(line) Regex.IsMatch(line, "^(<|\[)(TestClass|TestMethod|DataTestMethod)\b"))

    End Function


    ' The source files under a project folder, as the SDK compiles them: not
    ' those under bin, obj or a test results folder.
    Private Shared Function SourceFiles(folder As String) As List(Of String)

        Assert.IsTrue(Directory.Exists(folder), folder & " exists.")

        Return {"*.vb", "*.cs"}.SelectMany(Function(pattern) Directory.GetFiles(folder, pattern, SearchOption.AllDirectories)).
            Where(Function(source)
                      Dim parts As String() = Path.GetRelativePath(folder, source).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                      Return Not parts.Any(Function(part) part.Equals("bin", StringComparison.OrdinalIgnoreCase) OrElse
                                                         part.Equals("obj", StringComparison.OrdinalIgnoreCase) OrElse
                                                         part.Equals("TestResults", StringComparison.OrdinalIgnoreCase))
                  End Function).
            ToList()

    End Function


    ' The source files a project file compiles from outside its own folder.
    Private Shared Function LinkedFiles(projectFile As String) As List(Of String)

        Dim folder As String = Path.GetDirectoryName(projectFile)

        Return XDocument.Load(projectFile).Descendants().
            Where(Function(item) item.Name.LocalName = "Compile" AndAlso item.Attribute("Include") IsNot Nothing).
            Select(Function(item) Path.GetFullPath(Path.Combine(folder, item.Attribute("Include").Value.Replace("\"c, Path.DirectorySeparatorChar)))).
            Where(Function(source)
                      Assert.IsTrue(File.Exists(source), Path.GetFileName(projectFile) & " links " & source & ", which exists.")
                      Return Not source.StartsWith(folder & Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                  End Function).
            ToList()

    End Function

End Class
