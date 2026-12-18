Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' A save copies a version marked for the PaperRoute Library before it
' writes the library file (ManuscriptRepository.Save). When the write
' fails, the save takes the copy back: no file is left in the managed
' folder that no record names, and the record points at its source again,
' so the next save copies it once (#426, build 11; the frame design's A11).
<TestClass>
Public Class FailedSaveManagedCopyTests

    Private _root As String = String.Empty


    <TestInitialize>
    Public Sub Initialize()

        _root = CreateTemporaryRoot()

    End Sub


    <TestCleanup>
    Public Sub Cleanup()

        DeleteTemporaryRoot(_root)

    End Sub


    <TestMethod>
    Public Sub AFailedWriteTakesBackTheVersionCopyItMade()

        Dim dataDirectory As String = Path.Combine(_root, "data")
        Dim managedDirectory As String = Path.Combine(_root, "managed")
        Dim sourcePath As String = WriteSource("draft.txt", "A draft to keep.")

        Dim manuscript As New Manuscript With {.Title = "Failed save copy test"}
        Dim version As New ManuscriptVersion With {
            .Label = "Draft",
            .LocalFilePath = sourcePath,
            .IsManagedCopy = True
        }
        manuscript.Versions.Add(version)

        Dim repository As New ManuscriptRepository(dataDirectory, managedDirectory)
        Dim manuscripts As New List(Of Manuscript) From {manuscript}

        ' A folder where the save writes its temporary file stops the write.
        Directory.CreateDirectory(Path.Combine(dataDirectory, "manuscripts.tmp"))

        Assert.Throws(Of Exception)(Sub() repository.Save(manuscripts))

        Assert.AreEqual(sourcePath, version.LocalFilePath, "The record points at its source again.")
        Assert.IsTrue(version.IsManagedCopy, "The record still asks for a Library copy.")
        Assert.IsFalse(Directory.Exists(Path.Combine(managedDirectory, manuscript.Id.ToString("N"))), "The folders the copy made are gone.")
        Assert.IsTrue(File.Exists(sourcePath), "The source is untouched.")

        Directory.Delete(Path.Combine(dataDirectory, "manuscripts.tmp"))
        repository.Save(manuscripts)

        Dim copies As String() = Directory.GetFiles(managedDirectory, "*", SearchOption.AllDirectories)
        Assert.HasCount(1, copies, "The next save copies the file once.")
        Assert.AreEqual(Path.GetFullPath(copies(0)), Path.GetFullPath(version.LocalFilePath))
        Assert.AreEqual("A draft to keep.", File.ReadAllText(version.LocalFilePath))

    End Sub


    <TestMethod>
    Public Sub AFailedWriteKeepsTheFoldersAndCopiesItDidNotMake()

        Dim dataDirectory As String = Path.Combine(_root, "data")
        Dim managedDirectory As String = Path.Combine(_root, "managed")
        Dim firstSource As String = WriteSource("first.txt", "The first version.")

        Dim manuscript As New Manuscript With {.Title = "Failed save keeps earlier copies"}
        Dim first As New ManuscriptVersion With {.Label = "First", .LocalFilePath = firstSource, .IsManagedCopy = True}
        manuscript.Versions.Add(first)

        Dim repository As New ManuscriptRepository(dataDirectory, managedDirectory)
        Dim manuscripts As New List(Of Manuscript) From {manuscript}
        repository.Save(manuscripts)
        Dim firstCopy As String = first.LocalFilePath

        Dim second As New ManuscriptVersion With {
            .Label = "Second",
            .LocalFilePath = WriteSource("second.txt", "The second version."),
            .IsManagedCopy = True
        }
        manuscript.Versions.Add(second)
        Directory.CreateDirectory(Path.Combine(dataDirectory, "manuscripts.tmp"))

        Assert.Throws(Of Exception)(Sub() repository.Save(manuscripts))

        Assert.AreEqual(firstCopy, first.LocalFilePath)
        Assert.IsTrue(File.Exists(firstCopy), "The saved snapshot stays.")
        CollectionAssert.AreEqual(
            New String() {Path.GetFullPath(firstCopy)},
            Directory.GetFiles(managedDirectory, "*", SearchOption.AllDirectories).Select(Function(file) Path.GetFullPath(file)).ToArray())
        Assert.IsTrue(Directory.Exists(Path.Combine(managedDirectory, manuscript.Id.ToString("N"), "versions")), "The folder the first save made stays.")

    End Sub


    Private Function WriteSource(name As String, text As String) As String

        Dim sourceDirectory As String = Path.Combine(_root, "working")
        Directory.CreateDirectory(sourceDirectory)
        Dim sourcePath As String = Path.Combine(sourceDirectory, name)
        File.WriteAllText(sourcePath, text)
        Return sourcePath

    End Function

End Class