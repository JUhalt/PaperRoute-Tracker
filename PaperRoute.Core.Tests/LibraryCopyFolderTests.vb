Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' A record marked as a PaperRoute Library copy names a file in its own
' folder there, or is not marked (#582). Otherwise Backup Library, which
' holds its archive to Restore's checks, refuses to make a backup. Each
' test saves, backs up and restores through the real services under a
' temporary root.
<TestClass>
Public Class LibraryCopyFolderTests

    Private _root As String = String.Empty
    Private _managed As String = String.Empty
    Private _repository As ManuscriptRepository


    <TestInitialize>
    Public Sub Initialize()

        _root = CreateTemporaryRoot()
        _managed = Path.Combine(_root, "managed")
        _repository = New ManuscriptRepository(Path.Combine(_root, "data"), _managed)

    End Sub


    <TestCleanup>
    Public Sub Cleanup()

        DeleteTemporaryRoot(_root)

    End Sub


    ' =====================================================
    ' The two ways into the state
    ' =====================================================

    ' Edit an item kept in the Library, choose Clear and save: the editor
    ' keeps the mark (AddCorrespondenceForm.SaveItem) and empties the path.
    <TestMethod>
    Public Sub AClearedCorrespondenceFile_IsNoLongerMarkedAndBacksUp()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim letter As CorrespondenceItem = LetterOf(library(0))
        letter.LocalFilePath = String.Empty

        _repository.Save(library)

        AssertBacksUpAndRestores(library, markedFiles:=3)
        Assert.IsFalse(letter.IsManagedCopy, "An item with no file is still marked as a Library copy.")
        Assert.IsFalse(LetterOf(_repository.Load()(0)).IsManagedCopy, "The library on disk still marks the item.")

    End Sub


    ' The same state for a version. The version service refuses to make it,
    ' so only a library file that already holds one gets there.
    <TestMethod>
    Public Sub AVersionWithNoFile_IsNoLongerMarkedAndBacksUp()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim draft As ManuscriptVersion = library(0).Versions(0)

        Assert.Throws(Of ArgumentException)(
            Sub() ManuscriptVersionService.CreateVersion(library(0), "No file", String.Empty, String.Empty, True))

        draft.LocalFilePath = String.Empty
        _repository.Save(library)

        AssertBacksUpAndRestores(library, markedFiles:=3)
        Assert.IsFalse(draft.IsManagedCopy, "A version with no file is still marked as a Library copy.")

    End Sub


    ' Copy to Library... of a file that already lies in the Library: another
    ' manuscript's version, and the letter of another submission.
    <TestMethod>
    Public Sub ACorrespondenceFileFromAnotherFolderOfTheLibrary_IsCopiedIntoItsOwn()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim othersDraft As String = library(1).Versions(0).LocalFilePath
        Dim othersLetter As String = LetterOf(library(1)).LocalFilePath
        Dim first As CorrespondenceItem = AddLetter(library(0), othersDraft)
        Dim second As CorrespondenceItem = AddLetter(library(0), othersLetter)

        _repository.Save(library)

        AssertBacksUpAndRestores(library, markedFiles:=6)
        AssertInFolder(LetterFolder(library(0), first), first.LocalFilePath)
        AssertInFolder(LetterFolder(library(0), second), second.LocalFilePath)
        Assert.AreEqual("Second draft.", File.ReadAllText(first.LocalFilePath))
        Assert.AreEqual("Second letter.", File.ReadAllText(second.LocalFilePath))
        Assert.AreEqual(othersDraft, library(1).Versions(0).LocalFilePath, "The other record's path changed.")
        Assert.AreEqual("Second draft.", File.ReadAllText(othersDraft), "The other record's file changed.")
        Assert.AreEqual("Second letter.", File.ReadAllText(othersLetter), "The other record's file changed.")

    End Sub


    <TestMethod>
    Public Sub AVersionFileFromAnotherFolderOfTheLibrary_IsCopiedIntoItsOwn()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim othersDraft As String = library(1).Versions(0).LocalFilePath
        Dim ownLetter As String = LetterOf(library(0)).LocalFilePath
        Dim first As ManuscriptVersion = AddVersion(library(0), othersDraft)
        Dim second As ManuscriptVersion = AddVersion(library(0), ownLetter)

        _repository.Save(library)

        AssertBacksUpAndRestores(library, markedFiles:=6)
        AssertInFolder(VersionFolder(library(0), first), first.LocalFilePath)
        AssertInFolder(VersionFolder(library(0), second), second.LocalFilePath)
        Assert.AreEqual("Second draft.", File.ReadAllText(first.LocalFilePath))
        Assert.AreEqual("First letter.", File.ReadAllText(second.LocalFilePath))
        Assert.AreEqual("Second draft.", File.ReadAllText(othersDraft), "The other record's file changed.")
        Assert.AreEqual("First letter.", File.ReadAllText(ownLetter), "The other record's file changed.")

    End Sub


    ' A file beside the manuscripts' folders, as a library from before
    ' PaperRoute had its name can hold it, or in a folder below the record's
    ' own, is not where Restore looks either.
    <TestMethod>
    Public Sub AFileElsewhereInTheLibrary_IsCopiedIntoTheRecordsOwnFolder()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim atTheRoot As String = Path.Combine(_managed, "old-letter.txt")
        File.WriteAllText(atTheRoot, "An old letter.")
        Dim letter As CorrespondenceItem = AddLetter(library(0), atTheRoot)
        Dim draft As ManuscriptVersion = library(0).Versions(0)
        Dim below As String = Path.Combine(VersionFolder(library(0), draft), "sub", "draft.txt")
        Directory.CreateDirectory(Path.GetDirectoryName(below))
        File.WriteAllText(below, "One folder down.")
        draft.LocalFilePath = below

        _repository.Save(library)

        AssertBacksUpAndRestores(library, markedFiles:=5)
        Assert.AreEqual("An old letter.", File.ReadAllText(letter.LocalFilePath))
        Assert.AreEqual("One folder down.", File.ReadAllText(draft.LocalFilePath))
        Assert.IsTrue(File.Exists(atTheRoot) AndAlso File.Exists(below), "A source was moved.")

    End Sub


    ' =====================================================
    ' A library already in either state
    ' =====================================================

    <TestMethod>
    Public Sub ALibraryAlreadyInEitherState_IsPutRightByItsNextSave()

        Dim library As List(Of Manuscript) = SavedLibrary()
        LetterOf(library(0)).LocalFilePath = String.Empty
        Dim letter As CorrespondenceItem = AddLetter(library(0), library(1).Versions(0).LocalFilePath)
        Dim version As ManuscriptVersion = AddVersion(library(1), library(0).Versions(0).LocalFilePath)
        WriteAsItStands(library)

        Dim later As New ManuscriptRepository(Path.Combine(_root, "data"), _managed)
        Dim loaded As List(Of Manuscript) = later.Load()
        Assert.Throws(Of InvalidDataException)(Sub() BackUp(loaded, later), "The state no longer stops a backup: this test shows nothing.")

        later.Save(loaded)

        AssertBacksUpAndRestores(loaded, markedFiles:=5, repository:=later)
        Assert.AreEqual(String.Empty, later.LastSaveWarning)
        Dim savedLetter As CorrespondenceItem = loaded(0).Submissions(0).Correspondence.Single(Function(item) item.Id = letter.Id)
        Dim savedVersion As ManuscriptVersion = loaded(1).Versions.Single(Function(item) item.Id = version.Id)
        Assert.AreEqual("Second draft.", File.ReadAllText(savedLetter.LocalFilePath))
        Assert.AreEqual("First draft.", File.ReadAllText(savedVersion.LocalFilePath))

    End Sub


    ' Its file is gone: the save goes through as it always did, the record
    ' keeps its mark and path (its row says FILE MISSING), and the backup
    ' names the file.
    <TestMethod>
    Public Sub AMarkedFileThatIsGoneFromTheLibrary_StillSavesAndTheBackupNamesIt()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim gone As String = Path.Combine(_managed, Guid.NewGuid().ToString("N"), "versions", Guid.NewGuid().ToString("N"), "gone.txt")
        Dim letter As CorrespondenceItem = AddLetter(library(0), gone)
        Dim version As ManuscriptVersion = AddVersion(library(1), gone)

        _repository.Save(library)

        Assert.AreEqual(String.Empty, _repository.LastSaveWarning)
        Assert.AreEqual(gone, letter.LocalFilePath)
        Assert.AreEqual(gone, version.LocalFilePath)
        Assert.IsTrue(letter.IsManagedCopy AndAlso version.IsManagedCopy)
        Assert.IsFalse(Directory.Exists(LetterFolder(library(0), letter)), "A folder was made for a file that is gone.")

        ManuscriptVersionService.DeleteVersion(library(1), version.Id)
        _repository.Save(library)
        StringAssert.Contains(
            Assert.Throws(Of InvalidDataException)(Sub() BackUp(library, _repository)).Message,
            "The backup is missing a managed file: gone.txt")

    End Sub


    ' The file is there but cannot be copied: a library that saved before
    ' still saves, says which file waits, and the next save copies it.
    <TestMethod>
    Public Sub ALibraryFileThatCannotBeCopied_DoesNotStopTheSaveAndIsTriedAgain()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim othersDraft As String = library(1).Versions(0).LocalFilePath
        Dim letter As CorrespondenceItem = AddLetter(library(0), othersDraft)
        Dim blocker As String = LetterFolder(library(0), letter)
        File.WriteAllText(blocker, "In the way.")
        Dim second As CorrespondenceItem = AddLetter(library(0), othersDraft)
        Dim secondBlocker As String = LetterFolder(library(0), second)
        File.WriteAllText(secondBlocker, "In the way.")
        library(0).Title = "Saved all the same"

        _repository.Save(library)

        StringAssert.StartsWith(_repository.LastSaveWarning, "A file in the PaperRoute Library ", "One file two records name is one file.")
        StringAssert.EndsWith(_repository.LastSaveWarning, "so the next save tries again: " & othersDraft)
        Assert.AreEqual(othersDraft, letter.LocalFilePath)
        Assert.IsTrue(letter.IsManagedCopy)
        Assert.AreEqual("Saved all the same", _repository.Load()(0).Title)

        File.Delete(blocker)
        File.Delete(secondBlocker)
        _repository.Save(library)

        Assert.AreEqual(String.Empty, _repository.LastSaveWarning)
        AssertBacksUpAndRestores(library, markedFiles:=6)

    End Sub


    ' =====================================================
    ' What must not change
    ' =====================================================

    <TestMethod>
    Public Sub AFileInItsOwnFolder_IsNotCopiedAgain()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim before As Dictionary(Of String, Byte()) = SnapshotTree(_managed)

        _repository.Save(library)
        AssertSameTree(before, _managed, "A second save")

        Dim loaded As List(Of Manuscript) = _repository.Load()
        _repository.Save(loaded)
        AssertSameTree(before, _managed, "A save after a load")

    End Sub


    ' Two spellings of one folder are one folder where the system ignores
    ' case, and two folders on Linux.
    <TestMethod>
    Public Sub ALibraryPathInOtherLetterCase_FollowsTheSystemsRule()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim draft As ManuscriptVersion = library(0).Versions(0)
        Dim letter As CorrespondenceItem = LetterOf(library(0))
        Dim draftFolder As String = VersionFolder(library(0), draft)
        Dim letterFolderPath As String = LetterFolder(library(0), letter)
        draft.LocalFilePath = InOtherCase(draftFolder, draft.LocalFilePath)
        letter.LocalFilePath = InOtherCase(letterFolderPath, letter.LocalFilePath)
        Dim before As Dictionary(Of String, Byte()) = SnapshotTree(_managed)
        Dim draftPath As String = draft.LocalFilePath
        Dim letterPath As String = letter.LocalFilePath

        _repository.Save(library)

        If PathComparison.IgnoresCase Then
            AssertSameTree(before, _managed, "A save of paths in other letter case")
            Assert.AreEqual(draftPath, draft.LocalFilePath)
            Assert.AreEqual(letterPath, letter.LocalFilePath)
        Else
            AssertInFolder(draftFolder, draft.LocalFilePath)
            AssertInFolder(letterFolderPath, letter.LocalFilePath)
            Assert.IsTrue(File.Exists(draftPath) AndAlso File.Exists(letterPath), "A source was moved.")
        End If

        AssertBacksUpAndRestores(library, markedFiles:=4)

    End Sub


    ' A restored library's paths are rewritten for its new place, each into
    ' the record's own folder: its next save copies nothing.
    <TestMethod>
    Public Sub ARestoredLibrary_IsSavedWithoutNewCopies()

        Dim library As List(Of Manuscript) = SavedLibrary()
        AddLetter(library(0), library(1).Versions(0).LocalFilePath)
        _repository.Save(library)
        Dim targetManaged As String = Path.Combine(_root, "restored-managed")
        Dim target As New ManuscriptRepository(Path.Combine(_root, "restored-data"), targetManaged)
        Dim current As New List(Of Manuscript)()
        target.Save(current)
        Call New PortableRestoreService(targetManaged).RestoreBackup(BackUp(library, _repository), current, target)
        Dim restored As List(Of Manuscript) = target.Load()
        Dim before As Dictionary(Of String, Byte()) = SnapshotTree(targetManaged)

        target.Save(restored)

        AssertSameTree(before, targetManaged, "The first save after a restore")
        Assert.HasCount(5, MarkedTexts(restored))

    End Sub


    ' The Library folder was moved. While the old one is there its files are
    ' copied into the new one, as before; once it is gone the save says the
    ' file could not be found, as before, and changes nothing.
    <TestMethod>
    Public Sub AMovedLibraryFolder_IsTreatedAsBefore()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim newManaged As String = Path.Combine(_root, "new-place")
        Dim before As Dictionary(Of String, Byte()) = SnapshotTree(_managed)
        Dim moved As New ManuscriptRepository(Path.Combine(_root, "data"), newManaged)
        Dim loaded As List(Of Manuscript) = moved.Load()

        moved.Save(loaded)

        AssertSameTree(before, _managed, "The old Library folder")
        For Each filePath As String In MarkedPaths(loaded)
            StringAssert.StartsWith(filePath, newManaged)
        Next
        Assert.HasCount(4, MarkedTexts(loaded))

        Dim last As New ManuscriptRepository(Path.Combine(_root, "data"), Path.Combine(_root, "third-place"))
        Dim again As List(Of Manuscript) = last.Load()
        Directory.Move(newManaged, Path.Combine(_root, "third-place"))
        Dim atRest As Dictionary(Of String, Byte()) = SnapshotTree(_root)

        Assert.Throws(Of FileNotFoundException)(Sub() last.Save(again))

        AssertSameTree(atRest, _root, "A save that could not find its files")

    End Sub


    ' Opening a library in either state, and trying to back it up, writes
    ' nothing to it: only a save puts it right.
    <TestMethod>
    Public Sub OnlyASaveChangesALibraryInEitherState()

        Dim library As List(Of Manuscript) = SavedLibrary()
        LetterOf(library(0)).LocalFilePath = String.Empty
        AddLetter(library(0), library(1).Versions(0).LocalFilePath)
        WriteAsItStands(library)
        Dim before As Dictionary(Of String, Byte()) = SnapshotTree(_root)

        Dim reader As New ManuscriptRepository(Path.Combine(_root, "data"), _managed)
        Dim loaded As List(Of Manuscript) = reader.Load()
        Assert.Throws(Of InvalidDataException)(Sub() BackUp(loaded, reader))

        AssertSameTree(before, _root, "A load and a refused backup")

    End Sub


    ' =====================================================
    ' A save that fails
    ' =====================================================

    <TestMethod>
    Public Sub AFailedSave_TakesBackTheCopyAndTheMark()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim othersDraft As String = library(1).Versions(0).LocalFilePath
        Dim cleared As CorrespondenceItem = LetterOf(library(0))
        cleared.LocalFilePath = String.Empty
        Dim emptied As ManuscriptVersion = library(0).Versions(0)
        emptied.LocalFilePath = String.Empty
        Dim letter As CorrespondenceItem = AddLetter(library(0), othersDraft)
        Dim version As ManuscriptVersion = AddVersion(library(0), othersDraft)
        ' The source's own record goes in the same save, so its folder is
        ' staged after the copies and comes back with them.
        library(1).Versions.Clear()
        library(1).CurrentVersionId = Nothing
        Dim before As Dictionary(Of String, Byte()) = SnapshotTree(Path.Combine(_managed, library(0).Id.ToString("N")))
        Dim othersBefore As Dictionary(Of String, Byte()) = SnapshotTree(Path.Combine(_managed, library(1).Id.ToString("N")))
        Dim blocker As String = Path.Combine(_root, "data", "manuscripts.tmp")
        Directory.CreateDirectory(blocker)

        Assert.Throws(Of Exception)(Sub() _repository.Save(library))

        AssertSameTree(before, Path.Combine(_managed, library(0).Id.ToString("N")), "A failed save")
        AssertSameTree(othersBefore, Path.Combine(_managed, library(1).Id.ToString("N")), "A failed save, the source's own folder")
        Assert.AreEqual(othersDraft, letter.LocalFilePath)
        Assert.AreEqual(othersDraft, version.LocalFilePath)
        Assert.IsTrue(cleared.IsManagedCopy AndAlso emptied.IsManagedCopy, "A mark the failed save took away did not come back.")

        Directory.Delete(blocker)
        _repository.Save(library)
        AssertBacksUpAndRestores(library, markedFiles:=3)

    End Sub


    ' Nothing to copy, only a mark to take away: the undo is not skipped.
    <TestMethod>
    Public Sub AFailedSaveWithNothingToCopy_PutsTheMarkBack()

        Dim library As List(Of Manuscript) = SavedLibrary()
        LetterOf(library(0)).LocalFilePath = String.Empty
        Directory.CreateDirectory(Path.Combine(_root, "data", "manuscripts.tmp"))

        Assert.Throws(Of Exception)(Sub() _repository.Save(library))

        Assert.IsTrue(LetterOf(library(0)).IsManagedCopy)

    End Sub


    ' =====================================================
    ' The removed folder and its sweep
    ' =====================================================

    ' Two records pointed at one file. Each gets its own, and when the
    ' file's own record goes, in the same save or later, the others keep
    ' theirs.
    <TestMethod>
    <DataRow(True)>
    <DataRow(False)>
    Public Sub RecordsThatPointedAtOneFile_KeepTheirsWhenItsOwnerIsDeleted(inTheSameSave As Boolean)

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim owner As Manuscript = library(1)
        Dim ownersDraft As String = owner.Versions(0).LocalFilePath
        Dim ownersLetter As String = LetterOf(owner).LocalFilePath
        Dim letters As CorrespondenceItem() = {AddLetter(library(0), ownersDraft), AddLetter(library(0), ownersDraft), AddLetter(library(0), ownersLetter)}
        Dim version As ManuscriptVersion = AddVersion(library(0), ownersLetter)

        If Not inTheSameSave Then _repository.Save(library)
        library.Remove(owner)
        _repository.Save(library)

        AssertBacksUpAndRestores(library, markedFiles:=6)
        Assert.HasCount(6, MarkedPaths(library).Distinct(PathComparison.Comparer).ToList(), "Two records still share a file.")
        Assert.AreEqual("Second draft.", File.ReadAllText(letters(0).LocalFilePath))
        Assert.AreEqual("Second draft.", File.ReadAllText(letters(1).LocalFilePath))
        Assert.AreEqual("Second letter.", File.ReadAllText(letters(2).LocalFilePath))
        Assert.AreEqual("Second letter.", File.ReadAllText(version.LocalFilePath))
        Assert.AreEqual("Second draft.", File.ReadAllText(RemovedCopyOf(_managed, ownersDraft)), "The deleted manuscript's file did not go to the removed folder.")
        Assert.AreEqual("Second letter.", File.ReadAllText(RemovedCopyOf(_managed, ownersLetter)))

    End Sub


    ' A cleared file stays in the item's folder, and still goes to the
    ' removed folder with its manuscript though the item lost its mark, also
    ' after the library was closed and opened in between.
    <TestMethod>
    <DataRow(True)>
    <DataRow(False)>
    Public Sub AClearedFile_GoesToRemovedWithItsManuscript(reopened As Boolean)

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim letter As CorrespondenceItem = LetterOf(library(0))
        Dim clearedFile As String = letter.LocalFilePath
        letter.LocalFilePath = String.Empty
        _repository.Save(library)
        Assert.IsTrue(File.Exists(clearedFile), "Clearing the field moved the file.")

        If reopened Then library = _repository.Load()
        library.RemoveAt(0)
        _repository.Save(library)

        Assert.IsFalse(File.Exists(clearedFile), "The cleared file outlived its manuscript.")
        Assert.AreEqual("First letter.", File.ReadAllText(RemovedCopyOf(_managed, clearedFile)))

    End Sub


    ' A file from the removed folder gets a fresh copy, and the removed one
    ' stays, as before.
    <TestMethod>
    Public Sub AFileFromTheRemovedFolder_IsCopiedAndStaysThere()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim ownersDraft As String = library(1).Versions(0).LocalFilePath
        library.RemoveAt(1)
        _repository.Save(library)
        Dim removedFile As String = RemovedCopyOf(_managed, ownersDraft)
        Dim letter As CorrespondenceItem = AddLetter(library(0), removedFile)

        _repository.Save(library)

        AssertInFolder(LetterFolder(library(0), letter), letter.LocalFilePath)
        Assert.AreEqual("Second draft.", File.ReadAllText(removedFile))
        AssertBacksUpAndRestores(library, markedFiles:=3)

    End Sub


    ' A folder a record still points into is not swept, whether the record
    ' links to the file or its copy could not be made; once nothing points
    ' there, the next save moves it.
    <TestMethod>
    Public Sub AFolderAnotherRecordPointsInto_IsNotSweptUntilNothingDoes()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim owner As Manuscript = library(1)
        Dim packet As SubmissionPacket = SubmissionPacketService.CreatePacket(owner, owner.Versions(0).Id, "Packet", String.Empty)
        Dim packetFile As SubmissionPacketFile = SubmissionPacketService.AddFile(
            packet, SubmissionPacketFileRole.CoverLetter, "Cover letter", String.Empty,
            WriteSource("cover.txt", "A cover letter."), SubmissionPacketFileStorageMode.ManagedCopy)
        _repository.Save(library)
        Dim files As String() = {owner.Versions(0).LocalFilePath, LetterOf(owner).LocalFilePath, packetFile.LocalFilePath}

        Dim links As New List(Of CorrespondenceItem)()
        For Each filePath As String In files
            links.Add(AddLetter(library(0), filePath, managed:=False))
        Next
        library.Remove(owner)
        _repository.Save(library)

        For Each filePath As String In files
            Assert.IsTrue(File.Exists(filePath), "A file another record links to was swept: " & filePath)
        Next
        Assert.AreEqual(String.Empty, _repository.LastSaveWarning)
        AssertBacksUpAndRestores(library, markedFiles:=2)

        For Each link As CorrespondenceItem In links
            library(0).Submissions(0).Correspondence.Remove(link)
        Next
        _repository.Save(library)

        For Each filePath As String In files
            Assert.IsFalse(File.Exists(filePath), "A file nothing points at stayed: " & filePath)
            Assert.IsTrue(File.Exists(RemovedCopyOf(_managed, filePath)), "A file did not go to the removed folder: " & filePath)
        Next

    End Sub


    ' PaperRoute stopped in the middle of the save that took the last link
    ' away: the folders are in staging, and the library file still holds the
    ' links. The next load puts them back, also from the safety backup.
    <TestMethod>
    <DataRow(False)>
    <DataRow(True)>
    Public Sub AStagedFolderARecordPointsInto_IsPutBackByTheNextLoad(fromTheSafetyBackup As Boolean)

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim owner As Manuscript = library(1)
        Dim draft As ManuscriptVersion = owner.Versions(0)
        Dim packet As SubmissionPacket = SubmissionPacketService.CreatePacket(owner, draft.Id, "Packet", String.Empty)
        Dim packetFile As SubmissionPacketFile = SubmissionPacketService.AddFile(
            packet, SubmissionPacketFileRole.CoverLetter, "Cover letter", String.Empty,
            WriteSource("cover.txt", "A cover letter."), SubmissionPacketFileStorageMode.ManagedCopy)
        _repository.Save(library)

        Dim files As String() = {draft.LocalFilePath, packetFile.LocalFilePath}
        For Each filePath As String In files
            AddLetter(library(0), filePath, managed:=False)
        Next
        owner.SubmissionPackets.Clear()
        owner.Versions.Clear()
        owner.CurrentVersionId = Nothing
        _repository.Save(library)
        _repository.Save(library)

        Dim ownerName As String = owner.Id.ToString("N")
        MoveFolder(
            Path.GetDirectoryName(files(0)),
            Path.Combine(_managed, ".paperroute-version-delete", Guid.NewGuid().ToString("N"), ownerName, draft.Id.ToString("N")))
        MoveFolder(
            Path.GetDirectoryName(files(1)),
            Path.Combine(_managed, ManagedPacketDeletionService.StagingFolderName, Guid.NewGuid().ToString("N"), ownerName, packet.Id.ToString("N"), packetFile.Id.ToString("N")))
        If fromTheSafetyBackup Then File.WriteAllText(_repository.DataFilePath, "{ damaged")

        Dim later As New ManuscriptRepository(Path.Combine(_root, "data"), _managed)
        later.Load()

        Assert.AreEqual(fromTheSafetyBackup, later.LastLoadRecoveredFromBackup)
        Assert.AreEqual("Second draft.", File.ReadAllText(files(0)))
        Assert.AreEqual("A cover letter.", File.ReadAllText(files(1)))
        Assert.AreEqual(String.Empty, later.LastManagedLibraryRecoveryWarning)
        Assert.AreEqual(String.Empty, later.LastRecoveryKeptStagingNotice)

    End Sub


    <TestMethod>
    Public Sub AFileWhoseCopyCouldNotBeMade_IsNotSweptWithItsOwner()

        Dim library As List(Of Manuscript) = SavedLibrary()
        Dim ownersDraft As String = library(1).Versions(0).LocalFilePath
        Dim letter As CorrespondenceItem = AddLetter(library(0), ownersDraft)
        Dim blocker As String = LetterFolder(library(0), letter)
        File.WriteAllText(blocker, "In the way.")
        library.RemoveAt(1)

        _repository.Save(library)

        Assert.AreEqual("Second draft.", File.ReadAllText(letter.LocalFilePath), "The only file of a record was swept.")

        File.Delete(blocker)
        _repository.Save(library)

        AssertInFolder(LetterFolder(library(0), letter), letter.LocalFilePath)
        Assert.IsFalse(File.Exists(ownersDraft))
        Assert.AreEqual("Second draft.", File.ReadAllText(RemovedCopyOf(_managed, ownersDraft)))
        AssertBacksUpAndRestores(library, markedFiles:=3)

    End Sub


    ' =====================================================
    ' Helpers
    ' =====================================================

    ' Two saved manuscripts, each with one version and one letter kept in
    ' the Library: four marked files.
    Private Function SavedLibrary() As List(Of Manuscript)

        Dim library As New List(Of Manuscript)()

        For Each name As String In {"First", "Second"}
            Dim manuscript As New Manuscript With {.Title = name & " study"}
            manuscript.Submissions.Add(New JournalSubmission With {.JournalName = "Journal of Examples", .SubmittedDate = New DateTime(2026, 6, 1)})
            library.Add(manuscript)
            AddVersion(manuscript, WriteSource(name & "-draft.txt", name & " draft."))
            AddLetter(manuscript, WriteSource(name & "-letter.txt", name & " letter."))
        Next

        _repository.Save(library)
        Return library

    End Function


    Private Shared Function LetterOf(manuscript As Manuscript) As CorrespondenceItem
        Return manuscript.Submissions(0).Correspondence(0)
    End Function


    Private Shared Function AddLetter(manuscript As Manuscript, filePath As String, Optional managed As Boolean = True) As CorrespondenceItem

        Dim letter As New CorrespondenceItem With {
            .ItemDate = New DateTime(2026, 7, 1),
            .Type = CorrespondenceType.DecisionLetter,
            .Title = "Letter",
            .LocalFilePath = filePath,
            .IsManagedCopy = managed
        }
        manuscript.Submissions(0).Correspondence.Add(letter)
        Return letter

    End Function


    Private Shared Function AddVersion(manuscript As Manuscript, filePath As String) As ManuscriptVersion
        Return ManuscriptVersionService.CreateVersion(manuscript, "Draft", String.Empty, filePath, True, createdDate:=New DateTime(2026, 5, 1))
    End Function


    Private Function VersionFolder(manuscript As Manuscript, version As ManuscriptVersion) As String
        Return Path.Combine(_managed, manuscript.Id.ToString("N"), "versions", version.Id.ToString("N"))
    End Function


    Private Function LetterFolder(manuscript As Manuscript, letter As CorrespondenceItem) As String
        Return Path.Combine(_managed, manuscript.Id.ToString("N"), manuscript.Submissions(0).Id.ToString("N"), letter.Id.ToString("N"))
    End Function


    Private Shared Sub AssertInFolder(folder As String, filePath As String)
        Assert.AreEqual(folder, Path.GetDirectoryName(filePath), "The file is not in its record's own folder.")
        Assert.IsTrue(File.Exists(filePath), "The record's file is not there: " & filePath)
    End Sub


    ' The same file under its record's folders written in capitals: the same
    ' path where case is ignored, and a folder of its own on Linux.
    Private Function InOtherCase(folder As String, filePath As String) As String

        Dim other As String = Path.Combine(_managed, Path.GetRelativePath(_managed, folder).ToUpperInvariant(), Path.GetFileName(filePath))

        If Not PathComparison.IgnoresCase Then
            Directory.CreateDirectory(Path.GetDirectoryName(other))
            File.Copy(filePath, other)
        End If

        Return other

    End Function


    Private Shared Sub MoveFolder(folder As String, destination As String)
        Directory.CreateDirectory(Path.GetDirectoryName(destination))
        Directory.Move(folder, destination)
    End Sub


    Private Function WriteSource(name As String, text As String) As String

        Dim folder As String = Path.Combine(_root, "working")
        Directory.CreateDirectory(folder)
        Dim filePath As String = Path.Combine(folder, name)
        File.WriteAllText(filePath, text)
        Return filePath

    End Function


    ' The library file as PaperRoute 1.0.1 would have left it.
    Private Sub WriteAsItStands(library As List(Of Manuscript))
        File.WriteAllText(_repository.DataFilePath, JsonSerializer.Serialize(library, CreateJsonOptions()))
    End Sub


    Private Function BackUp(library As List(Of Manuscript), repository As ManuscriptRepository) As String

        Dim zipPath As String = Path.Combine(_root, "backup.zip")
        Call New PortableBackupService(_managed).CreateBackup(zipPath, library, repository)
        Return zipPath

    End Function


    ' The library backs up, and restored in another place every marked
    ' record has its own file with the same text.
    Private Sub AssertBacksUpAndRestores(library As List(Of Manuscript), markedFiles As Integer, Optional repository As ManuscriptRepository = Nothing)

        Dim zipPath As String = BackUp(library, If(repository, _repository))
        Dim place As String = Path.Combine(_root, "restored-" & Guid.NewGuid().ToString("N"))
        Dim target As New ManuscriptRepository(Path.Combine(place, "data"), Path.Combine(place, "managed"))
        Dim current As New List(Of Manuscript)()
        target.Save(current)
        Call New PortableRestoreService(Path.Combine(place, "managed")).RestoreBackup(zipPath, current, target)
        Dim restored As List(Of Manuscript) = target.Load()

        For Each filePath As String In MarkedPaths(restored)
            StringAssert.StartsWith(filePath, place)
        Next

        Dim expected As Dictionary(Of Guid, String) = MarkedTexts(library)
        Assert.HasCount(markedFiles, expected)
        CollectionAssert.AreEquivalent(expected.ToList(), MarkedTexts(restored).ToList(), "A restored file is not the one backed up.")

    End Sub


    ' Every marked record's file text, by the record's id.
    Private Shared Function MarkedTexts(library As List(Of Manuscript)) As Dictionary(Of Guid, String)
        Return Marked(library).ToDictionary(Function(record) record.Id, Function(record) File.ReadAllText(record.FilePath))
    End Function


    Private Shared Function MarkedPaths(library As List(Of Manuscript)) As List(Of String)
        Return Marked(library).Select(Function(record) record.FilePath).ToList()
    End Function


    Private Shared Function Marked(library As List(Of Manuscript)) As List(Of (Id As Guid, FilePath As String))

        Dim records As New List(Of (Id As Guid, FilePath As String))()

        For Each manuscript As Manuscript In library
            For Each version As ManuscriptVersion In manuscript.Versions
                If version.IsManagedCopy Then records.Add((version.Id, version.LocalFilePath))
            Next
            For Each submission As JournalSubmission In manuscript.Submissions
                For Each item As CorrespondenceItem In submission.Correspondence
                    If item.IsManagedCopy Then records.Add((item.Id, item.LocalFilePath))
                Next
            Next
        Next

        Return records

    End Function

End Class
