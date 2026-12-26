Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.RegularExpressions
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Services

' Links and files that arrive in a library open safely (#117).
<TestClass>
Public Class ExternalLinkSafetyTests

    ' A Source URL that is a program path or a file: address starts no
    ' process: OpenInBrowser refuses anything but http and https before it
    ' reaches the launcher.
    <TestMethod>
    Public Sub SourceUrl_ProgramPathOrFileAddressStartsNoProcess()

        For Each value As String In {
            "C:\Windows\System32\calc.exe",
            "file:///C:/Windows/System32/calc.exe",
            "\\server\share\run.bat",
            "javascript:alert(1)",
            "ms-settings:",
            String.Empty
        }

            Dim failure As ArgumentException =
                Assert.ThrowsExactly(Of ArgumentException)(Sub() UrlSafetyService.OpenInBrowser(value))

            StringAssert.Contains(failure.Message, "http://", value)

        Next

    End Sub


    ' The shell is reached from one place only: the Windows launcher, through
    ' which the browser opener for web links and the file opener that asks
    ' before a program reach it (core stage 2, step 10). SourceRuleTests in
    ' PaperRoute.Desktop.Tests holds the same for the interface.
    <TestMethod>
    Public Sub TheShellIsReachedOnlyThroughTheWindowsLauncher()

        Dim found As New List(Of String)()

        For Each source As String In DeleteQuestionTests.SourceFiles()

            Dim code As String = String.Join(Environment.NewLine, File.ReadAllLines(source).Where(Function(line) Not line.TrimStart().StartsWith("'"c)))

            ' An assignment written across two lines counts too.
            Dim uses As Integer = Regex.Matches(Regex.Replace(code, "\s+", ""), "UseShellExecute=True").Count

            For index As Integer = 1 To uses
                found.Add(Path.GetFileName(source))
            Next

        Next

        CollectionAssert.AreEqual({"WindowsLauncher.vb"}, found, String.Join(", ", found))

    End Sub

End Class
