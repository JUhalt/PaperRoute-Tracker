using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Journals;

// Look Up Facts... on the Journals page (#431, build 16, JOURNALFACTS):
// today's button of the facts card and what the Journals window did with it
// (JournalFactsCard.vb:113-134, JournalLibraryForm.vb:656-730): its two
// names, when it is off and why, the fictional journals of the example, the
// panel in place of the journal's fields, and the save through the session.
// The page is the catalog's, over a library in memory; the gate is the app's
// own with a key store of the test's.
[TestClass]
public sealed class LookUpFactsPlaceTests : KeyStoreDoubleTests
{
    private const string Beta = "Beta Journal";

    [TestMethod]
    public void TheButtonSaysLookUpOrRefreshAsToday()
    {
        MemorySession session = Own(out AuthorLibraryData library);
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        Assert.IsFalse(page.IsLookUpFactsShown || page.LookUpFactsCommand.CanExecute(null), "The button shows with no journal selected.");

        harness.Select(Beta);
        Assert.AreEqual("Look Up Facts...", page.LookUpFactsLabel);
        Assert.IsTrue(page.IsLookUpFactsShown && page.LookUpFactsCommand.CanExecute(null), page.WhyNoLookUpFacts);
        Assert.AreEqual("Look up this journal in DOAJ and OpenAlex, two open indexes. You see what was found before anything is saved.", page.LookUpFactsHelp);
        Assert.AreEqual(string.Empty, page.LookUpFactsLine);
        Assert.AreEqual(
            "Nothing looked up yet. PaperRoute can look up this journal in DOAJ and OpenAlex, two open indexes, by its ISSN or name. You see what was found before anything is saved, and it only fills empty fields.",
            JournalsViewModel.NothingLookedUp);

        // A metric the person entered is not a looked-up fact.
        JournalRecord beta = library.Journals.Single(journal => journal.Name == Beta);
        beta.Facts.Add(new JournalFact { Key = JournalFactCatalog.CiteScore, Value = "4.2", Source = "Scopus (Elsevier)", Year = 2025, EnteredByYou = true });
        session.RaiseChanged();
        Assert.AreEqual("Look Up Facts...", page.LookUpFactsLabel);

        beta.Facts.Add(new JournalFact { Key = JournalFactCatalog.License, Value = "CC BY", Source = "DOAJ", CheckedUtc = FakeJournalFacts.CheckedAt });
        session.RaiseChanged();
        Assert.AreEqual("Refresh Facts...", page.LookUpFactsLabel);

        page.SelectedRow = null;
        page.AddCommand.Execute(null);
        Assert.IsFalse(page.IsLookUpFactsShown || page.LookUpFactsCommand.CanExecute(null), "A journal not saved yet is offered a look-up.");
    }

