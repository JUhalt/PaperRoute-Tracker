using Avalonia.Controls;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests;

// The Avalonia test project's own catalog of target surfaces (the migration
// plan's section 3, check 1; d1 6.2 V22): every surface the new interface has,
// each with a factory that builds it over a library, so a test can show each
// one. The trial starts it with one entry, the Board. Its keys are those of
// Parity/target-surfaces.tsv, which lists every target surface, and
// Parity/parity-map.tsv maps today's Windows Forms catalog keys (85 of them)
// onto them. A surface is marked built there exactly when it has a factory
// here (ParityMapTests.EveryBuiltStateMatchesTheCodeCatalog).
//
// A surface shown in more than one state has one factory per state, each
// named by its state (TargetSurface.Name), and the sweeps show each as a
// subject of its own. A surface that needs no library (a window of start-up)
// names none.
internal static class TargetSurfaceCatalog
{
    // The libraries a factory can be given.
    public const string ExampleLibrary = "example";

    public static IReadOnlyList<TargetSurface> Surfaces { get; } =
    [
        new TargetSurface(
            "Page/Board",
            ExampleLibrary,
            typeof(BoardView),
            session =>
            {
                ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("Page/Board needs a library."));
                shell.Board.Render();
                return new BoardView { DataContext = shell.Board };
            }),

        // == Board, the empty library's welcome (#436) ==
        new TargetSurface("Page/Board", null, typeof(BoardView), _ => Board.WelcomeSurfaces.Board())
        {
            State = "welcome",
        },

        // == Board, Move to File Drawer (#423, build 8, FILING): Page/Board/MoveToFileDrawer ==
        // The Board over the example with the filing panel open on its first
        // Pipeline card and a reason typed (board design BD6).
        new TargetSurface("Page/Board/MoveToFileDrawer", ExampleLibrary, typeof(BoardView), session =>
            Board.FilingPanelSurfaces.Board(session ?? throw new InvalidOperationException("Page/Board/MoveToFileDrawer needs a library."))),

        // Each page and each section of the manuscript page puts its entries
        // under its own line "== <Page> (#issue): <keys> ==", so builds of two
        // pages or sections never change the same lines.

        // == Library (#430): Page/Library/... ==
        // The Manuscripts table as a visit begins, on the example and on a
        // library with no manuscripts (its empty line).
        new TargetSurface("Page/Library/Manuscripts", ExampleLibrary, typeof(PaperRoute.Desktop.Library.LibraryView), session =>
            Library.LibrarySurfaces.Table(session ?? throw new InvalidOperationException("Page/Library/Manuscripts needs a library.")))
        {
            State = "example",
        },
        new TargetSurface("Page/Library/Manuscripts", null, typeof(PaperRoute.Desktop.Library.LibraryView), _ => Library.LibrarySurfaces.Empty())
        {
            State = "empty",
        },

        // == Library, Authors & Affiliations (#430, build 15, LIBAUTHORS): Page/Library/AuthorsAffiliations, Page/Library/AuthorsAffiliations/Detail ==
        // The view's lists as it is shown on the example, and its panel open
        // on the first person and on the first affiliation.
        new TargetSurface("Page/Library/AuthorsAffiliations", ExampleLibrary, typeof(PaperRoute.Desktop.Library.LibraryView), session =>
            Library.AuthorsSurfaces.Lists(session ?? throw new InvalidOperationException("Page/Library/AuthorsAffiliations needs a library.")))
        {
            State = "lists",
        },
        new TargetSurface("Page/Library/AuthorsAffiliations/Detail", ExampleLibrary, typeof(PaperRoute.Desktop.Library.LibraryView), session =>
            Library.AuthorsSurfaces.Person(session ?? throw new InvalidOperationException("Page/Library/AuthorsAffiliations/Detail needs a library.")))
        {
            State = "person",
        },
        new TargetSurface("Page/Library/AuthorsAffiliations/Detail", ExampleLibrary, typeof(PaperRoute.Desktop.Library.LibraryView), session =>
            Library.AuthorsSurfaces.Place(session ?? throw new InvalidOperationException("Page/Library/AuthorsAffiliations/Detail needs a library.")))
        {
            State = "affiliation",
        },

        // == Journals (#431): Page/Journals/... ==
        // The list as a visit begins on the example, and the panel with its
        // first journal open.
        new TargetSurface("Page/Journals", ExampleLibrary, typeof(PaperRoute.Desktop.Journals.JournalsView), session =>
            Journals.JournalsSurfaces.View(session, detail: false))
        {
            State = "list",
        },
        new TargetSurface("Page/Journals/Detail", ExampleLibrary, typeof(PaperRoute.Desktop.Journals.JournalsView), session =>
            Journals.JournalsSurfaces.View(session, detail: true))
        {
            State = "edit",
        },

