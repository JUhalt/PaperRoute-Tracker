using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Fill Blanks from Crossref... on the Import & Export page, with no window
// (#422, build 7, STAGEFILL): when its command is on and why not, the panel
// in the place of the commands, and the page left and changed while it is open.
[TestClass]
public sealed class FillBlanksModelTests
{
    [TestInitialize]
    public void Start() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void End() => OnlineAccess.ResetForTests();

    [TestMethod]
    public void TheCommandIsOnWithTodaysWordsAndOpensThePanelInThePage()
    {
        using MemorySession session = Library();
        ImportExportViewModel page = new ExportHarness(session).Page;
        ImportExportRow row = page.FillBlanksRow;
        Assert.AreEqual("Fill Blanks from Crossref...", row.Text);
        Assert.AreEqual("For manuscripts with a DOI: fills empty fields such as the journal, date, volume, and pages, after showing every change. It never replaces a value.", row.Description);
        Assert.IsTrue(row.IsBuilt && row.WhyOff.Length == 0 && row.Command.CanExecute(null), row.WhyOff);

        row.Command.Execute(null);
        Assert.IsTrue(page.Stage.IsOpen);
        Assert.IsFalse(page.AreCommandsShown, "The commands stayed beside the panel.");
        Assert.AreEqual("Fill Blanks from Crossref", page.Stage.Panel!.Texts.Title);
        page.Stage.Panel.CloseCommand.Execute(null);
        Assert.IsTrue(page.AreCommandsShown);

        // A library with no DOI opens it, as today, and is told where to add one.
        using var none = new MemorySession([Papers.Paper("No DOI")], Papers.Today).Writable();
        ImportExportViewModel empty = new ExportHarness(none).Page;
        empty.OpenFillBlanksCommand.Execute(null);
        Assert.StartsWith("No manuscript has a DOI yet.", empty.Stage.Panel!.InputProblems.Single().Message);
    }

    [TestMethod]
    public async Task TheCommandIsOffWithItsReasonWhereItCouldNotFinish()
    {
        using MemorySession session = Library();
        session.SavesSettings = true;
        var harness = new ExportHarness(session);
        ImportExportRow row = harness.Page.FillBlanksRow;

        session.SetWorking(true);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(LibraryWrites.WhyNotNow(session), row.WhyOff);
        Assert.IsFalse(row.Command.CanExecute(null));
        session.SetWorking(false);
        harness.Dispatcher.RunAll();
        Assert.IsTrue(row.Command.CanExecute(null), "The command stayed off after the save.");

        session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.StartsWith("Work offline is on", row.WhyOff);
        Assert.IsFalse(row.Command.CanExecute(null));
        session.Settings.OnlineServices.WorkOffline = false;
        session.Settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.Crossref);
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.StartsWith("DOI lookup (Crossref) is turned off", row.WhyOff);

        using MemorySession readOnly = Library();
        readOnly.IsReadOnly = true;
        ImportExportRow muted = new ExportHarness(readOnly).Page.FillBlanksRow;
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
        harness.Page.OpenFillBlanksCommand.Execute(null);
        StageViewModel panel = harness.Page.Stage.Panel!;
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        session.Library.Add(WithDoi("Added Study", "10.1000/added"));
        session.RaiseChanged();
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)));

        Assert.AreSame(panel, harness.Page.Stage.Panel, "Leaving the page closed the panel.");
        Assert.AreEqual("Look Up 2 Manuscripts", panel.RunLabel);
        session.Library.RemoveAt(0);
        session.RaiseChanged();
        Assert.AreEqual("Look Up 1 Manuscript", panel.RunLabel, "The open list does not follow the library.");
    }

    [TestMethod]
    public void TheFillGoesThroughThePageToTheSession()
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
        StageViewModel panel = harness.Page.Stage.Panel!;
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);
        string before = JsonSerializer.Serialize(session.Library);
        Assert.AreEqual(0, session.SavesAsked);
        ui.Do(() => panel.ApplyCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => !harness.Page.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreEqual(1, session.SavesAsked);
        Assert.AreNotEqual(before, JsonSerializer.Serialize(session.Library));
        Assert.AreEqual("Filled 9 empty fields from Crossref.", harness.Log.Last);
    }

    private static MemorySession Library() => new MemorySession([WithDoi("A Study", "10.1000/study")], Papers.Today).Writable();

    private static Manuscript WithDoi(string title, string doi)
    {
        Manuscript manuscript = Papers.Paper(title);
        manuscript.Metadata.Doi = doi;
        return manuscript;
    }
}
