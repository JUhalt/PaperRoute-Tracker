using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Journals;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Letters;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Letters;

// Draft Cover Letter... on the manuscript page (#422, build 7, ASSISTCOVER;
// EditManuscriptForm.Readiness.vb:62-85, 184-240), over a library in memory:
// there only while the AI assistant is on, starting from the page's values as
// typed, changing nothing on the page or in the library, and a changed letter
// asked about before it could be dropped.
[TestClass]
public sealed class CoverLetterDraftingTests : KeyStoreDoubleTests
{
    // Off, as it is until a person turns it on: nothing of it shows, and no
    // key store is read.
    [TestMethod]
    public async Task ItShowsOnlyWhileTheAssistantIsOn()
    {
        OnlineAccess.KeyStoreFactory = () => throw new AssertFailedException("The key store was asked with the assistant off.");
        var page = await LetterPage.Open(on: false);
        CoverLetterDrafting drafting = page.Drafting;
        Assert.IsFalse(drafting.IsShown || drafting.HasWhyOff || drafting.OpenCommand.CanExecute(null), "The assistant is offered while it is off.");
        drafting.OpenCommand.Execute(null);
        Assert.IsFalse(drafting.IsOpen);

        AuthorInstructionsSurfaces.TurnOn(page.Session.Settings);
        await page.Navigator.Services.Online.SaveSettingsAsync();
        Assert.IsTrue(drafting.IsShown && drafting.OpenCommand.CanExecute(null), drafting.WhyOff);

        page.Session.Settings.OnlineServices.WorkOffline = true;
        await page.Navigator.Services.Online.SaveSettingsAsync();
        Assert.StartsWith("Work offline is on, so PaperRoute didn't go online.", drafting.WhyOff);
        Assert.IsTrue(drafting is { IsShown: true, HasWhyOff: true } && !drafting.OpenCommand.CanExecute(null));
        page.Session.Settings.OnlineServices.WorkOffline = false;
        page.Session.Settings.OnlineServices.Assistant.Enabled = false;
        await page.Navigator.Services.Online.SaveSettingsAsync();
        Assert.IsFalse(drafting.IsShown);
    }

    // The page's values as typed and not saved, the linked journal's facts,
    // and never a note or an author's name.
    [TestMethod]
    public async Task ItStartsFromThePageAsTypedAndSendsNoNotesOrNames()
    {
        var page = await LetterPage.Open();
        OverviewSection overview = page.Frame.Sections.OfType<OverviewSection>().Single();
        overview.TitleText.Text = "A Title Typed Just Now ";
        CoverLetterInput input = page.OpenPanel().Input;
        Assert.AreEqual(
            ("A Title Typed Just Now", "Example  Letters", "anchoring, judgment", WorkTypeService.DisplayName(WorkType.JournalArticle), "The abstract."),
            (input.Title, input.Journal, input.Keywords, input.WorkType, input.Abstract));
        Assert.AreEqual("From your Journal Library: " + JournalFactsService.OneLine(page.Library.Journals[1]), input.FactsLine, "The facts are not the linked journal's.");
        input.Journal = "other LETTERS";
        Assert.AreEqual("From your Journal Library: " + JournalFactsService.OneLine(page.Library.Journals[2]), input.FactsLine);
        input.Journal = "Unknown Letters";
        Assert.IsFalse(input.HasFacts);

        page.Draft();
        string sent = AssistantService.WhatIsSent(page.Assistant.Asked.Single());
        Assert.Contains("A Title Typed Just Now", sent);
        foreach (string never in (string[])["Secret note", "Trial", "Avery"])
        {
            Assert.IsFalse(sent.Contains(never, StringComparison.Ordinal), never + " was sent.");
        }
    }