        // == Journals, the checklist and metric rows (#431, build 16, JOURNALROWS): Page/Journals/Detail/ListRows ==
        // The panel on the example's journal with a checklist, a new
        // requirement row open and one of its metrics open for editing. The
        // window is tall enough to show both sections under the fields: at the
        // usual 800 the sweeps drew only the fields above them.
        new TargetSurface("Page/Journals/Detail/ListRows", ExampleLibrary, typeof(PaperRoute.Desktop.Journals.JournalsView), Journals.JournalRowsSurfaces.View)
        {
            State = "rows",
            Height = Journals.JournalRowsSurfaces.Height,
        },

        // == Deadlines (#432): Page/Deadlines/... ==
        // The page as a visit begins on the example (its four groups); and the
        // date choices of Postpone open in the reminder due today.
        new TargetSurface("Page/Deadlines", ExampleLibrary, typeof(PaperRoute.Desktop.Deadlines.DeadlinesView), session =>
            Deadlines.DeadlinesSurfaces.Page(session ?? throw new InvalidOperationException("Page/Deadlines needs a library.")))
        {
            State = "example",
        },
        new TargetSurface("Page/Deadlines/Postpone", ExampleLibrary, typeof(PaperRoute.Desktop.Deadlines.DeadlinesView), session =>
            Deadlines.DeadlinesSurfaces.Postponing(session ?? throw new InvalidOperationException("Page/Deadlines/Postpone needs a library.")))
        {
            State = "open",
        },

        // The add row open at the top of the page, the editor in the first
        // reminder's row, and Mark Published in a possible publication's row
        // (#432, build 17, DEADLINEREMIND).
        new TargetSurface("Page/Deadlines/Reminder", ExampleLibrary, typeof(PaperRoute.Desktop.Deadlines.DeadlinesView), session =>
            Deadlines.RemindersSurfaces.Adding(session ?? throw new InvalidOperationException("Page/Deadlines/Reminder needs a library.")))
        {
            State = "add",
        },
        new TargetSurface("Page/Deadlines/Reminder", ExampleLibrary, typeof(PaperRoute.Desktop.Deadlines.DeadlinesView), session =>
            Deadlines.RemindersSurfaces.Editing(session ?? throw new InvalidOperationException("Page/Deadlines/Reminder needs a library.")))
        {
            State = "edit",
        },
        new TargetSurface("Part/MarkPublished", ExampleLibrary, typeof(PaperRoute.Desktop.Deadlines.DeadlinesView), session =>
            Deadlines.RemindersSurfaces.Marking(session ?? throw new InvalidOperationException("Part/MarkPublished needs a library.")))
        {
            State = "deadlines-row",
        },
        // == Insights (#433): Page/Insights ==
        // The page as a visit shows it over the example, on each of its three
        // views: Your Journals, Your Routes and the Route Map; and over a
        // library with no manuscripts (today's empty figures and lines).
        new TargetSurface("Page/Insights", ExampleLibrary, typeof(PaperRoute.Desktop.Insights.InsightsView), session =>
            Insights.InsightsSurfaces.Journals(session ?? throw new InvalidOperationException("Page/Insights needs a library.")))
        {
            State = "journals",
        },
        new TargetSurface("Page/Insights", ExampleLibrary, typeof(PaperRoute.Desktop.Insights.InsightsView), session =>
            Insights.InsightsSurfaces.Routes(session ?? throw new InvalidOperationException("Page/Insights needs a library.")))
        {
            State = "routes",
        },
        new TargetSurface("Page/Insights", ExampleLibrary, typeof(PaperRoute.Desktop.Insights.InsightsView), session =>
            Insights.InsightsSurfaces.Map(session ?? throw new InvalidOperationException("Page/Insights needs a library.")))
        {
            State = "map",
        },
        new TargetSurface("Page/Insights", null, typeof(PaperRoute.Desktop.Insights.InsightsView), _ => Insights.InsightsSurfaces.Empty())
        {
            State = "empty",
        },

        // (build 18, CITATIONS) Your Citations, the fourth view: on the example with its fictional figures, with nothing saved and no ORCID iD, and with saved figures in a person's own library.
        new TargetSurface("Page/Insights", ExampleLibrary, typeof(PaperRoute.Desktop.Insights.InsightsView), session =>
            Insights.CitationsSurfaces.Example(session ?? throw new InvalidOperationException("Page/Insights needs a library.")))
        {
            State = "citations",
        },
        new TargetSurface("Page/Insights", null, typeof(PaperRoute.Desktop.Insights.InsightsView), _ => Insights.CitationsSurfaces.Empty()) { State = "citations-empty" },
        new TargetSurface("Page/Insights", null, typeof(PaperRoute.Desktop.Insights.InsightsView), _ => Insights.CitationsSurfaces.Saved()) { State = "citations-saved" },

