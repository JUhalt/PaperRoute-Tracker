Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports ManuscriptPipeline.Models

Namespace Services

    Public Class ManagedLibraryService

        Private Const VersionDeletionStagingFolder As String =
            ".paperroute-version-delete"

        ' Where managed files PaperRoute no longer needs wait, under a folder
        ' named for the day they were removed. Nothing empties it before 1.0.
        ' The interface's first-save backup leaves this folder out.
        Public Const RemovedFolderName As String =
            "removed"

        Private ReadOnly _rootDirectory As String


        Public Sub New()
            Me.New(GetDefaultRootDirectory())
        End Sub


        Friend Sub New(
            rootDirectory As String
        )

            If String.IsNullOrWhiteSpace(rootDirectory) Then
                Throw New ArgumentException("A managed-library root directory is required.", NameOf(rootDirectory))
            End If

            _rootDirectory =
                Path.GetFullPath(rootDirectory)

        End Sub


        Private Shared Function GetDefaultRootDirectory() As String

            If StorageEnvironment.IsIsolatedSession Then
                Return StorageMigrationService.CurrentManagedLibraryRoot()
            End If

            ' Empty on Windows for a redirected Documents folder that is
            ' missing right now. Elsewhere UserFolder refuses an empty answer.
            Dim documentsDirectory As String =
                StorageEnvironment.UserFolder(
                    Environment.SpecialFolder.MyDocuments
                )

            If String.IsNullOrWhiteSpace(documentsDirectory) Then

                Throw New InvalidOperationException(
                    "The user's Documents folder could not be located."
                )

            End If

            Return StorageMigrationService.CurrentManagedLibraryRoot()

        End Function


        Public ReadOnly Property RootDirectory As String

            Get
                Return _rootDirectory
            End Get

        End Property


        Public ReadOnly Property RemovedDirectory As String

            Get
                Return Path.Combine(
                    _rootDirectory,
                    RemovedFolderName
                )
            End Get

        End Property


        Public Function IsManagedPath(
            filePath As String
        ) As Boolean

            If String.IsNullOrWhiteSpace(filePath) Then
                Return False
            End If

            Try

                Dim fullRoot As String =
                    Path.GetFullPath(_rootDirectory)

                fullRoot =
                    fullRoot.TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar
                    ) &
                    Path.DirectorySeparatorChar

                Dim fullPath As String =
                    Path.GetFullPath(filePath)

                Return fullPath.StartsWith(
                    fullRoot,
                    PathComparison.Comparison
                )

            Catch

                Return False

            End Try

        End Function


        ' A file under the removed folder is inside the root, but PaperRoute
        ' no longer manages it: added back as a version or correspondence
        ' copy, it gets a fresh copy under its record's folder, and the
        ' removed copy stays where it is.
        Private Function IsRemovedPath(
            filePath As String
        ) As Boolean

            If String.IsNullOrWhiteSpace(filePath) Then
                Return False
            End If

            Try

                Dim removedRoot As String =
                    Path.GetFullPath(RemovedDirectory).TrimEnd(
                        Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar
                    ) &
                    Path.DirectorySeparatorChar

                Return Path.GetFullPath(filePath).StartsWith(
                    removedRoot,
                    PathComparison.Comparison
                )

            Catch

                Return False

            End Try

        End Function


        ' Whether a file lies directly in the folder given, the one place
        ' Backup and Restore look for that record's file.
        Private Shared Function LiesIn(
            filePath As String,
            directory As String
        ) As Boolean

            Return String.Equals(
                Path.GetDirectoryName(Path.GetFullPath(filePath)),
                directory,
                PathComparison.Comparison
            )

        End Function


        ' A marked version or correspondence file already in the Library that
        ' needs no copy (#582): it lies in its record's own folder, or it is
        ' gone, and then the save goes through and the record keeps naming
        ' it. Any other file in the Library belongs to another record, which
        ' can be deleted without this one, and is copied.
        Private Function StaysInTheLibrary(
            filePath As String,
            ownDirectory As String
        ) As Boolean

            Return IsInTheLibrary(filePath) AndAlso
                (LiesIn(filePath, ownDirectory) OrElse
                 Not File.Exists(filePath))

        End Function


        Private Function IsInTheLibrary(
            filePath As String
        ) As Boolean

            Return IsManagedPath(filePath) AndAlso
                Not IsRemovedPath(filePath)

        End Function


        Public Sub CommitManagedCopies(
            manuscripts As IEnumerable(Of Manuscript)
        )

            CommitManagedCopiesForSave(
                manuscripts
            )

        End Sub


        ' The same copies, for a save that may still fail after them
        ' (ManuscriptRepository.Save): the result takes them back, the
        ' files it made, the references it rewrote and the marks it took
        ' from records with no file (#582), when the library file is not
        ' replaced (#426, build 11). Nothing when nothing was to be done.
        Friend Function CommitManagedCopiesForSave(
            manuscripts As IEnumerable(Of Manuscript)
        ) As ManagedCopyCommit

            Dim operations As New List(Of CopyOperation)()
            Dim emptyVersions As New List(Of ManuscriptVersion)()
            Dim emptyItems As New List(Of CorrespondenceItem)()

            For Each manuscript As Manuscript In manuscripts

                If manuscript Is Nothing Then
                    Continue For
                End If

                If manuscript.Versions IsNot Nothing Then

                    For Each version As ManuscriptVersion In manuscript.Versions

                        If version Is Nothing OrElse
                           Not version.IsManagedCopy Then
                            Continue For
                        End If

                        If String.IsNullOrWhiteSpace(version.LocalFilePath) Then
                            emptyVersions.Add(version)
                            Continue For
                        End If

                        Dim destinationDirectory As String =
                            GetVersionDirectoryPath(
                                manuscript.Id,
                                version.Id
                            )

                        If StaysInTheLibrary(
                            version.LocalFilePath,
                            destinationDirectory
                        ) Then
                            Continue For
                        End If

                        If version.Id = Guid.Empty Then

                            Throw New InvalidDataException(
                                "A manuscript version marked for the PaperRoute Library does not have a valid identifier."
                            )

                        End If

                        If Not File.Exists(version.LocalFilePath) Then

                            Throw New FileNotFoundException(
                                "A manuscript version marked for the PaperRoute Library could not be found.",
                                version.LocalFilePath
                            )

                        End If

                        Dim destinationPath As String =
                            CreateUniqueDestinationPath(
                                destinationDirectory,
                                version.LocalFilePath
                            )

                        operations.Add(
                            New CopyOperation(
                                version,
                                version.LocalFilePath,
                                destinationDirectory,
                                destinationPath
                            ) With {
                                .FromTheLibrary = IsInTheLibrary(version.LocalFilePath)
                            }
                        )

                    Next

                End If

                If manuscript.SubmissionPackets IsNot Nothing Then

                    For Each packet As SubmissionPacket In manuscript.SubmissionPackets

                        If packet Is Nothing OrElse
                           packet.Files Is Nothing Then
                            Continue For
                        End If

                        If packet.Id = Guid.Empty Then
                            Throw New InvalidDataException(
                                "A Submission Packet marked for the PaperRoute Library does not have a valid identifier."
                            )
                        End If

                        For Each packetFile As SubmissionPacketFile In packet.Files

                            If packetFile Is Nothing OrElse
                               packetFile.StorageMode <>
                                   SubmissionPacketFileStorageMode.ManagedCopy Then
                                Continue For
                            End If

                            If String.IsNullOrWhiteSpace(packetFile.LocalFilePath) Then
                                Continue For
                            End If

                            If packetFile.Id = Guid.Empty Then
                                Throw New InvalidDataException(
                                    "A Submission Packet file marked for the PaperRoute Library does not have a valid identifier."
                                )
                            End If

                            Dim destinationDirectory As String =
                                Path.Combine(
                                    _rootDirectory,
                                    manuscript.Id.ToString("N"),
                                    "packets",
                                    packet.Id.ToString("N"),
                                    packetFile.Id.ToString("N")
                                )

                            ' A snapshot belongs to this exact packet-file record.
                            ' A source elsewhere in the library still needs its own
                            ' copy so deleting that source record cannot remove it.
                            If LiesIn(packetFile.LocalFilePath, destinationDirectory) Then
                                Continue For
                            End If

                            If Not File.Exists(packetFile.LocalFilePath) Then
                                Throw New FileNotFoundException(
                                    "A Submission Packet file marked for the PaperRoute Library could not be found.",
                                    packetFile.LocalFilePath
                                )
                            End If

                            Dim destinationPath As String =
                                CreateUniqueDestinationPath(
                                    destinationDirectory,
                                    packetFile.LocalFilePath
                                )

                            operations.Add(
                                New CopyOperation(
                                    packetFile,
                                    packetFile.LocalFilePath,
                                    destinationDirectory,
                                    destinationPath
                                )
                            )

                        Next

                    Next

                End If

                If manuscript.Submissions Is Nothing Then
                    Continue For
                End If

                For Each submission As JournalSubmission In manuscript.Submissions

                    If submission Is Nothing OrElse
                       submission.Correspondence Is Nothing Then

                        Continue For

                    End If

                    For Each item As CorrespondenceItem In submission.Correspondence

                        If item Is Nothing OrElse
                           Not item.IsManagedCopy Then
                            Continue For
                        End If

                        If String.IsNullOrWhiteSpace(item.LocalFilePath) Then
                            emptyItems.Add(item)
                            Continue For
                        End If

                        Dim destinationDirectory As String =
                            Path.Combine(
                                _rootDirectory,
                                manuscript.Id.ToString("N"),
                                submission.Id.ToString("N"),
                                item.Id.ToString("N")
                            )

                        If StaysInTheLibrary(
                            item.LocalFilePath,
                            destinationDirectory
                        ) Then
                            Continue For
                        End If

                        If Not File.Exists(item.LocalFilePath) Then

                            Throw New FileNotFoundException(
                                "A file marked for the PaperRoute Library could not be found.",
                                item.LocalFilePath
                            )

                        End If

                        Dim destinationPath As String =
                            CreateUniqueDestinationPath(
                                destinationDirectory,
                                item.LocalFilePath
                            )

                        operations.Add(
                            New CopyOperation(
                                item,
                                item.LocalFilePath,
                                destinationDirectory,
                                destinationPath
                            ) With {
                                .FromTheLibrary = IsInTheLibrary(item.LocalFilePath)
                            }
                        )

                    Next

                Next

            Next

            If operations.Count = 0 AndAlso
               emptyVersions.Count = 0 AndAlso
               emptyItems.Count = 0 Then
                Return Nothing
            End If

            Dim createdFiles As New List(Of String)()
            Dim notCopied As New List(Of CopyOperation)()

            Try

                For Each operation As CopyOperation In operations

                    operation.NoteMissingDirectories(
                        _rootDirectory
                    )

                    Try

                        Directory.CreateDirectory(
                            operation.DestinationDirectory
                        )

                        File.Copy(
                            operation.SourcePath,
                            operation.DestinationPath,
                            False
                        )

                    Catch copyFailure As Exception When operation.FromTheLibrary AndAlso
                                                        (TypeOf copyFailure Is IOException OrElse
                                                         TypeOf copyFailure Is UnauthorizedAccessException)

                        ' The file is in the Library already, so a save that
                        ' went through before #582 still does: the record
                        ' keeps naming it and the next save tries again.
                        operation.DeletePartialCopy()
                        notCopied.Add(operation)
                        Continue For

                    End Try

                    createdFiles.Add(
                        operation.DestinationPath
                    )

                Next

            Catch

                For Each createdFile As String In createdFiles

                    Try

                        If File.Exists(createdFile) Then
                            File.Delete(createdFile)
                        End If

                    Catch
                        ' Best-effort rollback only.
                    End Try

                Next

                ' The folders the copies made, newest first, each only
                ' while it is empty: a copy that fails part-way leaves
                ' no folder behind that no record names (#426).
                For index As Integer = operations.Count - 1 To 0 Step -1

                    Try
                        operations(index).DeleteMadeDirectories()
                    Catch
                        ' Best-effort rollback only.
                    End Try

                Next

                Throw

            End Try

            For Each operation As CopyOperation In notCopied
                operations.Remove(operation)
            Next

            For Each operation As CopyOperation In operations
                operation.CommitReference()
            Next

            ' A record with no file is not a Library copy: Backup and
            ' Restore look for the file of every record marked as one.
            For Each version As ManuscriptVersion In emptyVersions
                version.IsManagedCopy = False
            Next

            For Each item As CorrespondenceItem In emptyItems
                item.IsManagedCopy = False
            Next

            Return New ManagedCopyCommit(
                operations,
                emptyVersions,
                emptyItems,
                notCopied.Select(Function(operation) operation.SourcePath).Distinct(PathComparison.Comparer).ToList()
            )

        End Function


        ' The copies one save made (CommitManagedCopiesForSave). Rollback
        ' puts each record's reference back as it was before the copy and
        ' deletes the copied file and the folders made for it, newest
        ' first, as far as it can: a file that cannot be deleted is left
        ' behind, as before this existed, and the references go back all
        ' the same. The marks taken from records with no file go back too.
        Friend NotInheritable Class ManagedCopyCommit

            Private ReadOnly _operations As List(Of CopyOperation)
            Private ReadOnly _emptyVersions As List(Of ManuscriptVersion)
            Private ReadOnly _emptyItems As List(Of CorrespondenceItem)


            Friend Sub New(
                operations As List(Of CopyOperation),
                emptyVersions As List(Of ManuscriptVersion),
                emptyItems As List(Of CorrespondenceItem),
                notCopied As List(Of String)
            )

                _operations = operations
                _emptyVersions = emptyVersions
                _emptyItems = emptyItems
                Me.NotCopied = notCopied

            End Sub


            ' The files in the Library whose copy into their record's own
            ' folder could not be made; their records still name them.
            Friend ReadOnly Property NotCopied As IReadOnlyList(Of String)


            Friend ReadOnly Property CopiedFiles As IReadOnlyList(Of String)
                Get
                    Return _operations.Select(Function(operation) operation.DestinationPath).ToList()
                End Get
            End Property


            Friend Sub Rollback()

                For Each version As ManuscriptVersion In _emptyVersions
                    version.IsManagedCopy = True
                Next

                For Each item As CorrespondenceItem In _emptyItems
                    item.IsManagedCopy = True
                Next

                For index As Integer = _operations.Count - 1 To 0 Step -1

                    Dim operation As CopyOperation =
                        _operations(index)

                    operation.RevertReference()

                    Try

                        If File.Exists(operation.DestinationPath) Then
                            File.Delete(operation.DestinationPath)
                        End If

                        operation.DeleteMadeDirectories()

                    Catch cleanupFailure As Exception When TypeOf cleanupFailure Is IOException OrElse
                                                           TypeOf cleanupFailure Is UnauthorizedAccessException
                        ' Best-effort: the copy stays, unreferenced.
                    End Try

                Next

            End Sub

        End Class


        Friend Function BeginVersionDeletionTransaction(
            manuscripts As IEnumerable(Of Manuscript)
        ) As ManagedVersionDeletionTransaction

            Return BeginVersionDeletionTransaction(
                manuscripts,
                Nothing
            )

        End Function


        ' The baseline holds the version folders the library referenced when
        ' it was last loaded or saved; only a folder in it is staged. Nothing
        ' means no baseline check, which stages every unreferenced folder
        ' under a manuscript in the library.
        Friend Function BeginVersionDeletionTransaction(
            manuscripts As IEnumerable(Of Manuscript),
            baseline As Dictionary(Of Guid, HashSet(Of Guid))
        ) As ManagedVersionDeletionTransaction

            Return BeginVersionDeletionTransaction(
                manuscripts,
                baseline,
                Nothing
            )

        End Function


        ' The correspondence baseline names the managed correspondence copies
        ' the library referenced; a deleted manuscript's go to the removed
        ' folder with its version folders. Nothing means none move.
        Friend Function BeginVersionDeletionTransaction(
            manuscripts As IEnumerable(Of Manuscript),
            baseline As Dictionary(Of Guid, HashSet(Of Guid)),
            correspondenceBaseline As Dictionary(Of Guid, HashSet(Of (SubmissionId As Guid, ItemId As Guid)))
        ) As ManagedVersionDeletionTransaction

            Dim transaction As New ManagedVersionDeletionTransaction(
                _rootDirectory,
                VersionDeletionStagingFolder
            )

            Try

                transaction.StageOrphanedVersionDirectories(
                    manuscripts,
                    baseline,
                    correspondenceBaseline
                )

                Return transaction

            Catch

                Try
                    transaction.Rollback()
                Catch
                    ' Preserve the original staging failure. Startup recovery
                    ' can reconcile any staging directory that could not be
                    ' restored immediately.
                End Try

                Throw

            End Try

        End Function


        Friend Overridable Sub RecoverStagedVersionDeletions(
            manuscripts As IEnumerable(Of Manuscript)
        )

            RecoverStagedVersionDeletions(
                manuscripts,
                keepUnreferenced:=False
            )

        End Sub


        ' Puts back the staged version folders the library references, or
        ' that a record of it points into (BuildPointedAtFolders, #582), and
        ' discards the others of its manuscripts, or, when keepUnreferenced
        ' is set, leaves those in staging and returns them: a library
        ' recovered from its safety backup can be older than the set-aside
        ' primary file, which may still reference them.
        Friend Function RecoverStagedVersionDeletions(
            manuscripts As IEnumerable(Of Manuscript),
            keepUnreferenced As Boolean
        ) As List(Of String)

            Dim kept As New List(Of String)()

            Dim stagingRoot As String =
                Path.Combine(
                    _rootDirectory,
                    VersionDeletionStagingFolder
                )

            If Not Directory.Exists(stagingRoot) Then
                Return kept
            End If

            Dim referenced As Dictionary(Of Guid, HashSet(Of Guid)) =
                BuildReferencedVersionMap(
                    manuscripts
                )

            Dim pointedAt As HashSet(Of String) =
                BuildPointedAtFolders(
                    _rootDirectory,
                    manuscripts
                )

            For Each transactionDirectory As String In
                Directory.GetDirectories(
                    stagingRoot
                )

                RecoverTransactionDirectory(
                    transactionDirectory,
                    referenced,
                    pointedAt,
                    keepUnreferenced,
                    kept
                )

            Next

            DeleteDirectoryIfEmpty(
                stagingRoot
            )

            Return kept

        End Function


        Private Sub RecoverTransactionDirectory(
            transactionDirectory As String,
            referenced As Dictionary(Of Guid, HashSet(Of Guid)),
            pointedAt As HashSet(Of String),
            keepUnreferenced As Boolean,
            kept As List(Of String)
        )

            For Each manuscriptDirectory As String In
                Directory.GetDirectories(
                    transactionDirectory
                )

                Dim manuscriptId As Guid

                If Not Guid.TryParseExact(
                    Path.GetFileName(
                        manuscriptDirectory
                    ),
                    "N",
                    manuscriptId
                ) Then

                    Continue For

                End If

                For Each versionDirectory As String In
                    Directory.GetDirectories(
                        manuscriptDirectory
                    )

                    Dim versionId As Guid

                    If Not Guid.TryParseExact(
                        Path.GetFileName(
                            versionDirectory
                        ),
                        "N",
                        versionId
                    ) Then

                        Continue For

                    End If

                    Dim isReferenced As Boolean =
                        (referenced.ContainsKey(
                            manuscriptId
                        ) AndAlso
                        referenced(manuscriptId).Contains(
                            versionId
                        )) OrElse
                        pointedAt.Contains(
                            GetVersionDirectoryPath(
                                manuscriptId,
                                versionId
                            )
                        )

                    If isReferenced Then

                        Dim originalDirectory As String =
                            GetVersionDirectoryPath(
                                manuscriptId,
                                versionId
                            )

                        If Directory.Exists(
                            originalDirectory
                        ) Then

                            ' The destination may be empty or incomplete after
                            ' an interrupted save. Preserve both locations until
                            ' the conflict can be resolved without data loss.
                            Throw New IOException(
                                "PaperRoute could not safely restore a staged Version History file because the original directory already exists: " &
                                originalDirectory &
                                ". The staged files have been preserved at: " &
                                versionDirectory
                            )

                        Else

                            Directory.CreateDirectory(
                                Path.GetDirectoryName(
                                    originalDirectory
                                )
                            )

                            Directory.Move(
                                versionDirectory,
                                originalDirectory
                            )

                        End If

                    ElseIf referenced.ContainsKey(
                        manuscriptId
                    ) Then

                        If keepUnreferenced Then

                            kept.Add(
                                versionDirectory
                            )

                        Else

                            MoveToRemoved(
                                _rootDirectory,
                                versionDirectory,
                                GetVersionDirectoryPath(
                                    manuscriptId,
                                    versionId
                                )
                            )

                        End If

                    Else

                        ' This library does not contain the manuscript, but
                        ' another library sharing the folder may. Put the
                        ' snapshot back if its place is free; otherwise keep
                        ' both copies.
                        Dim originalDirectory As String =
                            GetVersionDirectoryPath(
                                manuscriptId,
                                versionId
                            )

                        If Not Directory.Exists(
                            originalDirectory
                        ) Then

                            Directory.CreateDirectory(
                                Path.GetDirectoryName(
                                    originalDirectory
                                )
                            )

                            Directory.Move(
                                versionDirectory,
                                originalDirectory
                            )

                        End If

                    End If

                Next

                DeleteDirectoryIfEmpty(
                    manuscriptDirectory
                )

            Next

            DeleteDirectoryIfEmpty(
                transactionDirectory
            )

        End Sub


        Friend Shared Function BuildReferencedVersionMap(
            manuscripts As IEnumerable(Of Manuscript)
        ) As Dictionary(Of Guid, HashSet(Of Guid))

            Dim result As New Dictionary(Of Guid, HashSet(Of Guid))()

            If manuscripts Is Nothing Then
                Return result
            End If

            For Each manuscript As Manuscript In manuscripts

                If manuscript Is Nothing OrElse
                   manuscript.Id = Guid.Empty Then

                    Continue For

                End If

                Dim ids As New HashSet(Of Guid)()

                If manuscript.Versions IsNot Nothing Then

                    For Each version As ManuscriptVersion In manuscript.Versions

                        If version IsNot Nothing AndAlso
                           version.Id <> Guid.Empty Then

                            ids.Add(
                                version.Id
                            )

                        End If

                    Next

                End If

                result(manuscript.Id) =
                    ids

            Next

            Return result

        End Function


        ' The library's correspondence items, by submission and item, which
        ' name the folder a managed copy has. An item with no mark counts
        ' too: its folder can still hold the copy it had before its file was
        ' cleared (#582).
        Friend Shared Function BuildReferencedCorrespondenceMap(
            manuscripts As IEnumerable(Of Manuscript)
        ) As Dictionary(Of Guid, HashSet(Of (SubmissionId As Guid, ItemId As Guid)))

            Dim result As New Dictionary(Of Guid, HashSet(Of (SubmissionId As Guid, ItemId As Guid)))()

            If manuscripts Is Nothing Then
                Return result
            End If

            For Each manuscript As Manuscript In manuscripts

                If manuscript Is Nothing OrElse
                   manuscript.Id = Guid.Empty Then

                    Continue For

                End If

                Dim items As New HashSet(Of (SubmissionId As Guid, ItemId As Guid))()

                If manuscript.Submissions IsNot Nothing Then

                    For Each submission As JournalSubmission In manuscript.Submissions

                        If submission Is Nothing OrElse
                           submission.Id = Guid.Empty OrElse
                           submission.Correspondence Is Nothing Then

                            Continue For

                        End If

                        For Each item As CorrespondenceItem In submission.Correspondence

                            If item IsNot Nothing AndAlso
                               item.Id <> Guid.Empty Then

                                items.Add(
                                    (submission.Id, item.Id)
                                )

                            End If

                        Next

                    Next

                End If

                result(manuscript.Id) =
                    items

            Next

            Return result

        End Function


        ' The folders under the root that a version, a packet file or a
        ' correspondence item of the library points into, linked or marked,
        ' with every folder above them. A sweep leaves these in place, so
        ' the file of a record that stays never leaves with another record
        ' (#582). A managed copy points into its own record's folder only.
        Friend Shared Function BuildPointedAtFolders(
            rootDirectory As String,
            manuscripts As IEnumerable(Of Manuscript)
        ) As HashSet(Of String)

            Dim result As New HashSet(Of String)(PathComparison.Comparer)

            If manuscripts Is Nothing Then
                Return result
            End If

            Dim root As String =
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory)) &
                Path.DirectorySeparatorChar

            For Each manuscript As Manuscript In manuscripts

                If manuscript Is Nothing Then
                    Continue For
                End If

                If manuscript.Versions IsNot Nothing Then
                    For Each version As ManuscriptVersion In manuscript.Versions
                        AddFoldersAbove(result, root, version?.LocalFilePath)
                    Next
                End If

                If manuscript.SubmissionPackets IsNot Nothing Then
                    For Each packet As SubmissionPacket In manuscript.SubmissionPackets
                        If packet?.Files Is Nothing Then Continue For
                        For Each packetFile As SubmissionPacketFile In packet.Files
                            AddFoldersAbove(result, root, packetFile?.LocalFilePath)
                        Next
                    Next
                End If

                If manuscript.Submissions IsNot Nothing Then
                    For Each submission As JournalSubmission In manuscript.Submissions
                        If submission?.Correspondence Is Nothing Then Continue For
                        For Each item As CorrespondenceItem In submission.Correspondence
                            AddFoldersAbove(result, root, item?.LocalFilePath)
                        Next
                    Next
                End If

            Next

            Return result

        End Function


        Private Shared Sub AddFoldersAbove(
            folders As HashSet(Of String),
            root As String,
            filePath As String
        )

            If String.IsNullOrWhiteSpace(filePath) Then
                Return
            End If

            Dim folder As String

            Try
                folder = Path.GetDirectoryName(Path.GetFullPath(filePath))
            Catch
                ' No path of this system, so no file of this library.
                Return
            End Try

            While folder IsNot Nothing AndAlso
                  folder.StartsWith(root, PathComparison.Comparison) AndAlso
                  folders.Add(folder)

                folder = Path.GetDirectoryName(folder)

            End While

        End Sub


        Private Shared Function IsReferenced(
            referenced As Dictionary(Of Guid, HashSet(Of Guid)),
            manuscriptId As Guid,
            versionId As Guid
        ) As Boolean

            Return referenced.ContainsKey(
                manuscriptId
            ) AndAlso
            referenced(manuscriptId).Contains(
                versionId
            )

        End Function


        Private Function GetVersionDirectoryPath(
            manuscriptId As Guid,
            versionId As Guid
        ) As String

            Return Path.Combine(
                _rootDirectory,
                manuscriptId.ToString("N"),
                "versions",
                versionId.ToString("N")
            )

        End Function


        Private Shared Sub DeleteDirectoryIfEmpty(
            directoryPath As String
        )

            If Not Directory.Exists(
                directoryPath
            ) Then

                Return

            End If

            If Directory.EnumerateFileSystemEntries(
                directoryPath
            ).Any() Then

                Return

            End If

            Directory.Delete(
                directoryPath,
                False
            )

        End Sub


        ' What a delete or remove question says of a managed file it takes
        ' out, after naming the file (#223): MoveToRemoved below moves it on
        ' save and never deletes it.
        Friend Const MovesToRemovedOnSave As String =
            "moves to the removed folder in your PaperRoute Library when you save the manuscript; it is not deleted."


        ' The one place a managed folder leaves the library. It is moved,
        ' never deleted, to removed\<yyyy-MM-dd>\... under the root, keeping
        ' its path there, so a mistake in a sweep is recoverable. Nothing
        ' empties that folder before 1.0. Returns where the folder went.
        Friend Shared Function MoveToRemoved(
            rootDirectory As String,
            sourceDirectory As String,
            originalDirectory As String
        ) As String

            Dim relativePath As String =
                Path.GetRelativePath(
                    rootDirectory,
                    originalDirectory
                )

            If Path.IsPathRooted(relativePath) OrElse
               relativePath.StartsWith(
                   "..",
                   StringComparison.Ordinal
               ) Then

                Throw New ArgumentException(
                    "A removed managed folder must come from inside the managed library.",
                    NameOf(originalDirectory)
                )

            End If

            Dim destination As String =
                Path.Combine(
                    rootDirectory,
                    RemovedFolderName,
                    CoreClock.Now.ToString(
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture
                    ),
                    relativePath
                )

            ' The same folder can be removed again on the same day, after a
            ' put-back; the later copy gets a numbered name.
            Dim candidate As String =
                destination

            Dim suffix As Integer =
                2

            While Directory.Exists(candidate) OrElse
                  File.Exists(candidate)

                candidate =
                    destination &
                    "-" &
                    suffix.ToString(
                        CultureInfo.InvariantCulture
                    )

                suffix += 1

            End While

            Directory.CreateDirectory(
                Path.GetDirectoryName(
                    candidate
                )
            )

            Directory.Move(
                sourceDirectory,
                candidate
            )

            Return candidate

        End Function


        Private Function CreateUniqueDestinationPath(
            destinationDirectory As String,
            sourcePath As String
        ) As String

            Dim sourceName As String =
                Path.GetFileNameWithoutExtension(
                    sourcePath
                )

            Dim extension As String =
                Path.GetExtension(
                    sourcePath
                )

            If String.IsNullOrWhiteSpace(sourceName) Then
                sourceName = "document"
            End If

            Dim uniqueSuffix As String =
                CoreIds.NewId().ToString("N").Substring(0, 8)

            ' Cleaned as a whole off Windows only: on Windows the name is
            ' what it always was (PortableFileName.CleanOffWindows).
            Dim destinationFileName As String =
                PortableFileName.CleanOffWindows(
                    sourceName &
                    "_" &
                    uniqueSuffix &
                    extension
                )

            Return Path.Combine(
                destinationDirectory,
                destinationFileName
            )

        End Function


        Friend NotInheritable Class ManagedVersionDeletionTransaction
            Implements IDisposable

            Private ReadOnly _rootDirectory As String
            Private ReadOnly _stagingRoot As String
            Private ReadOnly _operations As New List(Of MoveOperation)()
            Private ReadOnly _skipped As New List(Of (ManuscriptId As Guid, VersionId As Guid, Folder As String))()

            ' A deleted manuscript's managed correspondence copies. They are
            ' not staged: they stay where they are until the save has
            ' committed, and then move to the removed folder.
            Private ReadOnly _correspondenceFolders As New List(Of String)()

            Private ReadOnly _keptVersions As New List(Of (ManuscriptId As Guid, VersionId As Guid))()
            Private ReadOnly _keptCorrespondence As New List(Of (ManuscriptId As Guid, SubmissionId As Guid, ItemId As Guid))()

            ' BuildPointedAtFolders, made only when a folder is to go.
            Private _pointedAt As Lazy(Of HashSet(Of String))

            Private _completed As Boolean = False


            Public Sub New(
                rootDirectory As String,
                stagingFolderName As String
            )

                _rootDirectory =
                    rootDirectory

                _stagingRoot =
                    Path.Combine(
                        rootDirectory,
                        stagingFolderName,
                        Guid.NewGuid().ToString("N")
                    )

            End Sub


            Friend ReadOnly Property StagedDirectoryCount As Integer
                Get
                    Return _operations.Count
                End Get
            End Property


            ' Folders that could not be moved because a file in them was in
            ' use. They stay where they are, so the save can go through, and
            ' the repository keeps them in its baseline for the next save.
            Friend ReadOnly Property SkippedFolders As IReadOnlyList(Of (ManuscriptId As Guid, VersionId As Guid, Folder As String))
                Get
                    Return _skipped
                End Get
            End Property


            ' Folders left where they are because a record of the library
            ' still points into them (BuildPointedAtFolders). The repository
            ' keeps them in its baseline, so a later save moves them once
            ' none does.
            Friend ReadOnly Property KeptVersions As IReadOnlyList(Of (ManuscriptId As Guid, VersionId As Guid))
                Get
                    Return _keptVersions
                End Get
            End Property


            Friend ReadOnly Property KeptCorrespondence As IReadOnlyList(Of (ManuscriptId As Guid, SubmissionId As Guid, ItemId As Guid))
                Get
                    Return _keptCorrespondence
                End Get
            End Property


            Friend Sub StageOrphanedVersionDirectories(
                manuscripts As IEnumerable(Of Manuscript),
                baseline As Dictionary(Of Guid, HashSet(Of Guid)),
                correspondenceBaseline As Dictionary(Of Guid, HashSet(Of (SubmissionId As Guid, ItemId As Guid)))
            )

                _pointedAt =
                    New Lazy(Of HashSet(Of String))(
                        Function() ManagedLibraryService.BuildPointedAtFolders(_rootDirectory, manuscripts)
                    )

                Dim referenced As Dictionary(Of Guid, HashSet(Of Guid)) =
                    ManagedLibraryService.BuildReferencedVersionMap(
                        manuscripts
                    )

                For Each pair As KeyValuePair(Of Guid, HashSet(Of Guid)) In
                    referenced

                    Dim versionsDirectory As String =
                        Path.Combine(
                            _rootDirectory,
                            pair.Key.ToString("N"),
                            "versions"
                        )

                    If Not Directory.Exists(
                        versionsDirectory
                    ) Then

                        Continue For

                    End If

                    For Each versionDirectory As String In
                        Directory.GetDirectories(
                            versionsDirectory
                        )

                        Dim versionId As Guid

                        If Not Guid.TryParseExact(
                            Path.GetFileName(
                                versionDirectory
                            ),
                            "N",
                            versionId
                        ) Then

                            Continue For

                        End If

                        If pair.Value.Contains(
                            versionId
                        ) Then

                            Continue For

                        End If

                        ' Stage only a folder the loaded library referenced.
                        ' Another computer's library, a set-aside newer file,
                        ' or a library never loaded from disk may still need
                        ' a folder this one does not know.
                        If baseline IsNot Nothing AndAlso
                           Not ManagedLibraryService.IsReferenced(
                               baseline,
                               pair.Key,
                               versionId
                           ) Then

                            Continue For

                        End If

                        StageVersionDirectory(
                            pair.Key,
                            versionId,
                            versionDirectory
                        )

                    Next

                Next

                ' A manuscript the library held at its last load or save and
                ' holds no longer: every version folder it referenced goes,
                ' and its emptied folders with it.
                If baseline IsNot Nothing Then

                    For Each pair As KeyValuePair(Of Guid, HashSet(Of Guid)) In
                        baseline

                        If referenced.ContainsKey(
                            pair.Key
                        ) Then

                            Continue For

                        End If

                        Dim manuscriptDirectory As String =
                            Path.Combine(
                                _rootDirectory,
                                pair.Key.ToString("N")
                            )

                        Dim versionsDirectory As String =
                            Path.Combine(
                                manuscriptDirectory,
                                "versions"
                            )

                        For Each versionId As Guid In pair.Value

                            Dim versionDirectory As String =
                                Path.Combine(
                                    versionsDirectory,
                                    versionId.ToString("N")
                                )

                            If Directory.Exists(
                                versionDirectory
                            ) Then

                                StageVersionDirectory(
                                    pair.Key,
                                    versionId,
                                    versionDirectory
                                )

                            End If

                        Next

                        ' Its managed correspondence copies, at
                        ' <manuscript>\<submission>\<item>, move once the
                        ' save has committed; until then they stay put.
                        Dim correspondence As HashSet(Of (SubmissionId As Guid, ItemId As Guid)) =
                            Nothing

                        If correspondenceBaseline IsNot Nothing AndAlso
                           correspondenceBaseline.TryGetValue(
                               pair.Key,
                               correspondence
                           ) Then

                            For Each item In correspondence

                                Dim itemDirectory As String =
                                    Path.Combine(
                                        manuscriptDirectory,
                                        item.SubmissionId.ToString("N"),
                                        item.ItemId.ToString("N")
                                    )

                                If Not Directory.Exists(
                                    itemDirectory
                                ) Then
                                    Continue For
                                End If

                                If _pointedAt.Value.Contains(itemDirectory) Then

                                    _keptCorrespondence.Add(
                                        (pair.Key, item.SubmissionId, item.ItemId)
                                    )

                                Else

                                    _correspondenceFolders.Add(
                                        itemDirectory
                                    )

                                End If

                            Next

                        End If

                        ManagedLibraryService.DeleteDirectoryIfEmpty(
                            versionsDirectory
                        )

                        ManagedLibraryService.DeleteDirectoryIfEmpty(
                            manuscriptDirectory
                        )

                    Next

                End If

            End Sub


            ' Moves one version folder into staging, or leaves it in place
            ' when a file in it is in use or a record still points into it.
            Private Sub StageVersionDirectory(
                manuscriptId As Guid,
                versionId As Guid,
                versionDirectory As String
            )

                If _pointedAt.Value.Contains(versionDirectory) Then
                    _keptVersions.Add((manuscriptId, versionId))
                    Return
                End If

                Dim stagedDirectory As String =
                    Path.Combine(
                        _stagingRoot,
                        manuscriptId.ToString("N"),
                        versionId.ToString("N")
                    )

                Directory.CreateDirectory(
                    Path.GetDirectoryName(
                        stagedDirectory
                    )
                )

                Try

                    Directory.Move(
                        versionDirectory,
                        stagedDirectory
                    )

                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException

                    ' A file in the folder is open, or a sync client holds
                    ' it. Leave the folder where it is; the next save tries
                    ' again.
                    _skipped.Add(
                        (manuscriptId, versionId, versionDirectory)
                    )

                    Return

                End Try

                _operations.Add(
                    New MoveOperation(
                        versionDirectory,
                        stagedDirectory
                    )
                )

            End Sub


            Friend Sub Commit()

                If _completed Then
                    Return
                End If

                ' The authoritative metadata is already committed, so each
                ' staged folder now goes to the removed folder. One that
                ' cannot move stays in staging for startup recovery, which
                ' moves it later; nothing here may trigger a rollback.
                _completed =
                    True

                For Each operation As MoveOperation In _operations

                    Try

                        If Directory.Exists(
                            operation.StagedDirectory
                        ) Then

                            ManagedLibraryService.MoveToRemoved(
                                _rootDirectory,
                                operation.StagedDirectory,
                                operation.OriginalDirectory
                            )

                        End If

                    Catch
                        ' Startup recovery moves what is left in staging.
                    End Try

                Next

                ' A deleted manuscript's managed correspondence copies go the
                ' same way, and its emptied folders with them. One that
                ' cannot move stays under the manuscript's folder: an
                ' orphan, never a loss.
                For Each itemDirectory As String In _correspondenceFolders

                    Try

                        If Directory.Exists(
                            itemDirectory
                        ) Then

                            ManagedLibraryService.MoveToRemoved(
                                _rootDirectory,
                                itemDirectory,
                                itemDirectory
                            )

                        End If

                        Dim submissionDirectory As String =
                            Path.GetDirectoryName(
                                itemDirectory
                            )

                        ManagedLibraryService.DeleteDirectoryIfEmpty(
                            submissionDirectory
                        )

                        ManagedLibraryService.DeleteDirectoryIfEmpty(
                            Path.GetDirectoryName(
                                submissionDirectory
                            )
                        )

                    Catch
                        ' The copy stays where it is.
                    End Try

                Next

                DeleteStagingIfEmpty()

            End Sub


            ' Removes the staging folders once no file is left in them; a
            ' folder that could not be moved stays for startup recovery.
            Private Sub DeleteStagingIfEmpty()

                Try

                    If Directory.Exists(
                        _stagingRoot
                    ) AndAlso
                    Not Directory.EnumerateFiles(
                        _stagingRoot,
                        "*",
                        SearchOption.AllDirectories
                    ).Any() Then

                        Directory.Delete(
                            _stagingRoot,
                            True
                        )

                    End If

                    ManagedLibraryService.DeleteDirectoryIfEmpty(
                        Path.GetDirectoryName(
                            _stagingRoot
                        )
                    )

                Catch
                    ' Best-effort cleanup only.
                End Try

            End Sub


            Friend Sub Rollback()

                If _completed Then
                    Return
                End If

                For index As Integer =
                    _operations.Count - 1 To 0 Step -1

                    Dim operation As MoveOperation =
                        _operations(index)

                    If Not Directory.Exists(
                        operation.StagedDirectory
                    ) Then

                        Continue For

                    End If

                    If Directory.Exists(
                        operation.OriginalDirectory
                    ) Then

                        Throw New IOException(
                            "PaperRoute could not restore a staged manuscript-version snapshot because the original directory already exists: " &
                            operation.OriginalDirectory
                        )

                    End If

                    Directory.CreateDirectory(
                        Path.GetDirectoryName(
                            operation.OriginalDirectory
                        )
                    )

                    Directory.Move(
                        operation.StagedDirectory,
                        operation.OriginalDirectory
                    )

                Next

                If Directory.Exists(
                    _stagingRoot
                ) Then

                    Try
                        Directory.Delete(
                            _stagingRoot,
                            True
                        )
                    Catch
                    End Try

                End If

                _completed =
                    True

            End Sub


            Public Sub Dispose() Implements IDisposable.Dispose

                If Not _completed Then
                    Rollback()
                End If

            End Sub


            Private NotInheritable Class MoveOperation

                Public ReadOnly Property OriginalDirectory As String
                Public ReadOnly Property StagedDirectory As String


                Public Sub New(
                    originalDirectory As String,
                    stagedDirectory As String
                )

                    Me.OriginalDirectory =
                        originalDirectory

                    Me.StagedDirectory =
                        stagedDirectory

                End Sub

            End Class

        End Class


        Friend Class CopyOperation

            Private ReadOnly _correspondenceItem As CorrespondenceItem
            Private ReadOnly _version As ManuscriptVersion
            Private ReadOnly _packetFile As SubmissionPacketFile

            ' The folders this copy made, deepest first (ManagedCopyCommit).
            Private ReadOnly _madeDirectories As New List(Of String)()

            ' What CommitReference changed, as it was before.
            Private _oldManaged As Boolean
            Private _oldStorageMode As SubmissionPacketFileStorageMode
            Private _oldOriginalFileName As String

            Public ReadOnly Property SourcePath As String
            Public ReadOnly Property DestinationDirectory As String
            Public ReadOnly Property DestinationPath As String

            ' The source already lies in the Library, in another record's
            ' folder: a copy that cannot be made does not stop the save.
            Public Property FromTheLibrary As Boolean

            Private _destinationWasFree As Boolean


            ' Notes the folders from DestinationDirectory up to the root
            ' that do not exist yet, before they are made.
            Public Sub NoteMissingDirectories(
                rootDirectory As String
            )

                _destinationWasFree = Not File.Exists(DestinationPath)

                Dim root As String =
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootDirectory))

                Dim directory As String =
                    Path.GetFullPath(DestinationDirectory)

                While directory IsNot Nothing AndAlso
                      directory.Length > root.Length AndAlso
                      directory.StartsWith(root, PathComparison.Comparison) AndAlso
                      Not IO.Directory.Exists(directory)

                    _madeDirectories.Add(directory)
                    directory = Path.GetDirectoryName(directory)

                End While

            End Sub


            ' Deletes the folders NoteMissingDirectories noted, deepest
            ' first, each only while it is empty.
            Public Sub DeleteMadeDirectories()

                For Each directory As String In _madeDirectories

                    If IO.Directory.Exists(directory) AndAlso
                       Not IO.Directory.EnumerateFileSystemEntries(directory).Any() Then
                        IO.Directory.Delete(directory)
                    End If

                Next

            End Sub


            ' After a copy that failed: deletes what it wrote and the
            ' folders made for it, as far as it can.
            Public Sub DeletePartialCopy()

                Try

                    If _destinationWasFree AndAlso File.Exists(DestinationPath) Then
                        File.Delete(DestinationPath)
                    End If

                    DeleteMadeDirectories()

                Catch cleanupFailure As Exception When TypeOf cleanupFailure Is IOException OrElse
                                                       TypeOf cleanupFailure Is UnauthorizedAccessException
                    ' Best-effort: what is left names no record.
                End Try

            End Sub


            ' Puts back what CommitReference changed.
            Public Sub RevertReference()

                If _correspondenceItem IsNot Nothing Then
                    _correspondenceItem.LocalFilePath = SourcePath
                    _correspondenceItem.IsManagedCopy = _oldManaged
                    Return
                End If

                If _version IsNot Nothing Then
                    _version.LocalFilePath = SourcePath
                    _version.IsManagedCopy = _oldManaged
                    Return
                End If

                If _packetFile IsNot Nothing Then
                    _packetFile.LocalFilePath = SourcePath
                    _packetFile.StorageMode = _oldStorageMode
                    _packetFile.OriginalFileName = _oldOriginalFileName
                End If

            End Sub


            Public Sub New(
                item As CorrespondenceItem,
                sourcePath As String,
                destinationDirectory As String,
                destinationPath As String
            )

                Me._correspondenceItem = item
                Me.SourcePath = sourcePath
                Me.DestinationDirectory = destinationDirectory
                Me.DestinationPath = destinationPath

            End Sub


            Public Sub New(
                version As ManuscriptVersion,
                sourcePath As String,
                destinationDirectory As String,
                destinationPath As String
            )

                Me._version = version
                Me.SourcePath = sourcePath
                Me.DestinationDirectory = destinationDirectory
                Me.DestinationPath = destinationPath

            End Sub

            Public Sub New(
                packetFile As SubmissionPacketFile,
                sourcePath As String,
                destinationDirectory As String,
                destinationPath As String
            )

                Me._packetFile = packetFile
                Me.SourcePath = sourcePath
                Me.DestinationDirectory = destinationDirectory
                Me.DestinationPath = destinationPath

            End Sub

            Public Sub CommitReference()

                If _correspondenceItem IsNot Nothing Then

                    _oldManaged =
                        _correspondenceItem.IsManagedCopy

                    _correspondenceItem.LocalFilePath =
                        DestinationPath

                    _correspondenceItem.IsManagedCopy =
                        True

                    Return

                End If

                If _version IsNot Nothing Then

                    _oldManaged =
                        _version.IsManagedCopy

                    _version.LocalFilePath =
                        DestinationPath

                    _version.IsManagedCopy =
                        True

                    Return

                End If

                If _packetFile IsNot Nothing Then

                    _oldStorageMode =
                        _packetFile.StorageMode

                    _oldOriginalFileName =
                        _packetFile.OriginalFileName

                    _packetFile.LocalFilePath =
                        DestinationPath

                    _packetFile.StorageMode =
                        SubmissionPacketFileStorageMode.ManagedCopy

                    If String.IsNullOrWhiteSpace(
                        _packetFile.OriginalFileName
                    ) Then

                        _packetFile.OriginalFileName =
                            Path.GetFileName(
                                SourcePath
                            )

                    End If

                    Return

                End If

                Throw New InvalidOperationException(
                    "A managed-library copy operation does not have a target record."
                )

            End Sub

        End Class

    End Class

End Namespace
