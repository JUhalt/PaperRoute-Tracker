using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.Desktop.Tests.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// The ORCID public-profile import as a stage (#430, build 15, LIBORCID;
// build 7's design ST16; target map row 68), beside today's window
// (OrcidLookupForm.vb) and today's apply (AuthorLibraryForm.vb:673-865): the
// words, the iD's check, what is sent, the lookup and each way it can end,
// the choices in today's order with today's first checks, Select All and
// Select None on the works alone, and Apply Selected with everything it can
// end in. The lookups are FakeOrcid's; the machine is the app's, on the
// test's interface thread; nothing is written (MemorySession).
[TestClass]
public sealed class OrcidImportStageTests
{
    private const string Jordan = "Jordan Sample";
    private const string Avery = "Avery Example";

    [TestMethod]
    public void ThePanelKeepsTodaysWords()
    {
        var flow = new Flow();
        Assert.AreEqual("ORCID Public Profile", flow.Machine.Texts.Title);
        Assert.AreEqual(
            "Import public ORCID metadata for Jordan Sample. PaperRoute reads ORCID public data only. "
            + "A successful lookup checks that the iD exists; it does not authenticate ownership and never writes back to ORCID.",
            flow.Machine.Lead);
        Assert.AreEqual("ORCID iD", flow.Adapter.Input.Label);
        Assert.AreEqual("Look Up", flow.Machine.RunLabel);
        Assert.AreEqual("Cancel", flow.Machine.CloseLabel);
        Assert.AreEqual(OnlineServiceCatalog.OrcidImport, flow.Adapter.ServiceId);
        Assert.IsFalse(flow.Adapter.HasDefaultButton, "Today's window has no default button.");
        Assert.AreEqual(StopKind.Discard, flow.Adapter.Stop);
        Assert.IsNull(flow.Adapter.AssistantFeature);
    }

    // The box starts with the author's iD (OrcidLookupForm.vb:139); with one,
    // Look Up is on at once, and nothing is asked before it is pressed.
    [TestMethod]
    public void TheBoxStartsWithTheAuthorsId()
    {
        var known = new Flow(Avery);
        Assert.AreEqual(FakeOrcid.Id, known.Adapter.Input.Orcid);
        Assert.IsTrue(known.Machine.RunCommand.CanExecute(null));
        Assert.IsEmpty(known.Machine.InputProblems);
        Assert.IsEmpty(known.Orcid.Asked, "ORCID was asked before the lookup was started.");

        var blank = new Flow();
        Assert.AreEqual(string.Empty, blank.Adapter.Input.Orcid);
        Assert.IsFalse(blank.Machine.RunCommand.CanExecute(null));
    }

    // Today's "Enter a valid ORCID iD..." (OrcidLookupForm.vb:387), under the
    // box instead of in a message box; nothing is sent for it.
    [TestMethod]
    [DataRow("", DisplayName = "No iD")]
    [DataRow("not an id", DisplayName = "Words")]
    [DataRow("0000-0002-1825-0098", DisplayName = "A wrong checksum")]
    [DataRow("0000-0002-1825", DisplayName = "Too short")]
    public void AnIdThatIsNotOneIsSaidUnderItsBoxAndNothingIsSent(string typed)
    {
        var flow = new Flow();
        flow.Ui.Do(() => flow.Adapter.Input.Orcid = typed);

        Assert.AreEqual("Enter a valid ORCID iD, such as 0000-0002-1825-0097.", flow.Machine.InputProblems.Single().Message);
        Assert.AreEqual("ORCID iD", flow.Machine.InputProblems.Single().Field);
        Assert.AreEqual("Enter a valid ORCID iD, such as 0000-0002-1825-0097.", flow.Adapter.Input.Problem);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
        Assert.AreEqual("Nothing: the ORCID iD is not a valid one.", flow.Machine.WhatIsSent);
        flow.Press(flow.Machine.RunCommand);
        Assert.AreEqual(StageStep.Input, flow.Machine.Step);
        Assert.IsEmpty(flow.Orcid.Asked, "A lookup was sent for an iD that is not one.");
    }

