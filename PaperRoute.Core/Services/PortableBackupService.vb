Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.IO.Compression
Imports System.Text.Json
Imports ManuscriptPipeline.Models

Namespace Services

    ' backup.json (#115): what made a backup, so Restore can refuse one from
    ' a newer storage schema before anything changes. PaperRoute 0.9.1 and
    ' earlier wrote none, so a backup without one is taken as schema 9 or
    ' older.
    Public Class BackupManifest

        Public Const FileName As String = "backup.json"

        ' The layout of this file. Restore refuses a format it does not know.
        Public Const CurrentFormatVersion As Integer = 1

        Public Property FormatVersion As Integer = CurrentFormatVersion
        Public Property SchemaVersion As Integer = StorageMigrationService.CurrentSchemaVersion
        Public Property AppVersion As String = String.Empty
        Public Property CreatedUtc As DateTime
        Public Property Manuscripts As Integer
        Public Property Submissions As Integer
        Public Property EditorialDecisions As Integer
        Public Property CorrespondenceRecords As Integer

    End Class


    Public Class PortableBackupService

        Private ReadOnly _managedLibrary As ManagedLibraryService


        ' Restore's safety limits, so a library too large to take back is
        ' reported now rather than when the backup is needed (#114).
        ' Settable only so a test need not write twenty thousand files.
        Friend Property MaximumArchiveEntries As Integer =
            PortableRestoreService.MaximumArchiveEntries

        Friend Property MaximumUncompressedBytes As Long =
            PortableRestoreService.MaximumUncompressedBytes


        Public Sub New()
            _managedLibrary = New ManagedLibraryService()
        End Sub


        ' A backup with the managed library in the folder given: the library
        ' session names its own.
        Public Sub New(
            managedLibraryRootDirectory As String
        )

            _managedLibrary =
                New ManagedLibraryService(
                    managedLibraryRootDirectory
                )

        End Sub


        Public Sub CreateBackup(
            destinationZipPath As String,
            manuscripts As List(Of Manuscript),
            repository As ManuscriptRepository
        )

            CreateBackup(
                destinationZipPath,
                manuscripts,
                repository,
                proveRestorable:=True
            )

        End Sub


        ' proveRestorable holds the finished ZIP to Restore's acceptance
        ' checks. Restore's own emergency copy of the current library passes
        ' False: that library may be the reason for the restore, and a
        ' managed file missing from it must not stop the restore (#114).
        Friend Sub CreateBackup(
            destinationZipPath As String,
            manuscripts As List(Of Manuscript),
            repository As ManuscriptRepository,
            proveRestorable As Boolean
        )

            If String.IsNullOrWhiteSpace(destinationZipPath) Then
                Throw New ArgumentException("A backup destination is required.")
            End If

            If manuscripts Is Nothing Then
                Throw New ArgumentNullException(NameOf(manuscripts))
            End If

            If repository Is Nothing Then
                Throw New ArgumentNullException(NameOf(repository))
            End If

            If Not File.Exists(repository.DataFilePath) Then
                Throw New FileNotFoundException(
                    "The PaperRoute data file could not be found.",
                    repository.DataFilePath
                )
            End If

            Dim stagingDirectory As String =
                Path.Combine(
                    Path.GetTempPath(),
                    "PaperRouteBackup_" & Guid.NewGuid().ToString("N")
                )

            ' The ZIP is written here, beside the destination, and takes
            ' the destination's place only once it is finished and proved.
            Dim partialZipPath As String =
                destinationZipPath & ".partial"

            Try

                Directory.CreateDirectory(stagingDirectory)

                ' =============================================
                ' Native PaperRoute data
                ' =============================================

                Dim jsonDestination As String =
                    Path.Combine(
                        stagingDirectory,
                        "manuscripts.json"
                    )

                File.Copy(
                    repository.DataFilePath,
                    jsonDestination,
                    True
                )

                Dim authorLibrarySource As String =
                    Path.Combine(
                        Path.GetDirectoryName(
                            repository.DataFilePath
                        ),
                        "authors.json"
                    )

                If File.Exists(
                    authorLibrarySource
                ) Then

                    File.Copy(
                        authorLibrarySource,
                        Path.Combine(
                            stagingDirectory,
                            "authors.json"
                        ),
                        True
                    )

                End If

                ' Saved citation figures (#91), when present: read and written
                ' again, so a damaged file (or its readable citations.bak)
                ' never makes the backup unrestorable. Unreadable, it is left out.
                Dim savedCitations As CitationSnapshot = Nothing

                Try

                    savedCitations =
                        New CitationStore(
                            Path.GetDirectoryName(
                                repository.DataFilePath
                            )
                        ).Load()

                Catch ex As InvalidDataException

                    savedCitations = Nothing

                End Try

                If savedCitations IsNot Nothing Then

                    Dim stagedCitations As New CitationStore(
                        stagingDirectory
                    )

                    stagedCitations.Save(
                        savedCitations
                    )

                End If

                ' =============================================
                ' Human-readable Excel export
                ' =============================================

                Dim excelDestination As String =
                    Path.Combine(
                        stagingDirectory,
                        "library.xlsx"
                    )

                Dim excelExporter As New LibraryExcelExporter()

                excelExporter.Export(
                    excelDestination,
                    manuscripts
                )

                ' =============================================
                ' Managed document library
                ' =============================================

                If Directory.Exists(_managedLibrary.RootDirectory) Then

                    Dim filesDestination As String =
                        Path.Combine(
                            stagingDirectory,
                            "files"
                        )

                    ' Files PaperRoute no longer needs wait in the library's
                    ' removed folder; a backup leaves them out.
                    CopyDirectory(
                        _managedLibrary.RootDirectory,
                        filesDestination,
                        excludedSubdirectory:=ManagedLibraryService.RemovedFolderName
                    )

                End If

                ' =============================================
                ' Backup information
                ' =============================================

                Dim submissionCount As Integer = 0
                Dim decisionCount As Integer = 0
                Dim correspondenceCount As Integer = 0

                For Each manuscript As Manuscript In manuscripts

                    submissionCount += manuscript.Submissions.Count

                    For Each submission As JournalSubmission In manuscript.Submissions

                        decisionCount += submission.Decisions.Count
                        correspondenceCount += submission.Correspondence.Count

                    Next

                Next

                Dim backupInfo As String =
                    "PaperRoute Portable Backup" &
                    StoredText.NewLine &
                    StoredText.NewLine &
                    "Created: " &
                    CoreClock.Now.ToString("O") &
                    StoredText.NewLine &
                    "Manuscripts: " &
                    manuscripts.Count.ToString() &
                    StoredText.NewLine &
                    "Submissions: " &
                    submissionCount.ToString() &
                    StoredText.NewLine &
                    "Editorial decisions: " &
                    decisionCount.ToString() &
                    StoredText.NewLine &
                    "Correspondence records: " &
                    correspondenceCount.ToString() &
                    StoredText.NewLine &
                    StoredText.NewLine &
                    "manuscripts.json is the native PaperRoute manuscript data file." &
                    StoredText.NewLine &
                    "authors.json contains reusable authors, affiliations, and journals when present." &
                    StoredText.NewLine &
                    "citations.json contains your saved citation figures when present." &
                    StoredText.NewLine &
                    "library.xlsx is a human-readable export of the manuscript library." &
                    StoredText.NewLine &
                    "files contains documents managed by PaperRoute." &
                    StoredText.NewLine &
                    StoredText.NewLine &
                    "Externally linked files are referenced by path but are not copied into this backup."

                File.WriteAllText(
                    Path.Combine(
                        stagingDirectory,
                        "backup-info.txt"
                    ),
                    backupInfo
                )

                ' =============================================
                ' Manifest
                ' =============================================

                ' Read by Restore before anything changes (#115);
                ' backup-info.txt stays for people who read it.
                Dim manifest As New BackupManifest With {
                    .AppVersion = PacketExportService.AppVersion(),
                    .CreatedUtc = CoreClock.UtcNow,
                    .Manuscripts = manuscripts.Count,
                    .Submissions = submissionCount,
                    .EditorialDecisions = decisionCount,
                    .CorrespondenceRecords = correspondenceCount
                }

                File.WriteAllText(
                    Path.Combine(
                        stagingDirectory,
                        BackupManifest.FileName
                    ),
                    JsonSerializer.Serialize(
                        manifest,
                        New JsonSerializerOptions With {
                            .WriteIndented = True,
                            .NewLine = StoredText.NewLine
                        }
                    )
                )

                ' =============================================
                ' ZIP
                ' =============================================

                ' A full or unplugged drive, or a failed write, must never
                ' cost the previous backup (#114): write beside it, prove
                ' the archive, and only then replace it.
                If File.Exists(partialZipPath) Then
                    File.Delete(partialZipPath)
                End If

                ZipFile.CreateFromDirectory(
                    stagingDirectory,
                    partialZipPath,
                    CompressionLevel.Optimal,
                    False
                )

                ' The staging copy has served: removing it now keeps one
                ' copy of the library in %TEMP% while the archive is proved,
                ' which extracts it again.
                DeleteStagingDirectory(
                    stagingDirectory
                )

                If proveRestorable Then

                    ThrowIfLargerThanRestoreAccepts(
                        partialZipPath
                    )

                    Call New PortableRestoreService(
                        _managedLibrary.RootDirectory
                    ).InspectBackup(
                        partialZipPath
                    )

                End If

                ' With a backup name, ReplaceFile keeps both files under
                ' their own names if it fails after removing the destination;
                ' the sibling goes once the swap has succeeded.
                Dim previousZipPath As String =
                    destinationZipPath & ".previous"

                StorageFile.Replace(
                    partialZipPath,
                    destinationZipPath,
                    previousZipPath
                )

                If File.Exists(previousZipPath) Then

                    Try

                        File.Delete(
                            previousZipPath
                        )

                    Catch
                        ' Temporary cleanup is best-effort.
                    End Try

                End If

            Finally

                If File.Exists(partialZipPath) Then

                    Try

                        File.Delete(
                            partialZipPath
                        )

                    Catch
                        ' Temporary cleanup is best-effort.
                    End Try

                End If

                DeleteStagingDirectory(
                    stagingDirectory
                )

            End Try

        End Sub


        Private Shared Sub DeleteStagingDirectory(
            stagingDirectory As String
        )

            If Directory.Exists(stagingDirectory) Then

                Try

                    Directory.Delete(
                        stagingDirectory,
                        True
                    )

                Catch
                    ' Temporary cleanup is best-effort.
                End Try

            End If

        End Sub


        ' Restore refuses an archive over its safety limits, so a library
        ' that size is reported here, at backup time (#114).
        Private Sub ThrowIfLargerThanRestoreAccepts(
            zipPath As String
        )

            Dim entries As Integer
            Dim uncompressedBytes As Long = 0

            Using archive As ZipArchive = ZipFile.OpenRead(zipPath)

                entries = archive.Entries.Count

                For Each entry As ZipArchiveEntry In archive.Entries
                    uncompressedBytes += entry.Length
                Next

            End Using

            If entries > MaximumArchiveEntries Then

                Throw New InvalidDataException(
                    "Restore accepts a backup of up to " &
                    MaximumArchiveEntries.ToString("N0") &
                    " files, and this library has " &
                    entries.ToString("N0") &
                    ". The backup was not written."
                )

            End If

            If uncompressedBytes > MaximumUncompressedBytes Then

                Throw New InvalidDataException(
                    "Restore accepts a backup of up to " &
                    Gigabytes(MaximumUncompressedBytes) &
                    " GB, and this library is " &
                    Gigabytes(uncompressedBytes) &
                    " GB. The backup was not written."
                )

            End If

        End Sub


        Private Shared Function Gigabytes(
            bytes As Long
        ) As String

            Return (bytes / 1073741824.0).ToString("0.#")

        End Function


        Private Sub CopyDirectory(
            sourceDirectory As String,
            destinationDirectory As String,
            Optional excludedSubdirectory As String = Nothing
        )

            Directory.CreateDirectory(destinationDirectory)

            For Each sourceFile As String In Directory.GetFiles(sourceDirectory)

                Dim destinationFile As String =
                    Path.Combine(
                        destinationDirectory,
                        Path.GetFileName(sourceFile)
                    )

                File.Copy(
                    sourceFile,
                    destinationFile,
                    True
                )

            Next

            For Each sourceSubdirectory As String In Directory.GetDirectories(sourceDirectory)

                If excludedSubdirectory IsNot Nothing AndAlso
                   String.Equals(
                       Path.GetFileName(sourceSubdirectory),
                       excludedSubdirectory,
                       PathComparison.Comparison
                   ) Then

                    Continue For

                End If

                Dim destinationSubdirectory As String =
                    Path.Combine(
                        destinationDirectory,
                        Path.GetFileName(sourceSubdirectory)
                    )

                CopyDirectory(
                    sourceSubdirectory,
                    destinationSubdirectory
                )

            Next

        End Sub

    End Class

End Namespace