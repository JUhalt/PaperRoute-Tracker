using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript.TitlePage;

// TITLEPAGE (#425, build 10) with no window: the new page's Paste a Title
// Page panel over the shell's own navigator and manuscript page and a store
// in memory (NewPageSession). Today's dialog (TitlePageImportForm.vb) and
// its use in Add Manuscript (AddManuscriptForm.vb:55-67, 254-290, 355-413,
// 463-470): what the parser proposes, the grid's rows and the summary, Use
// These Details filling the copy with its new people waiting for Save, a
// second Use and Clear taking the first back, Discard, and the commands off
// on a library that cannot be saved and while library work runs.
[TestClass]
public sealed class TitlePageModelTests : StorageCheckedTests
{
    // Today's parser tests' fictional Word title page (TitlePageParserServiceTests.vb).
    public static readonly string WordTitlePage = string.Join("\n",
        "Running head: ANCHORING IN CLINICAL ESTIMATES",
        string.Empty,
        "A preregistered replication of anchoring effects in clinical risk estimates",
        string.Empty,
        "Dana Whitfield1, Rui Okafor1,2*, and Lena Marsh2",
        string.Empty,
        "1 Department of Psychology, Blue Mountain University",
        "2School of Nursing, Cascade State University",
        "* Corresponding author: Rui Okafor, rokafor@example.edu",
        string.Empty,
        "Abstract",
        "Anchoring is among the most replicated effects in judgment research,",
        "yet few studies test it with practicing clinicians.",
        string.Empty,
        "Keywords: anchoring; clinical judgment; replication.");

    public const string Title = "A preregistered replication of anchoring effects in clinical risk estimates";

    public const string Psychology = "Department of Psychology, Blue Mountain University";

    public const string Nursing = "School of Nursing, Cascade State University";

    // Lena Marsh is in the author library already, with the nursing school.
    public static AuthorLibraryData Library()
    {
        var nursing = new AffiliationRecord { Institution = Nursing };
        return new AuthorLibraryData
        {
            Authors = [new AuthorRecord { GivenName = "Lena", FamilyName = "Marsh" }],
            Affiliations = [nursing],
        };
    }

    // Paste a Title Page... opens an empty panel: its summary asks for text,
    // and Use These Details is off (TitlePageImportForm.vb:459-463).
    [TestMethod]
    public async Task ThePanelOpensEmptyAndAsksForText()
    {
        (_, NewPageShell shell, _) = await NewPage();
        TitlePagePanel panel = shell.Overview.TitlePage;

        Assert.IsFalse(panel.IsOpen);
        Assert.AreEqual(TitlePagePanel.NoProposal, panel.ProposalSummary);
        Assert.IsTrue(panel.OpenCommand.CanExecute(null), "Paste a Title Page... is off on a new page that can be saved.");
        Assert.AreEqual(string.Empty, panel.WhyOff);
        panel.OpenCommand.Execute(null);

        Assert.IsTrue(panel.IsOpen);
        Assert.IsFalse(panel.OpenCommand.CanExecute(null), "Paste a Title Page... is on while its panel is open.");
        Assert.AreEqual(TitlePagePanel.PasteFirst, panel.Summary);
        Assert.IsFalse(panel.UseCommand.CanExecute(null), "Use These Details is on with nothing pasted.");
        Assert.IsEmpty(panel.Rows);

        panel.SourceText = "\n\n";
        Assert.AreEqual(TitlePagePanel.NothingFound, panel.Summary);
        Assert.IsFalse(panel.UseCommand.CanExecute(null));
        panel.ProposedTitle = "A Title Typed by Hand";
        Assert.AreEqual("Found: title", panel.Summary);
        Assert.IsTrue(panel.UseCommand.CanExecute(null), "A title typed alone does not turn Use These Details on.");
    }

