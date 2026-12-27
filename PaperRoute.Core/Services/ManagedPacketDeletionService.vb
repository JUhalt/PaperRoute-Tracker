Imports System
Imports System.Collections.Generic
Imports System.IO
Imports ManuscriptPipeline.Models

Namespace Services

    Friend NotInheritable Class ManagedPacketDeletionService

        Friend Const StagingFolderName As String =
            ".paperroute-packet-delete"

        Private ReadOnly _rootDirectory As String


        Friend Sub New(
            rootDirectory As String
        )

            If String.IsNullOrWhiteSpace(
                rootDirectory
            ) Then

                Throw New ArgumentException(
                    "A managed-library root directory is required.",
                    NameOf(rootDirectory)
                )

            End If

            _rootDirectory =
                Path.GetFullPath(
                    rootDirectory
                )

        End Sub


        Friend Function BeginDeletionTransaction(
            manuscripts As IEnumerable(Of Manuscript)
        ) As ManagedPacketDeletionTransaction

            Return BeginDeletionTransaction(
                manuscripts,
                Nothing
            )

        End Function


        ' The baseline holds the packet file folders the library referenced
        ' when it was last loaded or saved; only a folder in it is staged.
        ' Nothing means no baseline check, which stages every unreferenced
        ' folder under a manuscript in the library.
        Friend Function BeginDeletionTransaction(
            manuscripts As IEnumerable(Of Manuscript),
            baseline As Dictionary(
                Of Guid,
                Dictionary(
                    Of Guid,
                    HashSet(Of Guid)
                )
            )
        ) As ManagedPacketDeletionTransaction

            Dim transaction As New ManagedPacketDeletionTransaction(
                _rootDirectory
            )

            Try

                transaction.StageOrphanedPacketFiles(
                    manuscripts,
                    baseline
                )

                Return transaction

            Catch

                Try
                    transaction.Rollback()
                Catch
                    ' Preserve the original staging failure.
                End Try

                Throw

            End Try

        End Function


        Friend Sub RecoverStagedDeletions(
            manuscripts As IEnumerable(Of Manuscript)
        )

            RecoverStagedDeletions(
                manuscripts,
                keepUnreferenced:=False
            )

        End Sub


        ' Puts back the staged packet files the library references, or that
        ' a record of it points into (BuildPointedAtFolders, #582), and
        ' discards the others of its manuscripts, or, when keepUnreferenced
        ' is set, leaves those in staging and returns them: a library
        ' recovered from its safety backup can be older than the set-aside
        ' primary file, which may still reference them.
        Friend Function RecoverStagedDeletions(
            manuscripts As IEnumerable(Of Manuscript),
            keepUnreferenced As Boolean
        ) As List(Of String)

            Dim kept As New List(Of String)()

            Dim stagingRoot As String =
                Path.Combine(
                    _rootDirectory,
                    StagingFolderName
                )

            If Not Directory.Exists(
                stagingRoot
            ) Then

                Return kept

            End If

            Dim referenced =
                BuildReferencedPacketFileMap(
                    manuscripts
                )

            Dim pointedAt As HashSet(Of String) =
                ManagedLibraryService.BuildPointedAtFolders(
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
            referenced As Dictionary(
                Of Guid,
                Dictionary(
                    Of Guid,
                    HashSet(Of Guid)
                )
            ),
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

                For Each packetDirectory As String In
                    Directory.GetDirectories(
                        manuscriptDirectory
                    )

                    Dim packetId As Guid

                    If Not Guid.TryParseExact(
                        Path.GetFileName(
                            packetDirectory
                        ),
                        "N",
                        packetId
                    ) Then

                        Continue For

                    End If

                    For Each fileDirectory As String In
                        Directory.GetDirectories(
                            packetDirectory
                        )

                        Dim packetFileId As Guid

                        If Not Guid.TryParseExact(
                            Path.GetFileName(
                                fileDirectory
                            ),
                            "N",
                            packetFileId
                        ) Then

                            Continue For

                        End If

                        Dim fileIsReferenced As Boolean =
                            IsReferenced(
                                referenced,
                                manuscriptId,
                                packetId,
                                packetFileId
                            ) OrElse
                            pointedAt.Contains(
                                GetPacketFileDirectoryPath(
                                    manuscriptId,
                                    packetId,
                                    packetFileId
                                )
                            )

                        If fileIsReferenced Then

                            Dim originalDirectory As String =
                                GetPacketFileDirectoryPath(
                                    manuscriptId,
                                    packetId,
                                    packetFileId
                                )

                            If Directory.Exists(
                                originalDirectory
                            ) Then

                                ' An existing directory does not prove that the
                                ' referenced snapshot was restored. Preserve
                                ' both copies so recovery cannot discard the
                                ' only complete file after an interrupted save.
                                Throw New IOException(
                                    "PaperRoute could not safely restore a staged Submission Packet file because the original directory already exists: " &
                                    originalDirectory &
                                    ". The staged files have been preserved at: " &
                                    fileDirectory
                                )

                            Else

                                Directory.CreateDirectory(
                                    Path.GetDirectoryName(
                                        originalDirectory
                                    )
                                )

                                Directory.Move(
                                    fileDirectory,
                                    originalDirectory
                                )

                            End If

                        ElseIf referenced.ContainsKey(
                            manuscriptId
                        ) Then

                            If keepUnreferenced Then

                                kept.Add(
                                    fileDirectory
                                )

                            Else

                                ManagedLibraryService.MoveToRemoved(
                                    _rootDirectory,
                                    fileDirectory,
                                    GetPacketFileDirectoryPath(
                                        manuscriptId,
                                        packetId,
                                        packetFileId
                                    )
                                )

                            End If

                        Else

                            ' This library does not contain the manuscript, but
                            ' another library sharing the folder may. Put the file
                            ' back if its place is free; otherwise keep both copies.
                            Dim originalDirectory As String =
                                GetPacketFileDirectoryPath(
                                    manuscriptId,
                                    packetId,
                                    packetFileId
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
                                    fileDirectory,
                                    originalDirectory
                                )

                            End If

                        End If

                    Next

                    DeleteDirectoryIfEmpty(
                        packetDirectory
                    )

                Next

                DeleteDirectoryIfEmpty(
                    manuscriptDirectory
                )

            Next

            DeleteDirectoryIfEmpty(
                transactionDirectory
            )

        End Sub


        Friend Shared Function BuildReferencedPacketFileMap(
            manuscripts As IEnumerable(Of Manuscript)
        ) As Dictionary(
            Of Guid,
            Dictionary(
                Of Guid,
                HashSet(Of Guid)
            )
        )

            Dim result As New Dictionary(
                Of Guid,
                Dictionary(
                    Of Guid,
                    HashSet(Of Guid)
                )
            )()

            If manuscripts Is Nothing Then
                Return result
            End If

            For Each manuscript As Manuscript In manuscripts

                If manuscript Is Nothing OrElse
                   manuscript.Id = Guid.Empty Then

                    Continue For

                End If

                Dim packetMap As New Dictionary(
                    Of Guid,
                    HashSet(Of Guid)
                )()

                If manuscript.SubmissionPackets IsNot Nothing Then

                    For Each packet As SubmissionPacket In
                        manuscript.SubmissionPackets

                        If packet Is Nothing OrElse
                           packet.Id = Guid.Empty Then

                            Continue For

                        End If

                        Dim fileIds As New HashSet(Of Guid)()

                        If packet.Files IsNot Nothing Then

                            For Each packetFile As SubmissionPacketFile In
                                packet.Files

                                If packetFile Is Nothing OrElse
                                   packetFile.Id = Guid.Empty OrElse
                                   packetFile.StorageMode <>
                                       SubmissionPacketFileStorageMode.ManagedCopy Then

                                    Continue For

                                End If

                                fileIds.Add(
                                    packetFile.Id
                                )

                            Next

                        End If

                        packetMap(packet.Id) =
                            fileIds

                    Next

                End If

                result(manuscript.Id) =
                    packetMap

            Next

            Return result

        End Function


        Private Shared Function IsReferenced(
            referenced As Dictionary(
                Of Guid,
                Dictionary(
                    Of Guid,
                    HashSet(Of Guid)
                )
            ),
            manuscriptId As Guid,
            packetId As Guid,
            packetFileId As Guid
        ) As Boolean

            If Not referenced.ContainsKey(
                manuscriptId
            ) Then

                Return False

            End If

            Dim packetMap =
                referenced(manuscriptId)

            If Not packetMap.ContainsKey(
                packetId
            ) Then

                Return False

            End If

            Return packetMap(packetId).Contains(
                packetFileId
            )

        End Function


        Private Function GetPacketFileDirectoryPath(
            manuscriptId As Guid,
            packetId As Guid,
            packetFileId As Guid
        ) As String

            Return Path.Combine(
                _rootDirectory,
                manuscriptId.ToString("N"),
                "packets",
                packetId.ToString("N"),
                packetFileId.ToString("N")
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

            If Directory.GetFileSystemEntries(
                directoryPath
            ).Length > 0 Then

                Return

            End If

            Directory.Delete(
                directoryPath,
                False
            )

        End Sub


        Friend NotInheritable Class ManagedPacketDeletionTransaction
            Implements IDisposable

            Private ReadOnly _rootDirectory As String
            Private ReadOnly _stagingRoot As String
            Private ReadOnly _operations As New List(Of MoveOperation)()
            Private ReadOnly _skipped As New List(Of (ManuscriptId As Guid, PacketId As Guid, PacketFileId As Guid, Folder As String))()
            Private ReadOnly _kept As New List(Of (ManuscriptId As Guid, PacketId As Guid, PacketFileId As Guid))()

            ' BuildPointedAtFolders, made only when a folder is to go.
            Private _pointedAt As Lazy(Of HashSet(Of String))

            Private _completed As Boolean = False


            Friend Sub New(
                rootDirectory As String
            )

                _rootDirectory =
                    rootDirectory

                _stagingRoot =
                    Path.Combine(
                        rootDirectory,
                        ManagedPacketDeletionService.StagingFolderName,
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
            Friend ReadOnly Property SkippedFolders As IReadOnlyList(Of (ManuscriptId As Guid, PacketId As Guid, PacketFileId As Guid, Folder As String))
                Get
                    Return _skipped
                End Get
            End Property


            ' Folders left where they are because a record of the library
            ' still points into them (ManagedLibraryService.BuildPointedAtFolders);
            ' the repository keeps them in its baseline.
            Friend ReadOnly Property KeptFolders As IReadOnlyList(Of (ManuscriptId As Guid, PacketId As Guid, PacketFileId As Guid))
                Get
                    Return _kept
                End Get
            End Property


            Friend Sub StageOrphanedPacketFiles(
                manuscripts As IEnumerable(Of Manuscript),
                baseline As Dictionary(
                    Of Guid,
                    Dictionary(
                        Of Guid,
                        HashSet(Of Guid)
                    )
                )
            )

                _pointedAt =
                    New Lazy(Of HashSet(Of String))(
                        Function() ManagedLibraryService.BuildPointedAtFolders(_rootDirectory, manuscripts)
                    )

                Dim referenced =
                    ManagedPacketDeletionService.BuildReferencedPacketFileMap(
                        manuscripts
                    )

                If Not Directory.Exists(
                    _rootDirectory
                ) Then

                    Return

                End If

                For Each manuscriptDirectory As String In
                    Directory.GetDirectories(
                        _rootDirectory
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

                    ' Sweep only manuscripts in the library being saved, as the
                    ' version sweep does. Documents can be shared with another
                    ' computer or outlive a reinstalled library, so a manuscript
                    ' this library does not contain may still need its files.
                    If Not referenced.ContainsKey(
                        manuscriptId
                    ) Then

                        Continue For

                    End If

                    Dim packetsDirectory As String =
                        Path.Combine(
                            manuscriptDirectory,
                            "packets"
                        )

                    If Not Directory.Exists(
                        packetsDirectory
                    ) Then

                        Continue For

                    End If

                    For Each packetDirectory As String In
                        Directory.GetDirectories(
                            packetsDirectory
                        )

                        Dim packetId As Guid

                        If Not Guid.TryParseExact(
                            Path.GetFileName(
                                packetDirectory
                            ),
                            "N",
                            packetId
                        ) Then

                            Continue For

                        End If

                        For Each fileDirectory As String In
                            Directory.GetDirectories(
                                packetDirectory
                            )

                            Dim packetFileId As Guid

                            If Not Guid.TryParseExact(
                                Path.GetFileName(
                                    fileDirectory
                                ),
                                "N",
                                packetFileId
                            ) Then

                                Continue For

                            End If

                            If ManagedPacketDeletionService.IsReferenced(
                                referenced,
                                manuscriptId,
                                packetId,
                                packetFileId
                            ) Then

                                Continue For

                            End If

                            ' Stage only a folder the loaded library
                            ' referenced. Another computer's library, a
                            ' set-aside newer file, or a library never loaded
                            ' from disk may still need a folder this one does
                            ' not know.
                            If baseline IsNot Nothing AndAlso
                               Not ManagedPacketDeletionService.IsReferenced(
                                   baseline,
                                   manuscriptId,
                                   packetId,
                                   packetFileId
                               ) Then

                                Continue For

                            End If

                            StagePacketFileDirectory(
                                manuscriptId,
                                packetId,
                                packetFileId,
                                fileDirectory
                            )

                        Next

                        ManagedPacketDeletionService.DeleteDirectoryIfEmpty(
                            packetDirectory
                        )

                    Next

                    ManagedPacketDeletionService.DeleteDirectoryIfEmpty(
                        packetsDirectory
                    )

                Next

                ' A manuscript the library held at its last load or save and
                ' holds no longer: every packet file folder it referenced
                ' goes, and its emptied folders with it.
                If baseline IsNot Nothing Then

                    For Each manuscriptPair In baseline

                        If referenced.ContainsKey(
                            manuscriptPair.Key
                        ) Then

                            Continue For

                        End If

                        Dim manuscriptDirectory As String =
                            Path.Combine(
                                _rootDirectory,
                                manuscriptPair.Key.ToString("N")
                            )

                        Dim packetsDirectory As String =
                            Path.Combine(
                                manuscriptDirectory,
                                "packets"
                            )

                        For Each packetPair In manuscriptPair.Value

                            Dim packetDirectory As String =
                                Path.Combine(
                                    packetsDirectory,
                                    packetPair.Key.ToString("N")
                                )

                            For Each packetFileId As Guid In packetPair.Value

                                Dim fileDirectory As String =
                                    Path.Combine(
                                        packetDirectory,
                                        packetFileId.ToString("N")
                                    )

                                If Directory.Exists(
                                    fileDirectory
                                ) Then

                                    StagePacketFileDirectory(
                                        manuscriptPair.Key,
                                        packetPair.Key,
                                        packetFileId,
                                        fileDirectory
                                    )

                                End If

                            Next

                            ManagedPacketDeletionService.DeleteDirectoryIfEmpty(
                                packetDirectory
                            )

                        Next

                        ManagedPacketDeletionService.DeleteDirectoryIfEmpty(
                            packetsDirectory
                        )

                        ManagedPacketDeletionService.DeleteDirectoryIfEmpty(
                            manuscriptDirectory
                        )

                    Next

                End If

            End Sub


            ' Moves one packet file folder into staging, or leaves it in
            ' place when a file in it is in use or a record still points
            ' into it.
            Private Sub StagePacketFileDirectory(
                manuscriptId As Guid,
                packetId As Guid,
                packetFileId As Guid,
                fileDirectory As String
            )

                If _pointedAt.Value.Contains(fileDirectory) Then
                    _kept.Add((manuscriptId, packetId, packetFileId))
                    Return
                End If

                Dim stagedDirectory As String =
                    Path.Combine(
                        _stagingRoot,
                        manuscriptId.ToString("N"),
                        packetId.ToString("N"),
                        packetFileId.ToString("N")
                    )

                Directory.CreateDirectory(
                    Path.GetDirectoryName(
                        stagedDirectory
                    )
                )

                Try

                    Directory.Move(
                        fileDirectory,
                        stagedDirectory
                    )

                Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException

                    ' A file in the folder is open, or a sync client holds
                    ' it. Leave the folder where it is; the next save tries
                    ' again.
                    _skipped.Add(
                        (manuscriptId, packetId, packetFileId, fileDirectory)
                    )

                    Return

                End Try

                _operations.Add(
                    New MoveOperation(
                        fileDirectory,
                        stagedDirectory
                    )
                )

            End Sub


            Friend Sub Commit()

                If _completed Then
                    Return
                End If

                ' The authoritative JSON has already been replaced, so each
                ' staged folder now goes to the removed folder. One that
                ' cannot move stays in staging for startup recovery, which
                ' moves it later; nothing here may trigger a rollback or
                ' report an unsaved edit.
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

                DeleteStagingIfEmpty()

            End Sub


            ' Removes the staging folders once no file is left in them; a
            ' folder that could not be moved stays for startup recovery.
            Private Sub DeleteStagingIfEmpty()

                Try

                    If Directory.Exists(
                        _stagingRoot
                    ) AndAlso
                    Directory.GetFiles(
                        _stagingRoot,
                        "*",
                        SearchOption.AllDirectories
                    ).Length = 0 Then

                        Directory.Delete(
                            _stagingRoot,
                            True
                        )

                    End If

                    ManagedPacketDeletionService.DeleteDirectoryIfEmpty(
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
                            "PaperRoute could not restore a staged Submission Packet file because the original directory already exists: " &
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
                        ' Best-effort cleanup only.
                    End Try

                End If

                ManagedPacketDeletionService.DeleteDirectoryIfEmpty(
                    Path.GetDirectoryName(
                        _stagingRoot
                    )
                )

                _completed =
                    True

            End Sub


            Public Sub Dispose() Implements IDisposable.Dispose

                If Not _completed Then
                    Rollback()
                End If

            End Sub


            Private NotInheritable Class MoveOperation

                Friend ReadOnly Property OriginalDirectory As String
                Friend ReadOnly Property StagedDirectory As String


                Friend Sub New(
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

    End Class

End Namespace
