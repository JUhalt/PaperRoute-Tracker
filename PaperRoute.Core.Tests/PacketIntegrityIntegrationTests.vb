Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

<TestClass>
<DoNotParallelize>
Public Class PacketIntegrityIntegrationTests

    <TestMethod>
    Public Sub ManagedSave_SourceChangedAfterCapturePreservesOriginalBaseline()

        Using fixture As New IntegrityFixture()
            Dim manuscript As Manuscript = fixture.CreateManuscript(SubmissionPacketFileStorageMode.ManagedCopy)
            Dim packetFile As SubmissionPacketFile = manuscript.SubmissionPackets.Single().Files.Single()
            Assert.AreEqual(PacketFileIntegrityStatus.Unchanged,
                SubmissionPacketIntegrityService.CaptureBaseline(packetFile, False).Status)
            Dim baseline As SubmissionPacketFile = ManuscriptCloneService.CloneSubmissionPacketFile(packetFile)
            File.WriteAllText(fixture.SourcePath, "edited bytes")
            File.SetLastWriteTimeUtc(fixture.SourcePath, baseline.LastWriteTimeUtc.Value)

            Dim managedRoot As String = Path.Combine(fixture.Root, "managed")
            Dim repository As New ManuscriptRepository(Path.Combine(fixture.Root, "data"), managedRoot)
            repository.Save(New List(Of Manuscript) From {manuscript})

            Dim reloaded As Manuscript = repository.Load().Single()
            Dim managedFile As SubmissionPacketFile = reloaded.SubmissionPackets.Single().Files.Single()
            Assert.AreNotEqual(fixture.SourcePath, managedFile.LocalFilePath)
            Assert.IsTrue(New ManagedLibraryService(managedRoot).IsManagedPath(managedFile.LocalFilePath))
            AssertBaselineEqual(baseline, managedFile)
            Assert.AreEqual(PacketFileIntegrityStatus.Changed,
                SubmissionPacketIntegrityService.Verify(managedFile).Status,
                "Copying a changed source must not silently accept new bytes as the original baseline.")
            Assert.AreEqual("edited bytes", File.ReadAllText(managedFile.LocalFilePath))
            Assert.AreEqual("edited bytes", File.ReadAllText(fixture.SourcePath))
            AssertLifecycleUnchanged(reloaded)
        End Using

    End Sub

    <TestMethod>
    Public Sub PortableRestore_RebasedSnapshotRemainsUnchangedWhenModificationTimeDiffers()

        Using fixture As New IntegrityFixture()
            Dim manuscript As Manuscript = fixture.CreateManuscript(SubmissionPacketFileStorageMode.ManagedCopy)
            Dim sourceData As String = Path.Combine(fixture.Root, "source-data")
            Dim sourceManaged As String = Path.Combine(fixture.Root, "source-library")
            Dim repository As New ManuscriptRepository(sourceData, sourceManaged)
            Dim manuscripts As New List(Of Manuscript) From {manuscript}
            Dim packetFile As SubmissionPacketFile = manuscript.SubmissionPackets.Single().Files.Single()
            Assert.AreEqual(PacketFileIntegrityStatus.Unchanged,
                SubmissionPacketIntegrityService.CaptureBaseline(packetFile, False).Status)
            repository.Save(manuscripts)
            Dim baseline As SubmissionPacketFile = ManuscriptCloneService.CloneSubmissionPacketFile(packetFile)
            Dim authors As New AuthorLibraryRepository(sourceData)
            authors.Save(New AuthorLibraryData())
            Dim backupPath As String = Path.Combine(fixture.Root, "packet.zip")
            Dim backup As New PortableBackupService(sourceManaged)
            backup.CreateBackup(backupPath, manuscripts, repository)

            Dim targetManaged As String = Path.Combine(fixture.Root, "restored-library")
            Dim targetRepository As New ManuscriptRepository(Path.Combine(fixture.Root, "restored-data"), targetManaged)
            Dim restore As New PortableRestoreService(targetManaged)
            restore.RestoreBackup(backupPath, New List(Of Manuscript)(), targetRepository)
            Dim restored As Manuscript = targetRepository.Load().Single()
            Dim restoredFile As SubmissionPacketFile = restored.SubmissionPackets.Single().Files.Single()
            File.SetLastWriteTimeUtc(restoredFile.LocalFilePath, baseline.LastWriteTimeUtc.Value.AddDays(1))

            Assert.AreNotEqual(baseline.LocalFilePath, restoredFile.LocalFilePath)
            AssertBaselineEqual(baseline, restoredFile)
            Assert.AreNotEqual(baseline.LastWriteTimeUtc.Value, File.GetLastWriteTimeUtc(restoredFile.LocalFilePath))
            Assert.AreEqual(PacketFileIntegrityStatus.Unchanged,
                SubmissionPacketIntegrityService.Verify(restoredFile).Status,
                "Portable restore changes the path; integrity must compare content rather than filesystem timestamps.")
            AssertBaselineEqual(baseline, restoredFile)
            Assert.AreEqual("source bytes", File.ReadAllText(fixture.SourcePath))
            AssertLifecycleUnchanged(restored)
        End Using

    End Sub

    Private Shared Sub AssertBaselineEqual(expected As SubmissionPacketFile, actual As SubmissionPacketFile)
        Assert.AreEqual(expected.Sha256, actual.Sha256)
        Assert.AreEqual(expected.FileSizeBytes, actual.FileSizeBytes)
        Assert.AreEqual(expected.LastWriteTimeUtc, actual.LastWriteTimeUtc)
        Assert.AreEqual(expected.HashComputedAtUtc, actual.HashComputedAtUtc)
    End Sub

    Private Shared Sub AssertLifecycleUnchanged(manuscript As Manuscript)
        Assert.AreEqual(PaperStage.Draft, manuscript.CurrentStage)
        Assert.AreEqual(ManuscriptLocation.Pipeline, manuscript.Location)
        Assert.AreEqual(New DateTime(2026, 9, 1), manuscript.StageEnteredDate)
        Assert.AreEqual(0, manuscript.Submissions.Count)
        Assert.AreEqual(1, manuscript.History.Count)
        Assert.AreEqual("Draft prepared", manuscript.History.Single().Note)
        Assert.AreEqual(manuscript.Versions.Single().Id, manuscript.CurrentVersionId.Value)
        Assert.AreEqual(manuscript.CurrentVersionId.Value, manuscript.SubmissionPackets.Single().ManuscriptVersionId)
    End Sub

    Private NotInheritable Class IntegrityFixture
        Implements IDisposable

        Public ReadOnly Property Root As String = CreateTemporaryRoot()
        Public ReadOnly Property SourcePath As String

        Public Sub New()
            SourcePath = Path.Combine(Root, "packet-source.txt")
            File.WriteAllText(SourcePath, "source bytes")
        End Sub

        Public Function CreateManuscript(
            Optional storageMode As SubmissionPacketFileStorageMode = SubmissionPacketFileStorageMode.LinkedExternal
        ) As Manuscript
            Dim manuscript As New Manuscript With {
                .Title = "Disposable packet integrity study",
                .CurrentStage = PaperStage.Draft,
                .Location = ManuscriptLocation.Pipeline,
                .StageEnteredDate = New DateTime(2026, 9, 1)
            }
            manuscript.History.Add(New HistoryEvent With {
                .Stage = PaperStage.Draft, .EventDate = manuscript.StageEnteredDate, .Note = "Draft prepared"
            })
            Dim version As New ManuscriptVersion With {.Label = "Exact packet version"}
            manuscript.Versions.Add(version)
            manuscript.CurrentVersionId = version.Id
            Dim packet As SubmissionPacket = SubmissionPacketService.CreatePacket(
                manuscript, version.Id, "Prepared packet", "Not a recorded submission")
            SubmissionPacketService.AddFile(packet, SubmissionPacketFileRole.CoverLetter,
                "Cover letter", "Disposable fixture", SourcePath, storageMode)
            Return manuscript
        End Function

        Public Sub Dispose() Implements IDisposable.Dispose
            DeleteTemporaryRoot(Root)
        End Sub
    End Class

End Class
