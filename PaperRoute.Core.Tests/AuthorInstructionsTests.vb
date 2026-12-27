Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' Read Author Instructions (#95): the assistant proposes checklist
' requirements from a fictional journal's instructions for authors, which the
' researcher pastes, and each is checked against the text. The window's part,
' that nothing changes until the researcher accepts, is
' AuthorInstructionsStageTests, in PaperRoute.Desktop.Tests.
<TestClass>
<DoNotParallelize>
Public Class AuthorInstructionsTests

    Friend Const Instructions As String =
        "Preparing your manuscript" & vbCrLf & vbCrLf &
        "Research articles should not exceed 8,000 words, including references. Brief reports are limited to 3,000 words." & vbCrLf &
        "Each manuscript must include a structured abstract of no more than 250 words." & vbCrLf &
        "Provide up to six keywords." & vbCrLf &
        "Remove all identifying information from the manuscript file, which is reviewed double-anonymously." & vbCrLf &
        "A data availability statement is required for all articles." & vbCrLf &
        "Authors are encouraged to follow the relevant reporting guideline, such as CONSORT or PRISMA." & vbCrLf &
        "Figures must be uploaded as separate TIFF or EPS files at 300 dpi or higher."

    ' Found and checked; found and checked, for every type; a number that
    ' isn't in its sentence; already in the checklist; found; optional; not
    ' in the text; a duplicate; no title; a category the checklist doesn't use.
    Friend Const InstructionsAnswer As String =
        "{""requirements"":[" &
        "{""title"":""Main text of at most 8,000 words"",""category"":""Manuscript"",""required"":true,""applies_to"":""Research articles"",""quote"":""Research articles should not exceed 8,000 words, including references.""}," &
        "{""title"":""Structured abstract of at most 250 words"",""category"":""manuscript"",""required"":true,""applies_to"":""All article types"",""quote"":""Each manuscript must include a structured abstract of no more than 250 words.""}," &
        "{""title"":""Up to 5 keywords"",""category"":""Manuscript"",""required"":true,""applies_to"":"""",""quote"":""Provide up to six keywords.""}," &
        "{""title"":""Anonymized manuscript file"",""category"":""peer review"",""required"":true,""applies_to"":"""",""quote"":""Remove all identifying information from the manuscript file, which is reviewed double-anonymously.""}," &
        "{""title"":""Data availability statement"",""category"":""Compliance"",""required"":true,""applies_to"":"""",""quote"":""A data availability statement is required for all articles.""}," &
        "{""title"":""Follow a reporting guideline"",""category"":""Compliance"",""required"":false,""applies_to"":"""",""quote"":""Authors are encouraged to follow the relevant reporting guideline, such as CONSORT or PRISMA.""}," &
        "{""title"":""One-page cover letter"",""category"":""Editorial"",""required"":true,""applies_to"":"""",""quote"":""Include a one-page cover letter addressed to the editor.""}," &
        "{""title"":""Data  Availability statement"",""category"":""Compliance"",""required"":true,""applies_to"":"""",""quote"":""A data availability statement is required for all articles.""}," &
        "{""title"":"""",""category"":""Files"",""required"":true,""applies_to"":"""",""quote"":""Figures must be uploaded.""}," &
        "{""title"":""Figures as separate TIFF or EPS files"",""category"":""Artwork"",""required"":true,""applies_to"":"""",""quote"":""Figures must be uploaded as separate TIFF or EPS files at 300 dpi or higher.""}" &
        "]}"

    Private _directory As String

    <TestInitialize>
    Public Sub Setup()
        Reset()
        _directory = CoreTestSupport.CreateTemporaryRoot()
        Dim keys As New ProtectedKeyStore(Path.Combine(_directory, "keys"))
        OnlineAccess.KeyStoreFactory = Function() keys
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        Reset()
        CoreTestSupport.DeleteTemporaryRoot(_directory)
    End Sub

    Private Shared Sub Reset()
        OnlineAccess.ResetForTests()
        AssistantService.ProviderFactory = Nothing
    End Sub

    Private Shared Function Reply(Optional text As String = InstructionsAnswer, Optional truncated As Boolean = False) As AssistantReply
        Return New AssistantReply With {.Text = text, .ProviderName = "Claude", .Model = "claude-opus-5-5", .Truncated = truncated}
    End Function

    ' ---------------------------------------------------------------
    ' What is sent, and how the answer is checked
    ' ---------------------------------------------------------------

    <TestMethod>
    Public Sub OnlyThePastedTextAndArticleTypeAreSent()
        Dim categories As List(Of String) = AssistantService.CategoriesFor({"Peer review", " peer   review ", "manuscript", "", Nothing})
        CollectionAssert.AreEqual({"Manuscript", "Editorial", "Compliance", "Files", "Figures", "Peer review"}, categories, "The standard categories, then the checklist's own, once each.")

        Dim plain As AssistantRequest = AssistantService.BuildAuthorInstructionsRequest("  " & Instructions & "  ", "  ")
        Assert.AreEqual(AssistantService.AuthorInstructionsFeature, plain.Feature)
        Assert.AreEqual(Instructions, plain.Content, "Only the text.")
        Assert.IsNotNull(plain.Schema, "The answer's format is fixed.")
        Assert.AreEqual(8000, plain.MaxTokens)
        StringAssert.Contains(plain.Instructions, "- category: one of Manuscript, Editorial, Compliance, Files, Figures.")
        Assert.IsFalse(plain.Instructions.Contains("Peer review"), "Not even the checklist's own category names are sent.")
        StringAssert.Contains(plain.Instructions, "copied exactly from the text")
        Assert.AreEqual("Read Author Instructions", AssistantService.FeatureName(AssistantService.AuthorInstructionsFeature))

        Dim typed As AssistantRequest = AssistantService.BuildAuthorInstructionsRequest(Instructions, "  Brief   report ")
        Assert.AreEqual("Article type: Brief report" & vbLf & vbLf & Instructions, typed.Content)
        Dim shown As String = AssistantService.WhatIsSent(typed)
        StringAssert.Contains(shown, "Article type: Brief report")
        StringAssert.Contains(shown, "Figures must be uploaded as separate TIFF or EPS files at 300 dpi or higher.")
        StringAssert.Contains(shown, "PaperRoute also asks for the answer in a fixed format (JSON)")
    End Sub

    <TestMethod>
    Public Sub EachRequirementIsCheckedAgainstTheText()
        Dim categories As List(Of String) = AssistantService.CategoriesFor({"Peer review"})
        Dim found As AuthorInstructionsProposal = AssistantService.ReadAuthorInstructionsReply(Reply(), Instructions, categories)
        Assert.AreEqual("Claude", found.ProviderName)
        Assert.AreEqual("claude-opus-5-5", found.Model)
        Assert.IsFalse(found.Truncated)

        Dim requirements As List(Of RequirementCandidate) = found.Requirements
        CollectionAssert.AreEqual(
            {"Main text of at most 8,000 words", "Structured abstract of at most 250 words", "Up to 5 keywords", "Anonymized manuscript file",
             "Data availability statement", "Follow a reporting guideline", "One-page cover letter", "Figures as separate TIFF or EPS files"},
            requirements.Select(Function(item) item.Title).ToList(), "A duplicate and a requirement without a title are left out.")
        CollectionAssert.AreEqual({"Manuscript", "Manuscript", "Manuscript", "Peer review", "Compliance", "Compliance", "Editorial", ""},
                                  requirements.Select(Function(item) item.Category).ToList(), "Only the checklist's categories, in their own spelling.")
        CollectionAssert.AreEqual({True, True, True, True, True, False, True, True}, requirements.Select(Function(item) item.IsRequired).ToList())
        CollectionAssert.AreEqual({"Research articles", "", "", "", "", "", "", ""}, requirements.Select(Function(item) item.AppliesTo).ToList(), "For every type, said plainly.")
        CollectionAssert.AreEqual({True, True, True, True, True, True, False, True}, requirements.Select(Function(item) item.Found).ToList())
        CollectionAssert.AreEqual({True, True, False, True, True, True, True, True}, requirements.Select(Function(item) item.NumbersMatch).ToList(), "Six isn't 5.")

        ' Each found quote is the sentence the assistant quoted, and its place
        ' in the text is that sentence's place.
        Dim quoted As String() = {
            "Research articles should not exceed 8,000 words, including references.",
            "Each manuscript must include a structured abstract of no more than 250 words.",
            "Provide up to six keywords.",
            "Remove all identifying information from the manuscript file, which is reviewed double-anonymously.",
            "A data availability statement is required for all articles.",
            "Authors are encouraged to follow the relevant reporting guideline, such as CONSORT or PRISMA.",
            Nothing,
            "Figures must be uploaded as separate TIFF or EPS files at 300 dpi or higher."
        }
        For index As Integer = 0 To quoted.Length - 1
            If quoted(index) Is Nothing Then Continue For
            Assert.AreEqual(quoted(index), requirements(index).Quote)
            Assert.AreEqual(Instructions.IndexOf(quoted(index), StringComparison.Ordinal), requirements(index).SourceStart, quoted(index))
            Assert.AreEqual(quoted(index).Length, requirements(index).SourceLength, quoted(index))
        Next
        Dim invented As RequirementCandidate = requirements(6)
        Assert.AreEqual(-1, invented.SourceStart)
        Assert.AreEqual("Include a one-page cover letter addressed to the editor.", invented.Quote, "Shown, never recorded.")

        Assert.AreEqual("Research articles should not exceed 8,000 words, including references." & Environment.NewLine & "Applies to: Research articles.",
                        AssistantService.RequirementDescription(requirements(0)))
        Assert.AreEqual("Each manuscript must include a structured abstract of no more than 250 words.", AssistantService.RequirementDescription(requirements(1)))
        Assert.AreEqual(String.Empty, AssistantService.RequirementDescription(invented), "Nothing unverified is kept as the journal's words.")
        Assert.AreEqual(String.Empty, AssistantService.RequirementDescription(Nothing))

        ' A quote found with different spacing, quote marks, or dashes is
        ' still the text's own words.
        Dim curly As String = "Figures must be uploaded as separate " & ChrW(&H201C) & "TIFF" & ChrW(&H201D) & " files " & ChrW(&H2014) & " at 300 dpi."
        Dim straight As AuthorInstructionsProposal = AssistantService.ReadAuthorInstructionsReply(
            Reply("{""requirements"":[{""title"":""Figures at 300 dpi"",""category"":""Figures"",""required"":true,""applies_to"":""every type"",""quote"":""figures must be uploaded as   separate \""TIFF\"" files - at 300 dpi.""}]}"),
            curly, Nothing)
        Dim figure As RequirementCandidate = straight.Requirements.Single()
        Assert.IsTrue(figure.Found)
        Assert.AreEqual(curly, figure.Quote)
        Assert.AreEqual(String.Empty, figure.AppliesTo)
        Assert.AreEqual("Figures", figure.Category, "The standard categories without a checklist.")

        ' Text pasted from a table keeps its tabs; a quote of the row with
        ' spaces is still found, and its numbers checked.
        Dim table As String = "Article type" & vbTab & "Words" & vbTab & "Abstract" & vbCrLf &
                              "Research article" & vbTab & "8,000" & vbTab & "250" & vbCrLf &
                              "Brief report" & vbTab & "3,000" & vbTab & "150"
        Dim fromTable As AuthorInstructionsProposal = AssistantService.ReadAuthorInstructionsReply(
            Reply("{""requirements"":[" &
                  "{""title"":""Brief report of at most 3,000 words"",""category"":""Manuscript"",""required"":true,""applies_to"":""Brief report"",""quote"":""Brief report 3,000 150""}," &
                  "{""title"":""Brief report abstract of at most 200 words"",""category"":""Manuscript"",""required"":true,""applies_to"":""Brief report"",""quote"":""Brief report 3,000 150""}]}"),
            table, Nothing)
        Dim row As RequirementCandidate = fromTable.Requirements(0)
        Assert.IsTrue(row.Found)
        Assert.AreEqual("Brief report" & vbTab & "3,000" & vbTab & "150", row.Quote)
        Assert.IsTrue(row.NumbersMatch)
        Assert.IsTrue(fromTable.Requirements(1).Found)
        Assert.IsFalse(fromTable.Requirements(1).NumbersMatch, "200 isn't in the row.")
    End Sub

    <TestMethod>
    Public Sub NumbersAreReadAsTheTextWritesThem()
        Assert.IsTrue(AssistantService.NumbersAppearIn("At most 8000 words", "no more than 8,000 words"))
        Assert.IsTrue(AssistantService.NumbersAppearIn("At most 8,000 words", "no more than 8 000 words"))
        Assert.IsTrue(AssistantService.NumbersAppearIn("At most 8000 words", "no more than 8" & ChrW(&HA0) & "000 words"))
        Assert.IsTrue(AssistantService.NumbersAppearIn("At most 8000 words", "no more than 8" & ChrW(&H202F) & "000 words"))
        Assert.IsTrue(AssistantService.NumbersAppearIn("Line spacing of 1.5", "Use 1.5 line spacing."))
        Assert.IsTrue(AssistantService.NumbersAppearIn("A title page", "Include a title page."), "No numbers, nothing to differ.")
        Assert.IsFalse(AssistantService.NumbersAppearIn("At most 800 words", "no more than 8,000 words"))
        Assert.IsFalse(AssistantService.NumbersAppearIn("Line spacing of 2", "Use 1.5 line spacing."))
        Assert.IsFalse(AssistantService.NumbersAppearIn("Up to 5 keywords", "Provide up to six keywords."))
        Assert.IsFalse(AssistantService.NumbersAppearIn("At most 250 words and 6 keywords", "An abstract of at most 250 words."), "Every number counts.")

        ' Numbers written as words count too.
        Assert.IsTrue(AssistantService.NumbersAppearIn("Up to 6 keywords", "Provide up to six keywords."))
        Assert.IsTrue(AssistantService.NumbersAppearIn("Up to Six keywords", "Provide up to six keywords."))
        Assert.IsFalse(AssistantService.NumbersAppearIn("Up to eight keywords", "Provide up to six keywords."), "A wrong word is caught.")
        Assert.IsTrue(AssistantService.NumbersAppearIn("At most 25 references", "List no more than twenty-five references."))
        Assert.IsFalse(AssistantService.NumbersAppearIn("At most 20 references", "List no more than twenty-five references."))
        Assert.IsTrue(AssistantService.NumbersAppearIn("Someone's ORCID iD", "Give the corresponding author's ORCID iD."), "Only whole words.")

        ' A thin-space thousands separator, and a table row pasted with spaces.
        Assert.IsTrue(AssistantService.NumbersAppearIn("At most 8000 words", "no more than 8" & ChrW(&H2009) & "000 words"))
        Assert.IsTrue(AssistantService.NumbersAppearIn("Brief report of at most 3,000 words", "Brief report 3,000 150"))
        Assert.IsTrue(AssistantService.NumbersAppearIn("Brief report abstract of at most 150 words", "Brief report 3,000 150"))
        Assert.IsFalse(AssistantService.NumbersAppearIn("Brief report of at most 3,000 words", "Brief report 2,000 150"))

        Assert.IsTrue(AssistantService.SameRequirement("Data availability statement", "  data  AVAILABILITY statement "))
        Assert.IsTrue(AssistantService.SameRequirement("Author" & ChrW(&H2019) & "s contributions " & ChrW(&H2013) & " CRediT", "Author's contributions - CRediT"))
        Assert.IsFalse(AssistantService.SameRequirement("Data availability statement", "Data availability"))
    End Sub

    <TestMethod>
    Public Sub AnAnswerCutShortSaysSo()
        Dim cutShort As AuthorInstructionsProposal = AssistantService.ReadAuthorInstructionsReply(Reply(truncated:=True), Instructions, Nothing)
        Assert.IsTrue(cutShort.Truncated, "Finished JSON, but the list may be missing requirements.")

        Dim broken As AssistantException = Assert.ThrowsExactly(Of AssistantException)(
            Sub() AssistantService.ReadAuthorInstructionsReply(Reply(InstructionsAnswer.Substring(0, 300), truncated:=True), Instructions, Nothing))
        Assert.AreEqual("The answer was cut short before it finished. Paste the instructions in parts, such as one section at a time. Nothing was changed.", broken.Message)

        Dim wrong As AssistantException = Assert.ThrowsExactly(Of AssistantException)(
            Sub() AssistantService.ReadAuthorInstructionsReply(Reply("I can't help with that."), Instructions, Nothing))
        Assert.AreEqual("The answer wasn't in the expected format. Nothing was changed.", wrong.Message)

        Dim empty As AuthorInstructionsProposal = AssistantService.ReadAuthorInstructionsReply(Reply("{""requirements"":[]}"), Instructions, Nothing)
        Assert.AreEqual(0, empty.Requirements.Count)
    End Sub

End Class
