using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Reports;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.Board.Papers;

namespace PaperRoute.Desktop.Tests.Reports;

// The Pipeline Report and the Route Report without a window (#433, build
// 18, REPORT): each test names the Windows Forms code it pins, in
// ManuscriptPipeline\Forms\ReportForm.vb and Form1.Reports.vb. The pages are
// made over the tests' navigator and a library held in memory
// (ReportHarness), under the fixed day Papers.Today. Every report is the
// core's own (ReportService), built here again from the same records and
// compared; a save writes only into a folder of the test's own, under the
// assembly's storage guard, and opening the saved page is only recorded.
[TestClass]
public sealed class ReportPanelTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-Reports-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    private static ReportHarness Example()
    {
        (List<Manuscript> manuscripts, AuthorLibraryData library) = ExampleLibraryService.Create(Today);
        return new ReportHarness(manuscripts, library);
    }

    // Every manuscript by shelf and then by title, as the window lists them (Form1.Reports.vb:29-31).
    private static List<Manuscript> Listed(ReportHarness harness) =>
        [.. harness.Session.Manuscripts.OrderBy(item => item.Location).ThenBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase)];

    private static string PreparedBy(ReportHarness harness) =>
        (harness.Session.AuthorLibrary?.Authors ?? []).FirstOrDefault(author => author.IsMe)?.DisplayName ?? string.Empty;

    // Pipeline Report... on the example: the window's title, every
    // manuscript by shelf then title with the Pipeline's checked, both boxes
    // checked (ReportForm.vb:72-91, 126), and the preview and the page to
    // save both the core's report of the checked manuscripts with their
    // next deadlines, prepared by the author marked as the person
    // (Form1.Reports.vb:15-36).
    [TestMethod]
    public void ThePipelineReportOfTheExampleIsTheCoresOwn()
    {
        ReportHarness harness = Example();
        List<Manuscript> listed = Listed(harness);
        List<Manuscript> pipeline = [.. listed.Where(item => item.Location == ManuscriptLocation.Pipeline)];
        string expected = ReportService.PipelineReport(pipeline, Today, PreparedBy(harness), includeDeadlines: true);

        ReportPanelViewModel panel = harness.OpenPipeline();

        Assert.AreEqual("Pipeline Report", panel.Title);
        Assert.IsTrue(harness.Insights.HasReport);
        Assert.IsTrue(panel.HasChoices);
        CollectionAssert.AreEqual(listed.Select(ReminderService.SafeManuscriptTitle).ToArray(), panel.Choices.Select(choice => choice.Title).ToArray());
        CollectionAssert.AreEqual(listed.Select(item => item.Location == ManuscriptLocation.Pipeline).ToArray(), panel.Choices.Select(choice => choice.IsChosen).ToArray());
        Assert.IsTrue(pipeline.Count > 0 && pipeline.Count < listed.Count, "The example has manuscripts in and out of the Pipeline.");
        Assert.IsTrue(panel.IncludeDeadlines, "Include the next deadline starts checked.");
        Assert.IsTrue(panel.OpenAfterSaving, "Open in my browser after saving starts checked.");
        Assert.AreEqual(expected, panel.Html);
        Assert.AreEqual(ReportPages.BodyText(expected), ReportPages.OneLine(panel.Document), "The preview does not say what the saved page says.");
        Assert.IsTrue(PreparedBy(harness).Length > 0 && panel.Html.Contains("Prepared by", StringComparison.Ordinal), "The example names who prepared the report.");
        Assert.IsTrue(panel.CanSave);
        Assert.AreEqual(string.Empty, panel.Message);
        Assert.IsFalse(harness.Insights.OpenPipelineReportCommand.CanExecute(null), "The button stays on beside its open panel.");
    }

    // The preview's parts on the example: the title, the line under it, a
    // heading and a table for each shelf checked with the core's columns
    // (the title's column a title, In stage a number), and the foot's note.
    [TestMethod]
    public void ThePipelinePreviewHasThePagesParts()
    {
        ReportHarness harness = Example();
        ReportPanelViewModel panel = harness.OpenPipeline();
        foreach (ReportChoice choice in panel.Choices)
        {
            choice.IsChosen = true;
        }

        Assert.IsTrue(harness.PreviewWait.Fire());
        IReadOnlyList<ReportBlock> blocks = panel.Document.Blocks;
        var title = (ReportHeading)blocks[0];
        var meta = (ReportLine)blocks[1];
        List<string> shelves = [.. blocks.OfType<ReportHeading>().Where(heading => !heading.IsTitle).Select(heading => heading.Text)];
        List<ReportTable> tables = [.. blocks.OfType<ReportTable>()];
        var foot = (ReportLine)blocks[^1];

        Assert.AreEqual(("Manuscript pipeline", true), (title.Text, title.IsTitle));
        Assert.AreEqual(ReportLineKind.Meta, meta.Kind);
        StringAssert.EndsWith(meta.Text, harness.Session.Manuscripts.Count + " manuscripts", StringComparison.Ordinal);
        CollectionAssert.AreEqual(
            new[] { ManuscriptLocation.Pipeline, ManuscriptLocation.Published, ManuscriptLocation.FileDrawer }
                .Where(location => harness.Session.Manuscripts.Any(item => item.Location == location))
                .Select(ReportService.ShelfName)
                .ToArray(),
            shelves,
            "A heading for each shelf with a manuscript, in the core's order.");
        CollectionAssert.AreEqual(shelves, tables.Select(table => table.Name).ToArray(), "Each table is named by its shelf.");
        ReportTable first = tables[0];
        CollectionAssert.AreEqual(new[] { "Manuscript", "Stage", "Journal", "Route", "In stage", "Next deadline" }, first.Columns.Select(column => column.Header).ToArray());
        Assert.AreEqual(ReportColumnKind.Title, first.Columns[0].Kind);
        Assert.AreEqual(ReportColumnKind.Number, first.Columns[4].Kind);
        Assert.AreEqual(ReportColumnKind.Text, first.Columns[5].Kind);
        Assert.AreEqual(harness.Session.Manuscripts.Count, tables.Sum(table => table.Rows.Count));
        StringAssert.StartsWith(first.Rows[0].Name, "Manuscript: " + first.Rows[0].Cells[0] + "; Stage: ", StringComparison.Ordinal);
        Assert.AreEqual(ReportLineKind.Note, foot.Kind);
        StringAssert.EndsWith(foot.Text, "Notes, correspondence, reviewer comments, and files are not included.", StringComparison.Ordinal);
        Assert.AreEqual(ReportPages.BodyText(panel.Html), ReportPages.OneLine(panel.Document));
    }

    // A check changed and the deadline box follow into the preview after
    // today's 250 ms, one preview for a run of changes (SchedulePreview and
    // RefreshPreview, ReportForm.vb:26, 166-178); with none checked Save
    // Report... is off at once (:176) and the preview is the core's empty
    // report.
    [TestMethod]
    public void ChecksAndTheDeadlineBoxRebuildThePreview()
    {
        ReportHarness harness = Example();
        List<Manuscript> listed = Listed(harness);
        string preparedBy = PreparedBy(harness);
        ReportPanelViewModel panel = harness.OpenPipeline();

        string opened = panel.Html;

        panel.IncludeDeadlines = false;
        string beforeTheWait = panel.Html;
        Assert.IsTrue(harness.PreviewWait.Fire());
        string withoutDeadlines = panel.Html;
        ReportChoice other = panel.Choices.First(choice => !choice.IsChosen);
        panel.ToggleCommand.Execute(other);
        List<Manuscript> chosen = [.. listed.Where((_, index) => panel.Choices[index].IsChosen)];
        Assert.IsTrue(harness.PreviewWait.Fire());
        string withOneMore = panel.Html;
        string preview = ReportPages.OneLine(panel.Document);
        foreach (ReportChoice choice in panel.Choices)
        {
            choice.IsChosen = false;
        }

        bool offAtOnce = !panel.CanSave;
        string duringTheRun = panel.Html;
        bool one = harness.PreviewWait.Fire() && !harness.PreviewWait.Fire();

        Assert.AreEqual(opened, beforeTheWait, "The preview was built before the wait ended.");
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), harness.PreviewWait.Delay);
        Assert.IsTrue(offAtOnce, "Save Report... waited for the preview to go off.");
        Assert.AreEqual(withOneMore, duringTheRun, "A run of changes built a preview for each.");
        Assert.IsTrue(one, "A run of changes left more than one preview to build.");
        Assert.AreEqual(
            ReportService.PipelineReport([.. listed.Where(item => item.Location == ManuscriptLocation.Pipeline)], Today, preparedBy, includeDeadlines: false),
            withoutDeadlines);
        Assert.IsFalse(withoutDeadlines.Contains("Next deadline", StringComparison.Ordinal));
        Assert.IsTrue(other.Title.Length > 0 && chosen.Count == listed.Count(item => item.Location == ManuscriptLocation.Pipeline) + 1);
        Assert.AreEqual(ReportService.PipelineReport(chosen, Today, preparedBy, includeDeadlines: false), withOneMore);
        Assert.AreEqual(ReportPages.BodyText(withOneMore), preview);
        Assert.IsEmpty(panel.Chosen);
        Assert.IsFalse(panel.CanSave, "Save Report... is on with no manuscript checked.");
        Assert.IsFalse(panel.SaveCommand.CanExecute(null));
        Assert.AreEqual(ReportService.PipelineReport([], Today, preparedBy, includeDeadlines: false), panel.Html);
        Assert.AreEqual(0, harness.Session.SavesAsked, "A report asked the library to save.");
    }

    // A library with no manuscript: today's line, and no panel (Form1.Reports.vb:24-27).
    [TestMethod]
    public void AnEmptyLibrarySaysTodaysLineAndOpensNothing()
    {
        var harness = new ReportHarness([]);
        harness.Insights.Shown(PageRequest.ForPage(PageKey.Insights));

        harness.Insights.OpenPipelineReportCommand.Execute(null);

        Assert.IsNull(harness.Insights.Report);
        Assert.IsFalse(harness.Insights.HasReport);
        CollectionAssert.AreEqual(new[] { "Add a manuscript before making a pipeline report." }, harness.Desk.Notices);
        Assert.IsEmpty(harness.Dialogs.Asked);
    }

    // Save Report...: the picker under the window's title with today's
    // name; the file is the core's page byte for byte, UTF-8 with no byte
    // order mark; the saved page is opened; the result line names the file;
    // and the panel closes (SaveReport, ReportForm.vb:181-222;
    // Form1.Reports.vb:35-39). Nothing asks the library to save.
    [TestMethod]
    public async Task SaveWritesTheCoresPipelineReportUnderTodaysName()
    {
        ReportHarness harness = Example();
        ReportPanelViewModel panel = harness.OpenPipeline();
        string expected = panel.Html;
        string target = Path.Combine(_root, "Pipeline as saved.html");
        harness.Dialogs.Path = target;
        int closed = 0;
        harness.Insights.ReportClosing += (_, _) => closed++;

        await panel.SaveCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { ("Pipeline Report", "PaperRoute-Pipeline-2026-10-16.html") }, harness.Dialogs.Asked);
        CollectionAssert.AreEqual(ReportPages.Bytes(expected), File.ReadAllBytes(target));
        Assert.AreEqual(ReportService.PipelineReport(panel.Chosen, Today, PreparedBy(harness), includeDeadlines: true), File.ReadAllText(target));
        CollectionAssert.AreEqual(new[] { target }, harness.Dialogs.Opened);
        CollectionAssert.AreEqual(new[] { "Saved the pipeline report to Pipeline as saved.html." }, harness.Desk.Notices);
        Assert.AreEqual(target, panel.SavedPath);
        Assert.IsNull(harness.Insights.Report, "The panel stayed after the save.");
        Assert.AreEqual(1, closed);
        Assert.IsTrue(harness.Insights.OpenPipelineReportCommand.CanExecute(null), "The button stayed off after the panel closed.");
        Assert.AreEqual(0, harness.Session.SavesAsked, "A report asked the library to save.");
        CollectionAssert.AreEqual(new[] { target }, Directory.GetFiles(_root), "The save wrote more than the one file.");
    }

    // A choice changed just before Save Report..., the preview not yet built
    // again: the file holds the choices as they are (CurrentHtml at the save,
    // ReportForm.vb:201), and no wait outlives the closed panel.
    [TestMethod]
    public async Task ASaveBeforeThePreviewFollowsHoldsTheChoicesAsTheyAre()
    {
        ReportHarness harness = Example();
        ReportPanelViewModel panel = harness.OpenPipeline();
        ReportChoice cleared = panel.Choices.First(choice => choice.IsChosen);
        string target = Path.Combine(_root, "At once.html");
        harness.Dialogs.Path = target;

        panel.ToggleCommand.Execute(cleared);
        panel.IncludeDeadlines = false;
        await panel.SaveCommand.ExecuteAsync(null);

        Assert.IsFalse(cleared.IsChosen);
        CollectionAssert.AreEqual(
            ReportPages.Bytes(ReportService.PipelineReport(panel.Chosen, Today, PreparedBy(harness), includeDeadlines: false)),
            File.ReadAllBytes(target),
            "The file holds the preview's choices, not the person's last ones.");
        Assert.IsFalse(harness.PreviewWait.IsPending, "A closed panel still waits to build its preview.");
    }

    // With the box cleared the saved page is not opened; a page that cannot
    // be opened is still saved and said (ReportForm.vb:209-217).
    [TestMethod]
    public async Task OpeningTheSavedPageIsAChoiceAndItsFailureIsNotTheSaves()
    {
        ReportHarness quiet = Example();
        ReportPanelViewModel unopened = quiet.OpenPipeline();
        unopened.OpenAfterSaving = false;
        quiet.Dialogs.Path = Path.Combine(_root, "Not opened.html");
        await unopened.SaveCommand.ExecuteAsync(null);

        ReportHarness failing = Example();
        ReportPanelViewModel panel = failing.OpenPipeline();
        failing.Dialogs.Path = Path.Combine(_root, "Not openable.html");
        failing.Dialogs.OpenFails = true;
        await panel.SaveCommand.ExecuteAsync(null);

        Assert.IsEmpty(quiet.Dialogs.Opened, "The page was opened with the box cleared.");
        Assert.IsTrue(File.Exists(quiet.Dialogs.Path));
        CollectionAssert.AreEqual(new[] { "Saved the pipeline report to Not opened.html." }, quiet.Desk.Notices);
        Assert.HasCount(1, failing.Dialogs.Opened);
        Assert.IsTrue(File.Exists(failing.Dialogs.Path));
        CollectionAssert.AreEqual(new[] { "Saved the pipeline report to Not openable.html." }, failing.Desk.Notices);
        Assert.IsNull(failing.Insights.Report);
    }

    // A report saved under a program's name asks before it is opened, as
    // 1.0.x's did (FileOpenService.OpenRecordedFile): No leaves it closed,
    // and it is saved and said either way.
    [TestMethod]
    [DataRow(1, 0, DisplayName = "No")]
    [DataRow(0, 1, DisplayName = "Yes")]
    public async Task AReportNamedAsAProgramAsksBeforeItOpens(int answer, int opened)
    {
        ReportHarness harness = Example();
        ReportPanelViewModel panel = harness.OpenPipeline();
        string target = Path.Combine(_root, "Pipeline.cmd");
        harness.Dialogs.Path = target;
        harness.Dialogs.Answer = answer;

        await panel.SaveCommand.ExecuteAsync(null);

        WindowQuestion asked = harness.Dialogs.Questions.Single();
        Assert.AreEqual(("Open a Program?", VersionTexts.OpenProgramQuestion(target)), (asked.Caption, asked.Text));
        Assert.HasCount(opened, harness.Dialogs.Opened);
        Assert.IsTrue(File.Exists(target));
        CollectionAssert.AreEqual(new[] { "Saved the pipeline report to Pipeline.cmd." }, harness.Desk.Notices);
    }

    // Cancel in the picker leaves the panel as it was; Cancel in the panel
    // closes it; neither writes a file or says a result (ReportForm.vb:197, 122).
    [TestMethod]
    public async Task CancelWritesNothing()
    {
        ReportHarness harness = Example();
        ReportPanelViewModel panel = harness.OpenPipeline();
        harness.Dialogs.Path = null;

        await panel.SaveCommand.ExecuteAsync(null);
        bool stayed = ReferenceEquals(harness.Insights.Report, panel) && panel.CanSave;
        panel.CancelCommand.Execute(null);

        Assert.HasCount(1, harness.Dialogs.Asked);
        Assert.IsTrue(stayed, "Cancel in the picker closed the panel.");
        Assert.IsNull(harness.Insights.Report, "Cancel left the panel open.");
        Assert.IsNull(panel.SavedPath);
        Assert.IsEmpty(harness.Dialogs.Opened);
        Assert.IsEmpty(harness.Desk.Notices);
        Assert.IsEmpty(Directory.GetFiles(_root));
        Assert.IsFalse(panel.CanSave, "A closed panel can still save.");
    }

    // A file that cannot be written: the panel says so in today's words and
    // why, stays open with its choices, opens nothing and says no result
    // (ReportForm.vb:200-207); a second try at a place that can be written
    // saves and clears the line.
    [TestMethod]
    public async Task AFailedWriteSaysSoAndChangesNothing()
    {
        ReportHarness harness = Example();
        ReportPanelViewModel panel = harness.OpenPipeline();
        panel.IncludeDeadlines = false;
        Assert.IsTrue(harness.PreviewWait.Fire());
        string html = panel.Html;
        string missing = Path.Combine(_root, "no such folder", "Report.html");
        harness.Dialogs.Path = missing;

        await panel.SaveCommand.ExecuteAsync(null);
        (string message, bool has, bool open, bool canSave, bool deadlines) = (panel.Message, panel.HasMessage, ReferenceEquals(harness.Insights.Report, panel), panel.CanSave, panel.IncludeDeadlines);
        int opened = harness.Dialogs.Opened.Count;
        int notices = harness.Desk.Notices.Count;
        string good = Path.Combine(_root, "Report.html");
        harness.Dialogs.Path = good;
        await panel.SaveCommand.ExecuteAsync(null);

        StringAssert.StartsWith(message, "PaperRoute could not save the report." + Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
        Assert.IsTrue(message.Length > ("PaperRoute could not save the report." + Environment.NewLine + Environment.NewLine).Length, "The line does not say why.");
        Assert.IsTrue(has && open && canSave, "A failed write closed the panel or turned Save Report... off.");
        Assert.IsFalse(deadlines, "A failed write changed a choice.");
        Assert.AreEqual((0, 0), (opened, notices), "A failed write opened a page or said a result.");
        Assert.IsFalse(File.Exists(missing));
        CollectionAssert.AreEqual(ReportPages.Bytes(html), File.ReadAllBytes(good));
        Assert.AreEqual(string.Empty, panel.Message);
        Assert.AreEqual(0, harness.Session.SavesAsked);
    }

    // A picker that fails is said in the panel too, and nothing is written.
    [TestMethod]
    public async Task APickerThatFailsIsSaidInThePanel()
    {
        ReportHarness harness = Example();
        ReportPanelViewModel panel = harness.OpenPipeline();
        harness.Dialogs.PickerFault = new InvalidOperationException("The picker is not available.");

        await panel.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual("PaperRoute could not save the report." + Environment.NewLine + Environment.NewLine + "The picker is not available.", panel.Message);
        Assert.AreSame(panel, harness.Insights.Report);
        Assert.IsTrue(panel.CanSave);
        Assert.IsEmpty(Directory.GetFiles(_root));
    }

    // While library work runs the button is off; an open panel reads no
    // record, keeps its preview, turns Save Report... off and says the busy
    // line; when the work has ended the preview is built from what changed.
    [TestMethod]
    public void WhileLibraryWorkRunsNoRecordIsRead()
    {
        ReportHarness harness = Example();
        string preparedBy = PreparedBy(harness);
        ReportPanelViewModel panel = harness.OpenPipeline();
        string before = panel.Html;
        var told = new List<string>();
        panel.PropertyChanged += (_, e) => told.Add(e.PropertyName ?? string.Empty);

        harness.Session.SetWorking(true);
        panel.IncludeDeadlines = false;
        (bool busy, bool canSave, bool command, string why, string during) = (panel.IsBusy, panel.CanSave, panel.SaveCommand.CanExecute(null), panel.WhyNotNow, panel.Html);
        bool toldBusy = told.Contains(nameof(ReportPanelViewModel.IsBusy)) && told.Contains(nameof(ReportPanelViewModel.CanSave));
        harness.Session.SetWorking(false);

        Assert.AreEqual((true, false, false, "Saving your library..."), (busy, canSave, command, why));
        Assert.IsTrue(toldBusy, "The panel was not told that library work began.");
        Assert.AreEqual(before, during, "The preview was built while library work ran.");
        Assert.AreEqual(ReportService.PipelineReport(panel.Chosen, Today, preparedBy, includeDeadlines: false), panel.Html);
        Assert.IsTrue(panel.CanSave && !panel.IsBusy);
        Assert.AreEqual(string.Empty, panel.WhyNotNow);

        var waiting = new ReportHarness([Paper("Waiting")]);
        waiting.Session.SetWorking(true);
        waiting.Insights.Shown(PageRequest.ForPage(PageKey.Insights));
        bool off = !waiting.Insights.OpenPipelineReportCommand.CanExecute(null);
        waiting.Insights.OpenPipelineReportCommand.Execute(null);
        bool none = waiting.Insights.Report is null;
        waiting.Session.SetWorking(false);
        Assert.IsTrue(off && none, "Pipeline Report... opened while library work ran.");
        Assert.IsTrue(waiting.Insights.OpenPipelineReportCommand.CanExecute(null), "Pipeline Report... stayed off after the work ended.");
    }

    // The list follows the library while the panel shows: a manuscript added
    // is listed, checked when it is in the Pipeline, and the checks made stay;
    // leaving the page closes the panel, and a new visit starts without one.
    [TestMethod]
    public void TheListFollowsTheLibraryAndAVisitEndsThePanel()
    {
        Manuscript first = Paper("Alpha");
        Manuscript filed = Paper("Beta", location: ManuscriptLocation.FileDrawer);
        var harness = new ReportHarness([first, filed]);
        ReportPanelViewModel panel = harness.OpenPipeline();
        panel.Choices.Single(choice => choice.Title == "Alpha").IsChosen = false;
        panel.Choices.Single(choice => choice.Title == "Beta").IsChosen = true;

        Manuscript added = Paper("Aardvark");
        harness.Session.Library.Add(added);
        harness.Session.RaiseChanged();
        (string[] titles, bool[] checks, string html) = ([.. panel.Choices.Select(choice => choice.Title)], [.. panel.Choices.Select(choice => choice.IsChosen)], panel.Html);
        harness.Insights.Hidden();
        bool closedByLeaving = harness.Insights.Report is null;
        harness.Insights.Shown(PageRequest.ForPage(PageKey.Insights));

        CollectionAssert.AreEqual(new[] { "Aardvark", "Alpha", "Beta" }, titles);
        CollectionAssert.AreEqual(new[] { true, false, true }, checks);
        Assert.AreEqual(ReportService.PipelineReport([added, filed], Today, string.Empty, includeDeadlines: true), html);
        Assert.IsTrue(closedByLeaving, "The panel stayed when the page was left.");
        Assert.IsNull(harness.Insights.Report, "A new visit began with a report open.");
        Assert.IsFalse(panel.CanSave);
    }

    // Route Report... on each manuscript of the example: the page shows its
    // Route section, the panel has the window's title and no list, and the
    // preview and the page to save are the core's report of the saved
    // record on the session's day (Form1.Reports.vb:45-52).
    [TestMethod]
    public async Task TheRouteReportOfEachExampleManuscriptIsTheCoresOwn()
    {
        ReportHarness harness = Example();
        Assert.IsTrue(harness.Session.Manuscripts.Any(item => item.Submissions.Count > 0), "The example has a manuscript that was sent out.");
        foreach (Manuscript manuscript in harness.Session.Manuscripts)
        {
            string expected = ReportService.RouteReport(manuscript, Today);

            ReportPanelViewModel panel = await harness.OpenRoute(manuscript);

            string title = ReminderService.SafeManuscriptTitle(manuscript);
            Assert.AreEqual(ManuscriptSectionKeys.Route, harness.Page.SelectedSection?.Key, title);
            Assert.IsTrue(harness.Route.HasReport && !harness.Route.ShowsRoute, title);
            Assert.AreEqual("Route Report", panel.Title);
            Assert.IsFalse(panel.HasChoices, title);
            Assert.IsEmpty(panel.Choices);
            Assert.AreEqual(expected, panel.Html, title);
            Assert.AreEqual(ReportPages.BodyText(expected), ReportPages.OneLine(panel.Document), title);
            Assert.IsTrue(panel.CanSave, title);
            Assert.AreEqual(manuscript.Submissions.Count > 0 ? 1 : 0, panel.Document.Blocks.OfType<ReportTable>().Count(), title);
            Assert.AreEqual(
                manuscript.Submissions.Count == 0,
                panel.Document.Blocks.OfType<ReportLine>().Any(line => line.Kind == ReportLineKind.Body && line.Text == "No submissions are recorded yet."),
                title);
            panel.CancelCommand.Execute(null);
            Assert.IsTrue(!harness.Route.HasReport && harness.Route.ShowsRoute, title);
        }

        Assert.IsEmpty(harness.Desk.Notices);
        Assert.AreEqual(0, harness.Session.SavesAsked);
    }

    // The Route Report's parts for a manuscript sent out twice: the title,
    // the line under it, the five figures, the Submissions table with the
    // core's columns, and the foot's two notes, the first led by its bold
    // words.
    [TestMethod]
    public async Task TheRoutePreviewHasThePagesParts()
    {
        Manuscript sent = Paper("A route to report", PaperStage.UnderReview).With(
            Submission(200, (EditorialDecision.RejectedAfterReview, 150, null)),
            Submission(100));
        sent.Submissions[0].JournalName = "First Journal";
        sent.Submissions[1].JournalName = "Second Journal";
        var harness = new ReportHarness([sent]);

        ReportPanelViewModel panel = await harness.OpenRoute(sent);
        IReadOnlyList<ReportBlock> blocks = panel.Document.Blocks;

        Assert.AreEqual(new ReportHeading("A route to report", IsTitle: true), blocks[0]);
        Assert.AreEqual(ReportLineKind.Meta, ((ReportLine)blocks[1]).Kind);
        StringAssert.Contains(((ReportLine)blocks[1]).Text, "Route as of ", StringComparison.Ordinal);
        var summary = (ReportSummary)blocks[2];
        CollectionAssert.AreEqual(
            new[] { "Journals", "Revision rounds", "First submitted", "First submission to acceptance", "First submission to publication" },
            summary.Figures.Select(figure => figure.Term).ToArray());
        Assert.AreEqual("Journals: 2", summary.Figures[0].Name);
        Assert.AreEqual("Not recorded", summary.Figures[3].Value);
        Assert.AreEqual(new ReportHeading("Submissions", IsTitle: false), blocks[3]);
        var table = (ReportTable)blocks[4];
        Assert.AreEqual("Submissions", table.Name);
        CollectionAssert.AreEqual(new[] { "#", "Journal", "Submitted", "Decisions", "First decision", "Outcome", "At the journal" }, table.Columns.Select(column => column.Header).ToArray());
        CollectionAssert.AreEqual(
            new[] { ReportColumnKind.Number, ReportColumnKind.Title, ReportColumnKind.Text, ReportColumnKind.Text, ReportColumnKind.Number, ReportColumnKind.Text, ReportColumnKind.Number },
            table.Columns.Select(column => column.Kind).ToArray());
        Assert.HasCount(2, table.Rows);
        Assert.AreEqual("First Journal", table.Rows[0].Cells[1]);
        Assert.AreEqual("\u2014", table.Rows[1].Cells[4], "An open submission's first decision is the page's dash.");
        StringAssert.StartsWith(table.Rows[1].Name, "#: 2; Journal: Second Journal; Submitted: ", StringComparison.Ordinal);
        var how = (ReportLine)blocks[5];
        var left = (ReportLine)blocks[6];
        Assert.AreEqual(("How this is calculated.", ReportLineKind.Note), (how.Lead, how.Kind));
        StringAssert.StartsWith(how.Text, "Days are calendar days", StringComparison.Ordinal);
        StringAssert.StartsWith(how.Whole, "How this is calculated. Days are", StringComparison.Ordinal);
        Assert.AreEqual((string.Empty, "Notes, correspondence, reviewer comments, and files are not included.", ReportLineKind.Note), (left.Lead, left.Text, left.Kind));
        Assert.HasCount(7, blocks);
    }

    // A manuscript never sent out: the report says the core's line where the
    // table would be, as today's did (ReportService.vb:137-138).
    [TestMethod]
    public async Task AManuscriptNeverSentOutSaysTheCoresLine()
    {
        Manuscript idea = Paper("Never sent", PaperStage.Idea);
        var harness = new ReportHarness([idea]);

        ReportPanelViewModel panel = await harness.OpenRoute(idea);

        Assert.AreEqual(ReportService.RouteReport(idea, Today), panel.Html);
        Assert.IsFalse(panel.Document.Blocks.OfType<ReportTable>().Any());
        Assert.AreEqual(new ReportLine(string.Empty, "No submissions are recorded yet.", ReportLineKind.Body), panel.Document.Blocks[3]);
        Assert.AreEqual(ReportPages.BodyText(panel.Html), ReportPages.OneLine(panel.Document));
        Assert.IsTrue(panel.CanSave);
    }

    // The report is of the saved record, as today's was (FindManuscript,
    // Form1.ManuscriptPage.vb:816): a title typed on the page and not saved
    // is not in it, in its name or in the result line, and the typing stays.
    [TestMethod]
    public async Task TheRouteReportIsOfTheSavedRecordAndKeepsThePagesEdits()
    {
        Manuscript paper = Paper("Saved title").With(Submission(40));
        var harness = new ReportHarness(new NewPageSession(paper));
        ManuscriptEditorViewModel page = await harness.ShowPage(paper);
        page.Sections.OfType<OverviewSection>().Single().TitleText.Text = "Typed, not saved";
        string target = Path.Combine(_root, "Route as saved.html");
        harness.Dialogs.Path = target;

        await page.RouteReportCommand.ExecuteAsync(null);
        ReportPanelViewModel panel = harness.Route.Report ?? throw new AssertFailedException("Route Report... opened no panel.");
        string html = panel.Html;
        await panel.SaveCommand.ExecuteAsync(null);

        Assert.AreEqual(ReportService.RouteReport(paper, Today), html);
        Assert.IsFalse(html.Contains("Typed, not saved", StringComparison.Ordinal));
        CollectionAssert.AreEqual(new[] { ("Route Report", "Saved title - Route.html") }, harness.Dialogs.Asked);
        CollectionAssert.AreEqual(ReportPages.Bytes(html), File.ReadAllBytes(target));
        CollectionAssert.AreEqual(new[] { target }, harness.Dialogs.Opened);
        CollectionAssert.AreEqual(new[] { "Saved the route report to Route as saved.html." }, harness.Desk.Notices);
        Assert.IsNull(harness.Route.Report, "The panel stayed after the save.");
        Assert.IsTrue(page.HasUnsavedWork, "The report dropped the page's edits.");
        Assert.AreEqual("Typed, not saved", page.Copy.Working.Title);
        Assert.AreEqual("Saved title", paper.Title, "The report changed the record.");
        Assert.AreEqual(ManuscriptSectionKeys.Route, page.SelectedSection?.Key);
        Assert.AreEqual(0, harness.Store.Writes, "A report wrote the library.");
    }

    // The Route Report's failed write, as the Pipeline Report's: said in the
    // panel, which stays, with no result line and nothing opened.
    [TestMethod]
    public async Task AFailedRouteWriteSaysSoAndKeepsThePanel()
    {
        Manuscript paper = Paper("Not written").With(Submission(40));
        var harness = new ReportHarness([paper]);
        ReportPanelViewModel panel = await harness.OpenRoute(paper);
        harness.Dialogs.Path = Path.Combine(_root, "no such folder", "Route.html");

        await panel.SaveCommand.ExecuteAsync(null);

        StringAssert.StartsWith(panel.Message, "PaperRoute could not save the report." + Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
        Assert.AreSame(panel, harness.Route.Report);
        Assert.IsEmpty(harness.Dialogs.Opened);
        Assert.IsEmpty(harness.Desk.Notices);
        Assert.IsEmpty(Directory.GetFiles(_root));
    }

    // The item is on for a saved record on a library that saves nothing (a
    // report writes no record), off while library work runs, when the More
    // button is told; run anyway while work runs it opens nothing and says
    // the busy line. A manuscript opened next has no report of the last one.
    [TestMethod]
    public async Task TheRouteReportItemFollowsWhatShows()
    {
        Manuscript paper = Paper("Shown").With(Submission(40));
        Manuscript other = Paper("Another");
        var harness = new ReportHarness([paper, other]);
        Assert.IsTrue(harness.Session.IsReadOnly, "The tests' library saves nothing.");
        ManuscriptEditorViewModel page = await harness.ShowPage(paper);
        (bool on, bool more, bool canDelete) = (page.CanRouteReport, page.ShowsMoreActions, page.CanDeleteManuscript);
        var told = new List<string>();
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ManuscriptEditorViewModel.ShowsMoreActions) or nameof(ManuscriptEditorViewModel.CanRouteReport))
            {
                told.Add(e.PropertyName + "=" + (e.PropertyName == nameof(ManuscriptEditorViewModel.CanRouteReport) ? page.CanRouteReport : page.ShowsMoreActions));
            }
        };

        harness.Session.SetWorking(true);
        (bool onWhileBusy, bool commandWhileBusy) = (page.CanRouteReport, page.RouteReportCommand.CanExecute(null));
        await page.RouteReportCommand.ExecuteAsync(null);
        bool openedWhileBusy = harness.Route.HasReport;
        harness.Session.SetWorking(false);
        await page.RouteReportCommand.ExecuteAsync(null);
        bool opened = harness.Route.HasReport;
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, other.Id)));
        bool keptForAnother = harness.Route.HasReport;

        Assert.AreEqual((true, true, false), (on, more, canDelete), "Route Report... is off on a library that saves nothing.");
        Assert.AreEqual((false, false, false), (onWhileBusy, commandWhileBusy, openedWhileBusy), "Route Report... ran while library work ran.");
        CollectionAssert.AreEqual(new[] { "Saving your library..." }, harness.Desk.Notices);
        CollectionAssert.AreEqual(
            new[] { "CanRouteReport=False", "ShowsMoreActions=False", "CanRouteReport=True", "ShowsMoreActions=True" },
            told,
            "The More menu was not told as the work began and ended.");
        Assert.IsTrue(opened, "Route Report... stayed off after the work ended.");
        Assert.IsFalse(keptForAnother, "Another manuscript shows the last one's report.");
    }

    // The report closes with the page: leaving for the Board ends it, and the
    // same manuscript opened again at its Route shows the route.
    [TestMethod]
    public async Task LeavingTheManuscriptPageClosesTheRouteReport()
    {
        Manuscript paper = Paper("Left").With(Submission(40));
        var harness = new ReportHarness([paper]);
        ReportPanelViewModel panel = await harness.OpenRoute(paper);
        RouteSection route = harness.Route;

        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        bool closed = route.Report is null;
        Assert.IsTrue(await harness.Navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route)));

        Assert.IsTrue(closed, "The report stayed open when the page was left.");
        Assert.AreEqual(ManuscriptSectionKeys.Route, harness.Page.SelectedSection?.Key);
        Assert.IsTrue(harness.Route.ShowsRoute && !harness.Route.HasReport, "The last visit's report stands where the route should.");
        Assert.IsFalse(panel.CanSave, "A closed panel can still save.");
        Assert.IsEmpty(harness.Desk.Notices);
    }

    // A new manuscript the library does not hold yet has no saved record to
    // report (FindManuscript answered Nothing, Form1.Reports.vb:47): the
    // item is off, and with Delete Manuscript off too the More button hides.
    [TestMethod]
    public async Task ANewManuscriptHasNoRouteReport()
    {
        var harness = new ReportHarness(new NewPageSession(Paper("Held already")));
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.IsTrue(await harness.Navigator.GoAsync(PageRequest.NewManuscript()));
        ManuscriptEditorViewModel page = harness.Page;

        await page.RouteReportCommand.ExecuteAsync(null);

        Assert.IsTrue(page.IsNewManuscript);
        Assert.AreEqual((false, false, false), (page.CanRouteReport, page.RouteReportCommand.CanExecute(null), page.ShowsMoreActions));
        Assert.IsFalse(harness.Route.HasReport, "Route Report... opened for a manuscript the library does not hold.");
        Assert.IsEmpty(harness.Desk.Notices);
    }

    // The suggested names (Form1.Reports.vb:35, 49-51): the day as
    // yyyy-MM-dd; the title's first 60 characters without those a file's
    // name cannot hold, trimmed; an untitled manuscript by the name a result
    // line gives it. The same on every system.
    [TestMethod]
    public void TheSuggestedNamesAreTodays()
    {
        string sixty = new string('a', 58) + "b c";
        Assert.AreEqual("PaperRoute-Pipeline-2027-01-05.html", ReportWords.PipelineFileName(new DateTime(2027, 1, 5, 23, 59, 0)));
        Assert.AreEqual("A plain title - Route.html", ReportWords.RouteFileName(Paper("A plain title")));
        Assert.AreEqual("Whatif then AB - Route.html", ReportWords.RouteFileName(Paper("What:if? <then> \"A/B\\\" |*")));
        Assert.AreEqual(new string('a', 58) + "b - Route.html", ReportWords.RouteFileName(Paper(sixty + "d")), "Sixty characters, then trimmed.");
        Assert.AreEqual(ReminderService.SafeManuscriptTitle(Paper(string.Empty)) + " - Route.html", ReportWords.RouteFileName(Paper(string.Empty)));
        Assert.AreEqual("Saved the route report to Name.html.", ReportWords.Saved(ReportWords.SavedRouteStart, Path.Combine(_root, "Name.html")));
    }

    // A text that is no page of the core's is refused, and an element the
    // reader does not know keeps its words.
    [TestMethod]
    public void TheReaderKeepsEveryWordAndRefusesWhatIsNoPage()
    {
        ReportDocument document = ReportDocument.Read(
            "<html><body><header><h1>T &amp; U</h1></header><section><p>One <em>two</em>\r\n  three</p><ul><li>kept</li></ul></section><footer>End</footer></body></html>");

        Assert.ThrowsExactly<FormatException>(() => ReportDocument.Read("no page"));
        Assert.AreEqual(new ReportHeading("T & U", IsTitle: true), document.Blocks[0]);
        Assert.AreEqual(new ReportLine(string.Empty, "One two three", ReportLineKind.Body), document.Blocks[1]);
        Assert.AreEqual("T & U One two three kept End", ReportPages.OneLine(document));
        Assert.IsEmpty(ReportDocument.Empty.Blocks);
    }
}
