using System.Globalization;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Build 9's OVERVIEW cards (#424; design O1-O4) over the store in memory:
// the Target journal field with its Journal Library link and chooser
// (EditManuscriptForm.vb:2314-2515, ManuscriptLinksForm.vb), the read-only
// Revision deadline line (:4219-4260), the File Drawer card and the target
// journal notes card (:650-698). Each change is unsaved until Save, which
// keeps it; typing the linked name back keeps the link (C-6); a journal
// added inline waits for Save and Discard drops it; nothing writes while the
// library is read-only or a save runs; and with no window to open a link
// from, the line says so.
[TestClass]
public sealed class OverviewCardsTests : StorageCheckedTests
{
    private const string Methods = "Journal of Research Methods";

    // The Target journal box: typing is unsaved, and Save keeps the text.
    [TestMethod]
    public async Task ATypedTargetJournalIsUnsavedAndSaveKeepsIt()
    {
        Page page = Page.Over(Papers.Paper("A Study of Tests", journal: string.Empty));

        page.Overview.TargetJournalText.Text = "  Typed Letters ";
        bool unsaved = page.Frame.HasUnsavedWork;
        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.IsTrue(unsaved, "Typing in the box left nothing unsaved.");
        Assert.AreEqual("Typed Letters", page.Store.Candidates.Single().TargetJournal);
        Assert.IsNull(page.Store.Candidates.Single().TargetJournalId);
        Assert.AreEqual(OverviewSection.NotLinked, page.Overview.LinkLine);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // C-6: other text drops the link at Save, and typing the linked name
    // back keeps it, as TargetJournalIdFor decides; the link line follows.
    [TestMethod]
    public async Task TypingTheLinkedNameBackKeepsTheLink()
    {
        JournalRecord methods = Journal(Methods);
        Page page = Page.Over(Linked(methods), methods);
        string atLoad = page.Overview.LinkLine;

        page.Overview.TargetJournalText.Text = "Other Letters";
        (bool linkedWhileOther, string lineWhileOther) = (page.Overview.IsLinked, page.Overview.LinkLine);
        page.Overview.TargetJournalText.Text = Methods;
        bool linkedAgain = page.Overview.IsLinked;
        page.Overview.TitleText.Text = "A Linked Study, Retitled";
        Assert.IsTrue(await page.Frame.SaveAsync());
        Guid? keptAfterTypingBack = page.Store.Candidates.Single().TargetJournalId;
        page.Overview.TargetJournalText.Text = "Other Letters";
        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.AreEqual("Linked to " + Methods + " in the Journal Library", atLoad);
        Assert.AreEqual((false, OverviewSection.NotLinked), (linkedWhileOther, lineWhileOther));
        Assert.IsTrue(linkedAgain, "Typing the linked name back dropped the link.");
        Assert.AreEqual(methods.Id, keptAfterTypingBack);
        Assert.IsNull(page.Store.Candidates[1].TargetJournalId, "Other text kept the link at Save.");
    }

    // Choosing from the Journal Library writes the name and the link,
    // unsaved until Save, which keeps both.
    [TestMethod]
    public async Task ChoosingFromTheLibraryLinksTheJournalAtSave()
    {
        JournalRecord methods = Journal(Methods);
        Page page = Page.Over(Papers.Paper("A Study of Tests", journal: "Old Letters"), methods, Journal("Other Review"));
        page.Overview.Chooser.OpenCommand.Execute(null);

        page.Overview.Chooser.SelectedMatch = page.Overview.Chooser.Matches.Single(match => match.Id == methods.Id);
        page.Overview.Chooser.ChooseCommand.Execute(null);
        (string text, string line, bool unsaved) = (page.Overview.TargetJournalText.Text, page.Overview.LinkLine, page.Frame.HasUnsavedWork);
        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.AreEqual(Methods, text, "The box did not show the journal chosen.");
        Assert.AreEqual("Linked to " + Methods + " in the Journal Library", line);
        Assert.IsTrue(unsaved);
        Assert.AreEqual((Methods, (Guid?)methods.Id), (page.Store.Candidates.Single().TargetJournal, page.Store.Candidates.Single().TargetJournalId));
        Assert.IsTrue(page.Overview.IsLinked, "The link was lost after Save.");
    }

    // Clear link drops the id and keeps the text, unsaved until Save.
    [TestMethod]
    public async Task ClearLinkKeepsTheText()
    {
        JournalRecord methods = Journal(Methods);
        Page page = Page.Over(Linked(methods), methods);
        Assert.IsTrue(page.Overview.ClearLinkCommand.CanExecute(null));

        page.Overview.ClearLinkCommand.Execute(null);
        (bool linked, bool unsaved, bool canClear) = (page.Overview.IsLinked, page.Frame.HasUnsavedWork, page.Overview.ClearLinkCommand.CanExecute(null));
        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.AreEqual((false, true, false), (linked, unsaved, canClear));
        Assert.AreEqual((Methods, (Guid?)null), (page.Store.Candidates.Single().TargetJournal, page.Store.Candidates.Single().TargetJournalId));
    }

    // A journal added inline waits for Save, which writes it to the author
    // file before the manuscript; Discard drops it from the page's library.
    [TestMethod]
    public async Task AJournalAddedInlineWaitsForSaveAndDiscardDropsIt()
    {
        Page saved = Page.Over(Papers.Paper("A Study of Tests", journal: string.Empty), Journal(Methods));
        Page dropped = Page.Over(Papers.Paper("A Study of Tests", journal: string.Empty), Journal(Methods));

        Guid savedId = AddInline(saved, "A New Review");
        bool inFileBeforeSave = saved.Store.AuthorFile.Journals.Any(journal => journal.Id == savedId);
        Assert.IsTrue(await saved.Frame.SaveAsync());
        Guid droppedId = AddInline(dropped, "A Dropped Review");
        dropped.Frame.Discard();

        Assert.IsFalse(inFileBeforeSave, "The journal reached the author file before Save.");
        Assert.AreEqual("A New Review", saved.Store.AuthorFile.Journals.Single(journal => journal.Id == savedId).Name);
        Assert.AreEqual(savedId, saved.Store.Candidates.Single().TargetJournalId);
        Assert.IsTrue(saved.Overview.IsLinked);
        Assert.IsFalse(dropped.Frame.Copy.Library.Journals.Any(journal => journal.Id == droppedId), "Discard kept the journal added.");
        Assert.IsFalse(dropped.Store.AuthorFile.Journals.Any(journal => journal.Id == droppedId));
        Assert.AreEqual(0, dropped.Store.Saves);
        Assert.AreEqual(OverviewSection.NotLinked, dropped.Overview.LinkLine);
    }

    // The deadline line in today's texts: outside Revision; the latest
    // decision's deadline; a legacy record's own; none.
    [TestMethod]
    public void TheDeadlineLineSaysTodaysTexts()
    {
        Page draft = Page.Over(Papers.Paper("A Draft"));
        Page revision = Page.Over(Papers.Revision("A Revision", deadlineInDays: 10));
        Manuscript legacyPaper = Papers.Paper("A Legacy Revision", PaperStage.Revision);
        legacyPaper.RevisionDeadline = Papers.Today.AddDays(5);
        Page legacy = Page.Over(legacyPaper);
        Page none = Page.Over(Papers.Paper("A Revision Without One", PaperStage.Revision));

        string draftText = draft.Overview.RevisionDeadlineText;
        draft.Overview.SelectedStage = draft.Overview.Stages.Single(stage => stage.Stage == PaperStage.Revision);

        Assert.AreEqual(OverviewSection.DeadlineOnlyInRevision, draftText);
        Assert.AreEqual(OverviewSection.DeadlineNotSet, draft.Overview.RevisionDeadlineText, "The stage chosen, not yet saved, did not decide the line.");
        Assert.AreEqual(Papers.Today.AddDays(10).ToString("MMMM d, yyyy", CultureInfo.CurrentCulture), revision.Overview.RevisionDeadlineText);
        Assert.AreEqual(Papers.Today.AddDays(5).ToString("MMMM d, yyyy", CultureInfo.CurrentCulture) + " (legacy record)", legacy.Overview.RevisionDeadlineText);
        Assert.AreEqual(OverviewSection.DeadlineNotSet, none.Overview.RevisionDeadlineText);
    }

    // The File Drawer card shows only for a filed manuscript, with its date
    // or today's "Date not recorded"; the reason is unsaved until Save.
    [TestMethod]
    public async Task TheFileDrawerReasonIsUnsavedAndSaveKeepsIt()
    {
        Manuscript filed = Papers.Paper("A Filed Study", location: ManuscriptLocation.FileDrawer);
        filed.FileDrawerDate = Papers.Today.AddDays(-60);
        filed.FileDrawerReason = "Three rejections.";
        Page page = Page.Over(filed);
        Page undated = Page.Over(Papers.Paper("An Undated One", location: ManuscriptLocation.FileDrawer));
        Page pipeline = Page.Over(Papers.Paper("A Pipeline One"));

        (bool shows, string filedOn, string reason) = (page.Overview.ShowsFileDrawer, page.Overview.FiledOnText, page.Overview.FileDrawerReasonText.Text);
        page.Overview.FileDrawerReasonText.Text = "Revisit with a larger sample.";
        bool unsaved = page.Frame.HasUnsavedWork;
        Assert.IsTrue(await page.Frame.SaveAsync());

        Assert.AreEqual((true, Papers.Today.AddDays(-60).ToString("MMMM d, yyyy", CultureInfo.CurrentCulture), "Three rejections."), (shows, filedOn, reason));
        Assert.IsTrue(unsaved);
        Assert.AreEqual("Revisit with a larger sample.", page.Store.Candidates.Single().FileDrawerReason);
        Assert.AreEqual((true, OverviewSection.DateNotRecorded), (undated.Overview.ShowsFileDrawer, undated.Overview.FiledOnText));
        Assert.IsFalse(pipeline.Overview.ShowsFileDrawer, "The File Drawer card showed for a Pipeline manuscript.");
    }

    // The notes card: the linked journal's notes cut at 700 characters,
    // then the checklist count; hidden with neither, or with no link.
    [TestMethod]
    public void TheNotesCardCutsAt700AndCountsTheChecklist()
    {
        JournalRecord long1 = Journal(Methods);
        long1.Notes = new string('a', 690) + " bbbbbbbbbbbbbbbbbbbb";
        long1.ReadinessChecklistTemplate.Add(new JournalChecklistTemplateItem { Title = "Cover letter" });
        JournalRecord three = Journal("Checklist Letters");
        three.ReadinessChecklistTemplate.AddRange([new() { Title = "One" }, new() { Title = "Two" }, new() { Title = "Three" }]);
        JournalRecord bare = Journal("Bare Letters");
        Page cut = Page.Over(Linked(long1), long1);
        Page counted = Page.Over(Linked(three), three);
        Page hidden = Page.Over(Linked(bare), bare);
        Page unlinked = Page.Over(Papers.Paper("Unlinked", journal: Methods), long1);

        const string Tail = " in the Journal Library; open Submission Readiness on the Readiness & Packets tab to work through them.";
        Assert.IsTrue(cut.Overview.ShowsJournalNotes);
        Assert.AreEqual("Notes for " + Methods, cut.Overview.JournalNotesTitle);
        Assert.AreEqual(new string('a', 690) + " bbbbbbbbb…" + Environment.NewLine + Environment.NewLine + "1 checklist item" + Tail, cut.Overview.JournalNotesText);
        Assert.AreEqual("3 checklist items" + Tail, counted.Overview.JournalNotesText);
        Assert.IsFalse(hidden.Overview.ShowsJournalNotes, "A journal with no notes and no checklist showed the card.");
        Assert.IsFalse(unlinked.Overview.ShowsJournalNotes, "Text alone showed a journal's notes.");
    }

    // A read-only library: the box is read-only, and Choose, Clear link and
    // the chooser's writes are off, say why, and refuse when run anyway.
    [TestMethod]
    public void AReadOnlyLibraryTurnsEveryWriteOff()
    {
        JournalRecord methods = Journal(Methods);
        methods.HomepageUrl = "https://example.org/methods";
        Page page = Page.Over(Linked(methods), canSave: false, methods);

        (bool open, bool clear) = (page.Overview.Chooser.OpenCommand.CanExecute(null), page.Overview.ClearLinkCommand.CanExecute(null));
        page.Overview.ClearLinkCommand.Execute(null);
        page.Overview.Chooser.OpenCommand.Execute(null);

        Assert.IsTrue(page.Overview.IsReadOnly);
        Assert.AreEqual((false, false), (open, clear));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Overview.WhyNoWrite);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Overview.Chooser.WhyOff);
        Assert.IsFalse(page.Overview.Chooser.IsOpen);
        Assert.AreEqual(methods.Id, page.Frame.Copy.Working.TargetJournalId, "Clear link wrote while read-only.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.IsTrue(page.Overview.OpenHomepageCommand.CanExecute(null), "Opening a link writes nothing, so it stays on.");
    }