    // The panel has the place of the journal's fields, and holds the page as
    // today's dialog held its window; it stays open while another page shows.
    [TestMethod]
    public async Task ThePanelOpensInPlaceOfTheFieldsAndHoldsThePage()
    {
        MemorySession session = Own(out AuthorLibraryData library);
        string before = JsonSerializer.Serialize(library);
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        var facts = new FakeJournalFacts();
        page.FactsSource = () => facts;
        harness.Select(Beta);
        Assert.IsTrue(page.AreFieldsShown && !page.IsStageOpen);

        page.LookUpFactsCommand.Execute(null);
        StageViewModel panel = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.WhyNoLookUpFacts);
        Assert.AreEqual("Look Up Journal Facts", panel.Texts.Title);
        Assert.Contains("PaperRoute will look up Beta Journal in OpenAlex and DOAJ", panel.Lead);
        Assert.IsTrue(page.IsStageOpen && !page.AreFieldsShown && page.IsDetailOpen, "The fields stayed beside the panel.");
        Assert.IsFalse(page.IsListEnabled, "The list takes input under the panel.");
        Assert.IsFalse(page.AddCommand.CanExecute(null) || page.DeleteCommand.CanExecute(null) || page.SaveJournalCommand.CanExecute(null) || page.LookUpFactsCommand.CanExecute(null));
        Assert.IsTrue(facts.Lookups.IsEmpty, "Opening the panel asked an index.");

        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The open panel kept the page.");
        Assert.IsTrue(await harness.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals)));
        Assert.AreSame(panel, page.Stage.Panel, "Leaving the page closed the panel.");
        Assert.EndsWith(Beta, page.SelectedRow?.Text ?? string.Empty, "The journal the panel is about is no longer selected.");

        panel.CloseCommand.Execute(null);
        Assert.IsTrue(page.AreFieldsShown && page.IsListEnabled && page.LookUpFactsCommand.CanExecute(null));
        Assert.AreEqual((0, before), (session.AuthorLibrarySavesAsked, JsonSerializer.Serialize(library)));
        Assert.IsEmpty(harness.Notices.Notices);
    }

    // JournalLibraryForm.vb:673-685: a journal of the example library that
    // carries the example's facts is in no index.
    [TestMethod]
    public void AFictionalJournalOfTheExampleSaysThatItIsInNoIndex()
    {
        MemorySession session = Own(out AuthorLibraryData library);
        session.Kind = LibraryKind.Example;
        JournalRecord beta = library.Journals.Single(journal => journal.Name == Beta);
        beta.Facts.Add(new JournalFact { Key = JournalFactCatalog.License, Value = "CC BY", Source = JournalFactCatalog.ExampleSource });
        var harness = new JournalsHarness(session);
        harness.Page.FactsSource = () => throw new AssertFailedException("A fictional journal was looked up.");
        harness.Select(Beta);
        Assert.AreEqual("Look Up Facts...", harness.Page.LookUpFactsLabel, "Example facts are not looked-up ones.");

        harness.Page.LookUpFactsCommand.Execute(null);
        Assert.AreEqual("Fictional journals aren't in any index. Add a real journal to try this.", harness.Notices.Notices.Single());
        Assert.IsFalse(harness.Page.IsStageOpen);

        // A journal the person added to the example has no such facts.
        harness.Select("Alpha Review");
        harness.Page.LookUpFactsCommand.Execute(null);
        Assert.IsTrue(harness.Page.IsStageOpen);
    }

    [TestMethod]
    public async Task TheButtonIsOffWithItsReasonWhereTheLookUpCouldNotFinish()
    {
        MemorySession session = Own(out _);
        session.SavesSettings = true;
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        harness.Select(Beta);

        // Library work runs: the page's own line says it, once.
        session.SetWorking(true);
        Assert.AreEqual((LibrarySaveReport.SavingText, LibrarySaveReport.SavingText, string.Empty), (page.WhyNoLookUpFacts, page.LookUpFactsHelp, page.LookUpFactsLine));
        Assert.IsFalse(page.LookUpFactsCommand.CanExecute(null));
        session.SetWorking(false);
        Assert.IsTrue(page.LookUpFactsCommand.CanExecute(null), "The button stayed off after the work.");

        // Changes not saved: the look-up saves the journal as the library holds it.
        page.Editor.Name = "Beta Journal of Things";
        Assert.AreEqual("Save or cancel your changes to this journal first. Looking facts up saves the journal as the library holds it.", page.LookUpFactsLine);
        Assert.IsFalse(page.LookUpFactsCommand.CanExecute(null));
        page.CancelCommand.Execute(null);
        Assert.IsTrue(page.LookUpFactsCommand.CanExecute(null));

        // Work offline, and the service turned off: today's sentences, under the button.
        session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual(
            "Work offline is on, so PaperRoute didn't go online. To use Journal facts (DOAJ and OpenAlex), turn off Work offline in Settings > Preferences > Online services.",
            page.LookUpFactsLine);
        Assert.AreEqual(page.LookUpFactsLine, page.LookUpFactsHelp);
        Assert.IsFalse(page.LookUpFactsCommand.CanExecute(null));
        session.Settings.OnlineServices.WorkOffline = false;
        session.Settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.JournalFacts);
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual("Journal facts (DOAJ and OpenAlex) is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.", page.LookUpFactsLine);
        Assert.IsFalse(page.LookUpFactsCommand.CanExecute(null));
        session.Settings.OnlineServices.TurnedOff.Clear();
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.IsTrue(page.LookUpFactsCommand.CanExecute(null) && page.LookUpFactsLine.Length == 0, "The button stayed off after the service came back.");

        // A library that cannot be saved.
        MemorySession readOnly = Own(out _);
        readOnly.IsReadOnly = true;
        var muted = new JournalsHarness(readOnly);
        muted.Select(Beta);
        Assert.AreEqual((LibraryWrites.ReadOnlyLine, string.Empty), (muted.Page.WhyNoLookUpFacts, muted.Page.LookUpFactsLine));
        Assert.IsFalse(muted.Page.LookUpFactsCommand.CanExecute(null));
    }

    // Through the page to the session: one save of the journal library, the
    // save's own line in the window, and the panel showing what was kept.
    [TestMethod]
    public void WhatIsKeptIsSavedThroughTheSessionAndShownInThePanel()
    {
        MemorySession session = Own(out AuthorLibraryData library);
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        var facts = new FakeJournalFacts();
        page.FactsSource = () => facts;
        harness.Select(Beta);
        var ui = new InterfaceThread();
        ui.Do(() =>
        {
            page.LookUpFactsCommand.Execute(null);
            page.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel panel = page.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);
        CollectionAssert.AreEqual(new[] { ("1932-6203", string.Empty) }, facts.Lookups.ToArray());
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);

        // Beta Journal's publisher was typed by hand: shown, and kept.
        UseRow publisher = panel.Review!.Rows.Single(row => row.Text == "Publisher");
        Assert.AreEqual("Found: Open Press  ·  Now: Beta Society  ·  Source: DOAJ  ·  What happens: Yours is kept", publisher.FactsLine);

        ui.Do(() => panel.ApplyCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => !page.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        JournalRecord beta = library.Journals.Single(journal => journal.Name == Beta);
        Assert.AreEqual(("Beta Society", "https://journal.example.org/", FakeJournalFacts.OpenAlexId), (beta.Publisher, beta.HomepageUrl, beta.OpenAlexId));
        Assert.IsTrue(beta.Facts.Count == 7 && beta.Facts.All(fact => fact.CheckedUtc == FakeJournalFacts.CheckedAt && !fact.EnteredByYou));
        Assert.StartsWith("Saved locally - ", harness.Notices.Notices.Single());

        Assert.IsTrue(page.AreFieldsShown && page.IsListEnabled);
        Assert.EndsWith(Beta, page.SelectedRow?.Text ?? string.Empty);
        Assert.AreEqual(7, page.Editor.Metrics.OpenRows.Count, "The panel does not show the facts that were saved.");
        Assert.AreEqual("https://journal.example.org/", page.Editor.HomepageUrl);
        Assert.AreEqual("Refresh Facts...", page.LookUpFactsLabel);
    }

    // The journal was found by the publisher the look-up then changes: it
    // stays listed and selected, whether the session tells the page while the
    // save ends, as the one on disk does, or the panel's close does.
    [TestMethod]
    [DataRow(true, DisplayName = "told while saving")]
    [DataRow(false, DisplayName = "told by the close")]
    public void ASaveThatTakesTheJournalOutOfTheSearchKeepsItSelected(bool told)
    {
        MemorySession session = Own(out AuthorLibraryData library);
        library.Journals.Single(journal => journal.Name == Beta).FieldSources[JournalFactsService.PublisherField] = new FieldSource { Source = "DOAJ", Value = "Beta Society" };
        var saving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.AuthorLibrarySaveWaitsFor = saving.Task;
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        page.FactsSource = () => new FakeJournalFacts();
        page.SearchText = "Beta Society";
        harness.Select(Beta);
        var ui = new InterfaceThread();
        ui.Do(() =>
        {
            page.LookUpFactsCommand.Execute(null);
            page.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel panel = page.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);
        ui.Do(() => panel.ApplyCommand.Execute(null));
        Assert.AreEqual(StageStep.Applying, panel.Step);
        if (told)
        {
            ui.Do(session.RaiseChanged);
            Assert.IsTrue(page.Stage.IsOpen, "The save closed the panel before it had ended.");
        }

        saving.SetResult();
        Assert.IsTrue(ui.RunUntil(() => !page.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreEqual("Open Press", library.Journals.Single(journal => journal.Name == Beta).Publisher);
        Assert.EndsWith(Beta, page.SelectedRow?.Text ?? string.Empty, "The journal just saved is no longer selected.");
        Assert.AreEqual("Open Press", page.Editor.Publisher);
        Assert.AreEqual(string.Empty, page.SearchText);
    }

    [TestMethod]
    public void ASaveThatFailsLeavesTheLibraryAndThePanelOpen()
    {
        MemorySession session = Own(out AuthorLibraryData library);
        session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        string before = JsonSerializer.Serialize(library);
        var harness = new JournalsHarness(session);
        harness.Page.FactsSource = () => new FakeJournalFacts();
        harness.Select(Beta);
        var ui = new InterfaceThread();
        ui.Do(() =>
        {
            harness.Page.LookUpFactsCommand.Execute(null);
            harness.Page.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel panel = harness.Page.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);
        ui.Do(() => panel.ApplyCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review && !panel.IsInputBlocked && panel.StatusLine.Contains("Nothing was changed.", StringComparison.Ordinal), StageMachineTests.Limit), panel.StatusLine);

        Assert.IsTrue(harness.Page.IsStageOpen);
        Assert.AreEqual(before, JsonSerializer.Serialize(library), "The library keeps what was not saved.");
        Assert.AreEqual("PaperRoute could not save your data: The disk is full.", harness.Notices.Notices.Single());
    }

    // A restore replaces the library: a panel about a journal that is gone
    // goes with it, unsaid.
    [TestMethod]
    public void AJournalThatLeavesTheLibraryTakesItsPanelAlong()
    {
        MemorySession session = Own(out _);
        var harness = new JournalsHarness(session);
        harness.Select(Beta);
        harness.Page.LookUpFactsCommand.Execute(null);
        Assert.IsTrue(harness.Page.IsStageOpen);

        session.AuthorLibrary = new AuthorLibraryData();
        session.RaiseChanged();
        Assert.IsFalse(harness.Page.IsStageOpen);
        Assert.IsTrue(harness.Page.IsListEnabled);
        Assert.IsEmpty(harness.Notices.Notices);
    }

    // The test's library of four journals, as a person's own that saves.
    private static MemorySession Own(out AuthorLibraryData library)
    {
        MemorySession session = JournalBooks.Library(out library).Writable();
        session.Kind = LibraryKind.Own;
        session.SaveAnswer = SaveOutcome.Saved(null);
        return session;
    }
}
