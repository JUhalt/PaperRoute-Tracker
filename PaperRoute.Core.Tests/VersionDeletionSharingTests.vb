Imports System
Imports System.Collections.Generic
Imports System.IO
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' Tests of a rule core stage 2 keeps for Windows only, for now (design d2,
' section 5.3): another program holding a file open stops PaperRoute
' replacing, moving or deleting it, and "file in use" is recognised from
' the Windows error codes. On Linux and macOS a lock is advisory and
' replacing, moving or deleting an open file succeeds, so each test returns
' at once there. Each was cut unchanged from the test class of the same
' name without "Sharing", with copies of the helpers it shares there.
<TestClass>
Public Class VersionDeletionSharingTests

    Private _root As String = String.Empty


    <TestInitialize>
    Public Sub Initialize()

        _root =
            CreateTemporaryRoot()

    End Sub


    <TestCleanup>
    Public Sub Cleanup()

        DeleteTemporaryRoot(
            _root
        )

    End Sub


    <TestMethod>
    Public Sub RepositorySave_LeavesADeletedVersionFolderInUseAndNamesIt()

        If Not OperatingSystem.IsWindows() Then Return

        Dim dataDirectory As String =
            Path.Combine(
                _root,
                "data"
            )

        Dim managedDirectory As String =
            Path.Combine(
                _root,
                "managed"
            )

        Dim workingPath As String =
            Path.Combine(
                _root,
                "revision.txt"
            )

        File.WriteAllText(
            workingPath,
            "Managed revision snapshot."
        )

        Dim manuscript As New Manuscript With {
            .Title = "Version in use"
        }

        Dim version As ManuscriptVersion =
            ManuscriptVersionService.CreateVersion(
                manuscript,
                "Revision 1",
                String.Empty,
                workingPath,
                True,
                makeCurrent:=True,
                createdDate:=New DateTime(2026, 3, 1)
            )

        Dim repository As New ManuscriptRepository(
            dataDirectory,
            managedDirectory
        )

        Dim library As New List(Of Manuscript) From {
            manuscript
        }

        repository.Save(
            library
        )

        Dim managedPath As String =
            version.LocalFilePath

        Dim managedVersionDirectory As String =
            Path.GetDirectoryName(
                managedPath
            )

        ManuscriptVersionService.DeleteVersion(
            manuscript,
            version.Id
        )

        ' The snapshot is open in another program, so its folder cannot move.
        Using File.Open(
            managedPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.None
        )

            repository.Save(
                library
            )

        End Using

        Assert.AreEqual(
            "Managed revision snapshot.",
            File.ReadAllText(
                managedPath
            ),
            "A folder in use is left where it is."
        )

        Assert.AreEqual(
            0,
            New ManuscriptRepository(
                dataDirectory,
                managedDirectory
            ).Load()(0).Versions.Count,
            "The save itself went through."
        )

        StringAssert.Contains(
            repository.LastSaveWarning,
            managedVersionDirectory
        )

        Dim stagingRoot As String =
            Path.Combine(
                managedDirectory,
                ".paperroute-version-delete"
            )

        Assert.IsFalse(
            Directory.Exists(
                stagingRoot
            ) AndAlso
            Directory.GetFiles(
                stagingRoot,
                "*",
                SearchOption.AllDirectories
            ).Length > 0,
            "Nothing of the folder in use was staged."
        )

        ' Once the file is closed, the next save finishes the removal.
        repository.Save(
            library
        )

        Assert.IsFalse(
            Directory.Exists(
                managedVersionDirectory
            ),
            "The next save removes the folder once the file is closed."
        )

        Assert.AreEqual(
            String.Empty,
            repository.LastSaveWarning
        )

    End Sub

    ' A letter that names another manuscript's version in the Library (#582),
    ' open in another program: the save goes through and names the file, and
    ' the next one copies it into the letter's own folder.
    <TestMethod>
    Public Sub RepositorySave_ALibraryFileInUseIsCopiedByTheNextSave()

        If Not OperatingSystem.IsWindows() Then Return

        Dim workingPath As String = Path.Combine(_root, "draft.txt")
        File.WriteAllText(workingPath, "Another manuscript's draft.")

        Dim owner As New Manuscript With {.Title = "Owner"}
        Dim version As ManuscriptVersion =
            ManuscriptVersionService.CreateVersion(owner, "Draft", String.Empty, workingPath, True)
        Dim manuscript As New Manuscript With {.Title = "Letter"}
        manuscript.Submissions.Add(New JournalSubmission With {.JournalName = "Journal of Examples"})

        Dim managedDirectory As String = Path.Combine(_root, "managed")
        Dim repository As New ManuscriptRepository(Path.Combine(_root, "data"), managedDirectory)
        Dim library As New List(Of Manuscript) From {owner, manuscript}
        repository.Save(library)

        Dim letter As New CorrespondenceItem With {
            .Title = "Letter",
            .LocalFilePath = version.LocalFilePath,
            .IsManagedCopy = True
        }
        manuscript.Submissions(0).Correspondence.Add(letter)

        Using File.Open(version.LocalFilePath, FileMode.Open, FileAccess.Read, FileShare.None)
            repository.Save(library)
        End Using

        StringAssert.Contains(repository.LastSaveWarning, version.LocalFilePath)
        Assert.AreEqual(version.LocalFilePath, letter.LocalFilePath)

        repository.Save(library)

        Assert.AreEqual(String.Empty, repository.LastSaveWarning)
        StringAssert.Contains(letter.LocalFilePath, letter.Id.ToString("N"))
        Assert.AreEqual("Another manuscript's draft.", File.ReadAllText(letter.LocalFilePath))

    End Sub

End Class
