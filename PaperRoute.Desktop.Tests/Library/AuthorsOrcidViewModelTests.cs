using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.Library;

// ORCID... in the Library's Authors & Affiliations view, with no window
// (#430, build 15, LIBORCID; target map row 68): when the button is on and
// why not, the panel in the Authors panel's place for the author selected,
// what waits while it is open, the view kept while another page shows, the
// whole flow through the app's own gate with its sentences for each failure,
// and the two other ways in (Import & Export's ORCID Works... and the
// welcome's ORCID works). The lookups are FakeOrcid's: nothing goes online.
[TestClass]
public sealed class AuthorsOrcidViewModelTests
{
    [TestInitialize]
    public void Start() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void End() => OnlineAccess.ResetForTests();

    // Today's button and words (AuthorLibraryForm.vb:64, 149-158, 277): off
    // with no author selected, where today a box said "Select an author
    // first.", and on for the author selected.
    [TestMethod]
    public void TheButtonIsTodaysAndNeedsAnAuthor()
    {
        AuthorsHarness harness = Harness(out _, out _);
        AuthorsAffiliationsViewModel view = harness.View;

        Assert.AreEqual("ORCID...", AuthorsAffiliationsViewModel.OrcidText);
        Assert.EndsWith(" ORCID can optionally read public profile metadata after you select an author.", AuthorsAffiliationsViewModel.Intro);
        Assert.EndsWith("; ORCID... can then read their public profile.", AuthorsAffiliationsViewModel.AuthorsEmpty);
        Assert.IsFalse(view.OpenOrcidCommand.CanExecute(null), "ORCID... is on with no author selected.");
        Assert.AreEqual(string.Empty, view.OrcidWhyOff);

        harness.SelectPerson("Jordan Sample");
        Assert.IsTrue(view.OpenOrcidCommand.CanExecute(null));
        view.SelectedAuthor = null;
        Assert.IsFalse(view.OpenOrcidCommand.CanExecute(null));
    }

    // The panel opens for the author selected, in the Authors panel's place;
    // the list, the other tab, Add Author, Edit and Delete wait while it is
    // open, as today's window held the form; Cancel gives them back and
    // names the button for the keyboard.
    [TestMethod]
    public void OrcidOpensThePanelForTheAuthorSelected()
    {
        AuthorsHarness harness = Harness(out _, out _);
        AuthorsAffiliationsViewModel view = harness.View;
        var closed = new List<string>();
        view.Stage.Closed += (_, e) => closed.Add(e.OpenedBy);
        harness.SelectPerson("Avery Example");
        view.OpenOrcidCommand.Execute(null);

        StageViewModel panel = view.Stage.Panel ?? throw new AssertFailedException("ORCID... opened nothing.");
        Assert.AreEqual("ORCID Public Profile", panel.Texts.Title);
        Assert.StartsWith("Import public ORCID metadata for Avery Example. ", panel.Lead);
        Assert.AreEqual(FakeOrcid.Id, ((OrcidLookupInput)panel.Adapter.InputPart!).Orcid, "The box does not start with the author's iD.");
        Assert.IsFalse(view.IsAuthorListEnabled, "The list takes input beside the panel.");
        Assert.IsFalse(view.IsAffiliationsTabEnabled, "The other tab can be chosen beside the panel.");
        Assert.IsFalse(view.AddAuthorCommand.CanExecute(null) || view.EditAuthorCommand.CanExecute(null) || view.DeleteAuthorCommand.CanExecute(null) || view.OpenOrcidCommand.CanExecute(null),
            "A command of the list runs beside the panel.");
        Assert.IsFalse(view.HoldsEdits, "An open lookup counts as unsaved edits.");
        Assert.IsTrue(((IPage)harness.Library).CanLeaveAsync().Result, "The page cannot be left with the panel open.");

        panel.CloseCommand.Execute(null);
        Assert.IsFalse(view.Stage.IsOpen);
        CollectionAssert.AreEqual(new[] { AuthorsAffiliationsViewModel.OrcidOpener }, closed);
        Assert.IsTrue(view.IsAuthorListEnabled && view.IsAffiliationsTabEnabled);
        Assert.IsTrue(view.OpenOrcidCommand.CanExecute(null) && view.EditAuthorCommand.CanExecute(null));
        Assert.AreEqual("Avery Example", view.SelectedAuthor?.Name, "The selection was lost.");
    }