    // While a save runs the writes are off and say so; they come back after.
    [TestMethod]
    public async Task EveryWriteIsOffWhileASaveRuns()
    {
        JournalRecord methods = Journal(Methods);
        Page page = Page.Over(Linked(methods), methods);
        page.Overview.Chooser.OpenCommand.Execute(null);
        page.Overview.TitleText.Text = "A Linked Study, Retitled";
        page.Store.HoldNextSave = true;

        Task<bool> saving = page.Frame.SaveAsync();
        (string why, bool open, bool clear, bool chooserMayWrite) = (page.Overview.WhyNoWrite, page.Overview.Chooser.OpenCommand.CanExecute(null), page.Overview.ClearLinkCommand.CanExecute(null), page.Overview.Chooser.MayWrite);
        page.Store.Release();
        Assert.IsTrue(await saving);

        Assert.AreEqual((LibrarySaveReport.SavingText, false, false), (why, open, clear));
        Assert.IsFalse(chooserMayWrite, "The open chooser could write while a save ran.");
        Assert.IsFalse(page.Overview.Chooser.IsOpen, "The chooser stayed open after the save.");
        Assert.AreEqual(string.Empty, page.Overview.WhyNoWrite);
        Assert.IsTrue(page.Overview.Chooser.OpenCommand.CanExecute(null));
        Assert.IsTrue(page.Overview.ClearLinkCommand.CanExecute(null));
    }