        // == Part/Report, the Pipeline Report and the Route Report (#433, build 18, REPORT) ==
        // The report panel open in its two pages over the example: the Pipeline
        // Report on the Insights page, and the Route Report in the Route section
        // of the Pipeline manuscript with the most submissions.
        new TargetSurface("Part/Report", ExampleLibrary, typeof(PaperRoute.Desktop.Insights.InsightsView), Reports.ReportSurfaces.Pipeline) { State = "pipeline" },
        new TargetSurface("Part/Report", ExampleLibrary, typeof(PaperRoute.Desktop.ManuscriptPage.ManuscriptPageView), Reports.ReportSurfaces.Route) { State = "route" },

        // == Import & Export (#434): Page/ImportExport/... ==
        // The page over the example, at the main window's own height: the example's
        // sections (no Learn and teach), Backup and Restore on, later builds' commands off.
        new TargetSurface("Page/ImportExport", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.ImportExportSurfaces.View)
        {
            Height = 840,
        },

        // The Export panel open on the example (#434, build 19, EXPORT):
        // Publication & CV Export as it opens (Published only, CV section,
        // Plain text, its preview), and the BibTeX choice of every record.
        new TargetSurface("Page/ImportExport/Export", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.ExportSurfaces.Publication)
        {
            State = "publication",
            Height = 840,
        },
        new TargetSurface("Page/ImportExport/Export", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.ExportSurfaces.BibTeX)
        {
            State = "bibtex",
            Height = 840,
        },

        // == Manuscript, the frame (#424): Page/Manuscript, Page/Manuscript/Missing ==
        new TargetSurface("Page/Manuscript", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.ManuscriptSurfaces.Edited) { State = "edited" },
        new TargetSurface("Page/Manuscript/Missing", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.ManuscriptSurfaces.Missing),

        // == Manuscript, new manuscript (#425): Page/Manuscript/New/... ==
        new TargetSurface("Page/Manuscript/New", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.NewManuscript.NewManuscriptSurfaces.Filled) { State = "filled" },
        // Paste a Title Page (TITLEPAGE): the panel open with a title page pasted.
        new TargetSurface("Page/Manuscript/New/TitlePage", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.NewManuscript.TitlePage.TitlePageSurfaces.Pasted) { State = "pasted" },

        // == Manuscript, Overview (#424): Page/Manuscript/Overview/... ==
        new TargetSurface("Page/Manuscript/Overview", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.ManuscriptSurfaces.StageMessage) { State = "stage-message" },
        new TargetSurface("Page/Manuscript/Overview", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.OverviewCardSurfaces.FileDrawer) { State = "file-drawer" },
        // Journal shortlist (#424, build 9, SHORTLIST): the card with its offer, and the candidate editor open under a row.
        new TargetSurface("Page/Manuscript/Overview/ShortlistEditor", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Shortlist.ShortlistSurfaces.Offer) { State = "offer" },
        new TargetSurface("Page/Manuscript/Overview/ShortlistEditor", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Shortlist.ShortlistSurfaces.Editor) { State = "editor" },
        // Type and tags, and Links (#424, build 9, TAGSLINKS): the Type and tags card with its chips in their colours, and the Links card with a related link's editor open under its row; each tall enough to draw its card in full.
        new TargetSurface("Page/Manuscript/Overview/TypeAndTags", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.TagsLinks.TagsLinksSurfaces.Tags) { State = "tags", Height = ManuscriptPage.TagsLinks.TagsLinksSurfaces.Height },
        new TargetSurface("Page/Manuscript/Overview/Links", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.TagsLinks.TagsLinksSurfaces.Editor) { State = "editor", Height = ManuscriptPage.TagsLinks.TagsLinksSurfaces.Height },

        // == Part/JournalChooser, the Journal Library chooser (#424, OVERVIEW) ==
        new TargetSurface("Part/JournalChooser", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.OverviewCardSurfaces.ChooserList) { State = "list" },
        new TargetSurface("Part/JournalChooser", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.OverviewCardSurfaces.ChooserForm) { State = "add" },

        // == Manuscript, Authors (#424): Page/Manuscript/Authors/... ==
        new TargetSurface("Page/Manuscript/Authors", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Authors.AuthorsSurfaces.Rows) { State = "rows" },
        new TargetSurface("Page/Manuscript/Authors/AuthorRow", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Authors.AuthorsSurfaces.Editing) { State = "editing" },

        // == Manuscript, Versions (#426): Page/Manuscript/Versions/... ==
        new TargetSurface("Page/Manuscript/Versions", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Versions.VersionsSurfaces.List) { State = "list" },
        new TargetSurface("Page/Manuscript/Versions/VersionEditor", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Versions.VersionsSurfaces.Editing) { State = "editing" },