    // Drafted, edited, copied and closed: the page and the library are as
    // they were. A read-only library has it too.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task NothingOnThePageOrInTheLibraryChanges(bool canSave)
    {
        var page = await LetterPage.Open(canSave: canSave);
        string working = JsonSerializer.Serialize(page.Frame.Copy.Working);
        string library = JsonSerializer.Serialize(page.Library);
        CoverLetterStage stage = page.OpenPanel();
        stage.Input.Title = "Typed in the panel";
        stage.Input.Journal = "Typed Letters";
        CoverLetterDraft letter = page.Draft();
        Assert.IsFalse(page.Frame.HasUnsavedWork, "A letter as drafted is unsaved work.");
        letter.Text += " Edited.";
        letter.CopyCommand.Execute(null);
        Assert.AreEqual("Copied.", letter.Line);
        Assert.EndsWith(" Edited.", page.Copied.Single());
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        page.Panel.CloseCommand.Execute(null);
        Assert.IsFalse(page.Drafting.IsOpen);
        Assert.AreEqual((working, library, 0), (JsonSerializer.Serialize(page.Frame.Copy.Working), JsonSerializer.Serialize(page.Library), page.Session.Store.Writes));
    }

    // A letter changed and neither copied nor saved: Save stops on it and
    // leads to it, leaving asks, and Close drops it as in 1.0.x.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task AChangedLetterIsAskedAboutBeforeThePageDropsIt(bool canSave)
    {
        var page = await LetterPage.Open(canSave: canSave);
        page.OpenPanel();
        CoverLetterDraft letter = page.Draft();
        letter.Text += " Edited.";
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        if (canSave)
        {
            Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, page.Frame.SaveBarHint);
        }

        int asked = 0;
        page.Drafting.PanelFocusRequested += (_, _) => asked++;
        Assert.IsTrue(page.Frame.ShowSection(OverviewSection.SectionKey));
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual((1, ReadinessSection.SectionKey, CoverLetterStage.NotKept), (asked, page.Frame.SelectedSection!.Key, letter.Line));
        page.Questions.SaveAnswers.Enqueue(SaveChoice.Cancel);
        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
        page.Questions.SaveAnswers.Enqueue(SaveChoice.Yes);
        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
        Assert.EndsWith(" Edited.", letter.Text);
        Assert.AreSame(letter, page.Panel.Review!.ExtraPart);

