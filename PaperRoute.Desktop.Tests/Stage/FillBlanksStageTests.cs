using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// Fill Blanks from Crossref as a stage (build 7's design, ST7b; target map
// row 45), beside today's window (FillBlanksForm.vb): which manuscripts are
// listed and why others are not, what is sent, the run and each way it can
// end, the review, and the one save that fills only fields still empty. The
// lookups are FakeCrossref's; the machine is the app's, on the test's
// interface thread.
[TestClass]
public sealed class FillBlanksStageTests
{
    private const string AlphaDoi = "10.1000/alpha";
    private const string BetaDoi = "10.1000/beta";
    private const string FullDoi = "10.1000/full";

    [TestMethod]
    public void OnlyManuscriptsWithAValidDoiAreListed()
    {
        var flow = new Flow();
        CollectionAssert.AreEqual(
            new[] { "Alpha Study  ·  DOI " + AlphaDoi, "beta Study  ·  DOI " + BetaDoi, "Full Study  ·  DOI " + FullDoi },
            flow.Adapter.Input.Rows.Select(row => row.Text).ToArray(),
            "The list is not the manuscripts with a valid DOI, by title, in today's words.");
        Assert.AreEqual("Manuscripts with a DOI", flow.Adapter.Input.Name);
        Assert.AreEqual(
            "1 manuscript is not listed because it has no DOI. Adding a DOI and Check for Publications are being built in issue #422. "
            + "Not listed because the DOI is not a valid one: \"Mistyped Study\". Correct it first.",
            flow.Adapter.Input.Note);
    }

    [TestMethod]
    public void AManuscriptWithBlanksStartsChecked()
    {
        var flow = new Flow();
        CollectionAssert.AreEqual(new[] { true, true, false }, flow.Adapter.Input.Rows.Select(row => row.IsChecked).ToArray());
        Assert.AreEqual(FillBlanksStage.NoBlanks, flow.Adapter.Input.Rows[2].Note, "A manuscript with nothing blank does not say why it is not checked.");
        Assert.IsTrue(flow.Adapter.Input.Rows[2].CanUse, "Today it can be checked all the same.");
    }

