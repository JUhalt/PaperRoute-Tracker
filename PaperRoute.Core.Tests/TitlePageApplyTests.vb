Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

<TestClass>
<DoNotParallelize>
Public Class TitlePageApplyTests

    ' All names and institutions are fictional.
    Private Shared ReadOnly TitlePage As String = String.Join(vbLf, {
        "A preregistered replication of anchoring effects in clinical risk estimates",
        "",
        "Dana Whitfield1, Rui Okafor1,2*, and Lena Marsh2",
        "",
        "1 Department of Psychology, Blue Mountain University",
        "2 School of Nursing, Cascade State University",
        "",
        "Abstract",
        "Anchoring is among the most replicated effects in judgment research.",
        "",
        "Keywords: anchoring; clinical judgment; replication"
    })

    Private Const Psychology As String = "Department of Psychology, Blue Mountain University"
    Private Const Nursing As String = "School of Nursing, Cascade State University"


    <TestMethod>
    Public Sub Apply_ReusesMatchingLibraryRecordsAndCreatesOnlyNewOnes()

        Dim library As AuthorLibraryData = CreateLibrary()
        Dim existingAuthor As AuthorRecord = library.Authors.Single()
        Dim existingAffiliation As AffiliationRecord = library.Affiliations.Single()
        Dim manuscript As New Manuscript With {.Title = "Synthetic manuscript"}

        Dim result As TitlePageApplyResult =
            TitlePageApplyService.Apply(TitlePageParserService.Parse(TitlePage), manuscript, library)

        Assert.AreEqual(1, result.AuthorsMatched)
        Assert.AreEqual(2, result.AuthorsCreated)
        Assert.AreEqual(1, result.AffiliationsCreated)
        Assert.IsTrue(result.LibraryChanged)
        Assert.AreEqual(3, library.Authors.Count)
        Assert.AreEqual(2, library.Affiliations.Count)

        Dim names As List(Of String) =
            manuscript.Authors.
                Select(Function(link) library.Authors.Single(Function(author) author.Id = link.AuthorId).FamilyName).
                ToList()
        CollectionAssert.AreEqual({"Whitfield", "Okafor", "Marsh"}, names)
        Assert.AreEqual(existingAuthor.Id, manuscript.Authors(0).AuthorId)

        Dim nursingRecord As AffiliationRecord = library.Affiliations.Single(Function(item) item.Institution = Nursing)
        CollectionAssert.AreEqual({existingAffiliation.Id}, manuscript.Authors(0).AffiliationIds)
        CollectionAssert.AreEqual({existingAffiliation.Id, nursingRecord.Id}, manuscript.Authors(1).AffiliationIds)
        CollectionAssert.AreEqual({nursingRecord.Id}, manuscript.Authors(2).AffiliationIds)

        CollectionAssert.AreEqual({False, True, False}, manuscript.Authors.Select(Function(link) link.IsCorrespondingAuthor).ToList())
        Assert.AreEqual("Anchoring is among the most replicated effects in judgment research.", manuscript.Metadata.AbstractText)
        CollectionAssert.AreEqual({"anchoring", "clinical judgment", "replication"}, manuscript.Metadata.Keywords)

    End Sub

    <TestMethod>
    Public Sub Apply_FillsOnlyEmptyMetadataAndLinksEachAuthorOnce()

        Dim library As New AuthorLibraryData()
        Dim manuscript As New Manuscript With {.Title = "Synthetic manuscript"}
        manuscript.Metadata.AbstractText = "Existing abstract."
        manuscript.Metadata.Keywords.Add("Anchoring")

        Dim proposal As TitlePageParseResult = TitlePageParserService.Parse(TitlePage)
        proposal.Authors.Add(proposal.Authors(0))

        TitlePageApplyService.Apply(proposal, manuscript, library)

        Assert.AreEqual("Existing abstract.", manuscript.Metadata.AbstractText)
        CollectionAssert.AreEqual({"Anchoring", "clinical judgment", "replication"}, manuscript.Metadata.Keywords)
        Assert.AreEqual(3, manuscript.Authors.Count)

    End Sub

    <TestMethod>
    Public Sub Apply_WithEverythingAlreadyInTheLibrary_LeavesItUnchanged()

        Dim library As New AuthorLibraryData()
        TitlePageApplyService.Apply(TitlePageParserService.Parse(TitlePage), New Manuscript(), library)

        Dim result As TitlePageApplyResult =
            TitlePageApplyService.Apply(TitlePageParserService.Parse(TitlePage), New Manuscript(), library)

        Assert.AreEqual(3, result.AuthorsMatched)
        Assert.IsFalse(result.LibraryChanged)
        Assert.AreEqual(3, library.Authors.Count)
        Assert.AreEqual(2, library.Affiliations.Count)

    End Sub

    Private Shared Function CreateLibrary() As AuthorLibraryData

        Dim library As New AuthorLibraryData()
        library.Authors.Add(New AuthorRecord With {.GivenName = "Dana", .FamilyName = "Whitfield"})
        library.Affiliations.Add(New AffiliationRecord With {.Institution = Psychology})
        Return library

    End Function

End Class