    // A pasted page fills every field as today's ParseNow does: the title,
    // one row per author (Use checked, the name, the affiliations joined
    // with "; ", Corresponding, and Library), the abstract, the keywords
    // joined with ", ", and the lines not placed; the summary counts them.
    [TestMethod]
    public async Task APastedPageFillsTheFieldsAndTheGrid()
    {
        (_, NewPageShell shell, _) = await NewPage();
        TitlePagePanel panel = Pasted(shell);

        Assert.AreEqual(Title, panel.ProposedTitle);
        Assert.HasCount(3, panel.Rows);
        CollectionAssert.AreEqual(new[] { "Dana Whitfield", "Rui Okafor", "Lena Marsh" }, panel.Rows.Select(row => row.Author).ToArray());
        CollectionAssert.AreEqual(new[] { Psychology, Psychology + "; " + Nursing, Nursing }, panel.Rows.Select(row => row.Affiliations).ToArray());
        CollectionAssert.AreEqual(new[] { false, true, false }, panel.Rows.Select(row => row.Corresponding).ToArray());
        Assert.IsTrue(panel.Rows.All(row => row.Use), "A proposed author is not in use at first.");
        CollectionAssert.AreEqual(
            new[] { TitlePagePanel.NewAuthorText, TitlePagePanel.NewAuthorText, TitlePagePanel.InLibraryText },
            panel.Rows.Select(row => row.Library).ToArray());
        StringAssert.StartsWith(panel.AbstractText, "Anchoring is among the most replicated effects");
        Assert.AreEqual("anchoring, clinical judgment, replication", panel.KeywordsText);
        StringAssert.Contains(panel.UnplacedText, "Running head: ANCHORING IN CLINICAL ESTIMATES");
        Assert.AreEqual("Found: title · 3 authors (1 in your library) · abstract · 3 keywords · 2 lines not placed", panel.Summary);

        // The grid's cells, named by column and author (a screen reader's line).
        TitlePageAuthorRow second = panel.Rows[1];
        Assert.AreEqual("Use, author 2", second.UseName);
        Assert.AreEqual("Author, author 2", second.AuthorName);
        Assert.AreEqual("Affiliations, author 2", second.AffiliationsName);
        Assert.AreEqual("Corresponding, author 2", second.CorrespondingName);
        Assert.AreEqual("Library, author 2: New author", second.LibraryName);

        // A name changed is looked up again; a row out of use leaves the count.
        second.Author = "Lena Marsh";
        Assert.AreEqual(TitlePagePanel.InLibraryText, second.Library);
        panel.Rows[0].Use = false;
        Assert.AreEqual("Found: title · 2 authors (2 in your library) · abstract · 3 keywords · 2 lines not placed", panel.Summary);
        second.Author = string.Empty;
        Assert.AreEqual(string.Empty, second.Library);
    }

    // Use These Details fills the working copy: the title, the authors in
    // order linked to the library's person or to a new one, their
    // affiliations and Corresponding, the abstract and the keywords. The new
    // people and affiliations wait in the page's pending changes; nothing is
    // written until Save. The line beside the button says what was added.
    [TestMethod]
    public async Task UseFillsTheCopyAndWritesNothing()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        TitlePagePanel panel = Pasted(shell);
        panel.Rows[2].Corresponding = true;

        panel.UseCommand.Execute(null);

        Assert.IsFalse(panel.IsOpen, "Use These Details left the panel open.");
        Manuscript working = page.Copy.Working;
        Assert.AreEqual(Title, working.Title);
        Assert.AreEqual(Title, shell.Overview.TitleText.Text, "The Title box does not show the title used.");
        AuthorLibraryData library = page.Copy.Library;
        string[] names = [.. working.Authors.Select(link => library.Authors.Single(person => person.Id == link.AuthorId).DisplayName)];
        CollectionAssert.AreEqual(new[] { "Dana Whitfield", "Rui Okafor", "Lena Marsh" }, names);
        CollectionAssert.AreEqual(new[] { false, true, true }, working.Authors.Select(link => link.IsCorrespondingAuthor).ToArray());
        Guid marsh = session.Store.AuthorFile.Authors.Single().Id;
        Assert.AreEqual(marsh, working.Authors[2].AuthorId, "Lena Marsh is not linked to the person in the library.");
        Assert.AreEqual(session.Store.AuthorFile.Affiliations.Single().Id, working.Authors[2].AffiliationIds.Single(), "The nursing school was made again.");
        StringAssert.StartsWith(working.Metadata.AbstractText, "Anchoring is among");
        CollectionAssert.AreEqual(new[] { "anchoring", "clinical judgment", "replication" }, working.Metadata.Keywords);