        // == Manuscript, Submissions (#427): Page/Manuscript/Submissions/... ==
        new TargetSurface("Page/Manuscript/Submissions", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.SubmissionsSurfaces.Rows) { State = "rows" },
        new TargetSurface("Page/Manuscript/Submissions/SubmissionEditor", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.SubmissionsSurfaces.Editing) { State = "editing" },
        new TargetSurface("Page/Manuscript/Submissions/DecisionEditor", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Decisions.DecisionsSurfaces.Editing) { State = "editing" },
        new TargetSurface("Page/Manuscript/Submissions/ReviewerCommentEditor", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Responses.ResponsesSurfaces.Editing) { State = "editing" },
        new TargetSurface("Page/Manuscript/Submissions/ResponseExport", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Responses.ResponsesSurfaces.Exporting) { State = "exporting" },
        new TargetSurface("Page/Manuscript/Submissions/CorrespondenceEditor", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Correspondence.CorrespondenceSurfaces.Editing) { State = "editing" },

        // == Manuscript, Readiness and Packets (#428): Page/Manuscript/ReadinessPackets/... ==
        // (build 13, READINESS) The readiness half: a profile begun from the example's journal with a checklist
        // template, its first requirement selected; and that requirement's notes editor.
        new TargetSurface("Page/Manuscript/ReadinessPackets", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Readiness.ReadinessSurfaces.Checklist) { State = "checklist" },
        new TargetSurface("Page/Manuscript/ReadinessPackets/Notes", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Readiness.ReadinessSurfaces.Notes) { State = "editing" },
        // (build 13, PACKETS) The packets half, at the example's packet: its editor (82) and its file editor (83).
        new TargetSurface("Page/Manuscript/ReadinessPackets/PacketDetail", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Readiness.Packets.PacketsSurfaces.EditingPacket) { State = "packet" },
        new TargetSurface("Page/Manuscript/ReadinessPackets/PacketDetail", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Readiness.Packets.PacketsSurfaces.EditingFile) { State = "file" },
        // (build 13, PACKETCHECK) The packet's files checked, one of them missing (81), and the export panel after its check (84).
        new TargetSurface("Page/Manuscript/ReadinessPackets", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Readiness.Packets.PacketsSurfaces.Checked) { State = "checked" },
        new TargetSurface("Page/Manuscript/ReadinessPackets/PacketExport", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Readiness.Packets.PacketsSurfaces.Exporting) { State = "export" },

