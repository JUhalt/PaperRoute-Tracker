Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Threading.Tasks
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' Unexpected errors are recorded in a local report (#120): a text file on
' this computer with the version, the system's build, exception type, message
' and stack, no manuscript content, the newest ten kept, never sent.
<TestClass>
<DoNotParallelize>
Public Class ErrorReportTests

    Private _root As String = String.Empty
    Private _logs As String = String.Empty
    Private _reports As ErrorReportService = Nothing


    <TestInitialize>
    Public Sub Initialize()

        _root =
            CreateTemporaryRoot()

        ' Every default root under the temporary folder, so the reports never
        ' touch the user's own profile.
        StorageEnvironment.RootOverride =
            _root

        _logs =
            ErrorReportService.DefaultDirectory()

        _reports =
            New ErrorReportService(
                Function() PacketExportService.AppVersion()
            )

    End Sub


    <TestCleanup>
    Public Sub Cleanup()

        StorageEnvironment.RootOverride =
            Nothing

        DeleteTemporaryRoot(
            _root
        )

    End Sub


    <TestMethod>
    Public Sub AThrownException_ProducesAReportWithNoManuscriptContent()

        Dim library As List(Of Manuscript) =
            CreateRepresentativeLibrary()

        Dim reportPath As String =
            String.Empty

        Try

            Throw New InvalidOperationException(
                "The board could not refresh."
            )

        Catch ex As Exception

            reportPath =
                _reports.Write(
                    ex,
                    "main window"
                )

        End Try

        Assert.IsTrue(
            File.Exists(reportPath),
            "The report is written under the logs folder."
        )

        Assert.AreEqual(
            _logs,
            Path.GetDirectoryName(reportPath)
        )

        Dim text As String =
            File.ReadAllText(
                reportPath
            )

        StringAssert.Contains(
            text,
            "Version: " & PacketExportService.AppVersion()
        )

        StringAssert.Contains(
            text,
            If(OperatingSystem.IsWindows(), "Windows: ", "OS: ")
        )

        StringAssert.Contains(
            text,
            "Exception: System.InvalidOperationException"
        )

        StringAssert.Contains(
            text,
            "Message: The board could not refresh."
        )

        StringAssert.Contains(
            text,
            "Where: main window"
        )

        StringAssert.Contains(
            text,
            NameOf(AThrownException_ProducesAReportWithNoManuscriptContent),
            "The stack names the method that threw."
        )

        For Each manuscript As Manuscript In library

            Assert.IsFalse(
                text.Contains(manuscript.Title, StringComparison.OrdinalIgnoreCase),
                "No title in the report: " & manuscript.Title
            )

            For Each submission As JournalSubmission In manuscript.Submissions

                If Not String.IsNullOrWhiteSpace(submission.Notes) Then

                    Assert.IsFalse(
                        text.Contains(submission.Notes, StringComparison.OrdinalIgnoreCase),
                        "No note in the report: " & submission.Notes
                    )

                End If

                For Each decision As EditorialDecisionEvent In submission.Decisions

                    If Not String.IsNullOrWhiteSpace(decision.Notes) Then

                        Assert.IsFalse(
                            text.Contains(decision.Notes, StringComparison.OrdinalIgnoreCase),
                            "No decision note in the report: " & decision.Notes
                        )

                    End If

                Next

            Next

        Next

        Assert.AreEqual(
            reportPath,
            _reports.LastReportPath()
        )

    End Sub


    ' The "Version:" line is the app's version text, passed in by the app
    ' (the service has no version of its own), read when the report is
    ' written. That the interface passes its version text wherever it makes
    ' the service is SourceRuleTests' business, in PaperRoute.Desktop.Tests.
    <TestMethod>
    Public Sub TheVersionLine_IsTheAppsVersionText()

        Dim calls As Integer = 0

        Dim reports As New ErrorReportService(
            Function()
                calls += 1
                Return "9.8.7-test"
            End Function
        )

        Assert.AreEqual(
            0,
            calls,
            "The version is read when a report is written."
        )

        Dim text As String =
            File.ReadAllText(
                reports.Write(
                    New InvalidOperationException("Version check."),
                    "test"
                )
            )

        StringAssert.Contains(
            text,
            Environment.NewLine & "Version: 9.8.7-test" & Environment.NewLine
        )

        Assert.AreEqual(
            1,
            calls
        )

        Assert.ThrowsExactly(Of ArgumentNullException)(
            Sub()
                Dim missing As New ErrorReportService(Nothing)
            End Sub
        )

    End Sub


    <TestMethod>
    Public Sub AnUnobservedTaskException_ProducesAReport()

        _reports.OnUnobservedTaskException(
            Nothing,
            New UnobservedTaskExceptionEventArgs(
                New AggregateException(
                    New IOException(
                        "A background copy failed."
                    )
                )
            )
        )

        Dim reportPath As String =
            _reports.LastReportPath()

        Assert.IsTrue(
            File.Exists(reportPath),
            "A faulted task nobody awaited is recorded."
        )

        Dim text As String =
            File.ReadAllText(
                reportPath
            )

        StringAssert.Contains(
            text,
            "A background copy failed."
        )

        StringAssert.Contains(
            text,
            "Where: background task"
        )

    End Sub


    <TestMethod>
    Public Sub TheEleventhReport_RemovesTheOldest()

        Dim written As New List(Of String)()

        For index As Integer = 1 To ErrorReportService.KeptReports + 1

            written.Add(
                _reports.Write(
                    New InvalidOperationException(
                        "Failure " & index.ToString()
                    ),
                    "test"
                )
            )

        Next

        Assert.AreEqual(
            ErrorReportService.KeptReports + 1,
            written.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            "Each report has its own file."
        )

        Assert.AreEqual(
            ErrorReportService.KeptReports,
            Directory.GetFiles(_logs).Length,
            "Only the newest ten are kept."
        )

        Assert.IsFalse(
            File.Exists(written(0)),
            "The oldest report is removed."
        )

        For index As Integer = 1 To ErrorReportService.KeptReports

            Assert.IsTrue(
                File.Exists(written(index)),
                "Report " & index.ToString() & " is kept."
            )

        Next

        Assert.AreEqual(
            written(ErrorReportService.KeptReports),
            _reports.LastReportPath()
        )

    End Sub

End Class