    // The Authors panel open with nothing edited gives way to ORCID...; one
    // that holds unsaved edits keeps ORCID... off, so the editor's own Save,
    // Cancel and leave rules stay the only ones.
    [TestMethod]
    public void AnEditorWithUnsavedEditsKeepsOrcidOff()
    {
        AuthorsHarness harness = Harness(out _, out _);
        AuthorsAffiliationsViewModel view = harness.View;
        harness.SelectPerson("Jordan Sample");
        view.EditAuthorCommand.Execute(null);
        Assert.IsTrue(view.OpenOrcidCommand.CanExecute(null), "ORCID... is off beside an editor with nothing edited.");
        view.AuthorEditor.Notes = "Edited.";
        Assert.IsFalse(view.OpenOrcidCommand.CanExecute(null), "ORCID... is on while the editor holds unsaved edits.");
        view.OpenOrcidCommand.Execute(null);
        Assert.IsFalse(view.Stage.IsOpen);
        view.CancelAuthorCommand.Execute(null);

        view.EditAuthorCommand.Execute(null);
        view.OpenOrcidCommand.Execute(null);
        Assert.IsTrue(view.Stage.IsOpen);
        Assert.IsFalse(view.IsAuthorOpen, "The editor stayed open under the panel.");
        view.AddAuthorCommand.Execute(null);
        Assert.IsFalse(view.IsAuthorOpen, "Add Author opened beside the panel.");
    }

    // Off, saying why, where the import could not finish: while library work
    // runs, in a library that cannot be saved, with Work offline on, and
    // with the ORCID import turned off in Settings, in the gate's words.
    [TestMethod]
    public async Task TheButtonIsOffWithItsReasonWhereItCouldNotFinish()
    {
        AuthorsHarness harness = Harness(out MemorySession session, out _);
        session.SavesSettings = true;
        AuthorsAffiliationsViewModel view = harness.View;
        harness.SelectPerson("Jordan Sample");

        session.SetWorking(true);
        Assert.IsFalse(view.OpenOrcidCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, view.WhyNotLine);
        session.SetWorking(false);
        Assert.IsTrue(view.OpenOrcidCommand.CanExecute(null), "ORCID... stayed off after the save.");

        session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual(
            "Work offline is on, so PaperRoute didn't go online. To use ORCID import, turn off Work offline in Settings > Preferences > Online services.",
            view.OrcidWhyOff);
        Assert.IsTrue(view.HasOrcidWhyOff);
        Assert.IsFalse(view.OpenOrcidCommand.CanExecute(null));
        Assert.IsTrue(view.EditAuthorCommand.CanExecute(null), "Work offline took Edit away too.");

        session.Settings.OnlineServices.WorkOffline = false;
        session.Settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.OrcidImport);
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual("ORCID import is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.", view.OrcidWhyOff);
        Assert.IsFalse(view.OpenOrcidCommand.CanExecute(null));

        session.Settings.OnlineServices.TurnedOff.Clear();
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual(string.Empty, view.OrcidWhyOff);
        Assert.IsTrue(view.OpenOrcidCommand.CanExecute(null));