        // == Manuscript, Route (#429): Page/Manuscript/Route ==
        new TargetSurface("Page/Manuscript/Route", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), RouteMap.RouteSurfaces.Route) { State = "route" },

        // == Stage panels (#422): Stage/... ==
        // (build 7, STAGEFILL) Fill Blanks from Crossref on Import & Export: before the start, and its review.
        new TargetSurface("Stage/FillBlanks", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.FillBlanksSurfaces.Before) { State = "before", Height = 840 },
        new TargetSurface("Stage/FillBlanks", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.FillBlanksSurfaces.Review) { State = "review", Height = 840 },
        // (build 7, PUBCHECK) Check for Publications on Import & Export: before the start, and its review with one match ignored.
        new TargetSurface("Stage/CheckForPublications", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.PublicationCheckSurfaces.Before) { State = "before", Height = 840 },
        new TargetSurface("Stage/CheckForPublications", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.PublicationCheckSurfaces.Review) { State = "review", Height = 840 },

        // (build 19, IMPORTBIB) Import BibTeX / RIS on Import & Export: the review of a file's records, a likely duplicate among them.
        new TargetSurface("Stage/ImportReview", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.ImportBibliographySurfaces.Review) { State = "review", Height = 840 },
        // (build 19, IMPORTSHEET) Import Spreadsheet on Import & Export: the mapping of a workbook's columns, and the review of a template's manuscripts with a warning and a title already held.
        new TargetSurface("Stage/ImportReview", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.ImportSpreadsheetSurfaces.Mapping) { State = "mapping", Height = 840 },
        new TargetSurface("Stage/ImportReview", ExampleLibrary, typeof(Desktop.ImportExport.ImportExportView), ImportExport.ImportSpreadsheetSurfaces.Review) { State = "spreadsheet", Height = 960 },
        // (build 7, FINDDOI) The Overview's two lookups, each before its start and in its review; tall, so the panel in its card is in sight.
        new TargetSurface("Stage/CrossrefMetadata", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Lookups.LookupSurfaces.CrossrefBefore) { State = "before", Height = 900 },
        new TargetSurface("Stage/CrossrefMetadata", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Lookups.LookupSurfaces.CrossrefReview) { State = "review", Height = 1100 },
        new TargetSurface("Stage/FindJournals", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Lookups.LookupSurfaces.FindJournalsBefore) { State = "before", Height = 900 },
        new TargetSurface("Stage/FindJournals", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Lookups.LookupSurfaces.FindJournalsReview) { State = "review", Height = 1100 },

        // (build 18, CITATIONS) Update from OpenAlex on Insights, Your Citations: before the start, and its review.
        new TargetSurface("Stage/UpdateFromOpenAlex", null, typeof(PaperRoute.Desktop.Insights.InsightsView), _ => Insights.CitationsSurfaces.Before()) { State = "before", Height = 840 },
        new TargetSurface("Stage/UpdateFromOpenAlex", null, typeof(PaperRoute.Desktop.Insights.InsightsView), _ => Insights.CitationsSurfaces.Review()) { State = "review", Height = 840 },

        // (build 16, JOURNALFACTS) Look Up Facts in the Journals page's detail panel: before the start, the name search of a journal without an ISSN, and its review.
        new TargetSurface("Stage/LookUpFacts", ExampleLibrary, typeof(Desktop.Journals.JournalsView), Journals.LookUpFactsSurfaces.Before) { State = "before", Height = 840 },
        new TargetSurface("Stage/LookUpFacts", ExampleLibrary, typeof(Desktop.Journals.JournalsView), Journals.LookUpFactsSurfaces.Search) { State = "search", Height = 840 },
        new TargetSurface("Stage/LookUpFacts", ExampleLibrary, typeof(Desktop.Journals.JournalsView), Journals.LookUpFactsSurfaces.Review) { State = "review", Height = Journals.LookUpFactsSurfaces.ReviewHeight },

        // (build 7, ASSISTBASE) Read Author Instructions in the Journals page's detail panel: before the start and its review; and Before Sending, the step every panel of the AI assistant has, as this one shows it.
        new TargetSurface("Stage/AuthorInstructions", ExampleLibrary, typeof(Desktop.Journals.JournalsView), Journals.AuthorInstructionsSurfaces.Before) { State = "before", Height = 840 },
        new TargetSurface("Stage/AuthorInstructions", ExampleLibrary, typeof(Desktop.Journals.JournalsView), Journals.AuthorInstructionsSurfaces.Review) { State = "review", Height = Journals.AuthorInstructionsSurfaces.ReviewHeight },
        new TargetSurface("Stage/BeforeSending", ExampleLibrary, typeof(Desktop.Journals.JournalsView), Journals.AuthorInstructionsSurfaces.Asking) { State = "asking", Height = 840 },

        // (build 7, ASSISTCOVER) Draft Cover Letter on the manuscript page's Readiness & Packets: before the start, and the letter to edit.
        new TargetSurface("Stage/CoverLetter", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Letters.CoverLetterSurfaces.Before) { State = "before", Height = 1240 },
        new TargetSurface("Stage/CoverLetter", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Letters.CoverLetterSurfaces.Letter) { State = "letter", Height = 840 },
        // (build 7, ASSISTLETTERS) Read Decision Letter in the Editorial History: before the start, its review, and its decision step; and its review for a recorded decision, in Reviewer Responses; Suggest a Starting Point in the comment editor, before it sends and with its suggestion; tall, so the panel in its tab is in sight.
        new TargetSurface("Stage/DecisionLetter", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Assistant.AssistantSurfaces.LetterBefore) { State = "before", Height = 900 },
        new TargetSurface("Stage/DecisionLetter", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Assistant.AssistantSurfaces.LetterReview) { State = "review", Height = ManuscriptPage.Submissions.Assistant.AssistantSurfaces.ReviewHeight },
        new TargetSurface("Stage/DecisionLetter", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Assistant.AssistantSurfaces.LetterDecision) { State = "decision", Height = 1100 },
        new TargetSurface("Stage/DecisionLetter", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Assistant.AssistantSurfaces.LetterRecorded) { State = "recorded", Height = ManuscriptPage.Submissions.Assistant.AssistantSurfaces.ReviewHeight },
        new TargetSurface("Stage/SuggestStartingPoint", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Assistant.AssistantSurfaces.StartingPointAsks) { State = "asks", Height = ManuscriptPage.Submissions.Assistant.AssistantSurfaces.ReviewHeight },
        new TargetSurface("Stage/SuggestStartingPoint", ExampleLibrary, typeof(Desktop.ManuscriptPage.ManuscriptPageView), ManuscriptPage.Submissions.Assistant.AssistantSurfaces.StartingPointReview) { State = "review", Height = ManuscriptPage.Submissions.Assistant.AssistantSurfaces.ReviewHeight },

        // (build 15, LIBORCID) The ORCID public-profile import beside the selected author in the Library's Authors & Affiliations: before the start, and its review.
        new TargetSurface("Stage/OrcidImport", ExampleLibrary, typeof(PaperRoute.Desktop.Library.LibraryView), Library.OrcidSurfaces.Before) { State = "before", Height = 840 },
        new TargetSurface("Stage/OrcidImport", ExampleLibrary, typeof(PaperRoute.Desktop.Library.LibraryView), Library.OrcidSurfaces.Review) { State = "review", Height = 840 },

        // == Settings (#435): Page/Settings/... ==
        // The Settings page on each tab built: General, and Attention &
        // reminders (#375), at the main window's own height.
        new TargetSurface("Page/Settings/General", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView),
            session => Settings.SettingsSurfaces.View(session, PaperRoute.ViewModels.Settings.SettingsPageViewModel.GeneralSection))
        {
            Height = 840,
        },
        new TargetSurface("Page/Settings/AttentionReminders", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView),
            session => Settings.SettingsSurfaces.View(session, PaperRoute.ViewModels.Settings.SettingsPageViewModel.AttentionSection))
        {
            Height = 840,
        },

        // == Settings, About and Diagnostics (#435, build 20, ABOUTDIAG): Page/Settings/About, Page/Settings/Diagnostics ==
        // The General tab with each section opened, at the main window's own
        // height, over a recording platform: nothing is copied, saved or opened.
        new TargetSurface("Page/Settings/About", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.AboutDiagnosticsSurfaces.AboutOpen)
        {
            State = "open",
            Height = 840,
        },
        new TargetSurface("Page/Settings/Diagnostics", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.AboutDiagnosticsSurfaces.DiagnosticsOpen)
        {
            State = "open",
            Height = 840,
        },

        // == Settings, Online services and AI assistant (#435, build 20, SETTINGSONLINE): Page/Settings, Page/Settings/OnlineServices, Page/Settings/AiAssistant, Page/Settings/KeyEntry ==
        // The page as the rail opens it, now that each of its tabs is built;
        // Online services as first seen and with Work offline ticked; the AI
        // assistant off, on with Claude, and on with a server whose address
        // Save refuses; and the OpenAlex key's panel open. The stored keys are
        // held in memory: no sweep reads a key store.
        new TargetSurface("Page/Settings", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.OnlineSettingsSurfaces.AsOpened)
        {
            Height = 840,
        },
        new TargetSurface("Page/Settings/OnlineServices", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.OnlineSettingsSurfaces.OnlineServices)
        {
            State = "online",
            Height = 840,
        },
        new TargetSurface("Page/Settings/OnlineServices", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.OnlineSettingsSurfaces.WorkingOffline)
        {
            State = "offline",
            Height = 840,
        },
        new TargetSurface("Page/Settings/AiAssistant", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.OnlineSettingsSurfaces.AssistantOff)
        {
            State = "off",
            Height = 840,
        },
        new TargetSurface("Page/Settings/AiAssistant", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.OnlineSettingsSurfaces.AssistantClaude)
        {
            State = "claude",
            Height = 840,
        },
        new TargetSurface("Page/Settings/AiAssistant", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.OnlineSettingsSurfaces.AssistantServer)
        {
            State = "server",
            Height = 840,
        },
        new TargetSurface("Page/Settings/KeyEntry", ExampleLibrary, typeof(Desktop.Settings.SettingsPageView), Settings.OnlineSettingsSurfaces.KeyEntry)
        {
            State = "open",
            Height = 840,
        },

        // "PaperRoute could not start" before start-up (build 6 F2), at
        // today's frame (StartupFailureWindow): the storage step's failure
        // with both offers, the same for a library a newer PaperRoute wrote
        // (nothing offered), and while a backup is read (every button off).
        // The mid-session states, the main window's panel, follow them.
        new TargetSurface("Modal/StartupFailure", null, typeof(StartupFailureView), _ => StartupFailureSurfaces.BothOffers())
        {
            State = "storage-both-offers",
            Width = StartupFailureWindow.WidthWithOffers,
            Height = StartupFailureSurfaces.Height,
        },
        new TargetSurface("Modal/StartupFailure", null, typeof(StartupFailureView), _ => StartupFailureSurfaces.NewerLibrary())
        {
            State = "storage-newer-library",
            Width = StartupFailureWindow.WidthWithoutOffers,
            Height = StartupFailureSurfaces.Height,
        },
        new TargetSurface("Modal/StartupFailure", null, typeof(StartupFailureView), _ => StartupFailureSurfaces.Working())
        {
            State = "working",
            Width = StartupFailureWindow.WidthWithOffers,
            Height = StartupFailureSurfaces.Height,
        },

        // == The recovery panel over the main window (#421, build 6, LOADFAIL) ==
        // The same failure once the main window shows, as that window's
        // panel at the window's own size: a library that could not be read,
        // with both offers; and the same over a library that may not be
        // written to, with the reason where the offers were.
        new TargetSurface("Modal/StartupFailure", null, typeof(Desktop.Startup.MidSession.RecoveryPanelView), _ => StartupFailureSurfaces.PanelWithOffers())
        {
            State = "panel-library-offers",
        },
        new TargetSurface("Modal/StartupFailure", null, typeof(Desktop.Startup.MidSession.RecoveryPanelView), _ => StartupFailureSurfaces.PanelReadOnly())
        {
            State = "panel-read-only",
        },

        // The one Restore confirmation (build 6 F2), as the failure window
        // asks it; #434 adds the main window's route and the typed RESTORE state.
        new TargetSurface("Modal/RestoreConfirmation", null, typeof(RestoreConfirmationView), _ => StartupFailureSurfaces.RestoreConfirmation())
        {
            Width = StartupFailureSurfaces.ConfirmationWidth,
            Height = StartupFailureSurfaces.ConfirmationHeight,
        },

        // == Modal/RestoreConfirmation from the main window, typed RESTORE (#434) ==
        // The main window's route: today's preview of the backup and of the library it
        // replaces (3 manuscripts now), and the RESTORE box.
        new TargetSurface("Modal/RestoreConfirmation", null, typeof(RestoreConfirmationView),
            _ => new RestoreConfirmationView { DataContext = new RestoreConfirmationViewModel(StartupFailureSurfaces.ExampleBackup(), 3) })
        {
            State = "typed",
            Width = StartupFailureSurfaces.ConfirmationWidth,
            Height = 560,
        },

        // == Window parts (#435): Window/Main/..., Window/ExampleLibrary ==
        // The update offer in the window's notice strip (#435, build 20, UPDATENOTICE).
        new TargetSurface("Window/Main/UpdateNotice", ExampleLibrary, typeof(Desktop.Shell.NoticeStripView),
            session => Updates.UpdateNoticeSurfaces.Strip(session ?? throw new InvalidOperationException("Window/Main/UpdateNotice needs a library."))),

        // == Start-up reminder (#432, build 17, STARTREMINDER): Window/Main/StartReminder ==
        // The start-up reminder in the window's notice strip, in 1.0.x's words
        // for what is due in the example within the default three days.
        new TargetSurface("Window/Main/StartReminder", ExampleLibrary, typeof(Desktop.Shell.NoticeStripView),
            session => Reminders.StartReminderSurfaces.Strip(session ?? throw new InvalidOperationException("Window/Main/StartReminder needs a library."))),

        // == The Help panel (#435, build 20, HELP): Window/Main/HelpPanel ==
        // The panel open after a search, at a page with one of everything the
        // guide uses, as wide as it stands beside a page.
        new TargetSurface("Window/Main/HelpPanel", null, typeof(PaperRoute.Desktop.Help.HelpPanelView), _ => Help.HelpSurfaces.Open())
        {
            Width = MainWindow.HelpMostWidth,
        },

        // == The rail's collapse and Online button (#420, build 5, RAILLOOK): Window/Main ==
        // The main window's rail over the example, alone: with Online, and
        // with Working offline and a count on Deadlines. The collapsed rail
        // draws no text, so RailLookWindowTests sweeps it (Shell\Rail).
        new TargetSurface("Window/Main", ExampleLibrary, typeof(Border), Shell.Rail.RailSurfaces.Expanded)
        {
            State = "rail",
            Width = Shell.Rail.RailSurfaces.Width,
        },
        new TargetSurface("Window/Main", ExampleLibrary, typeof(Border), Shell.Rail.RailSurfaces.WorkingOffline)
        {
            State = "rail-working-offline",
            Width = Shell.Rail.RailSurfaces.Width,
        },

        // == The example library's window (#435): Window/ExampleLibrary ==
        // The whole main window over the example as start-up dresses it: its
        // banner, with Return to My Library, above the rail, the Board and
        // the notice strip.
        new TargetSurface("Window/ExampleLibrary", ExampleLibrary, typeof(Grid), Shell.ExampleWindowSurfaces.Content)
        {
            Width = Shell.ExampleWindowSurfaces.Width,
            Height = Shell.ExampleWindowSurfaces.Height,
        },

        // == Modal/DeleteManuscript (#423) ==
        // Delete Manuscript (board design BD9a) as a card's Delete... asks it,
        // before anything is typed: Delete Manuscript off with its reason.
        new TargetSurface("Modal/DeleteManuscript", null, typeof(Desktop.Modal.DeleteManuscript.DeleteManuscriptView), _ => Board.DeleteManuscriptSurfaces.View())
        {
            Width = Board.DeleteManuscriptSurfaces.Width,
            Height = Board.DeleteManuscriptSurfaces.Height,
        },

        // == Modal/UnexpectedError (#421) ==
        new TargetSurface("Modal/UnexpectedError", null, typeof(PaperRoute.Desktop.Errors.UnexpectedErrorView), _ => Errors.ErrorSurfaces.Unsaved())
        {
            State = "unsaved",
            Width = Errors.ErrorSurfaces.Width,
            Height = Errors.ErrorSurfaces.Height,
        },
        new TargetSurface("Modal/UnexpectedError", null, typeof(PaperRoute.Desktop.Errors.UnexpectedErrorView), _ => Errors.ErrorSurfaces.NothingUnsaved())
        {
            State = "nothing-unsaved",
            Width = Errors.ErrorSurfaces.Width,
            Height = Errors.ErrorSurfaces.Height,
        },
    ];
}