    // While library work runs (the shell's busy flag, not the page's own
    // save), the chooser's writes are off and say so, an Add that comes
    // anyway joins nothing, and they come back once the work has ended. The
    // page is the shell's, over a session that says when its work starts and
    // ends (WorkingSession), whose empty Journal Library opens at the form.
    [TestMethod]
    public async Task EveryWriteIsOffWhileLibraryWorkRuns()
    {
        Manuscript paper = Papers.Paper("A Study of Tests", journal: string.Empty);
        using var session = new WorkingSession([paper]);
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id)));
        var frame = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        OverviewSection overview = frame.Sections.OfType<OverviewSection>().Single();
        overview.Chooser.OpenCommand.Execute(null);
        overview.Chooser.NewName = "A Busy Review";
        Assert.IsTrue(overview.Chooser.IsAdding, "The empty library did not open at the form.");

        session.SetWorking(true);
        (string why, string chooserWhy, bool open, bool add) =
            (overview.WhyNoWrite, overview.Chooser.WhyOff, overview.Chooser.OpenCommand.CanExecute(null), overview.Chooser.AddCommand.CanExecute(null));
        overview.Chooser.AddCommand.Execute(null);
        bool joined = !frame.Copy.Delta.IsEmpty;
        session.SetWorking(false);

        Assert.AreEqual((LibrarySaveReport.SavingText, LibrarySaveReport.SavingText, false, false), (why, chooserWhy, open, add));
        Assert.IsFalse(joined, "A journal joined the delta while library work ran.");
        Assert.AreEqual(string.Empty, overview.WhyNoWrite);
        Assert.IsTrue(overview.Chooser.AddCommand.CanExecute(null), "Add stayed off after the work ended.");
        overview.Chooser.AddCommand.Execute(null);
        Assert.AreEqual("A Busy Review", frame.Copy.Delta.Journals.Single().Name);
    }

    // Open homepage and Open portal: through the page's window, trimmed;
    // with no window (the frame's own answer) the line says it did not
    // open; an address PaperRoute would not open, or none, is off and says why.
    [TestMethod]
    public async Task OpeningALinkGoesThroughThePagesWindow()
    {
        JournalRecord methods = Journal(Methods);
        methods.HomepageUrl = " https://example.org/methods ";
        methods.SubmissionPortalUrl = "javascript:alert(1)";
        JournalRecord bare = Journal("Bare Letters");
        Page page = Page.Over(Linked(methods), methods);
        Page none = Page.Over(Linked(bare), bare);
        var opened = new List<Uri>();

        await page.Overview.OpenHomepageCommand.ExecuteAsync(null);
        string noWindow = page.Overview.LinkMessage;
        page.Frame.PageInteractions = new LinkOpener(opened);
        await page.Overview.OpenHomepageCommand.ExecuteAsync(null);

        Assert.AreEqual(OverviewSection.CouldNotOpenLink, noWindow);
        Assert.AreEqual(new Uri("https://example.org/methods"), opened.Single());
        Assert.AreEqual(string.Empty, page.Overview.LinkMessage);
        Assert.AreEqual((OverviewSection.UnsafeLink, false), (page.Overview.PortalHint, page.Overview.OpenPortalCommand.CanExecute(null)));
        Assert.AreEqual((OverviewSection.NoHomepage, OverviewSection.NoPortal), (none.Overview.HomepageHint, none.Overview.PortalHint));
        Assert.IsFalse(none.Overview.OpenHomepageCommand.CanExecute(null));
    }

    private static Guid AddInline(Page page, string name)
    {
        PaperRoute.ViewModels.Shared.JournalChooserViewModel chooser = page.Overview.Chooser;
        chooser.OpenCommand.Execute(null);
        chooser.StartAddingCommand.Execute(null);
        chooser.NewName = name;
        chooser.AddCommand.Execute(null);
        Assert.IsFalse(chooser.IsOpen, "Add did not close the chooser.");
        return page.Frame.Copy.Delta.Journals.Single().Id;
    }

    private static Manuscript Linked(JournalRecord journal)
    {
        Manuscript paper = Papers.Paper("A Linked Study", journal: journal.Name);
        paper.TargetJournalId = journal.Id;
        return paper;
    }

    private static JournalRecord Journal(string name) => new() { Name = name };

    // A window that opens every link it is given.
    private sealed class LinkOpener(List<Uri> opened) : IPageInteractions
    {
        public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);

        public Task<bool> OpenLinkAsync(Uri address)
        {
            opened.Add(address);
            return Task.FromResult(true);
        }
    }

    // The frame over the store in memory, the Overview section over the
    // frame, and the manuscript opened.
    private sealed class Page
    {
        private Page(Manuscript paper, bool canSave, JournalRecord[] journals)
        {
            var library = new AuthorLibraryData();
            library.Journals.AddRange(journals);
            Store = new FakeManuscriptStore([paper], library) { CanSave = canSave };
            Frame = new ManuscriptEditorViewModel(Store, new NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), []);
            Overview = new OverviewSection(Frame);
            Assert.IsTrue(Frame.Open(paper.Id), "The manuscript did not open.");
        }

        public FakeManuscriptStore Store { get; }

        public ManuscriptEditorViewModel Frame { get; }

        public OverviewSection Overview { get; }

        public static Page Over(Manuscript paper, params JournalRecord[] journals) => new(paper, canSave: true, journals);

        public static Page Over(Manuscript paper, bool canSave, params JournalRecord[] journals) => new(paper, canSave, journals);
    }
}