        CollectionAssert.AreEquivalent(new[] { "Dana Whitfield", "Rui Okafor" }, page.Copy.Delta.Authors.Select(person => person.DisplayName).ToArray());
        CollectionAssert.AreEqual(new[] { Psychology }, page.Copy.Delta.Affiliations.Select(place => place.Institution).ToArray());
        Assert.AreEqual(0, session.Store.Writes, "Use These Details wrote.");
        Assert.HasCount(1, session.Store.AuthorFile.Authors, "Use These Details put new people in the author file.");
        Assert.IsTrue(page.HasUnsavedWork);
        Assert.AreEqual("Will add 3 authors, the abstract, and 3 keywords.", panel.ProposalSummary);
        Assert.IsTrue(panel.HasProposal);
    }

    // Save writes the new people with the manuscript: they are in the delta
    // the store is given, before the record; afterwards nothing is pending.
    [TestMethod]
    public async Task SaveWritesTheNewPeopleWithTheManuscript()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        Pasted(shell).UseCommand.Execute(null);

        Assert.IsTrue(await page.SaveAsync(), "The new manuscript was not saved.");

        Assert.AreEqual(1, session.Store.Saves);
        CollectionAssert.AreEquivalent(new[] { "Dana Whitfield", "Rui Okafor" }, session.Store.Deltas.Single().Authors.Select(person => person.DisplayName).ToArray());
        Manuscript saved = session.Manuscripts.Single(manuscript => manuscript.Title == Title);
        Assert.HasCount(3, saved.Authors);
        Assert.IsFalse(page.IsNewManuscript);
        Assert.IsTrue(page.Copy.Delta.IsEmpty);
        Assert.IsFalse(shell.Overview.TitlePage.HasProposal, "The proposal outlived the save.");
    }

    // Discard: the page starts empty again, the panel is closed and forgets
    // its proposal, and no new person is pending or written.
    [TestMethod]
    public async Task DiscardDropsTheNewPeople()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        TitlePagePanel panel = Pasted(shell);
        panel.UseCommand.Execute(null);

        page.DiscardCommand.Execute(null);

        Assert.IsTrue(page.IsNewManuscript);
        Assert.IsTrue(page.Copy.Delta.IsEmpty, "Discard kept the new people.");
        Assert.IsEmpty(page.Copy.Working.Authors);
        Assert.HasCount(1, page.Copy.Library.Authors);
        Assert.IsFalse(panel.HasProposal);
        Assert.AreEqual(TitlePagePanel.NoProposal, panel.ProposalSummary);
        Assert.IsFalse(page.HasUnsavedWork);
        Assert.AreEqual(0, session.Store.Writes);

        // The panel opens empty again: the text last used went with the page.
        panel.OpenCommand.Execute(null);
        Assert.AreEqual(string.Empty, panel.SourceText);
    }

    // A second Use replaces the first, as today's dialog replaces the
    // proposal held (AddManuscriptForm.vb:57): the first proposal's authors,
    // abstract and keywords go, its new people too, and the text last used
    // is where the panel opens again.
    [TestMethod]
    public async Task ASecondUseReplacesTheFirst()
    {
        (_, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        TitlePagePanel panel = Pasted(shell);
        panel.UseCommand.Execute(null);

        panel.OpenCommand.Execute(null);
        Assert.AreEqual(WordTitlePage, panel.SourceText, "The panel did not open on the text last used.");
        Assert.AreEqual(TitlePagePanel.NewAuthorText, panel.Rows[0].Library, "A person the proposal in use made reads as in the library.");
        panel.Rows[0].Use = false;
        panel.KeywordsText = "anchoring";
        panel.UseCommand.Execute(null);

        Manuscript working = page.Copy.Working;
        Assert.HasCount(2, working.Authors);
        CollectionAssert.AreEqual(new[] { "anchoring" }, working.Metadata.Keywords);
        CollectionAssert.AreEqual(new[] { "Rui Okafor" }, page.Copy.Delta.Authors.Select(person => person.DisplayName).ToArray());
        Assert.IsFalse(page.Copy.Library.Authors.Any(person => person.DisplayName == "Dana Whitfield"), "The first proposal's new person stayed in the page's library.");
        Assert.AreEqual("Will add 2 authors, the abstract, and 1 keyword.", panel.ProposalSummary);
    }

    // Clear takes the proposal back out of the copy and keeps the title, as
    // today's Clear leaves the Title box; Cancel changes nothing.
    [TestMethod]
    public async Task ClearTakesTheProposalBackAndCancelChangesNothing()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        TitlePagePanel panel = Pasted(shell);
        panel.CancelCommand.Execute(null);
        Assert.IsFalse(panel.IsOpen);
        Assert.IsFalse(page.HasUnsavedWork, "Cancel changed the copy.");
        Assert.IsFalse(panel.ClearCommand.CanExecute(null), "Clear is on with no proposal.");

        Pasted(shell).UseCommand.Execute(null);
        Assert.IsTrue(panel.ClearCommand.CanExecute(null));
        panel.ClearCommand.Execute(null);

        Assert.AreEqual(Title, page.Copy.Working.Title);
        Assert.IsEmpty(page.Copy.Working.Authors);
        Assert.AreEqual(string.Empty, page.Copy.Working.Metadata.AbstractText);
        Assert.IsEmpty(page.Copy.Working.Metadata.Keywords);
        Assert.IsTrue(page.Copy.Delta.IsEmpty, "Clear kept the new people.");
        Assert.HasCount(1, page.Copy.Library.Authors);
        Assert.AreEqual(TitlePagePanel.NoProposal, panel.ProposalSummary);
        Assert.AreEqual(0, session.Store.Writes);
    }

    // Today's dialog was modal, so nothing left the page while it was open.
    // Here text in the open panel, and an edit in its authors' grid, is the
    // page's pending input: the bar shows, and leaving asks the save
    // question; Cancel stays with the panel as it was, and No drops it with
    // the page, writing nothing.
    [TestMethod]
    public async Task LeavingWithTextInTheOpenPanelAsks()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        TitlePagePanel panel = Pasted(shell);
        panel.Rows[0].Author = "Dana R. Whitfield";

        Assert.IsTrue(panel.HasInput);
        Assert.IsTrue(page.HasUnsavedWork, "Text in the open panel is not pending input.");
        Assert.IsTrue(page.ShowsSaveBar, "The bar does not show for text in the open panel.");

        shell.Questions.Answers.Enqueue(SaveChoice.Cancel);
        Assert.IsFalse(await shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)), "The page was left with text in the open panel.");
        Assert.AreEqual(new SaveQuestion("this manuscript", "Choose No to discard them."), shell.Questions.Questions.Single());
        Assert.IsTrue(panel.IsOpen, "Cancel closed the panel.");
        Assert.AreEqual(WordTitlePage, panel.SourceText);
        Assert.AreEqual("Dana R. Whitfield", panel.Rows[0].Author, "Cancel dropped the edit in the grid.");

        shell.Questions.Answers.Enqueue(SaveChoice.No);
        await shell.Go(PageKey.Settings);
        Assert.HasCount(2, shell.Questions.Questions);
        Assert.IsFalse(panel.IsOpen, "No on leaving left the panel open.");
        Assert.AreEqual(0, session.Store.Writes, "No on leaving wrote.");
    }

    // Save with text in the open panel writes nothing and says why, in the
    // words of the page's other editors, under Use These Details; the panel
    // stays as it was. Once the details are used, Save goes through.
    [TestMethod]
    public async Task SaveWithTextInTheOpenPanelWritesNothingAndSaysWhy()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        shell.Overview.TitleText.Text = "A Study Typed First";
        TitlePagePanel panel = Pasted(shell);

        Assert.IsFalse(await page.SaveAsync(), "Save went through with text in the open panel.");

        Assert.AreEqual(0, session.Store.Writes, "Save wrote with text in the open panel.");
        FieldProblem problem = page.Problems.Single();
        Assert.AreEqual(TitlePagePanel.EditorField, problem.Field);
        Assert.AreEqual("Choose Use These Details to keep these details, or Cancel.", problem.Message);
        Assert.AreEqual(problem.Message, panel.UnfinishedProblem);
        Assert.IsTrue(panel.IsOpen, "Save closed the panel.");
        Assert.AreEqual(WordTitlePage, panel.SourceText, "Save dropped the text pasted.");
        Assert.IsFalse(panel.HasProposal, "Save used the details.");
        Assert.IsTrue(page.IsNewManuscript);

        panel.UseCommand.Execute(null);
        Assert.AreEqual(string.Empty, panel.UnfinishedProblem, "The line stayed after Use These Details.");
        Assert.IsTrue(await page.SaveAsync(), "Save stopped after Use These Details.");
        Assert.AreEqual(1, session.Store.Saves);
        Assert.AreEqual(Title, session.Manuscripts.Single(manuscript => manuscript.Id == page.Copy.Working.Id).Title);
    }

    // A title typed into the panel before anything is pasted leaves Use These
    // Details off: Save writes nothing and says what the person can do, paste
    // the title page first or Cancel, not to choose the button that is off.
    // Once the text is pasted, Use is on and the line under it says so.
    [TestMethod]
    public async Task SaveBeforeAnythingIsPastedSaysToPasteFirst()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        shell.Overview.TitleText.Text = "A Study Typed First";
        TitlePagePanel panel = shell.Overview.TitlePage;
        panel.OpenCommand.Execute(null);
        panel.ProposedTitle = "A Title Typed Before the Paste";
        Assert.IsFalse(panel.UseCommand.CanExecute(null), "Use These Details is on with nothing pasted.");

        Assert.IsFalse(await page.SaveAsync(), "Save went through with text in the open panel.");

        Assert.AreEqual(0, session.Store.Writes, "Save wrote with text in the open panel.");
        Assert.AreEqual(new FieldProblem(TitlePagePanel.EditorField, "Paste a title page first, or Cancel."), page.Problems.Single());
        Assert.AreEqual(TitlePagePanel.PasteFirstOrCancel, panel.UnfinishedProblem);

        panel.SourceText = WordTitlePage;
        Assert.IsTrue(panel.UseCommand.CanExecute(null));
        Assert.AreEqual(TitlePagePanel.Unfinished, panel.UnfinishedProblem, "The line under Use These Details did not follow the paste.");
    }

    // Text pasted with nothing left to use (the title cleared, every author
    // left out) leaves Use These Details off: Save says to type a title, as
    // the summary does, or Cancel. A title typed turns Use on, and the line
    // under it says so.
    [TestMethod]
    public async Task SaveWithNothingLeftToUseSaysToTypeATitle()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        shell.Overview.TitleText.Text = "A Study Typed First";
        TitlePagePanel panel = Pasted(shell);
        panel.ProposedTitle = string.Empty;
        panel.AbstractText = string.Empty;
        panel.KeywordsText = string.Empty;
        foreach (TitlePageAuthorRow row in panel.Rows)
        {
            row.Use = false;
        }

        Assert.IsFalse(panel.UseCommand.CanExecute(null), "Use These Details is on with nothing to use.");

        Assert.IsFalse(await page.SaveAsync(), "Save went through with text in the open panel.");

        Assert.AreEqual(0, session.Store.Writes, "Save wrote with text in the open panel.");
        Assert.AreEqual(new FieldProblem(TitlePagePanel.EditorField, "Type a title, or Cancel."), page.Problems.Single());
        Assert.AreEqual(TitlePagePanel.TypeTitleOrCancel, panel.UnfinishedProblem);

        panel.ProposedTitle = "A Title Typed by Hand";
        Assert.IsTrue(panel.UseCommand.CanExecute(null));
        Assert.AreEqual(TitlePagePanel.Unfinished, panel.UnfinishedProblem, "The line under Use These Details did not follow the title typed.");
    }

    // An open panel with nothing in it, or only blank lines, is no pending
    // input: leaving asks nothing, and Save goes through and closes it.
    [TestMethod]
    public async Task AnEmptyOpenPanelDoesNotBlock()
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        TitlePagePanel panel = shell.Overview.TitlePage;
        panel.OpenCommand.Execute(null);
        panel.SourceText = "\n\n";

        Assert.IsTrue(panel.IsOpen);
        Assert.IsFalse(panel.HasInput);
        Assert.IsFalse(page.HasUnsavedWork, "An empty open panel is pending input.");
        await shell.Go(PageKey.Settings);
        Assert.IsEmpty(shell.Questions.Questions, "Leaving with an empty open panel asked the save question.");

        page = await shell.Add();
        panel = shell.Overview.TitlePage;
        shell.Overview.TitleText.Text = "A Study Saved Past an Empty Panel";
        panel.OpenCommand.Execute(null);
        Assert.IsTrue(panel.IsOpen);

        Assert.IsTrue(await page.SaveAsync(), "An empty open panel stopped Save.");
        Assert.AreEqual(1, session.Store.Saves);
        Assert.IsEmpty(page.Problems);
        Assert.IsFalse(panel.IsOpen, "Save left the empty panel open.");
    }

    // A person the proposal made that the page names elsewhere stays when
    // the proposal is taken back: only records nothing names any more go.
    [TestMethod]
    public async Task ClearKeepsANewAffiliationTheCopyStillNames()
    {
        (_, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        Pasted(shell).UseCommand.Execute(null);
        Guid psychology = page.Copy.Delta.Affiliations.Single().Id;
        Guid marsh = page.Copy.Working.Authors[2].AuthorId;
        var kept = new ManuscriptAuthor { AuthorId = marsh, AffiliationIds = [psychology] };

        // An author row the person added by hand, naming the new affiliation.
        page.Copy.Edit(working => working.Authors.Add(kept));
        shell.Overview.TitlePage.ClearCommand.Execute(null);

        Assert.HasCount(1, page.Copy.Working.Authors);
        CollectionAssert.AreEqual(new[] { psychology }, page.Copy.Delta.Affiliations.Select(place => place.Id).ToArray());
        Assert.IsEmpty(page.Copy.Delta.Authors);
    }

    // On a library that cannot be saved every command is off, says why, and
    // refuses when run anyway; while library work runs, the same with the
    // busy line. Nothing changes.
    [TestMethod]
    [DataRow("read-only")]
    [DataRow("busy")]
    public async Task EveryCommandIsOffWhileTheLibraryMayNotBeWritten(string state)
    {
        (NewPageSession session, NewPageShell shell, ManuscriptEditorViewModel page) = await NewPage();
        TitlePagePanel panel = Pasted(shell);
        panel.UseCommand.Execute(null);
        Pasted(shell);
        string snapshot = page.Copy.Snapshot();
        int pending = page.Copy.Delta.Authors.Count;
        int told = 0;
        panel.UseCommand.CanExecuteChanged += (_, _) => told++;

        if (state == "read-only")
        {
            session.Store.CanSave = false;
        }
        else
        {
            session.Store.SetBusy(true);
        }

        string expected = state == "read-only" ? page.WhyReadOnly : LibrarySaveReport.SavingText;
        Assert.IsFalse(string.IsNullOrEmpty(expected), "No line says why.");
        Assert.AreEqual(expected, panel.WhyOff);
        Assert.IsTrue(told > 0, $"Use These Details was not told its state changed ({state}).");
        Assert.IsFalse(panel.UseCommand.CanExecute(null), $"Use These Details is on ({state}).");
        Assert.IsFalse(panel.ClearCommand.CanExecute(null), $"Clear is on ({state}).");
        panel.UseCommand.Execute(null);
        panel.ClearCommand.Execute(null);
        panel.CancelCommand.Execute(null);
        Assert.IsFalse(panel.OpenCommand.CanExecute(null), $"Paste a Title Page... is on ({state}).");
        panel.OpenCommand.Execute(null);

        Assert.IsFalse(panel.IsOpen, "The panel opened.");
        Assert.AreEqual(snapshot, page.Copy.Snapshot(), $"The copy changed ({state}).");
        Assert.HasCount(pending, page.Copy.Delta.Authors);
        Assert.AreEqual(0, session.Store.Writes);
    }

    // An author file that cannot be read: the new page still opens, with
    // today's line beside an off button (AddManuscriptForm.vb:374-378).
    [TestMethod]
    public async Task AnUnreadableAuthorFileTurnsPasteOff()
    {
        var session = new NewPageSession(Library());
        session.Store.ReadFailure = new InvalidDataException("The author file is damaged.");
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        TitlePagePanel panel = shell.Overview.TitlePage;

        Assert.IsTrue(page.IsNewManuscript);
        Assert.IsTrue(page.NewLibraryUnreadable);
        Assert.AreEqual(TitlePagePanel.Unavailable, panel.ProposalSummary);
        Assert.AreEqual(TitlePagePanel.Unavailable, panel.WhyOff);
        Assert.IsFalse(panel.OpenCommand.CanExecute(null));
    }

    // The welcome's Paste a title page chip opens the new page at the
    // Overview with the panel open; Add leaves it closed.
    [TestMethod]
    public async Task TheWelcomeChipOpensThePanelReady()
    {
        var session = new NewPageSession(Library());
        NewPageShell shell = await NewPageShell.Start(session);
        Assert.IsTrue(shell.Board.PasteTitlePageCommand.CanExecute(null));

        await shell.Board.PasteTitlePageCommand.ExecuteAsync(null);

        Assert.IsTrue(shell.Page.IsNewManuscript);
        Assert.IsInstanceOfType<OverviewSection>(shell.Page.SelectedSection);
        Assert.IsTrue(shell.Overview.TitlePage.IsOpen, "The chip did not open the panel.");

        await shell.Go(PageKey.Settings);
        ManuscriptEditorViewModel page = await shell.Add();
        Assert.IsTrue(page.IsNewManuscript);
        Assert.IsFalse(shell.Overview.TitlePage.IsOpen, "Add opened the panel.");
    }

    // The chip is off with Add, saying the same, on a library that cannot be saved.
    [TestMethod]
    public async Task TheWelcomeChipIsOffWithAdd()
    {
        var session = new NewPageSession(Library());
        session.Store.CanSave = false;
        NewPageShell shell = await NewPageShell.Start(session);

        Assert.IsFalse(shell.Board.PasteTitlePageCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, shell.Board.AddManuscriptHelp);
    }

    // Today's proposal line (AddManuscriptForm.vb:386-410).
    [TestMethod]
    public void TheProposalLineSaysWhatIsAdded()
    {
        static TitlePageParseResult Proposal(int authors, bool hasAbstract, int keywords)
        {
            var proposal = new TitlePageParseResult { Title = "T", AbstractText = hasAbstract ? "A" : string.Empty };
            for (int i = 0; i < authors; i++)
            {
                proposal.Authors.Add(new TitlePageAuthor());
            }

            for (int i = 0; i < keywords; i++)
            {
                proposal.Keywords.Add("k" + i);
            }

            return proposal;
        }

        Assert.AreEqual("Title only.", TitlePagePanel.Describe(Proposal(0, false, 0)));
        Assert.AreEqual("Will add 1 author.", TitlePagePanel.Describe(Proposal(1, false, 0)));
        Assert.AreEqual("Will add the abstract.", TitlePagePanel.Describe(Proposal(0, true, 0)));
        Assert.AreEqual("Will add 2 authors and 1 keyword.", TitlePagePanel.Describe(Proposal(2, false, 1)));
        Assert.AreEqual("Will add 1 author, the abstract, and 2 keywords.", TitlePagePanel.Describe(Proposal(1, true, 2)));
    }

    private static async Task<(NewPageSession Session, NewPageShell Shell, ManuscriptEditorViewModel Page)> NewPage()
    {
        var session = new NewPageSession(Library(), Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        return (session, shell, page);
    }

    // The panel opened, with today's Word title page pasted.
    private static TitlePagePanel Pasted(NewPageShell shell)
    {
        TitlePagePanel panel = shell.Overview.TitlePage;
        if (!panel.IsOpen)
        {
            panel.OpenCommand.Execute(null);
        }

        panel.SourceText = WordTitlePage;
        return panel;
    }
}