// One surface: its key, the library its factory wants (none for a window of
// start-up), the type of control the factory returns, and the factory. Call
// the factory on the interface thread, over a library already loaded when it
// names one. A surface shown in several states has one entry per state; the
// size is the window's the surface is shown in.
internal sealed record TargetSurface(string Key, string? Library, Type ViewType, Func<ILibrarySession?, Control> Create)
{
    public string? State { get; init; }

    public double Width { get; init; } = 1280;

    public double Height { get; init; } = 800;

    // The surface's name in a sweep: its key, then its state.
    public string Name => State is null ? Key : Key + "/" + State;
}

// The start-up windows' contents in their catalog states, over the tests'
// stand-ins: no recovery touches a file, and no picker or launcher is opened.
internal static class StartupFailureSurfaces
{
    // Today's frame is 440 tall (StartupFailureForm.vb:300).
    public const double Height = 440;

    // The confirmation's window is 460 wide and as tall as its content
    // (RestoreConfirmationWindow.axaml); this height holds it.
    public const double ConfirmationWidth = 460;
    public const double ConfirmationHeight = 330;

    // A storage marker that is not JSON, in the core's own words
    // (StorageMigrationService.vb:256-259), with the parser's reason under it.
    public static StartupFailure DamagedMarker() => StartupFailure.ForStorage(
        new InvalidDataException(
            "The PaperRoute storage schema file contains invalid JSON. It was not changed.",
            new FormatException("'P' is an invalid start of a value. LineNumber: 0 | BytePositionInLine: 0.")),
        SchemaPath);

