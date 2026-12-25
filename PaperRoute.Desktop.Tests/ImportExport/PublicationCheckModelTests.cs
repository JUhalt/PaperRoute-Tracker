using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Check for Publications... on the Import & Export page, with no window
// (#422, build 7, PUBCHECK): when its command is on and why not, the panel in
// the place of the commands, the page left and changed while it is open, the
// panel opened for one manuscript, and where the person is taken when it
// closes.
[TestClass]
public sealed class PublicationCheckModelTests
{
    private const string Sent = "A submitted study of working memory";
    private const string SentDoi = "10.1000/sent";

    [TestInitialize]
    public void Start() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void End() => OnlineAccess.ResetForTests();

    [TestMethod]
    public void TheCommandIsOnWithTodaysWordsAndOpensThePanelInThePage()
    {
        using MemorySession session = Library();
        ImportExportViewModel page = new ExportHarness(session).Page;
        ImportExportRow row = page.PublicationCheckRow;
        Assert.AreEqual("Check for Publications...", row.Text);
        Assert.AreEqual("Asks Crossref, and your ORCID record if you like, whether manuscripts you are tracking have been published. Only when you ask; nothing changes until you choose Mark Published.", row.Description);
        Assert.AreEqual("ImportExport.CheckForPublications", row.AutomationId);
        Assert.IsTrue(row.IsBuilt && row.WhyOff.Length == 0 && row.Command.CanExecute(null), row.WhyOff);
        ImportExportSection section = page.Sections.Single(candidate => candidate.Rows.Contains(row));
        CollectionAssert.AreEqual(new[] { row, page.FillBlanksRow }, section.Rows.ToArray(), "Not today's place, before Fill Blanks from Crossref.");

        row.Command.Execute(null);
        Assert.IsTrue(page.Stage.IsOpen);
        Assert.IsFalse(page.AreCommandsShown, "The commands stayed beside the panel.");
        Assert.AreEqual("Check for Publications", page.Stage.Panel!.Texts.Title);
        Assert.IsInstanceOfType<PublicationCheckInput>(page.Stage.Panel.Adapter.InputPart);
        Assert.AreEqual("Check 1 Manuscript", page.Stage.Panel.RunLabel);
        page.Stage.Panel.CloseCommand.Execute(null);
        Assert.IsTrue(page.AreCommandsShown);

        // A library with nothing to check opens it, as today, and says why.
        using var none = new MemorySession([], Papers.Today).Writable();
        ImportExportViewModel empty = new ExportHarness(none).Page;
        empty.OpenPublicationCheckCommand.Execute(null);
        Assert.AreEqual("Add a manuscript first; there is nothing to check yet.", empty.Stage.Panel!.InputProblems.Single().Message);
    }

