Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Services

' The part of StorageFileTests that needs Windows (core stage 2): a file
' another program holds open is "in use" only by Windows' sharing rules
' (design d2 5.3), so the test returns at once on Linux and macOS. That
' the export pages use these words is SourceRuleTests' business, in
' PaperRoute.Desktop.Tests.
<TestClass>
Public Class StorageFileSharingTests

    Private _root As String = String.Empty


    <TestInitialize>
    Public Sub Initialize()
        _root = CreateTemporaryRoot()
    End Sub


    <TestCleanup>
    Public Sub Cleanup()
        DeleteTemporaryRoot(_root)
    End Sub


    ' An export's file held open the way Excel holds a workbook (shared for
    ' reading only) fails with a sharing violation, from File.WriteAllText
    ' and from ClosedXML's SaveAs alike; the box then names the file and
    ' says to close it there. The old file is left as it was. This also
    ' pins that ClosedXML raises a bare IOException, not a wrapped one.
    <TestMethod>
    Public Sub WriteFailureText_NamesAFileAnotherProgramHasOpen()

        If Not OperatingSystem.IsWindows() Then Return

        Dim exporter As New LibraryExcelExporter()

        Dim writers As New Dictionary(Of String, Action(Of String)) From {
            {"PaperRoute-Publications.md", Sub(filePath) File.WriteAllText(filePath, "new")},
            {"PaperRoute_Export.xlsx", Sub(filePath) exporter.Export(filePath, New List(Of ManuscriptPipeline.Models.Manuscript)())}
        }

        For Each writer As KeyValuePair(Of String, Action(Of String)) In writers

            Dim target As String = Path.Combine(_root, writer.Key)
            File.WriteAllText(target, "old")
            Dim before As Byte() = File.ReadAllBytes(target)
            Dim failure As IOException

            Using New FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.Read)
                failure = Assert.Throws(Of IOException)(Sub() writer.Value.Invoke(target))
            End Using

            Assert.IsTrue(StorageFile.IsSharingViolation(failure), writer.Key & ": " & failure.GetType().Name & " 0x" & failure.HResult.ToString("X8"))
            Assert.AreEqual(
                writer.Key & " is open in another program. Close it there, then try again.",
                StorageFile.WriteFailureText(target, failure))
            CollectionAssert.AreEqual(before, File.ReadAllBytes(target), writer.Key & " is left as it was.")

        Next

    End Sub

End Class