    [TestMethod]
    public void NoDoiSaysThatAddingOneIsBeingBuilt()
    {
        var flow = new Flow([Papers.Paper("No DOI")]);
        Assert.AreEqual("No manuscript has a DOI yet. Adding a DOI and Check for Publications are being built in issue #422.",
            flow.Machine.InputProblems.Single().Message);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, flow.Adapter.Input.Note, "The same is said twice.");
    }

    [TestMethod]
    public void TheButtonsCountWhatIsChosen()
    {
        var flow = new Flow();
        Assert.AreEqual("Look Up 2 Manuscripts", flow.Machine.RunLabel);
        flow.Adapter.Input.Rows[0].IsChecked = false;
        Assert.AreEqual("Look Up 1 Manuscript", flow.Machine.RunLabel);
        flow.Adapter.Input.Rows[1].IsChecked = false;
        Assert.AreEqual("Look Up 0 Manuscripts", flow.Machine.RunLabel);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null), "A lookup of nothing is offered.");
        flow.Adapter.Input.Rows[1].IsChecked = true;

        flow.RunToReview();
        int found = flow.Machine.Review!.Rows.Count;
        Assert.AreEqual($"Fill {found} Fields and Save the Library", flow.Machine.ApplyLabel);
        foreach (UseRow row in flow.Machine.Review.Rows.Skip(1))
        {
            row.IsChecked = false;
        }

        Assert.AreEqual("Fill 1 Field and Save the Library", flow.Machine.ApplyLabel);
        flow.Machine.Review.Rows[0].IsChecked = false;
        Assert.IsFalse(flow.Machine.ApplyCommand.CanExecute(null));
    }

    // What the person reads before the start: to whom, exactly which DOIs,
    // and that nothing about them goes with it. Nothing is asked before Run.
    [TestMethod]
    public void WhatWillBeSentIsTheCheckedDoisAndNothingElse()
    {
        var flow = new Flow();
        Assert.AreEqual(
            $"To Crossref (api.crossref.org), one at a time, these DOIs: {AlphaDoi}, {BetaDoi}. With each goes PaperRoute's name, version, and web address. Nothing about you, and nothing else from your library, is sent.",
            flow.Machine.WhatIsSent);
        flow.Adapter.Input.Rows[1].IsChecked = false;
        Assert.Contains("this DOI: " + AlphaDoi + ". With it goes PaperRoute's name, version, and web address.", flow.Machine.WhatIsSent);
        flow.Adapter.Input.Rows[0].IsChecked = false;
        Assert.AreEqual("Nothing: no manuscript is checked.", flow.Machine.WhatIsSent);
        Assert.IsEmpty(flow.Crossref.Asked, "Crossref was asked before the lookup was started.");
    }

    [TestMethod]
    public void EachLookupRunsOffTheInterfaceThreadAndReportsProgress()
    {
        var flow = new Flow();
        var said = new List<string>();
        flow.Machine.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageViewModel.StatusLine))
            {
                said.Add(flow.Machine.StatusLine);
            }
        };
        flow.RunToReview();

        CollectionAssert.AreEqual(new[] { AlphaDoi, BetaDoi }, flow.Crossref.Asked.ToArray(), "Not the checked DOIs, each once, in order.");
        CollectionAssert.IsSubsetOf(new[] { "Looking up 1 of 2:  Alpha Study", "Looking up 2 of 2:  beta Study" }, said);
        Assert.IsTrue(flow.Crossref.Threads.All(at => at.Thread != Environment.CurrentManagedThreadId && at.Context is not InterfaceThread), "A lookup ran on the interface thread.");
        Assert.AreEqual(string.Empty, flow.Machine.StatusLine);
        Assert.AreEqual(0, flow.Session.SavesAsked, "The lookup saved something.");
    }

    [TestMethod]
    public void EveryChangeStartsChecked()
    {
        var flow = new Flow();
        flow.Crossref.Gives(BetaDoi, With(FakeCrossref.Work(BetaDoi), work => work.AbstractText = new string('a', 400)));
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;

        CollectionAssert.AreEqual(
            new[] { "Publisher", "Publication date", "Volume", "Issue", "Pages", "Publication URL", "Abstract", "Keywords" },
            rows.Where(row => row.Text == "Alpha Study").Select(FieldOf).ToArray(),
            "Alpha Study's journal has a value, so it is not listed; every empty field is.");
        Assert.IsTrue(rows.All(row => row.IsChecked));
        Assert.AreEqual("Field: Volume  ·  Now: empty  ·  New value: 12", rows.First(row => FieldOf(row) == "Volume").FactsLine);
        Assert.AreEqual("Alpha Study, Field: Volume, Now: empty, New value: 12", rows.First(row => FieldOf(row) == "Volume").AutomationName);
        Assert.AreEqual(new string('a', 157) + "...", rows.Single(row => row.Text == "beta Study" && FieldOf(row) == "Abstract").Facts[2].Value);
        Assert.AreEqual(FillBlanksStage.UncheckText, flow.Machine.Lead);
    }

    [TestMethod]
    public void StopEndsTheLoopAndKeepsWhatWasFound()
    {
        var flow = new Flow();
        flow.Crossref.Waits(BetaDoi);
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Crossref.Asked.Count == 2, "The second lookup did not start.");
        flow.Press(flow.Machine.StopCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review, "The stopped run did not reach its review.");

        Assert.AreEqual("Stopped early: The lookup was stopped.", flow.Machine.StatusLine);
        Assert.IsTrue(flow.Machine.Review!.Rows.Count > 0 && flow.Machine.Review.Rows.All(row => row.Text == "Alpha Study"), "What was found before Stop is not offered.");
        Assert.IsNull(flow.Machine.Review.ExtraPart, "The lookup that was stopped is listed as a failure.");
    }

    [TestMethod]
    public void ARateLimitOrABlockedServiceStopsEarlyWithItsReason()
    {
        Exception[] reasons =
        [
            new CrossrefRateLimitException(),
            new OnlineServiceBlockedException(OnlineServiceCatalog.Find(OnlineServiceCatalog.Crossref), OnlineBlockReason.WorkOffline),
        ];
        foreach (Exception reason in reasons)
        {
            var flow = new Flow();
            flow.Adapter.Input.Rows[2].IsChecked = true;
            flow.Crossref.Fails(BetaDoi, reason);
            flow.RunToReview();
            Assert.HasCount(2, flow.Crossref.Asked, "The run went on after it was told to stop.");
            Assert.AreEqual("Stopped early: " + reason.Message, flow.Machine.StatusLine);
            Assert.IsTrue(flow.Machine.HasRows, "What was found before is not offered.");

            // Told to wait at the first lookup: nothing was found, and the
            // person can go back and try again.
            var first = new Flow();
            first.Crossref.Fails(AlphaDoi, reason);
            first.RunToReview();
            Assert.HasCount(1, first.Crossref.Asked);
            Assert.AreEqual("Stopped early: " + reason.Message, first.Machine.StatusLine);
            Assert.IsFalse(first.Machine.HasRows);
            Assert.IsTrue(first.Machine.CanGoBack, "There is no way to try again.");
            first.Press(first.Machine.BackCommand);
            Assert.IsTrue(first.Machine.RunCommand.CanExecute(null));
        }
    }

    [TestMethod]
    public void WorkOfflineTurnedOnDuringARunStopsIt()
    {
        const string why = "Work offline is on, so PaperRoute didn't go online. To use DOI lookup (Crossref), turn off Work offline in Settings > Preferences > Online services.";
        var flow = new Flow();
        flow.Crossref.Waits(BetaDoi);
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Crossref.Asked.Count == 2, "The second lookup did not start.");
        flow.Ui.Do(() => flow.Services.Change(services => services.Blocked[OnlineServiceCatalog.Crossref] = why));
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review, "Work offline did not stop the run.");
        Assert.AreEqual("Stopped early: " + why, flow.Machine.StatusLine);
        Assert.IsTrue(flow.Machine.HasRows);
    }

    // No network, a slow answer, an answer that is not Crossref's, a server
    // fault and an unknown DOI are each listed in words, and the rest go on.
    [TestMethod]
    public void AFailedManuscriptIsListedUnderNotLookedUpAndTheRestGoOn()
    {
        (Exception? Error, string Words)[] failures =
        [
            (null, "Crossref has no record for its DOI."),
            (new HttpRequestException("No such host."), "PaperRoute couldn't reach Crossref. Check your internet connection, then try again."),
            (new TaskCanceledException("Timed out.", new TimeoutException()), "Crossref didn't answer in time. Try again later."),
            (new JsonException("'<' is an invalid start of a value."), FillBlanksStage.CouldNotRead),
            (NotAnObject(), FillBlanksStage.CouldNotRead),
            (new InvalidOperationException("Crossref returned HTTP 503. Please try again later."), "Crossref returned HTTP 503. Please try again later."),
        ];
        foreach ((Exception? error, string words) in failures)
        {
            var flow = new Flow();
            _ = error is null ? flow.Crossref.Gives(AlphaDoi, null) : flow.Crossref.Fails(AlphaDoi, error);
            flow.RunToReview();
            var notes = (StageNotes)flow.Machine.Review!.ExtraPart!;
            Assert.AreEqual("Not looked up:", notes.Heading);
            CollectionAssert.AreEqual(new[] { "Alpha Study: " + words }, notes.Lines.ToArray());
            Assert.AreEqual("1 manuscript was not looked up; the list says why.", flow.Machine.StatusLine);
            Assert.IsTrue(flow.Machine.Review.Rows.All(row => row.Text == "beta Study") && flow.Machine.HasRows, "The rest did not go on.");
        }
    }

    [TestMethod]
    public void NothingToFillOffersOnlyClose()
    {
        var flow = new Flow();
        foreach (UseRow row in flow.Adapter.Input.Rows)
        {
            row.IsChecked = row.Text.StartsWith("Full", StringComparison.Ordinal);
        }

        flow.RunToReview();
        Assert.AreEqual("Every field Crossref could fill already has a value. Nothing to change.", flow.Machine.StatusLine);
        Assert.IsFalse(flow.Machine.HasRows || flow.Machine.CanGoBack);
        Assert.AreEqual("Close", flow.Machine.CloseLabel);

        // With every lookup failed, nothing is said of fields nobody asked about.
        var failed = new Flow();
        failed.Crossref.Fails(AlphaDoi, new HttpRequestException()).Fails(BetaDoi, new HttpRequestException());
        failed.RunToReview();
        Assert.AreEqual("2 manuscripts were not looked up; the list says why.", failed.Machine.StatusLine);
        Assert.IsTrue(failed.Machine.CanGoBack, "There is no way to try again.");
    }

    [TestMethod]
    public void FillSavesTheLibraryOnceAndRecordsWhereValuesCameFrom()
    {
        var flow = new Flow();
        Manuscript alpha = flow.Record("Alpha Study");
        Manuscript beta = flow.Record("beta Study");
        flow.RunToReview();
        foreach (UseRow row in flow.Machine.Review!.Rows)
        {
            row.IsChecked = FieldOf(row) is "Volume" or "Journal";
        }

        Assert.AreEqual("Fill 3 Fields and Save the Library", flow.Machine.ApplyLabel);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The fill did not close the panel.");

        Assert.AreEqual("Filled 3 empty fields from Crossref.", flow.Closed!.Notice);
        Assert.AreEqual(1, flow.Session.SavesAsked, "Two manuscripts are one save.");
        Assert.AreEqual(("Kept Journal", "12"), (alpha.Metadata.PublicationJournal, alpha.Metadata.Volume), "A value was replaced, or the volume was not filled.");
        Assert.AreEqual(("Journal of Examples", "12"), (beta.Metadata.PublicationJournal, beta.Metadata.Volume));
        Assert.AreEqual(string.Empty, alpha.Metadata.Issue, "An unchecked field was filled.");
        Assert.AreEqual(AlphaDoi, alpha.Metadata.ExternalIdentifiers["crossref:source-doi"]);
        Assert.IsTrue(beta.Metadata.ExternalIdentifiers.ContainsKey("crossref:last-applied-utc"));
        Assert.IsFalse(flow.Record("Full Study").Metadata.ExternalIdentifiers?.ContainsKey("crossref:source-doi") ?? false, "A record nothing was filled in is marked.");
    }

    [TestMethod]
    public void AFailedFillSaveTakesEveryRecordBack()
    {
        var flow = new Flow();
        flow.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        string before = JsonSerializer.Serialize(flow.Session.Library);
        flow.RunToReview();
        int found = flow.Machine.Review!.Rows.Count;
        flow.Machine.Review.Rows[0].IsChecked = false;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The failed fill did not come back to the review.");

        Assert.AreEqual(before, JsonSerializer.Serialize(flow.Session.Library), "A record kept a value that was not saved.");
        Assert.Contains("The disk is full.", flow.Machine.StatusLine);
        Assert.Contains("Nothing was changed.", flow.Machine.StatusLine);
        Assert.IsNull(flow.Closed, "The review closed on a failed save.");
        Assert.HasCount(found - 1, flow.Machine.Review.CheckedRows.ToList(), "The choices were lost.");

        flow.Session.SaveAnswer = SaveOutcome.Saved(null);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The second try did not fill.");
    }

    // The library can be edited while a review waits: a field with a value by
    // then is left, and so is a manuscript whose DOI is another one now.
    [TestMethod]
    public void AFieldFilledMeanwhileIsNotOverwritten()
    {
        var flow = new Flow();
        Manuscript alpha = flow.Record("Alpha Study");
        Manuscript beta = flow.Record("beta Study");
        flow.RunToReview();
        foreach (UseRow row in flow.Machine.Review!.Rows)
        {
            row.IsChecked = FieldOf(row) is "Volume" or "Issue";
        }

        alpha.Metadata.Volume = "Mine";
        beta.Metadata.Doi = "10.1000/another";
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The fill did not close the panel.");
        Assert.AreEqual(("Mine", "3"), (alpha.Metadata.Volume, alpha.Metadata.Issue));
        Assert.AreEqual(string.Empty, beta.Metadata.Volume, "Another work's volume was filled.");
        Assert.AreEqual("Filled 1 empty field from Crossref. 3 fields were left as they are, because their manuscripts changed after the lookup.", flow.Closed!.Notice);

        // With none left to fill, nothing is saved and the review says so.
        var none = new Flow();
        none.RunToReview();
        none.Session.Library.Clear();
        none.Press(none.Machine.ApplyCommand);
        none.WaitFor(() => none.Machine.Step == StageStep.Review && !none.Machine.IsInputBlocked, "The review went.");
        Assert.AreEqual(FillBlanksStage.NothingFilled, none.Machine.StatusLine);
        Assert.AreEqual(0, none.Session.SavesAsked);
    }

    // A run reads only its copies: a record edited while its lookup is on its
    // way does not disturb it, and the edit is found when Fill is pressed.
    [TestMethod]
    public void AnEditDuringTheRunIsLeftAlone()
    {
        var flow = new Flow();
        var answer = new TaskCompletionSource<CrossrefMetadataSuggestion?>(TaskCreationOptions.RunContinuationsAsynchronously);
        flow.Crossref.Answers[AlphaDoi] = _ => answer.Task;
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => !flow.Crossref.Asked.IsEmpty, "The lookup did not start.");
        flow.Record("Alpha Study").Metadata.Volume = "Mine";
        answer.SetResult(FakeCrossref.Work(AlphaDoi));
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review, "The run did not end.");
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The fill did not close the panel.");
        Assert.AreEqual("Mine", flow.Record("Alpha Study").Metadata.Volume);
        Assert.EndsWith(" 1 field was left as it is, because its manuscript changed after the lookup.", flow.Closed!.Notice);
    }

    [TestMethod]
    public void FillIsOffForAReadOnlyLibraryAndWhileASaveRuns()
    {
        foreach (bool readOnly in new[] { true, false })
        {
            var flow = new Flow();
            flow.RunToReview();
            string before = JsonSerializer.Serialize(flow.Session.Library);
            flow.Session.IsReadOnly = readOnly;
            flow.Session.IsWorking = !readOnly;
            flow.Press(flow.Machine.ApplyCommand);
            flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The review went.");
            Assert.IsGreaterThan(0, flow.Machine.StatusLine.Length, "The refusal gives no reason.");
            Assert.AreEqual(0, flow.Session.SavesAsked);
            Assert.AreEqual(before, JsonSerializer.Serialize(flow.Session.Library));
        }
    }

    // The library read again keeps the person's boxes, and the same rows
    // where nothing changed, so the list does not jump.
    [TestMethod]
    public void TheListFollowsTheLibraryAndKeepsTheChoices()
    {
        var flow = new Flow();
        flow.Adapter.Input.Rows[0].IsChecked = false;
        IReadOnlyList<UseRow> rows = flow.Adapter.Input.Rows;
        flow.Ui.Do(flow.Adapter.ReadLibrary);
        Assert.AreSame(rows, flow.Adapter.Input.Rows);

        flow.Record("No DOI Study").Metadata.Doi = "10.1000/new";
        flow.Ui.Do(flow.Adapter.ReadLibrary);
        Assert.HasCount(4, flow.Adapter.Input.Rows);
        Assert.IsFalse(flow.Adapter.Input.Rows.Single(row => row.Text.StartsWith("Alpha", StringComparison.Ordinal)).IsChecked, "A box went back.");
        Assert.AreEqual("Look Up 2 Manuscripts", flow.Machine.RunLabel);
    }

    private static string FieldOf(UseRow row) => row.Facts[0].Value;

    // What the JSON reader throws where an answer is a list and not an object.
    private static InvalidOperationException NotAnObject()
    {
        using JsonDocument list = JsonDocument.Parse("[]");
        JsonElement root = list.RootElement;
        return Assert.ThrowsExactly<InvalidOperationException>(() => root.TryGetProperty("message", out _));
    }

    private static CrossrefMetadataSuggestion With(CrossrefMetadataSuggestion work, Action<CrossrefMetadataSuggestion> change)
    {
        change(work);
        return work;
    }

    // One panel of the adapter over a small library in memory.
    private sealed class Flow
    {
        public Flow(IEnumerable<Manuscript>? library = null)
        {
            Session = new MemorySession(library ?? Library(), Papers.Today) { SaveAnswer = SaveOutcome.Saved(null) }.Writable();
            Adapter = new FillBlanksStage(Session, new LibrarySaveDoor(Session, new DialogLog(new ScriptedDialogs())), () => Crossref, TimeSpan.Zero);
            Machine = Ui.Enter(() => new StageViewModel(Adapter, Services, new ManualTicker(), new ManualDebouncer()));
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public MemorySession Session { get; }

        public FakeCrossref Crossref { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public FillBlanksStage Adapter { get; }

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        public Manuscript Record(string title) => Session.Library.Single(record => record.Title == title);

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review, "The lookup did not reach its review: " + Machine.StatusLine);
        }

        // Three with a DOI (one written as a link, one with every field), one
        // without, one whose DOI is not one.
        private static List<Manuscript> Library()
        {
            Manuscript full = WithDoi("Full Study", FullDoi);
            PublicationMatchService.ApplyFill(full, PublicationMatchService.PlanFill(full, FakeCrossref.Work(FullDoi)));
            Manuscript alpha = WithDoi("Alpha Study", AlphaDoi);
            alpha.Metadata.PublicationJournal = "Kept Journal";
            return [full, WithDoi("beta Study", "https://doi.org/" + BetaDoi), WithDoi("Mistyped Study", "not a doi"), Papers.Paper("No DOI Study"), alpha];
        }

        private static Manuscript WithDoi(string title, string doi)
        {
            Manuscript manuscript = Papers.Paper(title);
            manuscript.Metadata.Doi = doi;
            return manuscript;
        }
    }
}