    // The marker of a newer PaperRoute, in the core's own words (StorageMigrationService.vb:295-299).
    public static StartupFailure NewerMarker() => StartupFailure.ForStorage(
        new InvalidOperationException("This PaperRoute library was created by a newer storage schema (10). Update PaperRoute before opening it."),
        SchemaPath);

    public static StartupFailureView BothOffers() =>
        View(new StartupFailureViewModel(DamagedMarker(), () => new FakeStartupRecovery(), new RecordingStartupQuestions()));

    public static StartupFailureView NewerLibrary() =>
        View(new StartupFailureViewModel(
            NewerMarker(),
            () => new FakeStartupRecovery { PreviousSaveValid = false, FromANewerPaperRoute = true },
            new RecordingStartupQuestions()));

    // A backup being read: the reading waits on the worker until the view
    // leaves its window, when the view is closed and the reading let go, so
    // it goes no further and no thread is left waiting.
    public static StartupFailureView Working()
    {
        var recovery = new FakeStartupRecovery();
        recovery.HoldInspection();
        var model = new StartupFailureViewModel(DamagedMarker(), () => recovery, new RecordingStartupQuestions { Backup = "backup.zip", Confirms = false });
        _ = model.RestoreFromBackupAsync();
        if (!model.IsWorking)
        {
            throw new InvalidOperationException("The catalog's working state did not start its work.");
        }

        StartupFailureView view = View(model);
        view.DetachedFromVisualTree += (_, _) =>
        {
            model.Closed();
            recovery.ReleaseInspection();
        };
        return view;
    }