        using MemorySession readOnly = AuthorBooks.Library(out _);
        var muted = new AuthorsHarness(readOnly);
        muted.SelectPerson("Jordan Sample");
        Assert.IsFalse(muted.View.OpenOrcidCommand.CanExecute(null), "ORCID... is on in a library that cannot be saved.");
        Assert.AreEqual(LibraryWrites.WhyNotNow(readOnly), muted.View.WhyNotLine);
    }

    // The whole of it through the view and the app's gate: the lookup, the
    // choices, Apply Selected; the author library saved once through the
    // session, the list showing the iD, the author still selected, and
    // today's line in the window.
    [TestMethod]
    public void TheChosenValuesGoThroughTheViewToTheSession()
    {
        AuthorsHarness harness = Harness(out MemorySession session, out AuthorLibraryData library);
        AuthorsAffiliationsViewModel view = harness.View;
        var orcid = new FakeOrcid();
        view.OrcidLookup = orcid.LookupAsync;
        var ui = new InterfaceThread();
        harness.SelectPerson("Jordan Sample");
        ui.Do(() =>
        {
            view.OpenOrcidCommand.Execute(null);
            ((OrcidLookupInput)view.Stage.Panel!.Adapter.InputPart!).Orcid = FakeOrcid.Id;
            view.Stage.Panel.RunCommand.Execute(null);
        });
        StageViewModel panel = view.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked, "The lookup saved something.");
        ui.Do(() =>
        {
            panel.Review!.Rows[0].IsChecked = true;
            panel.Review.Rows[2].IsChecked = true;
            panel.ApplyCommand.Execute(null);
        });
        Assert.IsTrue(ui.RunUntil(() => !view.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);

        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        AuthorRecord jordan = library.Authors.Single(person => person.Orcid == FakeOrcid.Id && person.GivenName == "Avery" && !person.IsMe);
        Assert.AreEqual(("Example", "A. Q. Example"), (jordan.FamilyName, jordan.DisplayNameOverride));
        Assert.HasCount(5, library.Affiliations);
        Assert.AreEqual("ORCID changes applied. Affiliations added: 2. Works imported as Idea manuscripts: 0.", harness.Notices.Notices[^1]);
        Assert.AreEqual(jordan.Id, view.SelectedAuthor?.Id, "The author is no longer selected.");
        Assert.Contains("ORCID iD " + FakeOrcid.Id, view.SelectedAuthor!.Details, "The list does not show what was applied.");
        Assert.IsTrue(view.IsAuthorListEnabled && view.OpenOrcidCommand.CanExecute(null));
    }

    // Open Profile with no browser to open: said in the window's line, which
    // stays in sight under a long review (today a box, OrcidLookupForm.vb:
    // 646-657).
    [TestMethod]
    public void AProfileThatDidNotOpenIsSaidInTheWindow()
    {
        AuthorsHarness harness = Harness(out _, out _);
        AuthorsAffiliationsViewModel view = harness.View;
        view.OrcidLookup = new FakeOrcid().LookupAsync;
        var ui = new InterfaceThread();
        harness.SelectPerson("Avery Example");
        ui.Do(() =>
        {
            view.OpenOrcidCommand.Execute(null);
            view.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel panel = view.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);
        ui.Do(() => _ = panel.PressReviewActionAsync(panel.Review!.Actions.Single()));
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review && !panel.IsInputBlocked && panel.StatusLine.Length > 0, StageMachineTests.Limit), "Open Profile said nothing.");

        Assert.AreEqual("PaperRoute could not open the ORCID profile.", panel.StatusLine);
        Assert.AreEqual("PaperRoute could not open the ORCID profile.", harness.Notices.Notices[^1]);
        Assert.IsTrue(view.Stage.IsOpen, "The review closed.");
    }

    // Each failure in the gate's own sentence for ORCID (OnlineAccess.
    // Describe through CoreOnlineServices), with the client's sentences for
    // an iD it does not have and a record it cannot read (OrcidClient.vb),
    // as today's box said them (OrcidLookupForm.vb:434-446).
    [TestMethod]
    public void EachFailedLookupSaysWhatIsWrongInTodaysWords()
    {
        (Exception Failure, string Words)[] failures =
        [
            (new InvalidOperationException("ORCID did not find a public record for that iD."), "ORCID did not find a public record for that iD."),
            (new InvalidOperationException("ORCID is temporarily rate-limiting requests. Please wait a moment and try again."), "ORCID is temporarily rate-limiting requests. Please wait a moment and try again."),
            (new InvalidOperationException("ORCID returned HTTP 403. Please try again later."), "ORCID returned HTTP 403. Please try again later."),
            (new HttpRequestException("No such host is known."), "PaperRoute couldn't reach ORCID. Check your internet connection, then try again."),
            (new TaskCanceledException("The request was canceled.", new TimeoutException()), "ORCID didn't answer in time. Try again later."),
            (new JsonException("'<' is an invalid start of a value."), "ORCID returned an unexpected response."),
            (new OnlineServiceBlockedException(OnlineServiceCatalog.Find(OnlineServiceCatalog.OrcidImport), OnlineBlockReason.WorkOffline),
                "Work offline is on, so PaperRoute didn't go online. To use ORCID import, turn off Work offline in Settings > Preferences > Online services."),
        ];
        foreach ((Exception failure, string words) in failures)
        {
            AuthorsHarness harness = Harness(out MemorySession session, out AuthorLibraryData library);
            string before = JsonSerializer.Serialize(library);
            AuthorsAffiliationsViewModel view = harness.View;
            view.OrcidLookup = new FakeOrcid().Fails(failure).LookupAsync;
            var ui = new InterfaceThread();
            harness.SelectPerson("Avery Example");
            ui.Do(() =>
            {
                view.OpenOrcidCommand.Execute(null);
                view.Stage.Panel!.RunCommand.Execute(null);
            });
            StageViewModel panel = view.Stage.Panel!;
            Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Input && panel.StatusLine.Length > 0, StageMachineTests.Limit), "The failed lookup did not come back: " + failure.Message);

            Assert.AreEqual(words, panel.StatusLine);
            Assert.AreEqual(before, JsonSerializer.Serialize(library), "A failed lookup changed the author library.");
            Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
        }
    }

    // Work offline turned on in Settings during a lookup stops it; the panel
    // says why Look Up is off, and once it is closed so does the page.
    [TestMethod]
    public void WorkOfflineTurnedOnDuringALookupStopsIt()
    {
        AuthorsHarness harness = Harness(out MemorySession session, out _);
        session.SavesSettings = true;
        AuthorsAffiliationsViewModel view = harness.View;
        var orcid = new FakeOrcid().Waits();
        view.OrcidLookup = orcid.LookupAsync;
        var ui = new InterfaceThread();
        harness.SelectPerson("Avery Example");
        ui.Do(() =>
        {
            view.OpenOrcidCommand.Execute(null);
            view.Stage.Panel!.RunCommand.Execute(null);
        });
        StageViewModel panel = view.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => orcid.Asked.Count == 1, StageMachineTests.Limit), "The lookup did not start.");

        session.Settings.OnlineServices.WorkOffline = true;
        Task<bool> saved = ui.Enter(() => harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.IsTrue(ui.RunUntil(() => saved.IsCompleted && panel.Step == StageStep.Input, StageMachineTests.Limit), "Work offline did not stop the lookup.");
        Assert.StartsWith("Work offline is on", panel.BlockReason);
        Assert.IsFalse(panel.RunCommand.CanExecute(null));
        Assert.AreEqual("The lookup was stopped. No ORCID changes have been applied.", panel.StatusLine);

        ui.Do(() => panel.CloseCommand.Execute(null));
        Assert.StartsWith("Work offline is on", view.OrcidWhyOff);
        Assert.IsFalse(view.OpenOrcidCommand.CanExecute(null));
    }

    // The panel is the view's: it waits while another page, or the
    // Manuscripts view, shows, and the view comes back as it was left.
    [TestMethod]
    public async Task ThePanelWaitsWhileAnotherPageShows()
    {
        AuthorsHarness harness = Harness(out _, out _);
        AuthorsAffiliationsViewModel view = harness.View;
        harness.SelectPerson("Jordan Sample");
        view.OpenOrcidCommand.Execute(null);
        StageViewModel panel = view.Stage.Panel!;
        ((OrcidLookupInput)panel.Adapter.InputPart!).Orcid = FakeOrcid.Id;

        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The Library could not be left with the panel open.");
        Assert.IsTrue(await harness.Navigator.GoAsync(PageRequest.ForPage(PageKey.Library)));
        Assert.AreEqual(LibraryViewModel.AuthorsView, harness.Library.SelectedViewIndex, "The Library came back on its Manuscripts view.");
        Assert.AreSame(panel, view.Stage.Panel, "Leaving the page closed the panel.");
        Assert.AreEqual("Jordan Sample", view.SelectedAuthor?.Name);
        Assert.AreEqual(FakeOrcid.Id, ((OrcidLookupInput)panel.Adapter.InputPart!).Orcid, "The iD typed was lost.");

        harness.Library.SelectedViewIndex = LibraryViewModel.ManuscriptsView;
        harness.Library.SelectedViewIndex = LibraryViewModel.AuthorsView;
        Assert.AreSame(panel, view.Stage.Panel, "The Manuscripts view closed the panel.");
        Assert.AreEqual("Jordan Sample", view.SelectedAuthor?.Name);
    }

    // The other ways in (Form1.Welcome.vb:241-250, Form1.Shell.vb:1981): the
    // Library on its Authors & Affiliations view, with today's line.
    [TestMethod]
    public async Task OrcidWorksOpensAuthorsAndAffiliationsWithTodaysLine()
    {
        const string line = "Select an author, then choose ORCID... to review and import their public works.";
        using MemorySession session = AuthorBooks.Library(out _).Writable();
        var harness = new ImportExportHarness(session);
        ImportExportRow row = harness.Page.OrcidWorksRow;
        Assert.AreEqual("ORCID Works...", row.Text);
        Assert.AreEqual(
            "Public works from an author's ORCID record, reviewed before anything is added. Opens Library > Authors & Affiliations: select the author, then choose ORCID...",
            row.Description);
        Assert.IsTrue(row.IsBuilt && row.WhyOff.Length == 0 && row.Command.CanExecute(null), row.WhyOff);
        Assert.IsTrue(harness.Page.Sections[0].Rows.Contains(row), "ORCID Works... left Bring work in.");

        await harness.Page.OpenOrcidWorksCommand.ExecuteAsync(null);
        var library = harness.Navigator.CurrentPage as LibraryViewModel;
        Assert.IsNotNull(library, "ORCID Works... did not open the Library.");
        Assert.IsTrue(library.IsAuthorsView, "The Library is not on Authors & Affiliations.");
        Assert.AreEqual(line, harness.Log.Last);

        // The rail's Library still begins on Manuscripts and says nothing.
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        int said = harness.Log.Notices.Count;
        Assert.IsTrue(await harness.Navigator.GoAsync(PageRequest.ForPage(PageKey.Library)));
        Assert.IsTrue(((LibraryViewModel)harness.Navigator.CurrentPage!).IsManuscriptsView);
        Assert.AreEqual(said, harness.Log.Notices.Count);

        // The welcome's chip.
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        var board = (BoardViewModel)harness.Navigator.CurrentPage!;
        await board.OpenOrcidWorksCommand.ExecuteAsync(null);
        Assert.IsTrue((harness.Navigator.CurrentPage as LibraryViewModel)?.IsAuthorsView, "The welcome's ORCID works did not open Authors & Affiliations.");
        Assert.AreEqual(line, harness.Log.Last);
    }

    private static AuthorsHarness Harness(out MemorySession session, out AuthorLibraryData library)
    {
        session = AuthorBooks.Library(out library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        return new AuthorsHarness(session);
    }
}
