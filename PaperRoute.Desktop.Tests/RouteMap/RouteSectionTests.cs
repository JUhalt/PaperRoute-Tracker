using System.Globalization;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.RouteMap;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.RouteMap;

// The Route section's view model (#429, build 14): the saved record's
// waypoints in route order with today's words, the map's words, and a
// waypoint's section (ManuscriptEditorViewModel.ShowWaypointAsync): the
// section the core names, or the Overview while that one is not built, with
// the unsaved edits kept; nothing while library work runs; the same on a
// library that saves nothing. With no window.
[TestClass]
public sealed class RouteSectionTests
{
    private const string Title = "A paper on the route";

    // The rows are the core's waypoints in the core's order, each with
    // today's words; the summary line, the map, and the line on the first
    // and last rows as today's window draws them.
    [TestMethod]
    public void TheRouteShowsTheSavedRecordsWaypointsInRouteOrder()
    {
        using var culture = new EnglishDates();
        Manuscript paper = Revised();
        (ManuscriptEditorViewModel frame, RouteSection route) = Frame(paper);

        ManuscriptRoute expected = ManuscriptRouteProjectionService.Project(paper);
        CollectionAssert.AreEqual(
            expected.Waypoints.Select(point => point.Kind + " " + point.EventDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray(),
            route.Waypoints.Select(row => row.Kind + " " + row.Waypoint.EventDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray());
        Assert.AreEqual("Revision  •  1 submission  •  0 rejections  •  0 tracked versions", route.Summary);
        Assert.IsTrue(route.HasWaypoints);
        Assert.IsFalse(route.ShowsEmpty);
        Assert.IsTrue(route.HasMap, "A submission is recorded, so the map shows.");
        Assert.IsFalse(route.Waypoints[0].LineAbove);
        Assert.IsTrue(route.Waypoints[0].LineBelow);
        Assert.IsTrue(route.Waypoints[^1].LineAbove);
        Assert.IsFalse(route.Waypoints[^1].LineBelow);

        WaypointRow submitted = route.Waypoints.Single(row => row.Kind == ManuscriptRouteWaypointKind.Submission);
        Assert.AreEqual("SUBMISSION", submitted.KindText);
        Assert.AreEqual("Submitted to Journal", submitted.Title);
        Assert.AreEqual("Aug 17, 2026", submitted.DateText);
        Assert.AreEqual("Journal manuscript ID: JNL-42", submitted.Detail);
        Assert.AreEqual("Open in Manuscript: Submitted to Journal, Aug 17, 2026", submitted.OpenName);

        WaypointRow decided = route.Waypoints.Single(row => row.Kind == ManuscriptRouteWaypointKind.Decision);
        Assert.AreEqual("DECISION", decided.KindText);
        Assert.AreEqual("Major revision - Journal", decided.Title);
        StringAssert.Contains(decided.Detail, "Revision deadline: Oct 30, 2026");
        Assert.AreSame(frame.Sections[0], frame.SelectedSection, "Reading the route selects nothing.");
    }

    // #161 question 6, its default: the Route shows the saved record, as
    // today's window did, so an unsaved change to the working copy does not
    // reach it; a save (the header read again) does.
    [TestMethod]
    public void TheRouteShowsTheSavedRecordNotTheUnsavedEdits()
    {
        Manuscript paper = Revised();
        (ManuscriptEditorViewModel frame, RouteSection route) = Frame(paper);
        int rows = route.Waypoints.Count;

        frame.Copy.Working.Submissions.Clear();
        route.Refresh();

        Assert.HasCount(rows, route.Waypoints, "The unsaved working copy reached the Route.");
        Assert.AreSame(paper, frame.RouteRecord, "The Route reads the store's saved record.");
    }

    // Today's words, kind by kind (ManuscriptRouteViewForm.vb:1154-1658).
    [TestMethod]
    public void TheWordsAreTodays()
    {
        using var culture = new EnglishDates();
        var paper = new Manuscript { Title = Title, CurrentStage = PaperStage.UnderReview };
        var managed = new ManuscriptVersion { Label = "Draft 2", IsManagedCopy = true };
        var linked = new ManuscriptVersion { Label = " ", LocalFilePath = "paper.docx" };
        paper.Versions.Add(managed);
        paper.Versions.Add(linked);
        paper.CurrentVersionId = managed.Id;

        Assert.AreEqual("Under Review", RouteTexts.Title(paper, Point(ManuscriptRouteWaypointKind.Stage, PaperStage.UnderReview)));
        Assert.AreEqual("Stage change", RouteTexts.Title(paper, Point(ManuscriptRouteWaypointKind.Stage)));
        Assert.AreEqual("Currently In Press", RouteTexts.Title(paper, Point(ManuscriptRouteWaypointKind.CurrentState, PaperStage.InPress)));
        Assert.AreEqual("Current manuscript state", RouteTexts.Title(paper, Point(ManuscriptRouteWaypointKind.CurrentState)));
        Assert.AreEqual("Submitted to journal", RouteTexts.Title(paper, Point(ManuscriptRouteWaypointKind.Submission)));
        Assert.AreEqual("Editorial decision", RouteTexts.Title(paper, Point(ManuscriptRouteWaypointKind.Decision)));
        Assert.AreEqual("Desk rejected - J", RouteTexts.Title(paper, new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Decision, Decision = EditorialDecision.DeskRejected, JournalName = "J" }));
        Assert.AreEqual("Draft 2", RouteTexts.Title(paper, new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Version, VersionId = managed.Id }));
        Assert.AreEqual("Historical manuscript version", RouteTexts.Title(paper, new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Version, VersionId = linked.Id }));
        Assert.AreEqual("Moved to File Drawer", RouteTexts.Title(paper, Point(ManuscriptRouteWaypointKind.FileDrawer)));