        page.Panel.CloseCommand.Execute(null);
        Assert.IsFalse(page.Drafting.IsOpen || page.Frame.HasUnsavedWork);
        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
        Assert.AreEqual(0, page.Session.Store.Writes);
    }

    // The page's Save keeps an open panel, and Discard drops a changed letter
    // with the page's other typed text, but not a panel with none.
    [TestMethod]
    public async Task SaveKeepsThePanelAndDiscardDropsAChangedLetter()
    {
        var page = await LetterPage.Open();
        page.OpenPanel();
        CoverLetterDraft letter = page.Draft();
        OverviewSection overview = page.Frame.Sections.OfType<OverviewSection>().Single();
        overview.TitleText.Text += " (revised)";
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreSame(letter, page.Panel.Review!.ExtraPart, "The page's Save closed the panel.");
        overview.TitleText.Text += " again";
        page.Frame.DiscardCommand.Execute(null);
        Assert.AreSame(letter, page.Panel.Review!.ExtraPart, "Discard closed a panel with nothing typed in it.");

        letter.Text += " Edited.";
        page.Frame.DiscardCommand.Execute(null);
        Assert.IsFalse(page.Drafting.IsOpen || page.Frame.HasUnsavedWork);
    }

    // Another manuscript shown: the panel was the one before's.
    [TestMethod]
    public async Task AnotherManuscriptAbandonsThePanel()
    {
        var page = await LetterPage.Open();
        page.OpenPanel();
        List<bool> keyboard = [];
        page.Drafting.Slot!.Closed += (_, _) => keyboard.Add(page.Drafting.GivesTheKeyboardBack);
        Assert.IsTrue(await page.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.IsTrue(page.Drafting.IsOpen, "Leaving the page closed the panel.");
        Assert.IsTrue(await page.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, page.Other, ReadinessSection.SectionKey)));
        Assert.IsFalse(page.Drafting.IsOpen);
        CollectionAssert.AreEqual(new[] { false }, keyboard);
        Assert.AreEqual("The other paper", page.OpenPanel().Input.Title);
    }

    // The shell's manuscript page at Readiness & Packets, with the test's own
    // gate, assistant, clipboard and picker.
    private sealed class LetterPage
    {
        private LetterPage(AuthorsTestSession session, Navigator navigator, AuthorLibraryData library, Guid other)
        {
            Session = session;
            Navigator = navigator;
            Library = library;
            Other = other;
            Frame = (ManuscriptEditorViewModel)navigator.CurrentPage!;
            Frame.PageInteractions = Questions;
            Frame.CopyText = text =>
            {
                Copied.Add(text);
                return Task.FromResult(true);
            };
            Assistant.Answer = _ => Task.FromResult(new AssistantReply { Text = CoverLetterStageTests.Letter });
            Drafting.AssistantSource = () => Assistant;
        }

        public AuthorsTestSession Session { get; }

        public Navigator Navigator { get; }

        public AuthorLibraryData Library { get; }

        public Guid Other { get; }

        public SubmissionsInteractions Questions { get; } = new();

        public FakeAssistant Assistant { get; } = new();

        public List<string> Copied { get; } = [];

        public ManuscriptEditorViewModel Frame { get; }

        public CoverLetterDrafting Drafting => Frame.Sections.OfType<ReadinessSection>().Single().CoverLetter;

        public StageViewModel Panel => Drafting.Panel ?? throw new AssertFailedException("The panel is not open.");

        public static async Task<LetterPage> Open(bool canSave = true, bool on = true)
        {
            var library = new AuthorLibraryData();
            library.Journals.Add(Journal("Example Letters", "Single-anonymous"));
            library.Journals.Add(Journal("Example Letters", "Double-anonymous"));
            library.Journals.Add(Journal("Other Letters", "Open"));
            var author = new AuthorRecord { GivenName = "Avery", FamilyName = "Trial" };
            library.Authors.Add(author);
            Manuscript paper = Papers.Paper("Saved title");
            paper.TargetJournal = "Example  Letters";
            paper.TargetJournalId = library.Journals[1].Id;
            paper.WorkType = WorkType.JournalArticle;
            paper.Versions.Add(new ManuscriptVersion { Label = "Draft", Notes = "Secret note on the version" });
            paper.Reminders.Add(new ManuscriptReminder { Title = "Secret note in a reminder", DueDate = new DateTime(2026, 10, 9) });
            paper.ReadinessProfiles.Add(new ManuscriptReadiness { JournalName = "Example Letters", Items = [new ReadinessItemState { Title = "Word count", UserNotes = "Secret note" }] });
            paper.Metadata.Keywords = ["anchoring", "judgment"];
            paper.Metadata.AbstractText = " The abstract. ";
            paper.Authors.Add(new ManuscriptAuthor { AuthorId = author.Id });
            Manuscript other = Papers.Paper("The other paper");

            var session = new AuthorsTestSession([paper, other], library);
            session.Store.CanSave = canSave;
            if (on)
            {
                AuthorInstructionsSurfaces.TurnOn(session.Settings);
                session.Settings.OnlineServices.Assistant.Endpoint = "http://localhost:11434/v1";
            }

            var navigator = new Navigator(PageCatalog.Standard, session, new Shell.NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
            Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey)), "The navigator did not show the manuscript page.");
            return new LetterPage(session, navigator, library, other.Id);
        }

        public CoverLetterStage OpenPanel()
        {
            Drafting.OpenCommand.Execute(null);
            return (CoverLetterStage)Panel.Adapter;
        }

        // A model on this computer, which is not asked about: drafted at once.
        public CoverLetterDraft Draft()
        {
            StageViewModel panel = Panel;
            var ui = new InterfaceThread();
            ui.Do(() => panel.RunCommand.Execute(null));
            Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), $"{panel.Step}: {panel.StatusLine}");
            return (CoverLetterDraft)panel.Review!.ExtraPart!;
        }

        private static JournalRecord Journal(string name, string review) =>
            new() { Name = name, Notes = "Secret note on the journal", Facts = [new JournalFact { Key = JournalFactCatalog.Review, Value = review, Source = "DOAJ" }] };
    }
}