    // What the person reads before the start: to whom, exactly which iD, and
    // that nothing else goes with it. The lookup asks once, for the iD as
    // ORCID writes it, off the interface thread, and saves nothing.
    [TestMethod]
    public void WhatWillBeSentIsTheIdAndNothingElse()
    {
        var flow = new Flow();
        flow.Ui.Do(() => flow.Adapter.Input.Orcid = "  https://orcid.org/" + FakeOrcid.Id + " ");
        Assert.AreEqual(
            "To ORCID (orcid.org): this ORCID iD, 0000-0002-1825-0097. With it goes PaperRoute's name, version, and web address. Nothing else from your library is sent.",
            flow.Machine.WhatIsSent);
        Assert.IsEmpty(flow.Orcid.Asked, "ORCID was asked before the lookup was started.");

        var said = new List<string>();
        flow.Machine.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageViewModel.StatusLine))
            {
                said.Add(flow.Machine.StatusLine);
            }
        };
        flow.RunToReview();

        CollectionAssert.AreEqual(new[] { FakeOrcid.Id }, flow.Orcid.Asked.ToArray(), "Not the one iD, once, as ORCID writes it.");
        Assert.IsTrue(flow.Orcid.Threads.All(at => at.Thread != Environment.CurrentManagedThreadId && at.Context is not InterfaceThread), "The lookup ran on the interface thread.");
        CollectionAssert.Contains(said, "Reading the public ORCID record...");
        Assert.AreEqual(0, flow.Session.SavesAsked + flow.Session.AuthorLibrarySavesAsked + flow.Session.ImportsAsked.Count, "The lookup saved something.");
        Assert.AreEqual(FakeOrcid.Id, flow.Adapter.Input.Orcid, "The box does not show the iD as ORCID gave it.");
    }

    // Today's Profile and Works tabs as two headed groups (PopulatePreview,
    // OrcidLookupForm.vb:464-570): the choices in today's order and words,
    // checked as today (a name only for an author with none, the credit name
    // only for an author without a display override, affiliations and works
    // never), the works newest first, then by title.
    [TestMethod]
    public void TheReviewOffersTodaysChoicesInTodaysOrder()
    {
        var flow = new Flow();
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;

        CollectionAssert.AreEqual(
            new[]
            {
                "Apply public name: Avery Example",
                "Apply credit/display name: A. Q. Example",
                "Add public employment affiliations to reusable library (2)",
                "2024 — A Newer Article  [10.1234/newer]",
                "2019 — An Older Article",
                "n.d. — A Working Paper",
            },
            rows.Select(row => row.Text).ToArray());
        CollectionAssert.AreEqual(new[] { "Profile", "", "", "Works", "", "" }, rows.Select(row => row.GroupHeading).ToArray());
        CollectionAssert.AreEqual(new[] { false, true, false, false, false, false }, rows.Select(row => row.IsChecked).ToArray(),
            "Jordan has a name and no display override: only the credit name starts checked.");
        Assert.IsTrue(rows.All(row => row.CanUse));
        Assert.AreEqual(
            "Public ORCID record found. Review each proposed change before applying it. This is a registry existence check, not record-holder authentication.",
            flow.Machine.Lead);
        Assert.AreEqual("Apply Selected", flow.Machine.ApplyLabel);
        Assert.AreEqual("Open Profile", flow.Machine.Review.Actions.Single().Label);
        Assert.AreEqual("Select All", flow.Adapter.Select!.AllLabel);
        Assert.AreEqual("Select None", flow.Adapter.Select.NoneLabel);

        var part = (OrcidReviewPart)flow.Machine.Review.ExtraPart!;
        Assert.AreEqual(
            string.Join(Environment.NewLine,
                "ORCID iD: 0000-0002-1825-0097",
                "Public name: Avery Example",
                "Credit name: A. Q. Example",
                "Public keywords: 2",
                "Public researcher URLs: 1",
                "Public employment affiliations: 2",
                "Candidate works: 3"),
            part.Details);
        Assert.IsTrue(part.HasWorks);
        Assert.IsTrue(part.ImportDatedAsPublished, "Today the box starts checked.");
        Assert.AreEqual("Import selected works with a publication date as Published", part.ImportAsPublishedText);
        Assert.AreEqual(
            "Check works to create as new PaperRoute manuscripts. You control whether dated works enter the Published shelf; undated works always enter as Idea.",
            part.WorksNote);
    }

    // What ORCID does not show cannot be chosen and says so in today's words
    // (:476-520); Apply Selected is on all the same, as today (:419-420).
    [TestMethod]
    public void WhatIsNotPublicCannotBeChosenAndSaysSo()
    {
        var flow = new Flow(Avery);
        flow.Author.OrcidLastCheckedUtc = new DateTime(2026, 3, 4, 5, 6, 0, DateTimeKind.Utc);
        flow.Orcid.Gives(new OrcidProfileSuggestion { Orcid = FakeOrcid.Id });
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;

        CollectionAssert.AreEqual(
            new[] { "Apply public name", "Apply credit/display name", "Add public employment affiliations to reusable library (0)" },
            rows.Select(row => row.Text).ToArray());
        CollectionAssert.AreEqual(
            new[] { "Public name is not available", "Public credit name is not available", "Public employment affiliations: 0" },
            rows.Select(row => row.Note).ToArray());
        Assert.IsTrue(rows.All(row => !row.CanUse && !row.IsChecked));
        var part = (OrcidReviewPart)flow.Machine.Review.ExtraPart!;
        Assert.Contains("Public name: (not public)", part.Details);
        Assert.Contains("Credit name: (not public)", part.Details);
        Assert.Contains("PaperRoute last checked this author's ORCID record: " + flow.Author.OrcidLastCheckedUtc.Value.ToLocalTime().ToString("g"), part.Details);
        Assert.IsFalse(part.HasWorks, "The works' note and option show with no work to import.");

        flow.Press(flow.Machine.SelectAllCommand);
        Assert.IsTrue(rows.All(row => !row.IsChecked), "Select All checked a choice that cannot be used.");
        Assert.IsTrue(flow.Machine.ApplyCommand.CanExecute(null), "Apply Selected is off with nothing to check: the iD could not be kept.");
    }

    // An author with no name starts with the public name checked, and one
    // with a display override starts without the credit name (:478-480, 497-498).
    [TestMethod]
    public void AnAuthorWithoutANameStartsWithThePublicNameChecked()
    {
        var flow = new Flow(Jordan, author =>
        {
            author.GivenName = string.Empty;
            author.FamilyName = " ";
            author.DisplayNameOverride = "Dr. Sample";
        });
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        CollectionAssert.AreEqual(new[] { true, false, false }, flow.Machine.Review!.Rows.Take(3).Select(row => row.IsChecked).ToArray());
    }

    // Select All and Select None stood on the Works tab and set the works
    // alone (SetAllWorkChecks, :344-356).
    [TestMethod]
    public void SelectAllAndSelectNoneSetTheWorksAlone()
    {
        var flow = new Flow();
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;

        flow.Press(flow.Machine.SelectAllCommand);
        CollectionAssert.AreEqual(new[] { false, true, false, true, true, true }, rows.Select(row => row.IsChecked).ToArray(), "Select All did not check exactly the works.");
        flow.Ui.Do(() => rows[0].IsChecked = true);
        flow.Press(flow.Machine.SelectNoneCommand);
        CollectionAssert.AreEqual(new[] { true, true, false, false, false, false }, rows.Select(row => row.IsChecked).ToArray(), "Select None cleared a Profile choice.");
    }

    // Apply Selected with nothing checked keeps the iD that was looked up and
    // when, as today (OrcidApplyService.vb:49-56), and nothing else: values
    // not chosen stay as they were.
    [TestMethod]
    public void ApplyWithNothingCheckedKeepsOnlyTheId()
    {
        var flow = new Flow();
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        flow.Ui.Do(() => flow.Machine.Review!.Rows[1].IsChecked = false);
        int places = flow.Library.Affiliations.Count;
        string papers = JsonSerializer.Serialize(flow.Session.Library);
        flow.Apply();

        Assert.AreEqual("ORCID changes applied. Affiliations added: 0. Works imported as Idea manuscripts: 0.", flow.Closed?.Notice);
        Assert.AreEqual(FakeOrcid.Id, flow.Author.Orcid);
        Assert.IsNotNull(flow.Author.OrcidLastCheckedUtc, "When the record was checked is not kept.");
        Assert.AreEqual(("Jordan", "Sample", string.Empty), (flow.Author.GivenName, flow.Author.FamilyName, flow.Author.DisplayNameOverride), "A value not chosen changed.");
        Assert.AreEqual(places, flow.Library.Affiliations.Count, "An affiliation not chosen was added.");
        Assert.AreEqual(papers, JsonSerializer.Serialize(flow.Session.Library), "A work not chosen was imported.");
        Assert.AreEqual(1, flow.Session.AuthorLibrarySavesAsked, "The author library was not saved exactly once.");
        Assert.IsEmpty(flow.Session.ImportsAsked, "The library was written with no work to add.");
    }

    // Everything chosen lands on the author, the library and the manuscripts,
    // and is saved: the works first, with the copy made before an import,
    // then the author library (AuthorLibraryForm.vb:713-737, 827-857).
    [TestMethod]
    public void TheChosenValuesLandOnTheAuthorAndAreSaved()
    {
        var flow = new Flow();
        flow.Session.ImportCopiesFolder = "the backups folder";
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;
        int places = flow.Library.Affiliations.Count;
        int papers = flow.Session.Library.Count;
        flow.Ui.Do(() =>
        {
            foreach (UseRow row in rows.Where(row => row.Text != "2019 — An Older Article"))
            {
                row.IsChecked = true;
            }
        });
        flow.Apply();

        Assert.AreEqual(
            "ORCID changes applied. Affiliations added: 2. Works imported as Idea manuscripts: 2. A copy of your library from before this import is in: the backups folder",
            flow.Closed?.Notice);
        Assert.AreEqual((FakeOrcid.Id, "Avery", "Example", "A. Q. Example"), (flow.Author.Orcid, flow.Author.GivenName, flow.Author.FamilyName, flow.Author.DisplayNameOverride));
        CollectionAssert.AreEqual(
            new[] { "Westbrook Institute", "Northfield College" },
            flow.Library.Affiliations.Skip(places).Select(place => place.Institution).ToArray());
        Assert.StartsWith("Imported from public ORCID record.", flow.Library.Affiliations[places].Notes);

        List<Manuscript> added = [.. flow.Session.Library.Skip(papers)];
        CollectionAssert.AreEquivalent(new[] { "A Newer Article", "A Working Paper" }, added.Select(paper => paper.Title).ToArray(), "Not exactly the works checked.");
        Manuscript dated = added.Single(paper => paper.Title == "A Newer Article");
        Assert.AreEqual((PaperStage.Published, ManuscriptLocation.Published), (dated.CurrentStage, dated.Location), "A dated work did not enter the Published shelf.");
        Assert.AreEqual(("10.1234/newer", "13", FakeOrcid.Id), (dated.Metadata.Doi, dated.Metadata.ExternalIdentifiers["orcid:work-put-code"], dated.Metadata.ExternalIdentifiers["orcid:source-author"]));
        Assert.AreEqual(flow.Author.Id, dated.Authors.Single().AuthorId);
        Manuscript undated = added.Single(paper => paper.Title == "A Working Paper");
        Assert.AreEqual((PaperStage.Idea, ManuscriptLocation.Pipeline), (undated.CurrentStage, undated.Location), "An undated work is not an Idea.");
        Assert.HasCount(2, flow.Session.ImportsAsked.Single().Manuscripts);
        Assert.AreEqual(1, flow.Session.AuthorLibrarySavesAsked);
        Assert.AreEqual(0, flow.Session.SavesAsked, "The works were saved a second time.");
    }

    // The box cleared: a dated work enters as an Idea too (:599-600).
    [TestMethod]
    public void ClearingTheBoxBringsDatedWorksInAsIdeas()
    {
        var flow = new Flow();
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        flow.Ui.Do(() =>
        {
            ((OrcidReviewPart)flow.Machine.Review!.ExtraPart!).ImportDatedAsPublished = false;
            flow.Machine.Review.Rows.Single(row => row.Text.Contains("A Newer Article", StringComparison.Ordinal)).IsChecked = true;
        });
        flow.Apply();

        Manuscript dated = flow.Session.Library.Single(paper => paper.Title == "A Newer Article");
        Assert.AreEqual((PaperStage.Idea, ManuscriptLocation.Pipeline), (dated.CurrentStage, dated.Location));
    }

    // A work the library already has is skipped and counted, in today's
    // words (:842-847).
    [TestMethod]
    public void AWorkAlreadyInTheLibraryIsSkippedAndCounted()
    {
        var flow = new Flow();
        flow.Session.Library.Add(Papers.Paper("a newer article"));
        int papers = flow.Session.Library.Count;
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        flow.Press(flow.Machine.SelectAllCommand);
        flow.Apply();

        Assert.AreEqual(
            "ORCID changes applied. Affiliations added: 0. Works imported as Idea manuscripts: 2. Duplicate works skipped: 1.",
            flow.Closed?.Notice);
        Assert.AreEqual(papers + 2, flow.Session.Library.Count);
    }

    // An iD ORCID does not have, a refusal, a slow answer and no network come
    // back to the input in the gate's words for what the lookup threw, the
    // iD kept, nothing changed. (The gate's own sentences for each are read
    // through the real gate in AuthorsOrcidViewModelTests.)
    [TestMethod]
    public void ALookupThatFailsReturnsToTheInputWithItsWords()
    {
        Exception[] failures =
        [
            new InvalidOperationException("ORCID did not find a public record for that iD."),
            new InvalidOperationException("ORCID is temporarily rate-limiting requests. Please wait a moment and try again."),
            new HttpRequestException("No such host is known."),
            new TaskCanceledException("The request timed out."),
        ];
        foreach (Exception failure in failures)
        {
            var flow = new Flow(Avery);
            string before = JsonSerializer.Serialize(flow.Library);
            flow.Orcid.Fails(failure);
            flow.Press(flow.Machine.RunCommand);
            flow.WaitFor(() => flow.Machine.Step == StageStep.Input && flow.Machine.StatusLine.Length > 0, "The failed lookup did not come back to the input.");

            Assert.AreEqual(FakeOnlineServices.WordsPrefix + failure.Message, flow.Machine.StatusLine);
            Assert.AreEqual(FakeOrcid.Id, flow.Adapter.Input.Orcid, "The iD typed was lost.");
            Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null), "Look Up cannot be pressed again.");
            Assert.AreEqual(before, JsonSerializer.Serialize(flow.Library), "A failed lookup changed the author library.");
            Assert.AreEqual(0, flow.Session.AuthorLibrarySavesAsked);
        }
    }

    // An answer that is not a record is said in the client's own words for
    // it (OrcidClient.vb:173), not in the JSON reader's.
    [TestMethod]
    public void AnAnswerThatIsNotARecordSaysSo()
    {
        var flow = new Flow(Avery);
        flow.Orcid.Fails(new JsonException("'<' is an invalid start of a value. LineNumber: 0 | BytePositionInLine: 0."));
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Input && flow.Machine.StatusLine.Length > 0, "The failed lookup did not come back to the input.");
        Assert.AreEqual(FakeOnlineServices.WordsPrefix + "ORCID returned an unexpected response.", flow.Machine.StatusLine);
    }

    // Stop, new with the stage: the lookup on its way is given up, nothing
    // is offered and nothing was changed; a late answer changes nothing.
    [TestMethod]
    public void StopMidwayDropsTheLookup()
    {
        var flow = new Flow(Avery);
        string before = JsonSerializer.Serialize(flow.Library);
        flow.Orcid.Waits();
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Orcid.Asked.Count == 1, "The lookup did not start.");
        Assert.AreEqual(StageStep.Running, flow.Machine.Step);
        flow.Press(flow.Machine.StopCommand);

        Assert.AreEqual(StageStep.Input, flow.Machine.Step);
        Assert.AreEqual("The lookup was stopped. No ORCID changes have been applied.", flow.Machine.StatusLine);
        Assert.IsNull(flow.Machine.Review);
        Assert.AreEqual(before, JsonSerializer.Serialize(flow.Library));
        Assert.AreEqual(0, flow.Session.AuthorLibrarySavesAsked);
    }

    // Work offline turned on during a lookup stops it as Stop does, and the
    // panel says why Look Up is off now.
    [TestMethod]
    public void WorkOfflineTurnedOnDuringALookupStopsIt()
    {
        const string why = "Work offline is on, so PaperRoute didn't go online. To use ORCID import, turn off Work offline in Settings > Preferences > Online services.";
        var flow = new Flow(Avery);
        flow.Orcid.Waits();
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Orcid.Asked.Count == 1, "The lookup did not start.");
        flow.Ui.Do(() => flow.Services.Change(services => services.Blocked[OnlineServiceCatalog.OrcidImport] = why));

        Assert.AreEqual(StageStep.Input, flow.Machine.Step, "Work offline did not stop the lookup.");
        Assert.AreEqual(why, flow.Machine.BlockReason);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
        Assert.AreEqual("The lookup was stopped. No ORCID changes have been applied.", flow.Machine.StatusLine);
    }

    // The works were saved and the author library was not (today's "ORCID
    // Import Incomplete", AuthorLibraryForm.vb:757-773): the works stay, the
    // author and the affiliations go back as they were, the line says what
    // is on disk and what to do, and the review waits. A second Apply
    // Selected saves the rest and skips the works as duplicates.
    [TestMethod]
    public void WorksSavedButNotTheRestSaysSoAndPutsTheAuthorBack()
    {
        var flow = new Flow();
        flow.Session.ImportAnswer = SaveOutcome.Saved(null);
        flow.Session.ImportCopiesFolder = "the backups folder";
        flow.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        string before = JsonSerializer.Serialize(flow.Library);
        int papers = flow.Session.Library.Count;
        flow.Ui.Do(() =>
        {
            foreach (UseRow row in flow.Machine.Review!.Rows)
            {
                row.IsChecked = true;
            }
        });
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The failed apply did not come back to the review.");

        Assert.AreEqual(
            "PaperRoute imported the selected works but could not save the other ORCID changes. Works imported as Idea manuscripts: 3. The disk is full. "
            + "Choose Apply Selected again to save them. Works already imported are skipped as duplicates. A copy of your library from before this import is in: the backups folder",
            flow.Machine.StatusLine);
        Assert.AreEqual(before, JsonSerializer.Serialize(flow.Library), "The author or the affiliations kept a change that was not saved.");
        Assert.AreEqual(papers + 3, flow.Session.Library.Count, "The works that were saved left the library.");
        Assert.IsNull(flow.Closed, "The review closed on a failed save.");
        Assert.HasCount(6, flow.Machine.Review!.CheckedRows.ToList(), "The choices were lost.");

        flow.Session.SaveAnswer = SaveOutcome.Saved(null);
        flow.Apply();
        Assert.AreEqual(
            "ORCID changes applied. Affiliations added: 2. Works imported as Idea manuscripts: 0. Duplicate works skipped: 3.",
            flow.Closed?.Notice);
        Assert.AreEqual(papers + 3, flow.Session.Library.Count);
        Assert.AreEqual("A. Q. Example", flow.Author.DisplayNameOverride);
    }

    // The works could not be saved (today's "ORCID Import Error", :775-783):
    // nothing joins the library, everything goes back, and the author
    // library is not written.
    [TestMethod]
    public void WorksThatCannotBeSavedChangeNothing()
    {
        var flow = new Flow();
        flow.Session.ImportAnswer = SaveOutcome.Failed("The disk is full.");
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        string before = JsonSerializer.Serialize(flow.Library);
        string papers = JsonSerializer.Serialize(flow.Session.Library);
        flow.Press(flow.Machine.SelectAllCommand);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The failed apply did not come back to the review.");

        Assert.AreEqual("PaperRoute could not save the selected ORCID changes. The disk is full.", flow.Machine.StatusLine);
        Assert.AreEqual(before, JsonSerializer.Serialize(flow.Library));
        Assert.AreEqual(papers, JsonSerializer.Serialize(flow.Session.Library));
        Assert.AreEqual(0, flow.Session.AuthorLibrarySavesAsked, "The author library was written after the works failed.");
    }

    // A library that cannot be saved, or one whose save runs, refuses the
    // apply with the read-only rule's line; nothing is changed or asked.
    [TestMethod]
    public void ApplyIsRefusedForAReadOnlyLibraryAndWhileASaveRuns()
    {
        foreach (bool readOnly in new[] { true, false })
        {
            var flow = new Flow();
            flow.Type(FakeOrcid.Id);
            flow.RunToReview();
            string before = JsonSerializer.Serialize(flow.Library);
            flow.Session.IsReadOnly = readOnly;
            flow.Session.IsWorking = !readOnly;
            flow.Press(flow.Machine.SelectAllCommand);
            flow.Press(flow.Machine.ApplyCommand);
            flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The review went.");

            Assert.AreEqual(PaperRoute.ViewModels.Shell.LibraryWrites.WhyNotNow(flow.Session), flow.Machine.StatusLine);
            Assert.IsGreaterThan(0, flow.Machine.StatusLine.Length, "The refusal gives no reason.");
            Assert.AreEqual(before, JsonSerializer.Serialize(flow.Library));
            Assert.AreEqual(0, flow.Session.AuthorLibrarySavesAsked + flow.Session.ImportsAsked.Count);
        }
    }

    // The author deleted while the review waited: nothing is changed.
    [TestMethod]
    public void AnAuthorWhoLeftTheLibraryIsNotChanged()
    {
        var flow = new Flow();
        flow.Type(FakeOrcid.Id);
        flow.RunToReview();
        flow.Library.Authors.Remove(flow.Author);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The review went.");

        Assert.AreEqual(AuthorImportDoor.AuthorGone, flow.Machine.StatusLine);
        Assert.AreEqual(string.Empty, flow.Author.Orcid);
        Assert.AreEqual(0, flow.Session.AuthorLibrarySavesAsked);
    }

    // Open Profile (:629-661) opens the record's page and leaves the review;
    // a browser that did not open says so in today's words.
    [TestMethod]
    public void OpenProfileOpensTheRecordsPage()
    {
        var flow = new Flow(Avery);
        flow.RunToReview();
        ReviewAction open = flow.Machine.Review!.Actions.Single();
        flow.Ui.Do(() => _ = flow.Machine.PressReviewActionAsync(open));
        flow.WaitFor(() => flow.Opened.Count == 1 && !flow.Machine.IsInputBlocked, "Open Profile opened nothing.");
        Assert.AreEqual("https://orcid.org/0000-0002-1825-0097", flow.Opened.Single().AbsoluteUri);
        Assert.AreEqual(StageStep.Review, flow.Machine.Step);
        Assert.IsNull(flow.Closed, "Open Profile closed the review.");

        flow.Opens = false;
        flow.Ui.Do(() => _ = flow.Machine.PressReviewActionAsync(open));
        flow.WaitFor(() => flow.Opened.Count == 2 && flow.Machine.StatusLine.Length > 0, "The second press did nothing.");
        Assert.AreEqual("PaperRoute could not open the ORCID profile.", flow.Machine.StatusLine);
    }

    private sealed class Flow
    {
        public Flow(string author = Jordan, Action<AuthorRecord>? change = null)
        {
            Session = AuthorBooks.Library(out AuthorLibraryData library).Writable();
            Session.SaveAnswer = SaveOutcome.Saved(null);
            Session.ImportCopiesFolder = string.Empty;
            Library = library;
            Author = library.Authors.Single(person => person.DisplayName == author);
            change?.Invoke(Author);
            Adapter = new OrcidImportStage(
                Session,
                new AuthorImportDoor(Session, new DialogLog(new ScriptedDialogs())),
                Author,
                address =>
                {
                    Opened.Add(address);
                    return Task.FromResult(Opens);
                },
                Orcid.LookupAsync);
            Machine = Ui.Enter(() => new StageViewModel(Adapter, Services, new ManualTicker(), new ManualDebouncer()));
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public MemorySession Session { get; }

        public AuthorLibraryData Library { get; }

        public AuthorRecord Author { get; }

        public FakeOrcid Orcid { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public OrcidImportStage Adapter { get; }

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        public List<Uri> Opened { get; } = [];

        public bool Opens { get; set; } = true;

        public void Type(string orcid) => Ui.Do(() => Adapter.Input.Orcid = orcid);

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review, "The lookup did not reach its review: " + Machine.StatusLine);
        }

        public void Apply()
        {
            Press(Machine.ApplyCommand);
            WaitFor(() => Closed is not null, "Apply Selected did not close the panel: " + Machine.StatusLine);
        }
    }
}