        Assert.AreEqual("Snapshot stored in the PaperRoute Library", RouteTexts.Detail(paper, new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Version, VersionId = managed.Id }));
        Assert.AreEqual("Externally linked file" + Environment.NewLine + "a note", RouteTexts.Detail(paper, new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Version, VersionId = linked.Id, Note = " a note " }));
        Assert.AreEqual("File Drawer", RouteTexts.Detail(paper, new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.CurrentState, Location = ManuscriptLocation.FileDrawer }));
        Assert.AreEqual("Version: Draft 2 (current), Tracked version, Tracked version", RouteTexts.RelatedVersions(paper, new ManuscriptRouteWaypoint
        {
            Kind = ManuscriptRouteWaypointKind.Submission,
            RelatedVersionIds = [managed.Id, linked.Id, Guid.NewGuid()],
        }));

        string[] badges = [.. RouteTexts.Badges(new ManuscriptRouteWaypoint
        {
            Kind = ManuscriptRouteWaypointKind.Decision,
            IsCurrent = true,
            ContainsCurrentVersion = true,
            IsRerouteSource = true,
            RevisionRoundNumber = 2,
            HasUnresolvedLink = true,
        }).Select(badge => badge.Text + (badge.HasHelp ? " (help)" : string.Empty))];
        CollectionAssert.AreEqual(new[] { "CURRENT STATE (help)", "CURRENT VERSION (help)", "REROUTED", "REVISION 2", "HISTORICAL LINK" }, badges);
        Assert.AreEqual("CURRENT VERSION", RouteTexts.Badges(new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Version, IsCurrent = true, ContainsCurrentVersion = true }).Single().Text);

        CollectionAssert.AreEqual(
            new[] { "Editorial decision", "Rejected", "Desk rejected", "Rejected after review", "Major revision", "Minor revision", "Revise and resubmit", "Accepted", "Withdrawn" },
            Enum.GetValues<EditorialDecision>().Select(RouteTexts.FormatDecision).ToArray());
        CollectionAssert.AreEqual(
            new[] { "STAGE", "SUBMISSION", "DECISION", "VERSION", "CURRENT STATE", "FILE DRAWER" },
            Enum.GetValues<ManuscriptRouteWaypointKind>().Select(RouteTexts.KindText).ToArray());
    }

    // The ink of a marker and its kind's word, by today's rule (:1532-1597).
    [TestMethod]
    public void EachWaypointHasTodaysInk()
    {
        Assert.AreEqual("AccentBrush", RouteTexts.InkKey(new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Version, IsCurrent = true }));
        Assert.AreEqual("DangerBrush", RouteTexts.InkKey(new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Decision, Decision = EditorialDecision.RejectedAfterReview }));
        Assert.AreEqual("SuccessBrush", RouteTexts.InkKey(new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Decision, Decision = EditorialDecision.Accepted }));
        Assert.AreEqual("WarningBrush", RouteTexts.InkKey(new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Decision, Decision = EditorialDecision.MinorRevision }));
        Assert.AreEqual("AccentSecondaryBrush", RouteTexts.InkKey(new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Decision, Decision = EditorialDecision.Withdrawn }));
        Assert.AreEqual("AccentSecondaryBrush", RouteTexts.InkKey(Point(ManuscriptRouteWaypointKind.Submission)));
        Assert.AreEqual("WarningBrush", RouteTexts.InkKey(Point(ManuscriptRouteWaypointKind.FileDrawer)));
        Assert.AreEqual("SecondaryTextBrush", RouteTexts.InkKey(Point(ManuscriptRouteWaypointKind.Version)));
        Assert.AreEqual("StageUnderReviewForegroundBrush", RouteTexts.InkKey(Point(ManuscriptRouteWaypointKind.Stage, PaperStage.UnderReview)));
        Assert.AreEqual("AccentBrush", RouteTexts.InkKey(Point(ManuscriptRouteWaypointKind.CurrentState)));
    }

    // The map's words (RouteMapStyle.Summary, DayTotals; the form's title).
    [TestMethod]
    public void TheMapsWordsAreTodays()
    {
        var map = new ManuscriptPipeline.Services.RouteMap();
        map.Segments.Add(new RouteSegment { Kind = RouteSegmentKind.Journal, Start = new DateTime(2026, 1, 1), Finish = new DateTime(2026, 2, 1), JournalName = "A" });
        map.Segments.Add(new RouteSegment { Kind = RouteSegmentKind.Author, Start = new DateTime(2026, 2, 1), Finish = new DateTime(2026, 2, 2) });
        map.Segments.Add(new RouteSegment { Kind = RouteSegmentKind.Journal, Start = new DateTime(2026, 2, 2), Finish = new DateTime(2026, 3, 1), JournalName = "B" });
        map.Markers.Add(new RouteMarker { Kind = RouteMarkerKind.Submitted, MarkerDate = new DateTime(2026, 1, 1), JournalName = "A" });
        map.Markers.Add(new RouteMarker { Kind = RouteMarkerKind.Decision, MarkerDate = new DateTime(2026, 3, 1), Decision = EditorialDecision.Accepted, JournalName = "B" });
        var model = new RouteMapModel(map);

        Assert.AreEqual(map.TotalDays + " days from first submission to the last decision", model.Title);
        CollectionAssert.AreEqual(new[] { "58 days with the journals", "1 day with you" }, model.Legend.Select(item => item.Text).ToArray());
        Assert.AreEqual(map.TotalDays + " days from first submission to the last decision: 58 days with the journals, 1 day with you.", model.Summary);
        Assert.AreEqual("Route drawn to scale. " + model.Summary, model.AccessibleName);
        Assert.HasCount(model.Steps.Count, model.Key);
        Assert.IsFalse(model.HasNotRecorded);

        var empty = new RouteMapModel(new ManuscriptPipeline.Services.RouteMap());
        Assert.AreEqual(RouteMapModel.EmptySummary, empty.Summary);
        Assert.IsTrue(empty.IsEmpty);
    }

    // The section a waypoint refers to, as the core names it.
    [TestMethod]
    [DataRow(ManuscriptRouteWaypointKind.Version, "Versions")]
    [DataRow(ManuscriptRouteWaypointKind.Submission, "Submissions")]
    [DataRow(ManuscriptRouteWaypointKind.Decision, "Submissions")]
    [DataRow(ManuscriptRouteWaypointKind.Stage, "Overview")]
    [DataRow(ManuscriptRouteWaypointKind.CurrentState, "Overview")]
    [DataRow(ManuscriptRouteWaypointKind.FileDrawer, "Overview")]
    public void AWaypointsSectionIsTheOneTheCoreNames(ManuscriptRouteWaypointKind kind, string key) =>
        Assert.AreEqual(key, ManuscriptEditorViewModel.WaypointSectionKey(Point(kind)));

    // The done test (#429): opening a waypoint shows its section through the
    // navigator, the Overview while that section is not built, and keeps the
    // unsaved edit: nothing is read again and nothing is asked. A section
    // the page has is asked to show the waypoint's own item (TryShow).
    [TestMethod]
    public async Task AWaypointShowsItsSectionAndKeepsUnsavedEdits()
    {
        Manuscript paper = Revised();
        var session = new MemorySession([paper], Papers.Today).Writable();
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route)));
        var frame = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        RouteSection route = frame.Sections.OfType<RouteSection>().Single();
        Assert.AreSame(route, frame.SelectedSection, "View route lands on the Route section.");

        frame.Sections.OfType<OverviewSection>().Single().TitleText.Text = "An edited title";
        Assert.IsTrue(frame.HasUnsavedWork);
        int token = frame.Copy.Token;

        WaypointRow decision = route.Waypoints.Single(row => row.Kind == ManuscriptRouteWaypointKind.Decision);
        Assert.IsTrue(await route.OpenAsync(decision));
        string expected = ManuscriptSectionKeys.Submissions;
        Assert.AreEqual(expected, frame.SelectedSection?.Key);
        Assert.AreEqual(decision.Waypoint.SubmissionId, frame.Sections.OfType<SubmissionsSection>().Single().SelectedRow?.Id);
        Assert.AreEqual(PageRequest.ManuscriptAt(paper.Id, expected), navigator.Current);
        Assert.AreEqual("An edited title", frame.Copy.Working.Title, "The unsaved edit was lost.");
        Assert.AreEqual(token, frame.Copy.Token, "The record was read again.");
        Assert.IsTrue(frame.HasUnsavedWork);

        // Back on the Route, the same waypoint's section again: selected again.
        Assert.IsTrue(frame.ShowSection(ManuscriptSectionKeys.Route));
        await decision.OpenCommand.ExecuteAsync(null);
        Assert.AreEqual(expected, frame.SelectedSection?.Key);
        Assert.AreEqual("An edited title", frame.Copy.Working.Title);

        // A page with the waypoint's section shows it and asks it to show the item.
        var store = new FakeManuscriptStore([paper]);
        var submissions = new ShowingSection(ManuscriptSectionKeys.Submissions);
        var own = new ManuscriptEditorViewModel(store, new NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), [new StandInSection(ManuscriptSectionKeys.Overview), submissions]);
        Assert.IsTrue(own.Open(paper.Id));
        Assert.IsTrue(await own.ShowWaypointAsync(decision.Waypoint));
        Assert.AreSame(submissions, own.SelectedSection);
        Assert.AreSame(decision.Waypoint, submissions.Shown.Single());

        // A version's section, not built on this page: the Overview.
        Assert.IsTrue(await own.ShowWaypointAsync(new ManuscriptRouteWaypoint { Kind = ManuscriptRouteWaypointKind.Version }));
        Assert.AreEqual(ManuscriptSectionKeys.Overview, own.SelectedSection?.Key);
        Assert.HasCount(1, submissions.Shown);
    }

    // A waypoint of an older version or an older submission (TryShow, today's
    // ApplyPendingRouteNavigation): its section shows with that row selected,
    // not the row the section starts on (the current version, the most recent
    // submission), and the unsaved edit stays.
    [TestMethod]
    [DataRow(ManuscriptRouteWaypointKind.Version)]
    [DataRow(ManuscriptRouteWaypointKind.Submission)]
    public async Task AWaypointSelectsItsOwnRowAndKeepsUnsavedEdits(ManuscriptRouteWaypointKind kind)
    {
        Manuscript paper = Papers.Waiting(Title, 30).With(Papers.Submission(200, (EditorialDecision.Rejected, 150, null)));
        paper.Submissions[1].JournalName = "Older Journal";
        var first = new ManuscriptVersion { Id = Guid.NewGuid(), Label = "First draft", CreatedDate = Papers.Today.AddDays(-300) };
        var second = new ManuscriptVersion { Id = Guid.NewGuid(), Label = "Second draft", CreatedDate = Papers.Today.AddDays(-250) };
        paper.Versions = [first, second];
        paper.CurrentVersionId = second.Id;
        var session = new MemorySession([paper], Papers.Today).Writable();
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route)));
        var frame = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        RouteSection route = frame.Sections.OfType<RouteSection>().Single();
        VersionsSection versions = frame.Sections.OfType<VersionsSection>().Single();
        SubmissionsSection submissions = frame.Sections.OfType<SubmissionsSection>().Single();
        Assert.AreEqual(second.Id, versions.SelectedRow?.Id, "The Versions section starts on the current version.");
        Assert.AreEqual(paper.Submissions[0].Id, submissions.SelectedRow?.Id, "The Submissions section starts on the most recent.");
        frame.Sections.OfType<OverviewSection>().Single().TitleText.Text = "An edited title";
        int token = frame.Copy.Token;

        WaypointRow older = route.Waypoints.Single(row => row.Kind == kind &&
            (kind == ManuscriptRouteWaypointKind.Version ? row.Waypoint.VersionId == first.Id : row.Waypoint.SubmissionId == paper.Submissions[1].Id));
        Assert.IsTrue(await route.OpenAsync(older));

        string key = kind == ManuscriptRouteWaypointKind.Version ? ManuscriptSectionKeys.Versions : ManuscriptSectionKeys.Submissions;
        Assert.AreEqual(key, frame.SelectedSection?.Key);
        Assert.AreEqual(PageRequest.ManuscriptAt(paper.Id, key), navigator.Current);
        Guid? selected = kind == ManuscriptRouteWaypointKind.Version ? versions.SelectedRow?.Id : submissions.SelectedRow?.Id;
        Assert.AreEqual(kind == ManuscriptRouteWaypointKind.Version ? first.Id : paper.Submissions[1].Id, selected, "The waypoint's own row is not selected.");
        Assert.AreEqual("An edited title", frame.Copy.Working.Title, "The unsaved edit was lost.");
        Assert.AreEqual(token, frame.Copy.Token, "The record was read again.");
        Assert.IsTrue(frame.HasUnsavedWork);
    }

    // While library work runs no waypoint moves the page, and nothing changes.
    [TestMethod]
    public async Task NothingMovesWhileLibraryWorkRuns()
    {
        Manuscript paper = Revised();
        var session = new MemorySession([paper], Papers.Today).Writable();
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route)));
        var frame = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        RouteSection route = frame.Sections.OfType<RouteSection>().Single();

        session.SetWorking(true);
        Assert.IsFalse(await route.OpenAsync(route.Waypoints[0]));
        Assert.AreSame(route, frame.SelectedSection);
        Assert.AreEqual(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route), navigator.Current);

        session.SetWorking(false);
        Assert.IsTrue(await route.OpenAsync(route.Waypoints[0]));
    }

    // On a library that saves nothing the Route reads and opens as anywhere:
    // it changes nothing.
    [TestMethod]
    public async Task OnALibraryThatSavesNothingTheRouteStillOpensItsWaypoints()
    {
        Manuscript paper = Revised();
        var session = new MemorySession([paper], Papers.Today);
        Assert.IsTrue(session.IsReadOnly);
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Route)));
        var frame = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        RouteSection route = frame.Sections.OfType<RouteSection>().Single();

        Assert.IsTrue(route.HasWaypoints);
        Assert.IsTrue(route.HasMap);
        Assert.IsFalse(route.HasPendingInput());
        Assert.IsEmpty(route.Problems());
        Assert.IsTrue(await route.OpenAsync(route.Waypoints[^1]));
        Assert.AreNotSame(route, frame.SelectedSection);
        Assert.IsFalse(frame.HasUnsavedWork);
    }

    // A record with no submission: waypoints, but no map.
    [TestMethod]
    public void ARecordWithNoSubmissionHasNoMap()
    {
        (_, RouteSection route) = Frame(Papers.Paper(Title));
        Assert.IsFalse(route.HasMap);
        Assert.AreEqual(RouteMapModel.EmptySummary, route.Map?.Summary);
        Assert.AreEqual(route.Waypoints.Count == 0, route.ShowsEmpty);
    }

    // A new manuscript (#425) is not in the library yet, so it has no saved
    // route: the Route says so with today's empty line, and no map.
    [TestMethod]
    public async Task ANewManuscriptsRouteSaysItHasNone()
    {
        NewPageShell shell = await NewPageShell.Start(new NewPageSession(Revised()));
        ManuscriptEditorViewModel frame = await shell.Add();
        Assert.IsTrue(frame.IsNewManuscript);
        RouteSection route = frame.Sections.OfType<RouteSection>().Single();

        Assert.IsNull(frame.RouteRecord);
        Assert.IsFalse(route.HasWaypoints);
        Assert.IsFalse(route.HasMap);
        Assert.IsTrue(route.ShowsEmpty, "The new manuscript's Route shows nothing under its header.");
    }

    // A revision: submitted 60 days before the test's day with a journal's
    // number, a major revision 30 days before it, due in 14 days.
    private static Manuscript Revised()
    {
        Manuscript paper = Papers.Revision(Title, 14);
        paper.Submissions[0].ManuscriptNumber = "JNL-42";
        return paper;
    }

    private static ManuscriptRouteWaypoint Point(ManuscriptRouteWaypointKind kind, PaperStage? stage = null) =>
        new() { Kind = kind, Stage = stage, EventDate = Papers.Today };

    // A frame with no shell over the record, its Route made over it.
    private static (ManuscriptEditorViewModel Frame, RouteSection Route) Frame(Manuscript paper)
    {
        var store = new FakeManuscriptStore([paper]);
        var frame = new ManuscriptEditorViewModel(store, new NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), [new StandInSection(ManuscriptSectionKeys.Overview)]);
        var route = new RouteSection(frame);
        Assert.IsTrue(frame.Open(paper.Id));
        route.Attach(frame.Copy);
        return (frame, route);
    }

    // A section that shows a waypoint's item, and remembers each it showed.
    private sealed class ShowingSection(string key) : IManuscriptSection
    {
        public event EventHandler? PendingChanged
        {
            add { }
            remove { }
        }

        public List<ManuscriptRouteWaypoint> Shown { get; } = [];

        public string Key { get; } = key;

        public string Title => Key;

        public void Attach(WorkingCopy copy)
        {
        }

        public void Refresh()
        {
        }

        public bool HasPendingInput() => false;

        public void ApplyPending(Manuscript target, PendingUse use)
        {
        }

        public void ClearPending()
        {
        }

        public IReadOnlyList<FieldProblem> Problems() => [];

        public bool TryShow(ManuscriptRouteWaypoint waypoint)
        {
            Shown.Add(waypoint);
            return true;
        }
    }

    // Dates in today's English (the form's "MMM d, yyyy").
    private sealed class EnglishDates : IDisposable
    {
        private readonly CultureInfo _before = CultureInfo.CurrentCulture;

        public EnglishDates() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        public void Dispose() => CultureInfo.CurrentCulture = _before;
    }
}