    [TestMethod]
    public async Task TheCommandIsOffWithItsReasonWhereItCouldNotFinish()
    {
        using MemorySession session = Library();
        session.SavesSettings = true;
        var harness = new ExportHarness(session);
        ImportExportRow row = harness.Page.PublicationCheckRow;

        session.SetWorking(true);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(LibraryWrites.WhyNotNow(session), row.WhyOff);
        Assert.IsFalse(row.Command.CanExecute(null));
        session.SetWorking(false);
        harness.Dispatcher.RunAll();
        Assert.IsTrue(row.Command.CanExecute(null), "The command stayed off after the save.");

        session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual("Work offline is on, so PaperRoute didn't go online. To use Publication check, turn off Work offline in Settings > Preferences > Online services.", row.WhyOff);
        Assert.IsFalse(row.Command.CanExecute(null));
        row.Command.Execute(null);
        Assert.IsFalse(harness.Page.Stage.IsOpen, "The panel opened while the check may not go online.");

        // Its own switch, not the DOI lookup's, as today (#86).
        session.Settings.OnlineServices.WorkOffline = false;
        session.Settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.Crossref);
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.IsTrue(row.Command.CanExecute(null), row.WhyOff);
        session.Settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.PublicationCheck);
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual("Publication check is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.", row.WhyOff);

        using MemorySession readOnly = Library();
        readOnly.IsReadOnly = true;
        ImportExportRow muted = new ExportHarness(readOnly).Page.PublicationCheckRow;
        Assert.AreEqual(LibraryWrites.WhyNotNow(readOnly), muted.WhyOff);
        Assert.IsFalse(muted.Command.CanExecute(null));
    }

    // Left at its input, the panel is still open when the page comes back,
    // and its list follows what the library became meanwhile.
    [TestMethod]
    public async Task ThePanelWaitsWhileThePageIsAwayAndFollowsTheLibrary()
    {
        using MemorySession session = Library();
        var harness = new ExportHarness(session);
        harness.Page.OpenPublicationCheckCommand.Execute(null);
        StageViewModel panel = harness.Page.Stage.Panel!;
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        session.Library.Add(Papers.Paper("Another study sent to a journal", PaperStage.UnderReview));
        session.RaiseChanged();
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)));

        Assert.AreSame(panel, harness.Page.Stage.Panel, "Leaving the page closed the panel.");
        Assert.AreEqual("Check 2 Manuscripts", panel.RunLabel);
        session.Library.RemoveAt(0);
        session.RaiseChanged();
        Assert.AreEqual("Check 1 Manuscript", panel.RunLabel, "The open list does not follow the library.");
    }

    // What is found is saved when the check ends, and Mark Published saves
    // again; the window's line says what was marked.
    [TestMethod]
    public void TheCheckGoesThroughThePageToTheSession()
    {
        using MemorySession session = Library();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new ExportHarness(session);
        var ui = new InterfaceThread();
        var source = new FakePublications().Gives(SentDoi, FakePublications.Article(Sent, SentDoi, Papers.Today.AddDays(-5)));
        harness.Page.PublicationSource = () => source;
        harness.Page.LookupPause = TimeSpan.Zero;
        ui.Do(() =>
        {
            harness.Page.OpenPublicationCheckCommand.Execute(null);
            harness.Page.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel panel = harness.Page.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review && !panel.IsInputBlocked, StageMachineTests.Limit), panel.StatusLine);
        CollectionAssert.AreEqual(new[] { "doi " + SentDoi }, source.Asked.ToArray());
        Assert.AreEqual(1, session.SavesAsked, "What was found was not saved when the check ended.");
        Assert.AreEqual(PaperStage.Submitted, session.Library[0].CurrentStage);

        panel.Review!.Rows.Single().IsChecked = true;
        ui.Do(() => panel.ApplyCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => !harness.Page.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreEqual(2, session.SavesAsked);
        Assert.AreEqual((PaperStage.Published, ManuscriptLocation.Published), (session.Library[0].CurrentStage, session.Library[0].Location));
        Assert.AreEqual($"Marked \"{Sent}\" published.", harness.Log.Last);
        Assert.AreEqual(PageKey.ImportExport, harness.Navigator.Current?.Page, "A check opened here took the person elsewhere.");
    }

    // The manuscript page's command: the panel for that one manuscript,
    // listed first and alone checked; when it closes the manuscript's page
    // shows again; and a panel of this page that is at work does not give way.
    [TestMethod]
    public async Task OpenedForOneManuscriptThePanelChecksItAloneAndGoesBackToItsPage()
    {
        using MemorySession session = Library();
        Manuscript draft = Papers.Paper("A draft about something else", PaperStage.Draft);
        session.Library.Add(draft);
        var harness = new ExportHarness(session);
        Assert.AreEqual(string.Empty, harness.Page.OpenPublicationCheckFor(draft.Id));
        StageViewModel panel = harness.Page.Stage.Panel!;
        var input = (PublicationCheckInput)panel.Adapter.InputPart!;
        Assert.StartsWith(draft.Title, input.List.Rows[0].Text);
        CollectionAssert.AreEqual(new[] { true, false }, input.List.Rows.Select(row => row.IsChecked).ToArray());

        panel.CloseCommand.Execute(null);
        Assert.AreEqual(PageKey.ImportExport, harness.Navigator.Current?.Page, "The page changed before the keyboard was back on the command.");
        harness.Dispatcher.RunAll();
        Assert.AreEqual(PageRequest.ManuscriptAt(draft.Id), harness.Navigator.Current, "The manuscript's page did not show again.");
        Assert.IsInstanceOfType<ManuscriptEditorViewModel>(harness.Navigator.CurrentPage);
        Assert.AreEqual(PageKey.ImportExport, harness.Navigator.BackTarget?.Page, "Back from the manuscript does not lead where its link says.");

        // A person who came back to the page themselves stays on it.
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)));
        Assert.AreEqual(string.Empty, harness.Page.OpenPublicationCheckFor(draft.Id));
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)));
        harness.Page.Stage.Panel!.CloseCommand.Execute(null);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(PageKey.ImportExport, harness.Navigator.Current?.Page);

        // A manuscript deleted meanwhile has no page to go back to.
        Assert.AreEqual(string.Empty, harness.Page.OpenPublicationCheckFor(draft.Id));
        session.Library.Remove(draft);
        session.RaiseChanged();
        harness.Page.Stage.Panel!.CloseCommand.Execute(null);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(PageKey.ImportExport, harness.Navigator.Current?.Page);
    }

    // Marked published from its own page's check, the manuscript's page shows
    // the record as it is now, not the copy it had: saving that copy would
    // take the manuscript off the Published shelf again.
    [TestMethod]
    public void MarkedFromItsPagesCheckTheManuscriptsPageShowsItPublished()
    {
        using MemorySession session = Library();
        session.SaveAnswer = SaveOutcome.Saved(null);
        Manuscript sent = session.Library[0];
        var harness = new ExportHarness(session);
        Assert.IsTrue(harness.Navigator.GoAsync(PageRequest.ManuscriptAt(sent.Id)).GetAwaiter().GetResult());
        var editor = (ManuscriptEditorViewModel)harness.Navigator.CurrentPage!;
        Assert.AreEqual(PaperStage.Submitted, editor.Copy.Working.CurrentStage);

        var ui = new InterfaceThread();
        var source = new FakePublications().Gives(SentDoi, FakePublications.Article(Sent, SentDoi, Papers.Today.AddDays(-5)));
        harness.Page.PublicationSource = () => source;
        harness.Page.LookupPause = TimeSpan.Zero;
        ui.Do(() => editor.CheckForPublicationCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => harness.Page.Stage.IsOpen, StageMachineTests.Limit), "The panel did not open: " + harness.Log.Last);
        StageViewModel panel = harness.Page.Stage.Panel!;
        ui.Do(() => panel.RunCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review && !panel.IsInputBlocked, StageMachineTests.Limit), panel.StatusLine);
        panel.Review!.Rows.Single().IsChecked = true;
        ui.Do(() => panel.ApplyCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => !harness.Page.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
        ui.Do(() => harness.Dispatcher.RunAll());
        Assert.IsTrue(ui.RunUntil(() => harness.Navigator.CurrentPage is ManuscriptEditorViewModel, StageMachineTests.Limit), "The manuscript's page did not show again.");

        Assert.AreEqual(PageRequest.ManuscriptAt(sent.Id), harness.Navigator.Current, "The manuscript's page did not show again.");
        var shown = (ManuscriptEditorViewModel)harness.Navigator.CurrentPage!;
        Assert.AreEqual(
            (PaperStage.Published, ManuscriptLocation.Published, "Journal of Examples", "12"),
            (shown.Copy.Working.CurrentStage, shown.Copy.Working.Location, shown.Copy.Working.TargetJournal, shown.Copy.Working.Metadata.Volume),
            "The page shows the manuscript as it was before the check.");
        Assert.IsFalse(shown.HasUnsavedWork);
        Assert.AreEqual($"Marked \"{Sent}\" published.", harness.Log.Last);
    }

    // Left while the check runs, the person is told where the results are:
    // the last line, after the one of the save of what was found.
    [TestMethod]
    public void ACheckThatEndsOutOfSightSaysWhereItsResultsAreAfterItsSave()
    {
        using MemorySession session = Library();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new ExportHarness(session);
        var ui = new InterfaceThread();
        var answer = new TaskCompletionSource<CrossrefMetadataSuggestion?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var source = new FakePublications();
        source.Dois[SentDoi] = _ => answer.Task;
        harness.Page.PublicationSource = () => source;
        harness.Page.LookupPause = TimeSpan.Zero;
        ui.Do(() =>
        {
            harness.Page.OpenPublicationCheckCommand.Execute(null);
            harness.Page.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel panel = harness.Page.Stage.Panel!;
        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        answer.SetResult(FakePublications.Article(Sent, SentDoi, Papers.Today.AddDays(-5)));
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review && !panel.IsInputBlocked && session.SavesAsked == 1, StageMachineTests.Limit), panel.StatusLine);
        Assert.IsTrue(harness.Log.Notices.Any(line => line.StartsWith("Saved locally - ", StringComparison.Ordinal)), "What was found was not saved with its line.");
        Assert.AreEqual("Check for Publications has finished. Its results are on Import & Export.", harness.Log.Last);
    }

    [TestMethod]
    public void APanelAtWorkDoesNotGiveWayToTheManuscriptPagesCheck()
    {
        using MemorySession session = Library();
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new ExportHarness(session);
        var ui = new InterfaceThread();
        harness.Page.PublicationSource = () => new FakeCrossref();
        harness.Page.LookupPause = TimeSpan.Zero;
        ui.Do(() =>
        {
            harness.Page.OpenFillBlanksCommand.Execute(null);
            harness.Page.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel fill = harness.Page.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => fill.Step == StageStep.Review, StageMachineTests.Limit), fill.StatusLine);

        const string why = "Fill Blanks from Crossref is open on Import & Export. Finish or close it there first.";
        Assert.AreEqual(why, harness.Page.WhyNoPublicationCheckNow());
        Assert.AreEqual(why, harness.Page.OpenPublicationCheckFor(session.Library[0].Id));
        Assert.AreSame(fill, harness.Page.Stage.Panel, "The review was dropped.");

        // One still at its input gives way, and takes nobody anywhere.
        fill.CloseCommand.Execute(null);
        harness.Page.OpenFillBlanksCommand.Execute(null);
        Assert.AreEqual(string.Empty, harness.Page.WhyNoPublicationCheckNow());
        Assert.AreEqual(string.Empty, harness.Page.OpenPublicationCheckFor(session.Library[0].Id));
        Assert.AreEqual("Check for Publications", harness.Page.Stage.Panel!.Texts.Title);
        Assert.AreEqual(PageKey.ImportExport, harness.Navigator.Current?.Page);
    }

    private static MemorySession Library()
    {
        Manuscript sent = Papers.Paper(Sent, PaperStage.Submitted);
        sent.Metadata.Doi = SentDoi;
        return new MemorySession([sent], Papers.Today).Writable();
    }
}
