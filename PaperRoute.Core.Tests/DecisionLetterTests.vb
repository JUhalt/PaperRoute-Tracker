Imports System
Imports System.IO
Imports System.Linq
Imports System.Text.Json
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' What Add from Letter (#84) adds to a decision once the researcher accepts:
' every comment or none, each with where it came from. What is asked of the
' assistant and how its answer is read is in AssistantCoreTests.
<TestClass>
Public Class DecisionLetterTests

    <TestMethod>
    Public Sub AddItemsAddsEveryCommentOrNone()
        Dim submission As New JournalSubmission With {.JournalName = "Fictional Journal of Psychology"}
        Dim decision As New EditorialDecisionEvent With {.Decision = EditorialDecision.MajorRevision}
        submission.Decisions.Add(decision)
        ReviewerResponseService.AddItem(submission, New ReviewerResponseItem With {.DecisionId = decision.Id, .RevisionRoundNumber = 1, .ReviewerLabel = "Editor", .CommentText = "Shorten the abstract."})
        Dim before As String = JsonSerializer.Serialize(submission)

        Dim valid As New ReviewerResponseItem With {.DecisionId = decision.Id, .RevisionRoundNumber = 1, .ReviewerLabel = "Reviewer 1", .CommentText = "Clarify the sample."}
        Dim noLabel As New ReviewerResponseItem With {.DecisionId = decision.Id, .RevisionRoundNumber = 1, .ReviewerLabel = " ", .CommentText = "No reviewer."}
        Dim elsewhere As New ReviewerResponseItem With {.DecisionId = Guid.NewGuid(), .RevisionRoundNumber = 1, .ReviewerLabel = "Reviewer 2", .CommentText = "Another decision."}
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() ReviewerResponseService.AddItems(submission, {valid, noLabel}))
        Assert.ThrowsExactly(Of InvalidDataException)(Sub() ReviewerResponseService.AddItems(submission, {valid, elsewhere}))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() ReviewerResponseService.AddItems(submission, {valid, Nothing}))
        Assert.ThrowsExactly(Of ArgumentNullException)(Sub() ReviewerResponseService.AddItems(submission, Nothing))
        Assert.AreEqual(before, JsonSerializer.Serialize(submission), "A failure adds none.")

        Dim second As New ReviewerResponseItem With {.DecisionId = decision.Id, .RevisionRoundNumber = 1, .ReviewerLabel = "Reviewer 2", .CommentText = "Discuss experience.",
                                                     .CommentSuggestion = New AssistantSuggestion With {.Feature = AssistantService.DecisionLetterFeature, .SourceText = "Discuss experience."}}
        Dim added As IReadOnlyList(Of ReviewerResponseItem) = ReviewerResponseService.AddItems(submission, {valid, second})
        Assert.AreEqual(2, added.Count)
        CollectionAssert.AreEqual({"Editor", "Reviewer 1", "Reviewer 2"}, submission.ReviewerResponses.Select(Function(item) item.ReviewerLabel).ToList(), "Appended in order.")
        Assert.AreSame(added(0), submission.ReviewerResponses(1))
        Assert.AreNotEqual(valid.Id, added(0).Id, "Each gets a new identifier.")
        Assert.AreNotEqual(added(0).Id, added(1).Id)
        Assert.IsNull(added(1).LastModifiedAtUtc)
        Assert.IsTrue(added(1).CreatedAtUtc > DateTime.UtcNow.AddMinutes(-1))
        Assert.AreNotSame(second.CommentSuggestion, added(1).CommentSuggestion, "Copied, not shared.")
        Assert.AreEqual("Discuss experience.", added(1).CommentSuggestion.SourceText)
        Assert.AreEqual(0, ReviewerResponseService.AddItems(submission, Array.Empty(Of ReviewerResponseItem)()).Count)
        Assert.AreEqual(3, submission.ReviewerResponses.Count)
    End Sub

End Class
