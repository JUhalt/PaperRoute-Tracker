Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports System.Text.Json.Serialization
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' A recovery draft of the open manuscript page (#123): written when
' PaperRoute closes without being able to ask, offered at the next start,
' and never saved into the library until the user saves.
<TestClass>
<DoNotParallelize>
Public Class RecoveryDraftTests

    Private _root As String = String.Empty
    Private _dataDirectory As String = String.Empty
    Private _managedDirectory As String = String.Empty


    <TestInitialize>
    Public Sub Initialize()

        _root = CreateTemporaryRoot()
        _dataDirectory = Path.Combine(_root, "data")
        _managedDirectory = Path.Combine(_root, "managed")

        Dim repository As New ManuscriptRepository(_dataDirectory, _managedDirectory)
        repository.Save(New List(Of Manuscript) From {Sample("Saved title")})

    End Sub


    <TestCleanup>
    Public Sub Cleanup()
        DeleteTemporaryRoot(_root)
    End Sub


    ' The library records survive the store's Write and Read (#361), the
    ' ORCID check time in UTC included.
    <TestMethod>
    Public Sub ADraftsLibraryRecordsSurviveWriteAndRead()
        Dim checkedAt As New DateTime(2026, 11, 1, 12, 34, 56, DateTimeKind.Utc)
        Dim affiliation As New AffiliationRecord With {.Institution = "Example Institute", .Department = "Physics", .City = "Springfield", .Region = "IL", .Country = "USA", .Notes = "Lab"}
        Dim person As New AuthorRecord With {
            .GivenName = "Ada", .MiddleName = "B", .FamilyName = "Lookup", .Suffix = "Jr", .DisplayNameOverride = "A. Lookup",
            .Orcid = "0000-0002-1825-0097", .OrcidLastCheckedUtc = checkedAt, .Notes = "Found by Crossref"}
        LeaveADraft("Edited", New RecoveryDraftLibrary With {
            .Authors = New List(Of AuthorRecord) From {person},
            .Affiliations = New List(Of AffiliationRecord) From {affiliation},
            .TagColors = New List(Of TagColor) From {New TagColor With {.Tag = "teaching", .Color = TagPalette.Violet}}})

        Dim read As RecoveryDraftLibrary = New RecoveryDraftStore(_dataDirectory).Read().UnsavedLibrary

        Assert.IsNotNull(read)
        Dim author As AuthorRecord = read.Authors.Single()
        Assert.AreEqual(person.Id, author.Id)
        Assert.AreEqual("Ada", author.GivenName)
        Assert.AreEqual("B", author.MiddleName)
        Assert.AreEqual("Lookup", author.FamilyName)
        Assert.AreEqual("Jr", author.Suffix)
        Assert.AreEqual("A. Lookup", author.DisplayNameOverride)
        Assert.AreEqual("0000-0002-1825-0097", author.Orcid)
        Assert.AreEqual(checkedAt, author.OrcidLastCheckedUtc.Value, "The check time is kept.")
        Assert.AreEqual(DateTimeKind.Utc, author.OrcidLastCheckedUtc.Value.Kind, "The check time stays in UTC.")
        Assert.AreEqual("Found by Crossref", author.Notes)
        Dim place As AffiliationRecord = read.Affiliations.Single()
        Assert.AreEqual(affiliation.Id, place.Id)
        Assert.AreEqual("Example Institute", place.Institution)
        Assert.AreEqual("Physics", place.Department)
        Assert.AreEqual("Springfield", place.City)
        Assert.AreEqual("IL", place.Region)
        Assert.AreEqual("USA", place.Country)
        Assert.AreEqual("Lab", place.Notes)
        Dim colour As TagColor = read.TagColors.Single()
        Assert.AreEqual("teaching", colour.Tag)
        Assert.AreEqual(TagPalette.Violet, colour.Color)
    End Sub


    ' v1.0.0 reading a 1.0.1 draft that carries library records (#361):
    ' the unknown key is skipped and the manuscript is intact, so v1.0.0
    ' recovers the manuscript and loses only the people.
    <TestMethod>
    Public Sub V100ReadsADraftWithLibraryRecords()
        LeaveADraft("Edited before the crash", New RecoveryDraftLibrary With {
            .Authors = New List(Of AuthorRecord) From {New AuthorRecord With {.GivenName = "Ada", .FamilyName = "Lookup"}}})
        StringAssert.Contains(File.ReadAllText(DraftPath), "UnsavedLibrary")
        Dim expected As RecoveryDraft = New RecoveryDraftStore(_dataDirectory).Read()

        Dim old As V100RecoveryDraft
        Using stream As Stream = File.OpenRead(DraftPath)
            old = JsonSerializer.Deserialize(Of V100RecoveryDraft)(CalendarDateJson.Read(stream), V100Options())
        End Using

        Assert.IsNotNull(old)
        Assert.AreEqual(expected.ManuscriptId, old.ManuscriptId)
        Assert.IsNotNull(old.Manuscript)
        Assert.AreEqual(expected.Manuscript.Id, old.Manuscript.Id)
        Assert.AreEqual("Edited before the crash", old.Manuscript.Title)
    End Sub


    ' A session edited the one manuscript and ended without asking, so its
    ' draft is on disk. Written through the store: a session's own close
    ' removes the draft it wrote.
    Private Sub LeaveADraft(editedTitle As String, Optional library As RecoveryDraftLibrary = Nothing)
        Dim edited As Manuscript = New ManuscriptRepository(_dataDirectory, _managedDirectory).Load().Single()
        edited.Title = editedTitle

        Call New RecoveryDraftStore(_dataDirectory).Write(
            New RecoveryDraft With {
                .ManuscriptId = edited.Id,
                .WrittenAtUtc = DateTime.UtcNow,
                .Reason = "test",
                .Manuscript = edited,
                .UnsavedLibrary = library
            })
    End Sub


    ' The draft as v1.0.0 declared it: four properties, read and written
    ' with v1.0.0's options. RecoveryDraftStore was unchanged from v1.0.0
    ' until #361 added UnsavedLibrary.
    Public NotInheritable Class V100RecoveryDraft
        Public Property ManuscriptId As Guid
        Public Property WrittenAtUtc As DateTime
        Public Property Reason As String = String.Empty
        Public Property Manuscript As Manuscript
    End Class


    Private Shared Function V100Options() As JsonSerializerOptions
        Dim options As New JsonSerializerOptions With {
            .WriteIndented = True,
            .IgnoreReadOnlyProperties = True,
            .PropertyNameCaseInsensitive = True
        }
        options.Converters.Add(New JsonStringEnumConverter())
        Return options
    End Function


    Private ReadOnly Property DraftPath As String
        Get
            Return Path.Combine(_dataDirectory, "recovery", "manuscript-page-draft.json")
        End Get
    End Property


    Private Shared Function Sample(title As String) As Manuscript
        Return New Manuscript With {
            .Title = title,
            .Location = ManuscriptLocation.Pipeline,
            .CurrentStage = PaperStage.Draft,
            .TargetJournal = "A fictional journal"
        }
    End Function

End Class
