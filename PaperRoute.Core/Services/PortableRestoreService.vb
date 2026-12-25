Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.IO.Compression
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports System.Threading
Imports ManuscriptPipeline.Models

Namespace Services

    Public Class BackupInspection

        Public Property ManuscriptCount As Integer
        Public Property SubmissionCount As Integer
        Public Property DecisionCount As Integer
        Public Property CorrespondenceCount As Integer
        Public Property ManagedFileCount As Integer
        Public Property ArchiveEntryCount As Integer
        Public Property UncompressedBytes As Long

        ' From the backup's backup.json (#115). A backup without one has the
        ' date its backup-info.txt records, if any, and no version.
        Public Property CreatedUtc As DateTime?
        Public Property AppVersion As String = String.Empty


        ' The backup's date and the PaperRoute that made it, as both restore
        ' questions show them (#115), each "not recorded" when the backup
        ' does not say.
        Public Function DescribeOrigin() As String

            Dim created As String =
                "not recorded"

            If CreatedUtc.HasValue Then

                created =
                    CreatedUtc.Value.ToLocalTime().ToString(
                        "MMM d, yyyy h:mm tt",
                        CultureInfo.CurrentCulture
                    )

            End If

            Dim version As String =
                If(
                    String.IsNullOrWhiteSpace(AppVersion),
                    "not recorded",
                    AppVersion
                )

            Return "Created: " &
                created &
                Environment.NewLine &
                "PaperRoute version: " &
                version

        End Function

    End Class


    Public Class RestoreResult

        Public Property ManuscriptCount As Integer
        Public Property EmergencyBackupPath As String

    End Class


    ' A restore that failed while the library was being swapped (#116). The
    ' message says that the rollback put the library back, names anything
    ' it could not, and names the emergency ZIP of the library from just
    ' before the restore.
    Public Class RestoreFailedException
        Inherits IOException

        Public ReadOnly Property EmergencyBackupPath As String
        Public ReadOnly Property LeftBehind As IReadOnlyList(Of String)


        Friend Sub New(
            cause As Exception,
            emergencyBackupPath As String,
            leftBehind As List(Of String)
        )

            MyBase.New(
                BuildMessage(
                    cause,
                    emergencyBackupPath,
                    leftBehind
                ),
                cause
            )

            Me.EmergencyBackupPath =
                If(emergencyBackupPath, String.Empty)

            Me.LeftBehind =
                leftBehind.AsReadOnly()

        End Sub


        Private Shared Function BuildMessage(
            cause As Exception,
            emergencyBackupPath As String,
            leftBehind As List(Of String)
        ) As String

            Dim message As String =
                "PaperRoute could not restore the backup." &
                Environment.NewLine &
                Environment.NewLine &
                cause.Message

            If leftBehind.Count = 0 Then

                message &=
                    Environment.NewLine &
                    Environment.NewLine &
                    "Your library was put back as it was."

            Else

                message &=
                    Environment.NewLine &
                    Environment.NewLine &
                    "Your library could not be fully put back. What was set aside is at:" &
                    Environment.NewLine &
                    String.Join(
                        Environment.NewLine,
                        leftBehind
                    )

            End If

            If Not String.IsNullOrWhiteSpace(emergencyBackupPath) Then

                message &=
                    Environment.NewLine &
                    Environment.NewLine &
                    "A copy of your library from just before the restore is at:" &
                    Environment.NewLine &
                    emergencyBackupPath

            End If

            Return message

        End Function

    End Class


    Public Class PortableRestoreService

        ' Backup reports a library over these at backup time (#114).
        Friend Const MaximumArchiveEntries As Integer = 20000
        Friend Const MaximumUncompressedBytes As Long = 21474836480L

        ' OneDrive and Defender hold files just written into a sync root
        ' for a moment, and a folder cannot be renamed over them:
        ' Directory.Move reports "Access to the path ... is denied" as an
        ' IOException. Restores into a folder in OneDrive failed so in 2 of
        ' 5 attempts (#295). The swap tries again after these waits, under
        ' ten seconds in all, and so does each later move that puts a folder
        ' back or carries one over.
        Private Shared ReadOnly BusyFolderWaitsMilliseconds As Integer() =
            {250, 500, 1000, 2000, 3000, 3000}

        Private ReadOnly _jsonOptions As JsonSerializerOptions
        Private ReadOnly _managedLibrary As ManagedLibraryService


        Public Sub New()
            Me.New(Nothing)
        End Sub


        ' A restore into the managed library in the folder given: the library
        ' session names its own.
        Public Sub New(
            managedLibraryRootDirectory As String
        )

            If String.IsNullOrWhiteSpace(managedLibraryRootDirectory) Then
                _managedLibrary = New ManagedLibraryService()
            Else
                _managedLibrary = New ManagedLibraryService(managedLibraryRootDirectory)
            End If

            _jsonOptions =
                New JsonSerializerOptions With {
                    .WriteIndented = True,
                    .NewLine = StoredText.NewLine,
                    .IgnoreReadOnlyProperties = True,
                    .PropertyNameCaseInsensitive = True
                }

            _jsonOptions.Converters.Add(
                New JsonStringEnumConverter()
            )

        End Sub


        ' =====================================================
        ' Inspect
        ' =====================================================

        Public Function InspectBackup(
            backupZipPath As String
        ) As BackupInspection

            ValidateBackupPath(
                backupZipPath
            )

            ValidateArchiveLimits(
                backupZipPath
            )

            Dim manifest As BackupManifest =
                ReadManifest(
                    backupZipPath
                )

            Dim extractionDirectory As String =
                CreateTemporaryDirectory()

            Try

                ZipFile.ExtractToDirectory(
                    backupZipPath,
                    extractionDirectory
                )

                Dim jsonPath As String =
                    Path.Combine(
                        extractionDirectory,
                        "manuscripts.json"
                    )

                If Not File.Exists(jsonPath) Then

                    Throw New InvalidDataException(
                        "This archive does not contain manuscripts.json and does not appear to be a PaperRoute backup."
                    )

                End If

                Dim restoredManuscripts As List(Of Manuscript) =
                    ReadManuscriptsJson(
                        jsonPath
                    )

                Dim authorsPath As String =
                    Path.Combine(
                        extractionDirectory,
                        "authors.json"
                    )

                If File.Exists(
                    authorsPath
                ) Then

                    ReadAuthorLibraryJson(
                        authorsPath
                    )

                End If

                ReadCitationsJson(
                    Path.Combine(
                        extractionDirectory,
                        CitationStore.FileName
                    )
                )

                ValidateManagedFiles(
                    restoredManuscripts,
                    extractionDirectory
                )

                Dim inspection As BackupInspection =
                    BuildInspection(
                        restoredManuscripts
                    )

                If manifest IsNot Nothing Then

                    inspection.CreatedUtc =
                        manifest.CreatedUtc

                    inspection.AppVersion =
                        manifest.AppVersion

                Else

                    ' PaperRoute 0.9.1 and earlier wrote no backup.json, but
                    ' their backup-info.txt says when the backup was made.
                    inspection.CreatedUtc =
                        ReadBackupInfoCreated(
                            extractionDirectory
                        )

                End If

                Using archive As ZipArchive = ZipFile.OpenRead(backupZipPath)

                    inspection.ArchiveEntryCount =
                        archive.Entries.Count

                    For Each entry As ZipArchiveEntry In archive.Entries
                        inspection.UncompressedBytes += entry.Length
                    Next

                End Using

                Return inspection

            Finally

                SafeDeleteDirectory(
                    extractionDirectory
                )

            End Try

        End Function


        ' =====================================================
        ' Restore
        ' =====================================================

        Public Function RestoreBackup(
            backupZipPath As String,
            currentManuscripts As List(Of Manuscript),
            repository As ManuscriptRepository
        ) As RestoreResult

            If currentManuscripts Is Nothing Then
                Throw New ArgumentNullException(NameOf(currentManuscripts))
            End If

            If repository Is Nothing Then
                Throw New ArgumentNullException(NameOf(repository))
            End If

            Return Restore(
                backupZipPath,
                repository,
                Function(backupDirectory)

                    If Not File.Exists(repository.DataFilePath) Then
                        Return String.Empty
                    End If

                    Dim emergencyBackupPath As String =
                        EmergencyBackupPathIn(
                            backupDirectory
                        )

                    ' A copy of the library being replaced, which may be the
                    ' reason for the restore: not held to Restore's
                    ' acceptance checks (#114).
                    Call New PortableBackupService(
                        _managedLibrary.RootDirectory
                    ).CreateBackup(
                        emergencyBackupPath,
                        currentManuscripts,
                        repository,
                        proveRestorable:=False
                    )

                    Return emergencyBackupPath

                End Function
            )

        End Function


        ' Restores over the library on disk when it could not be loaded
        ' (#124): the emergency copy is of the storage files as they are,
        ' safety backups included. The startup window runs this on a worker
        ' thread, as the main window runs its restore (#132), so a busy
        ' folder is waited for here too (#295).
        Public Function RestoreBackup(
            backupZipPath As String,
            repository As ManuscriptRepository
        ) As RestoreResult

            If repository Is Nothing Then
                Throw New ArgumentNullException(NameOf(repository))
            End If

            Return Restore(
                backupZipPath,
                repository,
                Function(backupDirectory) ZipStorageFiles(backupDirectory, repository)
            )

        End Function


        ' writeEmergencyBackup writes a copy of the current library into the
        ' backups folder and returns its path, or an empty string when there
        ' was nothing to copy. The swap waits for a folder OneDrive or
        ' Defender holds (#295), which only a caller off the UI thread can
        ' afford: both windows run a restore on a worker thread (#132, #295).
        Private Function Restore(
            backupZipPath As String,
            repository As ManuscriptRepository,
            writeEmergencyBackup As Func(Of String, String)
        ) As RestoreResult

            ValidateBackupPath(
                backupZipPath
            )

            ValidateArchiveLimits(
                backupZipPath
            )

            ' Before any folder is made or file written: this build would
            ' drop what a newer schema holds when it rewrites the library.
            ReadManifest(
                backupZipPath
            )

            Dim extractionDirectory As String =
                CreateTemporaryDirectory()

            Dim restoreId As String =
                Guid.NewGuid().ToString("N")

            Dim dataDirectory As String =
                Path.GetDirectoryName(
                    repository.DataFilePath
                )

            If String.IsNullOrWhiteSpace(dataDirectory) Then
                Throw New InvalidOperationException("The PaperRoute data directory could not be determined.")
            End If

            Directory.CreateDirectory(
                dataDirectory
            )

            Dim managedRoot As String =
                _managedLibrary.RootDirectory

            Dim managedParent As String =
                Path.GetDirectoryName(
                    managedRoot
                )

            If String.IsNullOrWhiteSpace(managedParent) Then
                Throw New InvalidOperationException("The managed-library parent directory could not be determined.")
            End If

            Directory.CreateDirectory(
                managedParent
            )

            ' Named after the managed folder itself (#295), so the
            ' development profile's "PaperRoute Dev Library" stages under
            ' its own name, never under "PaperRoute Library".
            Dim managedFolderName As String =
                Path.GetFileName(
                    managedRoot
                )

            Dim stagedFilesDirectory As String =
                Path.Combine(
                    managedParent,
                    managedFolderName & ".restore-staging-" & restoreId
                )

            Dim rollbackFilesDirectory As String =
                Path.Combine(
                    managedParent,
                    managedFolderName & ".restore-rollback-" & restoreId
                )

            Dim stagedJsonPath As String =
                Path.Combine(
                    dataDirectory,
                    "restore-staging-" & restoreId & ".json"
                )

            Dim rollbackJsonPath As String =
                Path.Combine(
                    dataDirectory,
                    "restore-rollback-" & restoreId & ".json"
                )

            Dim authorLibraryPath As String =
                Path.Combine(
                    dataDirectory,
                    "authors.json"
                )

            Dim stagedAuthorsPath As String =
                Path.Combine(
                    dataDirectory,
                    "restore-staging-" & restoreId & "-authors.json"
                )

            Dim rollbackAuthorsPath As String =
                Path.Combine(
                    dataDirectory,
                    "restore-rollback-" & restoreId & "-authors.json"
                )

            Dim authorsBackupPath As String =
                Path.Combine(
                    dataDirectory,
                    "authors.bak"
                )

            Dim citationsPath As String =
                Path.Combine(
                    dataDirectory,
                    CitationStore.FileName
                )

            Dim stagedCitationsPath As String =
                Path.Combine(
                    dataDirectory,
                    "restore-staging-" & restoreId & "-citations.json"
                )

            Dim rollbackCitationsPath As String =
                Path.Combine(
                    dataDirectory,
                    "restore-rollback-" & restoreId & "-citations.json"
                )

            Dim emergencyBackupPath As String =
                String.Empty

            Try

                ' =============================================
                ' Extract backup into temporary staging area.
                ' =============================================

                ZipFile.ExtractToDirectory(
                    backupZipPath,
                    extractionDirectory
                )

                Dim extractedJsonPath As String =
                    Path.Combine(
                        extractionDirectory,
                        "manuscripts.json"
                    )

                If Not File.Exists(extractedJsonPath) Then

                    Throw New InvalidDataException(
                        "This archive does not contain manuscripts.json."
                    )

                End If

                Dim restoredManuscripts As List(Of Manuscript) =
                    ReadManuscriptsJson(
                        extractedJsonPath
                    )

                ValidateManagedFiles(
                    restoredManuscripts,
                    extractionDirectory
                )

                Dim extractedAuthorsPath As String =
                    Path.Combine(
                        extractionDirectory,
                        "authors.json"
                    )

                Dim restoreAuthorLibrary As Boolean =
                    File.Exists(
                        extractedAuthorsPath
                    )

                If restoreAuthorLibrary Then

                    ReadAuthorLibraryJson(
                        extractedAuthorsPath
                    )

                    File.Copy(
                        extractedAuthorsPath,
                        stagedAuthorsPath,
                        True
                    )

                End If

                Dim extractedCitationsPath As String =
                    Path.Combine(
                        extractionDirectory,
                        CitationStore.FileName
                    )

                Dim restoreCitations As Boolean =
                    ReadCitationsJson(
                        extractedCitationsPath
                    )

                If restoreCitations Then

                    File.Copy(
                        extractedCitationsPath,
                        stagedCitationsPath,
                        True
                    )

                End If

                ' =============================================
                ' Rewrite managed paths for THIS computer.
                ' =============================================

                RewriteManagedPaths(
                    restoredManuscripts,
                    managedRoot
                )

                ' =============================================
                ' Build staged managed library.
                ' =============================================

                If Directory.Exists(stagedFilesDirectory) Then
                    Directory.Delete(stagedFilesDirectory, True)
                End If

                Directory.CreateDirectory(
                    stagedFilesDirectory
                )

                Dim extractedFilesDirectory As String =
                    Path.Combine(
                        extractionDirectory,
                        "files"
                    )

                If Directory.Exists(extractedFilesDirectory) Then

                    CopyDirectory(
                        extractedFilesDirectory,
                        stagedFilesDirectory
                    )

                End If

                ' =============================================
                ' Serialize restored JSON to staging.
                ' =============================================

                Dim restoredJson As String =
                    JsonSerializer.Serialize(
                        restoredManuscripts,
                        _jsonOptions
                    )

                File.WriteAllText(
                    stagedJsonPath,
                    CalendarDateJson.WithoutOffsets(restoredJson)
                )

                ' =============================================
                ' Emergency backup of current state.
                ' =============================================

                emergencyBackupPath =
                    If(
                        writeEmergencyBackup(
                            Path.Combine(
                                dataDirectory,
                                "backups"
                            )
                        ),
                        String.Empty
                    )

                ' =============================================
                ' Swap live managed library.
                ' =============================================

                Dim oldLibraryMoved As Boolean = False
                Dim newLibraryInstalled As Boolean = False
                Dim originalJsonExisted As Boolean =
                    File.Exists(repository.DataFilePath)
                Dim originalAuthorsExisted As Boolean =
                    File.Exists(authorLibraryPath)
                Dim authorsInstalled As Boolean =
                    False
                Dim originalCitationsExisted As Boolean =
                    File.Exists(citationsPath)
                Dim citationsInstalled As Boolean =
                    False

                Try

                    ' A busy folder is waited for (#295) only with the
                    ' library in its place: when the backup's folder cannot
                    ' be moved in, the library goes back before the wait, so
                    ' a restore cut short there leaves it where it was. The
                    ' two moves share one set of waits.
                    Dim busyAttempt As Integer =
                        0

                    ' Where the move under way goes: a destination already
                    ' there is no busy folder.
                    Dim movingTo As String =
                        managedRoot

                    Do

                        Try

                            If Directory.Exists(managedRoot) Then

                                If Directory.Exists(rollbackFilesDirectory) Then
                                    Directory.Delete(rollbackFilesDirectory, True)
                                End If

                                movingTo =
                                    rollbackFilesDirectory

                                MoveDirectory(
                                    managedRoot,
                                    rollbackFilesDirectory
                                )

                                oldLibraryMoved =
                                    True

                            End If

                            movingTo =
                                managedRoot

                            MoveDirectory(
                                stagedFilesDirectory,
                                managedRoot
                            )

                            newLibraryInstalled =
                                True

                        Catch moveError As Exception When busyAttempt < BusyFolderWaitsMilliseconds.Length AndAlso
                                                          IsBusyFolder(moveError, movingTo)

                            ' If this move is refused too, the rollback below
                            ' puts the library back, waiting as it does.
                            If oldLibraryMoved Then

                                Directory.Move(
                                    rollbackFilesDirectory,
                                    managedRoot
                                )

                                oldLibraryMoved =
                                    False

                            End If

                            WaitBeforeRetry(
                                BusyFolderWaitsMilliseconds(busyAttempt)
                            )

                            busyAttempt += 1

                        End Try

                    Loop Until newLibraryInstalled

                    ' =========================================
                    ' Swap JSON last.
                    ' =========================================

                    If originalJsonExisted Then

                        CopyFile(
                            repository.DataFilePath,
                            rollbackJsonPath
                        )

                    End If

                    CopyFile(
                        stagedJsonPath,
                        repository.DataFilePath
                    )

                    If restoreAuthorLibrary Then

                        If originalAuthorsExisted Then

                            CopyFile(
                                authorLibraryPath,
                                rollbackAuthorsPath
                            )

                        End If

                        authorsInstalled =
                            True

                        CopyFile(
                            stagedAuthorsPath,
                            authorLibraryPath
                        )

                    End If

                    If restoreCitations Then

                        If originalCitationsExisted Then

                            CopyFile(
                                citationsPath,
                                rollbackCitationsPath
                            )

                        End If

                        citationsInstalled =
                            True

                        CopyFile(
                            stagedCitationsPath,
                            citationsPath
                        )

                    End If

                Catch ex As Exception

                    ' Each step is undone from its own copy. A copy that
                    ' cannot be put back stays where it is, and the message
                    ' names it (#116).
                    Dim leftBehind As New List(Of String)()

                    ' =========================================
                    ' Roll back saved citations.
                    ' =========================================

                    Try

                        If citationsInstalled Then

                            If originalCitationsExisted AndAlso
                               File.Exists(rollbackCitationsPath) Then

                                File.Copy(
                                    rollbackCitationsPath,
                                    citationsPath,
                                    True
                                )

                            ElseIf Not originalCitationsExisted AndAlso
                                   File.Exists(citationsPath) Then

                                File.Delete(
                                    citationsPath
                                )

                            End If

                        End If

                        SafeDeleteFile(
                            rollbackCitationsPath
                        )

                    Catch

                        KeepLeftBehind(
                            leftBehind,
                            rollbackCitationsPath
                        )

                    End Try

                    ' =========================================
                    ' Roll back reusable author metadata.
                    ' =========================================

                    Try

                        If authorsInstalled Then

                            If originalAuthorsExisted AndAlso
                               File.Exists(rollbackAuthorsPath) Then

                                File.Copy(
                                    rollbackAuthorsPath,
                                    authorLibraryPath,
                                    True
                                )

                            ElseIf Not originalAuthorsExisted AndAlso
                                   File.Exists(authorLibraryPath) Then

                                File.Delete(
                                    authorLibraryPath
                                )

                            End If

                        End If

                        SafeDeleteFile(
                            rollbackAuthorsPath
                        )

                    Catch

                        KeepLeftBehind(
                            leftBehind,
                            rollbackAuthorsPath
                        )

                    End Try

                    ' =========================================
                    ' Roll back JSON.
                    ' =========================================

                    Try

                        If originalJsonExisted AndAlso
                           File.Exists(rollbackJsonPath) Then

                            File.Copy(
                                rollbackJsonPath,
                                repository.DataFilePath,
                                True
                            )

                        ElseIf Not originalJsonExisted AndAlso
                               File.Exists(repository.DataFilePath) Then

                            File.Delete(
                                repository.DataFilePath
                            )

                        End If

                        SafeDeleteFile(
                            rollbackJsonPath
                        )

                    Catch

                        KeepLeftBehind(
                            leftBehind,
                            rollbackJsonPath
                        )

                    End Try

                    ' =========================================
                    ' Roll back managed library.
                    ' =========================================

                    Try

                        If newLibraryInstalled AndAlso
                           Directory.Exists(managedRoot) Then

                            Directory.Delete(
                                managedRoot,
                                True
                            )

                        End If

                        If oldLibraryMoved AndAlso
                           Directory.Exists(rollbackFilesDirectory) Then

                            MoveWhenFree(
                                rollbackFilesDirectory,
                                managedRoot
                            )

                        End If

                    Catch

                        KeepLeftBehind(
                            leftBehind,
                            rollbackFilesDirectory
                        )

                    End Try

                    Throw New RestoreFailedException(
                        ex,
                        emergencyBackupPath,
                        leftBehind
                    )

                End Try

                ' =============================================
                ' Restore succeeded.
                ' Old temporary live-state copies may go.
                ' Emergency ZIP remains intentionally.
                ' =============================================

                ' The old library's removed folder holds files PaperRoute
                ' no longer needs, which no backup holds. It comes across to
                ' the restored library; if it cannot, the old library stays
                ' beside the new one rather than being lost with it.
                If CarryRemovedFolderOver(rollbackFilesDirectory) Then

                    SafeDeleteDirectory(
                        rollbackFilesDirectory
                    )

                End If

                SafeDeleteFile(
                    rollbackJsonPath
                )

                SafeDeleteFile(
                    rollbackAuthorsPath
                )

                SafeDeleteFile(
                    rollbackCitationsPath
                )

                ' Left as they were, manuscripts.bak and authors.bak would
                ' hold the pre-restore library, and a later fallback would
                ' bring it back as the previous save (#116): they become
                ' copies of the restored files.
                ReplaceSafetyBackup(
                    repository.DataFilePath,
                    repository.BackupFilePath
                )

                If restoreAuthorLibrary Then

                    ReplaceSafetyBackup(
                        authorLibraryPath,
                        authorsBackupPath
                    )

                End If

                ' citations.json falls back to citations.bak without a word,
                ' so it too becomes a copy of what was restored.
                If restoreCitations Then

                    ReplaceSafetyBackup(
                        citationsPath,
                        Path.Combine(
                            dataDirectory,
                            "citations.bak"
                        )
                    )

                End If

                Return New RestoreResult With {
                    .ManuscriptCount = restoredManuscripts.Count,
                    .EmergencyBackupPath = emergencyBackupPath
                }

            Finally

                SafeDeleteDirectory(
                    extractionDirectory
                )

                SafeDeleteDirectory(
                    stagedFilesDirectory
                )

                SafeDeleteFile(
                    stagedJsonPath
                )

                SafeDeleteFile(
                    stagedAuthorsPath
                )

                SafeDeleteFile(
                    stagedCitationsPath
                )

            End Try

        End Function


        ' =====================================================
        ' Archive validation
        ' =====================================================

        Private Sub ValidateBackupPath(
            backupZipPath As String
        )

            If String.IsNullOrWhiteSpace(backupZipPath) Then
                Throw New ArgumentException("A backup ZIP path is required.")
            End If

            If Not File.Exists(backupZipPath) Then

                Throw New FileNotFoundException(
                    "The selected backup archive could not be found.",
                    backupZipPath
                )

            End If

        End Sub


        Private Sub ValidateArchiveLimits(
            backupZipPath As String
        )

            Using archive As ZipArchive = ZipFile.OpenRead(backupZipPath)

                If archive.Entries.Count > MaximumArchiveEntries Then

                    Throw New InvalidDataException(
                        "The backup archive contains too many entries to restore safely."
                    )

                End If

                Dim totalUncompressedBytes As Long = 0

                For Each entry As ZipArchiveEntry In archive.Entries

                    totalUncompressedBytes +=
                        entry.Length

                    If totalUncompressedBytes > MaximumUncompressedBytes Then

                        Throw New InvalidDataException(
                            "The backup archive expands beyond the restore safety limit."
                        )

                    End If

                Next

            End Using

        End Sub


        ' =====================================================
        ' Manifest
        ' =====================================================

        Private Const UnreadableManifestMessage As String =
            "The backup's manifest (backup.json) could not be read."


        ' backup.json (#115), read from the archive before anything is
        ' extracted or changed. Nothing when there is none, as in a backup
        ' made before PaperRoute wrote one: it is taken as schema 9 or older
        ' and restores as it always has. One that cannot be read, or is in a
        ' format this build does not know, is refused, as is one from a
        ' newer storage schema.
        Private Shared Function ReadManifest(
            backupZipPath As String
        ) As BackupManifest

            Dim json As String

            Using archive As ZipArchive = ZipFile.OpenRead(backupZipPath)

                Dim entry As ZipArchiveEntry =
                    archive.GetEntry(
                        BackupManifest.FileName
                    )

                If entry Is Nothing Then
                    Return Nothing
                End If

                Using reader As New StreamReader(entry.Open())
                    json = reader.ReadToEnd()
                End Using

            End Using

            Dim manifest As BackupManifest

            Try

                Using document As JsonDocument = JsonDocument.Parse(json)

                    manifest =
                        ParseManifest(
                            document.RootElement
                        )

                End Using

            Catch ex As JsonException

                Throw New InvalidDataException(
                    UnreadableManifestMessage,
                    ex
                )

            End Try

            If manifest.SchemaVersion > StorageMigrationService.CurrentSchemaVersion Then

                Throw New InvalidOperationException(
                    "This backup was created by a newer storage schema (" &
                    manifest.SchemaVersion.ToString() &
                    "). Update PaperRoute before restoring it."
                )

            End If

            Return manifest

        End Function


        Private Shared Function ParseManifest(
            root As JsonElement
        ) As BackupManifest

            If root.ValueKind <> JsonValueKind.Object Then
                Throw New InvalidDataException(UnreadableManifestMessage)
            End If

            Dim formatVersion As Integer =
                PositiveInteger(
                    root,
                    "FormatVersion"
                )

            If formatVersion <> BackupManifest.CurrentFormatVersion Then

                ' Format 1 is the first, so any other was written by a newer
                ' PaperRoute: say so, as a newer schema does.
                Throw New InvalidDataException(
                    "The backup's manifest (backup.json) is in format " &
                    formatVersion.ToString() &
                    ", from a newer PaperRoute. Update PaperRoute before restoring it."
                )

            End If

            Dim appVersion As JsonElement
            Dim createdUtc As JsonElement
            Dim created As DateTimeOffset

            If Not root.TryGetProperty("AppVersion", appVersion) OrElse
               appVersion.ValueKind <> JsonValueKind.String OrElse
               String.IsNullOrWhiteSpace(appVersion.GetString()) OrElse
               Not root.TryGetProperty("CreatedUtc", createdUtc) OrElse
               createdUtc.ValueKind <> JsonValueKind.String OrElse
               Not createdUtc.TryGetDateTimeOffset(created) Then

                Throw New InvalidDataException(UnreadableManifestMessage)

            End If

            Return New BackupManifest With {
                .FormatVersion = formatVersion,
                .SchemaVersion = PositiveInteger(root, "SchemaVersion"),
                .AppVersion = appVersion.GetString(),
                .CreatedUtc = created.UtcDateTime
            }

        End Function


        ' A whole number above zero, or the manifest cannot be read.
        Private Shared Function PositiveInteger(
            root As JsonElement,
            name As String
        ) As Integer

            Dim element As JsonElement
            Dim value As Integer

            If Not root.TryGetProperty(name, element) OrElse
               element.ValueKind <> JsonValueKind.Number OrElse
               Not element.TryGetInt32(value) OrElse
               value <= 0 Then

                Throw New InvalidDataException(UnreadableManifestMessage)

            End If

            Return value

        End Function


        ' The Created line of an extracted backup-info.txt, which every
        ' backup has written in round-trip form, with its offset. Nothing
        ' when there is no such file or line, or it does not parse, as in the
        ' copy a restore makes of a library that could not be loaded.
        Private Shared Function ReadBackupInfoCreated(
            extractionDirectory As String
        ) As DateTime?

            Const CreatedPrefix As String = "Created: "

            Dim infoPath As String =
                Path.Combine(
                    extractionDirectory,
                    "backup-info.txt"
                )

            If Not File.Exists(infoPath) Then
                Return Nothing
            End If

            For Each line As String In File.ReadLines(infoPath)

                If Not line.StartsWith(
                    CreatedPrefix,
                    StringComparison.Ordinal
                ) Then
                    Continue For
                End If

                Dim created As DateTimeOffset

                If DateTimeOffset.TryParse(
                    line.Substring(CreatedPrefix.Length),
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    created
                ) Then
                    Return created.UtcDateTime
                End If

                Return Nothing

            Next

            Return Nothing

        End Function


        ' =====================================================
        ' JSON
        ' =====================================================

        ' A backup's optional citations.json (#91): False when absent,
        ' InvalidDataException when present but unreadable.
        Private Function ReadCitationsJson(
            citationsPath As String
        ) As Boolean

            If Not File.Exists(citationsPath) Then Return False

            Try
                CitationStore.ReadJson(File.ReadAllText(citationsPath))
            Catch ex As InvalidDataException
                Throw New InvalidDataException("The backup's saved citations (citations.json) could not be read.", ex)
            End Try
            Return True

        End Function


        Private Function ReadAuthorLibraryJson(
            jsonPath As String
        ) As AuthorLibraryData

            Dim json As String =
                File.ReadAllText(
                    jsonPath
                )

            If String.IsNullOrWhiteSpace(
                json
            ) Then

                Throw New InvalidDataException(
                    "The backup contains an empty authors.json file."
                )

            End If

            Dim authorLibrary As AuthorLibraryData =
                JsonSerializer.Deserialize(
                    Of AuthorLibraryData
                )(
                    json,
                    _jsonOptions
                )

            If authorLibrary Is Nothing Then

                Throw New InvalidDataException(
                    "The backup author library could not be read."
                )

            End If

            If authorLibrary.Authors Is Nothing Then

                authorLibrary.Authors =
                    New List(Of AuthorRecord)()

            End If

            If authorLibrary.Affiliations Is Nothing Then

                authorLibrary.Affiliations =
                    New List(Of AffiliationRecord)()

            End If

            If authorLibrary.Journals Is Nothing Then

                authorLibrary.Journals =
                    New List(Of JournalRecord)()

            End If

            Dim authorIds As New HashSet(Of Guid)()

            For Each author As AuthorRecord In authorLibrary.Authors

                If author Is Nothing Then

                    Throw New InvalidDataException(
                        "The backup contains an invalid null author record."
                    )

                End If

                If author.Id = Guid.Empty OrElse
                   Not authorIds.Add(author.Id) Then

                    Throw New InvalidDataException(
                        "The backup contains invalid or duplicate author identifiers."
                    )

                End If

            Next

            Dim affiliationIds As New HashSet(Of Guid)()

            For Each affiliation As AffiliationRecord In authorLibrary.Affiliations

                If affiliation Is Nothing Then

                    Throw New InvalidDataException(
                        "The backup contains an invalid null affiliation record."
                    )

                End If

                If affiliation.Id = Guid.Empty OrElse
                   Not affiliationIds.Add(affiliation.Id) Then

                    Throw New InvalidDataException(
                        "The backup contains invalid or duplicate affiliation identifiers."
                    )

                End If

            Next

            Dim journalIds As New HashSet(Of Guid)()

            For Each journal As JournalRecord In authorLibrary.Journals

                If journal Is Nothing Then

                    Throw New InvalidDataException(
                        "The backup contains an invalid null journal record."
                    )

                End If

                If journal.Id = Guid.Empty OrElse
                   Not journalIds.Add(
                       journal.Id
                   ) Then

                    Throw New InvalidDataException(
                        "The backup contains invalid or duplicate journal identifiers."
                    )

                End If

                SubmissionReadinessValidationService.NormalizeAndValidateJournal(
                    journal
                )

            Next

            Return authorLibrary

        End Function


        Private Function ReadManuscriptsJson(
            jsonPath As String
        ) As List(Of Manuscript)

            Dim json As String =
                File.ReadAllText(
                    jsonPath
                )

            If String.IsNullOrWhiteSpace(json) Then

                Throw New InvalidDataException(
                    "The backup contains an empty manuscripts.json file."
                )

            End If

            ' Calendar dates as written (#118): a backup made before the
            ' repository dropped offsets carries the ones its machine wrote,
            ' and a restore in another zone must not move its dates.
            Dim restoredManuscripts As List(Of Manuscript) =
                JsonSerializer.Deserialize(Of List(Of Manuscript))(
                    CalendarDateJson.WithoutOffsets(json),
                    _jsonOptions
                )

            If restoredManuscripts Is Nothing Then

                Throw New InvalidDataException(
                    "The backup manuscript data could not be read."
                )

            End If

            NormalizeLoadedData(
                restoredManuscripts
            )

            Return restoredManuscripts

        End Function


        Private Sub NormalizeLoadedData(
            manuscripts As List(Of Manuscript)
        )

            For Each manuscript As Manuscript In manuscripts

                If manuscript.Metadata Is Nothing Then
                    manuscript.Metadata = New ManuscriptMetadata()
                End If

                If manuscript.Metadata.Keywords Is Nothing Then
                    manuscript.Metadata.Keywords = New List(Of String)()
                End If

                If manuscript.Metadata.ExternalIdentifiers Is Nothing Then
                    manuscript.Metadata.ExternalIdentifiers =
                        New Dictionary(Of String, String)()
                End If

                manuscript.ManuscriptUrl =
                    If(
                        manuscript.ManuscriptUrl,
                        String.Empty
                    )

                If manuscript.RelatedLinks Is Nothing Then
                    manuscript.RelatedLinks =
                        New List(Of ManuscriptExternalLink)()
                End If

                Dim relatedLinkIds As New HashSet(Of Guid)()

                For Each relatedLink As ManuscriptExternalLink In manuscript.RelatedLinks

                    If relatedLink Is Nothing Then
                        Throw New InvalidDataException(
                            "The backup contains an invalid null manuscript external-link record."
                        )
                    End If

                    If relatedLink.Id = Guid.Empty OrElse
                       Not relatedLinkIds.Add(
                           relatedLink.Id
                       ) Then
                        Throw New InvalidDataException(
                            "The backup contains invalid or duplicate manuscript external-link identifiers."
                        )
                    End If

                    relatedLink.Label =
                        If(
                            relatedLink.Label,
                            String.Empty
                        )

                    relatedLink.Url =
                        If(
                            relatedLink.Url,
                            String.Empty
                        )

                    relatedLink.Notes =
                        If(
                            relatedLink.Notes,
                            String.Empty
                        )

                Next

                If manuscript.Reminders Is Nothing Then
                    manuscript.Reminders =
                        New List(Of ManuscriptReminder)()
                End If

                Dim reminderIds As New HashSet(Of Guid)()

                For Each reminder As ManuscriptReminder In manuscript.Reminders

                    If reminder Is Nothing Then

                        Throw New InvalidDataException(
                            "The backup contains an invalid null manuscript reminder record."
                        )

                    End If

                    If reminder.Id = Guid.Empty OrElse
                       Not reminderIds.Add(
                           reminder.Id
                       ) Then

                        Throw New InvalidDataException(
                            "The backup contains invalid or duplicate manuscript reminder identifiers."
                        )

                    End If

                    reminder.Title =
                        If(
                            reminder.Title,
                            String.Empty
                        )

                    reminder.Notes =
                        If(
                            reminder.Notes,
                            String.Empty
                        )

                    reminder.DueDate =
                        reminder.DueDate.Date

                Next

                If manuscript.Versions Is Nothing Then
                    manuscript.Versions = New List(Of ManuscriptVersion)()
                End If

                Dim versionIds As New HashSet(Of Guid)()

                For Each version As ManuscriptVersion In manuscript.Versions

                    If version Is Nothing Then
                        Throw New InvalidDataException(
                            "The backup contains an invalid null manuscript-version record."
                        )
                    End If

                    If version.Id = Guid.Empty OrElse
                       Not versionIds.Add(version.Id) Then

                        Throw New InvalidDataException(
                            "The backup contains invalid or duplicate manuscript-version identifiers."
                        )

                    End If

                    version.Label =
                        If(
                            version.Label,
                            String.Empty
                        )

                    version.Notes =
                        If(
                            version.Notes,
                            String.Empty
                        )

                    version.LocalFilePath =
                        If(
                            version.LocalFilePath,
                            String.Empty
                        )

                    If version.SubmissionId.HasValue AndAlso
                       version.SubmissionId.Value = Guid.Empty Then

                        Throw New InvalidDataException(
                            "The backup contains a manuscript version with an invalid submission reference."
                        )

                    End If

                    If version.DecisionId.HasValue AndAlso
                       version.DecisionId.Value = Guid.Empty Then

                        Throw New InvalidDataException(
                            "The backup contains a manuscript version with an invalid decision reference."
                        )

                    End If

                    If version.RevisionRoundNumber.HasValue AndAlso
                       version.RevisionRoundNumber.Value <= 0 Then

                        Throw New InvalidDataException(
                            "The backup contains a manuscript version with an invalid revision-round number."
                        )

                    End If

                Next

                If manuscript.CurrentVersionId.HasValue AndAlso
                   Not versionIds.Contains(
                       manuscript.CurrentVersionId.Value
                   ) Then

                    Throw New InvalidDataException(
                        "The backup identifies a current manuscript version that is not present in version history."
                    )

                End If

                If manuscript.Authors Is Nothing Then
                    manuscript.Authors = New List(Of ManuscriptAuthor)()
                End If

                Dim manuscriptAuthorIds As New HashSet(Of Guid)()

                For Each authorLink As ManuscriptAuthor In manuscript.Authors

                    If authorLink Is Nothing Then
                        Throw New InvalidDataException(
                            "The backup contains an invalid null manuscript author link."
                        )
                    End If

                    If authorLink.AuthorId = Guid.Empty Then
                        Throw New InvalidDataException(
                            "The backup contains a manuscript author link without a valid author identifier."
                        )
                    End If

                    If Not manuscriptAuthorIds.Add(authorLink.AuthorId) Then
                        Throw New InvalidDataException(
                            "The backup contains the same structured author more than once on a manuscript."
                        )
                    End If

                    If authorLink.AffiliationIds Is Nothing Then
                        authorLink.AffiliationIds = New List(Of Guid)()
                    End If

                Next

                If manuscript.History Is Nothing Then
                    manuscript.History = New List(Of HistoryEvent)()
                End If

                If manuscript.Submissions Is Nothing Then
                    manuscript.Submissions = New List(Of JournalSubmission)()
                End If

                For Each submission As JournalSubmission In manuscript.Submissions

                    If submission.Decisions Is Nothing Then
                        submission.Decisions = New List(Of EditorialDecisionEvent)()
                    End If

                    If submission.Correspondence Is Nothing Then
                        submission.Correspondence = New List(Of CorrespondenceItem)()
                    End If

                    If submission.FollowUpDate.HasValue Then

                        submission.FollowUpDate =
                            submission.FollowUpDate.Value.Date

                    End If

                Next

                SubmissionReadinessValidationService.NormalizeAndValidateManuscript(
                    manuscript
                )

                ReviewerResponseService.NormalizeAndValidateManuscript(manuscript)
                PublicationMatchService.NormalizeAndValidateManuscript(manuscript)
                WorkTypeService.NormalizeAndValidateManuscript(manuscript)
                JournalShortlistService.NormalizeManuscript(manuscript)
                AssistantSuggestionService.NormalizeManuscript(manuscript)

            Next

        End Sub


        ' =====================================================
        ' Managed files
        ' =====================================================

        Private Sub ValidateManagedFiles(
            manuscripts As List(Of Manuscript),
            extractionDirectory As String
        )

            Dim extractedFilesRoot As String =
                Path.Combine(
                    extractionDirectory,
                    "files"
                )

            For Each manuscript As Manuscript In manuscripts

                For Each version As ManuscriptVersion In manuscript.Versions

                    If Not version.IsManagedCopy Then
                        Continue For
                    End If

                    If String.IsNullOrWhiteSpace(version.LocalFilePath) Then

                        Throw New InvalidDataException(
                            "A managed manuscript-version record does not contain a file path."
                        )

                    End If

                    Dim versionFileName As String =
                        StoredPath.FileName(
                            version.LocalFilePath
                        )

                    Dim expectedVersionFile As String =
                        Path.Combine(
                            extractedFilesRoot,
                            manuscript.Id.ToString("N"),
                            "versions",
                            version.Id.ToString("N"),
                            versionFileName
                        )

                    If Not File.Exists(expectedVersionFile) Then

                        Throw New InvalidDataException(
                            "The backup is missing a managed manuscript version: " &
                            versionFileName
                        )

                    End If

                Next

                For Each packet As SubmissionPacket In manuscript.SubmissionPackets

                    For Each packetFile As SubmissionPacketFile In packet.Files

                        If packetFile.StorageMode <>
                           SubmissionPacketFileStorageMode.ManagedCopy Then
                            Continue For
                        End If

                        If String.IsNullOrWhiteSpace(packetFile.LocalFilePath) Then
                            Throw New InvalidDataException(
                                "A managed Submission Packet file does not contain a file path."
                            )
                        End If

                        Dim packetFileName As String =
                            StoredPath.FileName(packetFile.LocalFilePath)

                        Dim expectedPacketFile As String =
                            Path.Combine(
                                extractedFilesRoot,
                                manuscript.Id.ToString("N"),
                                "packets",
                                packet.Id.ToString("N"),
                                packetFile.Id.ToString("N"),
                                packetFileName
                            )

                        If Not File.Exists(expectedPacketFile) Then
                            Throw New InvalidDataException(
                                "The backup is missing a managed Submission Packet file: " &
                                packetFileName
                            )
                        End If

                    Next

                Next

                For Each submission As JournalSubmission In manuscript.Submissions

                    For Each item As CorrespondenceItem In submission.Correspondence

                        If Not item.IsManagedCopy Then
                            Continue For
                        End If

                        If String.IsNullOrWhiteSpace(item.LocalFilePath) Then

                            Throw New InvalidDataException(
                                "A managed correspondence record does not contain a file path."
                            )

                        End If

                        Dim fileName As String =
                            StoredPath.FileName(
                                item.LocalFilePath
                            )

                        Dim expectedBackupFile As String =
                            Path.Combine(
                                extractedFilesRoot,
                                manuscript.Id.ToString("N"),
                                submission.Id.ToString("N"),
                                item.Id.ToString("N"),
                                fileName
                            )

                        If Not File.Exists(expectedBackupFile) Then

                            Throw New InvalidDataException(
                                "The backup is missing a managed file: " &
                                fileName
                            )

                        End If

                    Next

                Next

            Next

        End Sub


        Private Sub RewriteManagedPaths(
            manuscripts As List(Of Manuscript),
            managedRoot As String
        )

            For Each manuscript As Manuscript In manuscripts

                For Each version As ManuscriptVersion In manuscript.Versions

                    If Not version.IsManagedCopy Then
                        Continue For
                    End If

                    Dim versionFileName As String =
                        StoredPath.FileName(
                            version.LocalFilePath
                        )

                    version.LocalFilePath =
                        Path.Combine(
                            managedRoot,
                            manuscript.Id.ToString("N"),
                            "versions",
                            version.Id.ToString("N"),
                            versionFileName
                        )

                Next

                For Each packet As SubmissionPacket In manuscript.SubmissionPackets

                    For Each packetFile As SubmissionPacketFile In packet.Files

                        If packetFile.StorageMode <>
                           SubmissionPacketFileStorageMode.ManagedCopy Then
                            Continue For
                        End If

                        packetFile.LocalFilePath =
                            Path.Combine(
                                managedRoot,
                                manuscript.Id.ToString("N"),
                                "packets",
                                packet.Id.ToString("N"),
                                packetFile.Id.ToString("N"),
                                StoredPath.FileName(packetFile.LocalFilePath)
                            )

                    Next

                Next

                For Each submission As JournalSubmission In manuscript.Submissions

                    For Each item As CorrespondenceItem In submission.Correspondence

                        If Not item.IsManagedCopy Then
                            Continue For
                        End If

                        Dim fileName As String =
                            StoredPath.FileName(
                                item.LocalFilePath
                            )

                        item.LocalFilePath =
                            Path.Combine(
                                managedRoot,
                                manuscript.Id.ToString("N"),
                                submission.Id.ToString("N"),
                                item.Id.ToString("N"),
                                fileName
                            )

                    Next

                Next

            Next

        End Sub


        ' =====================================================
        ' Inspection
        ' =====================================================

        Private Function BuildInspection(
            manuscripts As List(Of Manuscript)
        ) As BackupInspection

            Dim result As New BackupInspection()

            result.ManuscriptCount =
                manuscripts.Count

            For Each manuscript As Manuscript In manuscripts

                For Each version As ManuscriptVersion In manuscript.Versions

                    If version.IsManagedCopy Then
                        result.ManagedFileCount += 1
                    End If

                Next

                For Each packet As SubmissionPacket In manuscript.SubmissionPackets

                    For Each packetFile As SubmissionPacketFile In packet.Files

                        If packetFile.StorageMode =
                           SubmissionPacketFileStorageMode.ManagedCopy Then
                            result.ManagedFileCount += 1
                        End If

                    Next

                Next

                result.SubmissionCount +=
                    manuscript.Submissions.Count

                For Each submission As JournalSubmission In manuscript.Submissions

                    result.DecisionCount +=
                        submission.Decisions.Count

                    result.CorrespondenceCount +=
                        submission.Correspondence.Count

                    For Each item As CorrespondenceItem In submission.Correspondence

                        If item.IsManagedCopy Then
                            result.ManagedFileCount += 1
                        End If

                    Next

                Next

            Next

            Return result

        End Function


        ' =====================================================
        ' Filesystem helpers
        ' =====================================================

        Private Function CreateTemporaryDirectory() As String

            Dim directoryPath As String =
                Path.Combine(
                    Path.GetTempPath(),
                    "PaperRouteRestore_" &
                    Guid.NewGuid().ToString("N")
                )

            Directory.CreateDirectory(
                directoryPath
            )

            Return directoryPath

        End Function


        ' Where a restore keeps its copy of the library being replaced.
        Private Shared Function EmergencyBackupPathIn(
            backupDirectory As String
        ) As String

            Directory.CreateDirectory(
                backupDirectory
            )

            Return Path.Combine(
                backupDirectory,
                "PaperRoute_PreRestore_" &
                CoreClock.Now.ToString("yyyy-MM-dd_HHmmss") &
                ".zip"
            )

        End Function


        ' The storage files as they are, zipped with no checks, for a restore
        ' when the library could not be loaded (#124): the data files with
        ' their safety backups and marker, and the managed files. Empty when
        ' there is nothing to copy.
        Private Function ZipStorageFiles(
            backupDirectory As String,
            repository As ManuscriptRepository
        ) As String

            Dim dataDirectory As String =
                Path.GetDirectoryName(
                    repository.DataFilePath
                )

            Dim dataFiles As New List(Of String)()

            For Each name As String In {
                "manuscripts.json",
                "manuscripts.bak",
                "authors.json",
                "authors.bak",
                CitationStore.FileName,
                "citations.bak",
                "schema.json"
            }

                Dim filePath As String =
                    Path.Combine(
                        dataDirectory,
                        name
                    )

                If File.Exists(filePath) Then
                    dataFiles.Add(filePath)
                End If

            Next

            Dim managedRoot As String =
                _managedLibrary.RootDirectory

            If dataFiles.Count = 0 AndAlso Not Directory.Exists(managedRoot) Then
                Return String.Empty
            End If

            Dim stagingDirectory As String =
                CreateTemporaryDirectory()

            Try

                For Each filePath As String In dataFiles

                    File.Copy(
                        filePath,
                        Path.Combine(
                            stagingDirectory,
                            Path.GetFileName(filePath)
                        ),
                        True
                    )

                Next

                If Directory.Exists(managedRoot) Then

                    CopyDirectory(
                        managedRoot,
                        Path.Combine(
                            stagingDirectory,
                            "files"
                        ),
                        excludedSubdirectory:=ManagedLibraryService.RemovedFolderName
                    )

                End If

                Dim emergencyBackupPath As String =
                    EmergencyBackupPathIn(
                        backupDirectory
                    )

                ZipFile.CreateFromDirectory(
                    stagingDirectory,
                    emergencyBackupPath,
                    CompressionLevel.Optimal,
                    False
                )

                Return emergencyBackupPath

            Finally

                SafeDeleteDirectory(
                    stagingDirectory
                )

            End Try

        End Function


        Private Sub CopyDirectory(
            sourceDirectory As String,
            destinationDirectory As String,
            Optional excludedSubdirectory As String = Nothing
        )

            Directory.CreateDirectory(
                destinationDirectory
            )

            For Each sourceFile As String In Directory.GetFiles(sourceDirectory)

                File.Copy(
                    sourceFile,
                    Path.Combine(
                        destinationDirectory,
                        Path.GetFileName(sourceFile)
                    ),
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

                CopyDirectory(
                    sourceSubdirectory,
                    Path.Combine(
                        destinationDirectory,
                        Path.GetFileName(sourceSubdirectory)
                    )
                )

            Next

        End Sub


        ' Moves the removed folder of the library a restore set aside into
        ' the restored library, which has none of its own, since a backup
        ' leaves the folder out. False when there is one after all, or the
        ' move still fails after the waits for a busy folder (#295): the
        ' set-aside library then stays where it is.
        Private Function CarryRemovedFolderOver(
            rollbackFilesDirectory As String
        ) As Boolean

            Dim rollbackRemoved As String =
                Path.Combine(
                    rollbackFilesDirectory,
                    ManagedLibraryService.RemovedFolderName
                )

            If Not Directory.Exists(rollbackRemoved) Then
                Return True
            End If

            Dim destination As String =
                _managedLibrary.RemovedDirectory

            If Directory.Exists(destination) Then
                Return False
            End If

            Try

                Directory.CreateDirectory(
                    Path.GetDirectoryName(destination)
                )

                MoveWhenFree(
                    rollbackRemoved,
                    destination
                )

                Return True

            Catch

                Return False

            End Try

        End Function


        ' The swap's two file-system operations, overridable so a test can
        ' fail each step of the swap (#116). The rollback, and the swap's
        ' putting the library back before a wait (#295), do not go through
        ' them.
        Friend Overridable Sub MoveDirectory(
            sourceDirectory As String,
            destinationDirectory As String
        )

            Directory.Move(
                sourceDirectory,
                destinationDirectory
            )

        End Sub


        Friend Overridable Sub CopyFile(
            sourceFile As String,
            destinationFile As String
        )

            File.Copy(
                sourceFile,
                destinationFile,
                True
            )

        End Sub


        ' Runs one folder move after the swap, of the rollback or the
        ' removed folder, trying again while the folder is busy (#295).
        ' After the last wait the failure is passed on as it is.
        Private Sub MoveWhenFree(
            sourceDirectory As String,
            destinationDirectory As String
        )

            Dim attempt As Integer =
                0

            Do

                Try

                    Directory.Move(
                        sourceDirectory,
                        destinationDirectory
                    )

                    Return

                Catch ex As Exception When attempt < BusyFolderWaitsMilliseconds.Length AndAlso
                                           IsBusyFolder(ex, destinationDirectory)

                    WaitBeforeRetry(
                        BusyFolderWaitsMilliseconds(attempt)
                    )

                    attempt += 1

                End Try

            Loop

        End Sub


        ' Waiting can free a held folder, which Directory.Move reports as
        ' access denied (#295), so it is tried for any refusal but those it
        ' cannot clear: a folder that is gone, a path too long or a
        ' destination already there. That last is read from the destination,
        ' not from the error's number: Windows gives ERROR_ALREADY_EXISTS,
        ' Linux and macOS give the errno EEXIST.
        Private Shared Function IsBusyFolder(
            ex As Exception,
            destinationDirectory As String
        ) As Boolean

            If TypeOf ex Is UnauthorizedAccessException Then
                Return True
            End If

            Return TypeOf ex Is IOException AndAlso
                   TypeOf ex IsNot DirectoryNotFoundException AndAlso
                   TypeOf ex IsNot FileNotFoundException AndAlso
                   TypeOf ex IsNot PathTooLongException AndAlso
                   Not Directory.Exists(destinationDirectory) AndAlso
                   Not File.Exists(destinationDirectory)

        End Function


        ' Overridable so a test need not wait (#295).
        Friend Overridable Sub WaitBeforeRetry(
            milliseconds As Integer
        )

            Thread.Sleep(
                milliseconds
            )

        End Sub


        ' A rollback copy the rollback could not put back, if it is still there.
        Private Shared Sub KeepLeftBehind(
            leftBehind As List(Of String),
            path As String
        )

            If File.Exists(path) OrElse Directory.Exists(path) Then
                leftBehind.Add(path)
            End If

        End Sub


        ' A safety backup becomes a copy of the restored file, swapped in
        ' whole from a sibling (#125) so a cut partway leaves the old backup
        ' or the new one, never a torn one. One that cannot be written is
        ' removed: no safety backup is a known state, and a stale one is not.
        Private Sub ReplaceSafetyBackup(
            restoredPath As String,
            backupPath As String
        )

            Dim tempPath As String =
                backupPath & ".tmp"

            Try

                File.Copy(
                    restoredPath,
                    tempPath,
                    True
                )

                StorageFile.Replace(
                    tempPath,
                    backupPath,
                    Nothing
                )

            Catch

                SafeDeleteFile(
                    backupPath
                )

            Finally

                SafeDeleteFile(
                    tempPath
                )

            End Try

        End Sub


        Private Sub SafeDeleteDirectory(
            directoryPath As String
        )

            If String.IsNullOrWhiteSpace(directoryPath) Then
                Return
            End If

            Try

                If Directory.Exists(directoryPath) Then
                    Directory.Delete(directoryPath, True)
                End If

            Catch
                ' Best-effort cleanup.
            End Try

        End Sub


        Private Sub SafeDeleteFile(
            filePath As String
        )

            If String.IsNullOrWhiteSpace(filePath) Then
                Return
            End If

            Try

                If File.Exists(filePath) Then
                    File.Delete(filePath)
                End If

            Catch
                ' Best-effort cleanup.
            End Try

        End Sub

    End Class

End Namespace