    public static RestoreConfirmationView RestoreConfirmation() =>
        new() { DataContext = new RestoreConfirmationViewModel(ExampleBackup()) };

    // == The recovery panel over the main window (#421, build 6, LOADFAIL) ==
    // The panel as the main window shows it, over a manuscripts file that
    // could not be read: with both offers, and with none and the read-only
    // rule's reason (ShellViewModel.ShowFailure writes the same line).
    public static Desktop.Startup.MidSession.RecoveryPanelView PanelWithOffers() =>
        Panel(new StartupFailureViewModel(UnreadLibrary(), () => new FakeStartupRecovery(), new RecordingStartupQuestions()));

    public static Desktop.Startup.MidSession.RecoveryPanelView PanelReadOnly() =>
        Panel(new StartupFailureViewModel(UnreadLibrary().WithoutOffers(), () => new FakeStartupRecovery(), new RecordingStartupQuestions())
        {
            WhyNotNow = () => ShellViewModel.NothingRestoredHere + " " + ViewModels.Shell.LibraryWrites.ReadOnlyLine,
        });

    // The file's path as text only: never made or opened.
    private static StartupFailure UnreadLibrary() => StartupFailure.ForManuscriptLibrary(
        new InvalidDataException("The manuscript library could not be read."),
        Path.Combine("PaperRoute", "data", "manuscripts.json"));

    private static Desktop.Startup.MidSession.RecoveryPanelView Panel(StartupFailureViewModel model)
    {
        var panel = new Desktop.Startup.MidSession.RecoveryPanelView { DataContext = model };
        panel.FailureView.OpenActions = new RecordingOpenActions();
        return panel;
    }

    // A backup as the core reads one: made by 1.0.1 on November 14, 2026.
    public static BackupInspection ExampleBackup() => new()
    {
        ManuscriptCount = 7,
        SubmissionCount = 12,
        ManagedFileCount = 9,
        CreatedUtc = new DateTime(2026, 11, 14, 15, 30, 0, DateTimeKind.Utc),
        AppVersion = "1.0.1",
    };

    // The marker's path as text only: never made or opened, and the same
    // words on every computer but for the separator.
    private static string SchemaPath => Path.Combine("PaperRoute", "data", "schema.json");

    private static StartupFailureView View(StartupFailureViewModel model) =>
        new() { DataContext = model, OpenActions = new RecordingOpenActions() };
}
