using System.ComponentModel;
using System.Reflection;
using System.Windows.Input;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Lookups;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions;
using PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Letters;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The page's one rule for its inline editors (PageEditors; #424, "one Save
// bar keeps every edit"): one is open at a time, wherever it is on the page,
// so what is typed in one is never lost and never kept over what another
// changed. The editors are found by reflection and in the page's register,
// and every command of the page is sorted into one that waits and one that
// stays, so neither a new editor nor a new button can be forgotten. The page
// is the shell's own over a library in memory.
[TestClass]
public sealed class OneEditorRuleTests : StorageCheckedTests
{
    // Every editor of the register, by the property that holds it, and how
    // OpenEditors opens and types in it.
    internal static readonly Dictionary<string, string> s_kinds = new(StringComparer.Ordinal)
    {
        ["RevisionDeadlineEditing.Editor"] = "revision deadline",
        ["JournalShortlist.Editor"] = "shortlisted journal",
        ["ManuscriptLinks.Editor"] = "related link",
        ["OverviewSection.Chooser"] = "new journal",
        ["AuthorsSection.Editor"] = "new person",
        ["VersionsSection.Editor"] = "version with no label",
        ["SubmissionsSection.Editor"] = "submission",
        ["SubmissionsSection.Deadline"] = "submission's deadline",
        ["DecisionsList.Editor"] = "decision",
        ["ReviewerResponsesList.Editor"] = "reviewer comment",
        ["ReviewerResponsesList.Export"] = "reviewer responses export",
        ["CorrespondenceList.Editor"] = "correspondence item",
        ["ReadinessSection.Editor"] = "readiness notes",
        ["ReadinessSection.Chooser"] = "new journal of Readiness",
        ["PacketsList.Editor"] = "packet",
        ["PacketsList.FileEditor"] = "packet file",
    };

    // Of the register too, but not typed in: tested on their own below.
    private static readonly string[] s_ownTests = ["OverviewSection.TitlePage", "PacketsList.Export", "PacketsList.IsWorking"];

    // Properties that hold an editor and are not one of their own: a second
    // name of one above, or a part of one, which closes with it.
    private static readonly string[] s_parts =
    [
        "JournalShortlist.NewEditor", "ShortlistRow.Editor", "ManuscriptLinks.NewEditor", "LinkRow.Editor", "AuthorRow.Editor",
        "AuthorEditor.NewPerson", "AuthorEditor.NewAffiliation",
        "SubmissionsSection.Chooser", "SubmissionEditor.Chooser",
    ];

    // The lookups' panels over the page: they stay beside an editor, and
    // apply nothing while one is open (ManuscriptCopyDoor; tested below).
    // Draft Cover Letter's applies nothing at all: its letter goes to the
    // clipboard or a file, and one changed and not kept stops Save, as the
    // export's text does (CoverLetterDraftingTests).
    private static readonly string[] s_lookups = ["OverviewLookups.CrossrefPanel", "OverviewLookups.FindJournalsPanel", "CoverLetterDrafting.Panel", "AssistantPlace.Panel"];

    // A panel with nothing to type, which reads the saved record alone.
    private static readonly string[] s_reads = ["RouteSection.Report"];

    // The commands that wait for an open editor, by the property that says why.
    private static readonly Dictionary<Type, Dictionary<string, string>> s_waits = new()
    {
        [typeof(JournalShortlist)] = new() { ["Add"] = "WhyWaits", ["TakeOffer"] = "WhyWaits" },
        [typeof(ShortlistRow)] = new() { ["Edit"] = "WhyOff", ["MakeTarget"] = "WhyOff", ["MoveUp"] = "WhyOff", ["MoveDown"] = "WhyOff", ["Remove"] = "WhyOff" },
        [typeof(ManuscriptLinks)] = new() { ["Add"] = "WhyWaits" },
        [typeof(LinkRow)] = new() { ["Edit"] = "WhyOff", ["Delete"] = "WhyOff" },
        [typeof(RevisionDeadlineEditing)] = new() { ["Open"] = "Hint" },
        [typeof(JournalChooserViewModel)] = new() { ["Open"] = "OpenHint" },
        [typeof(AuthorsSection)] = new() { ["AddAuthor"] = "AddHint" },
        [typeof(AuthorRow)] = new() { ["Edit"] = "EditHint", ["MoveUp"] = "WhyOff", ["MoveDown"] = "WhyOff", ["Remove"] = "WhyOff" },
        [typeof(VersionsSection)] = new() { ["AddVersion"] = "WhyOff", ["EditDetails"] = "WhyOff", ["SetCurrent"] = "WhyOff", ["DeleteVersion"] = "WhyOff" },
        [typeof(SubmissionsSection)] = new() { ["Record"] = "WhyOff", ["Edit"] = "WhyOff", ["Delete"] = "WhyOff", ["EditDeadline"] = "DeadlineHint" },
        [typeof(DecisionsList)] = new() { ["Add"] = "WhyOff", ["Edit"] = "WhyOff", ["Delete"] = "WhyOff", ["ReadLetter"] = "WhyNoReadLetter" },
        [typeof(ReviewerResponsesList)] = new() { ["Add"] = "WhyOff", ["Edit"] = "WhyOff", ["Remove"] = "WhyOff", ["MoveUp"] = "WhyOff", ["MoveDown"] = "WhyOff", ["AddFromLetter"] = "WhyNoAddFromLetter" },
        [typeof(CorrespondenceList)] = new() { ["Add"] = "WhyOff", ["Edit"] = "WhyOff", ["Remove"] = "WhyOff", ["LinkFiles"] = "WhyOff", ["CopyFiles"] = "WhyOff" },
        [typeof(ReadinessSection)] = new()
        {
            ["NewFromJournal"] = "NewFromJournalHint", ["AddTemplateRequirements"] = "TemplateRefreshHint", ["DeleteProfile"] = "WhyOff",
            ["MarkComplete"] = "WhyOff", ["MarkNotApplicable"] = "NotApplicableHint", ["Reset"] = "WhyOff", ["EditNotes"] = "WhyOff",
        },
        [typeof(PacketsList)] = new()
        {
            ["NewPacket"] = "WhyOff", ["EditPacket"] = "WhyOff", ["DeletePacket"] = "WhyOff", ["RecordSubmission"] = "WhyOff",
            ["AddFile"] = "WhyOff", ["EditFile"] = "WhyOff", ["RemoveFile"] = "WhyOff", ["RecordFingerprint"] = "WhyOff",
            ["CheckFiles"] = "WhyReadWaits", ["ExportPacket"] = "WhyReadWaits",
        },
    };

    // The commands that stay: they change nothing in the record, or only
    // what a box of the page shows, or belong to the open editor itself.
    private static readonly Dictionary<Type, string[]> s_stays = new()
    {
        [typeof(OverviewSection)] = ["ClearLink", "GoToJournals", "OpenHomepage", "OpenPortal"],
        [typeof(JournalShortlist)] = ["ShowGuide"],
        [typeof(ManuscriptLinks)] = ["OpenManuscriptUrl", "OpenPreprint"],
        [typeof(LinkRow)] = ["Open"],
        [typeof(JournalChooserViewModel)] = ["Add", "CancelAdding", "Choose", "Close", "StartAdding"],
        [typeof(VersionsSection)] = ["OpenFile", "ShowPackets"],
        [typeof(SubmissionsSection)] = ["OpenPortal", "ViewPackets"],
        [typeof(ReviewerResponsesList)] = ["OpenExport"],
        [typeof(CorrespondenceList)] = ["OpenFile", "OpenSource"],
        [typeof(ReadinessSection)] = ["OpenPortal", "ViewPackets"],

        // Draft Cover Letter... only reads the page, beside whatever is open.
        [typeof(CoverLetterDrafting)] = ["Open"],
        [typeof(PacketsList)] = ["GoToReadiness", "GoToSubmission", "GoToVersion", "OpenFile", "ShowAll", "StopChecking"],
    };

    // Everything typed as an editor of the page (a type with its own Cancel
    // or Close) is in the register, or is a part of one that is, or a
    // lookup's panel; and every one of the register has its walk here.
    [TestMethod]
    public async Task EveryEditorOfThePageIsInTheRegister()
    {
        string[] found =
        [
            .. typeof(ManuscriptEditorViewModel).Assembly.GetTypes()
                .Where(type => type.IsPublic && type.IsClass && type.Namespace?.StartsWith("PaperRoute.ViewModels.ManuscriptPage", StringComparison.Ordinal) == true)
                .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(property => IsEditorType(property.PropertyType))
                    .Select(property => type.Name + "." + property.Name))
                .Order(StringComparer.Ordinal),
        ];
        SubmissionsTestPage page = await Open();
        NewPageShell added = await NewPageShell.Start(new NewPageSession());
        await added.Add();
        _ = added.Overview.TitlePage;
        string[] joined = [.. Joined(page.Frame).Select(editor => Name(page.Frame, editor)).Concat(Joined(added.Page).Select(editor => Name(added.Page, editor))).Distinct()];

        CollectionAssert.AreEquivalent(s_kinds.Keys.Concat(s_ownTests).ToArray(), joined, "The register holds other editors than this class walks: " + string.Join(", ", joined));
        string[] forgotten = [.. found.Except(joined).Except(s_parts).Except(s_lookups).Except(s_reads)];
        Assert.IsEmpty(forgotten, "Not in the page's rule: " + string.Join(", ", forgotten));
        string[] gone = [.. s_parts.Concat(s_lookups).Concat(s_reads).Except(found)];
        Assert.IsEmpty(gone, "Named here and no longer there: " + string.Join(", ", gone));
    }

    // Every command of the page's lists and cards is sorted: it waits, or
    // it stays. A new one fails here until it is.
    [TestMethod]
    public async Task EveryCommandOfThePageWaitsOrStays()
    {
        SubmissionsTestPage page = await Open();
        string[] unsorted =
        [
            .. Parts(page.Frame).DistinctBy(part => part.GetType()).SelectMany(part => Commands(part)
                .Where(command => WhyOf(part, command.Name) is null && !(s_stays.TryGetValue(part.GetType(), out string[]? stays) && stays.Contains(command.Name)))
                .Select(command => part.GetType().Name + "." + command.Name)),
        ];
        Assert.IsEmpty(unsorted, "Neither waits nor stays: " + string.Join(", ", unsorted));
        CollectionAssert.IsSubsetOf(s_waits.Keys.ToArray(), Parts(page.Frame).Select(part => part.GetType()).Distinct().ToArray(), "The page of this test does not show every part.");
    }

    public static IEnumerable<object[]> Kinds => s_kinds.Select(pair => new object[] { pair.Key, pair.Value });

    // The walk, for each editor of the page: opened and typed in, every
    // other editor's button and every list's command waits and says which
    // tab holds it; each tab shown and left keeps it and what was typed;
    // Save stops on it, or keeps it, and never drops it; leaving asks; and
    // Cancel lets the others go on.
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public async Task AnOpenEditorKeepsItsTextAndTheOthersWait(string holder, string kind)
    {
        SubmissionsTestPage page = await Open();
        ManuscriptEditorViewModel frame = page.Frame;
        (object Part, string Name, ICommand Command)[] on = [.. Waiting(frame).Where(item => item.Command.CanExecute(null))];
        Assert.IsGreaterThan(30, on.Length, "The page of this test has too few buttons on to say anything: " + Names(on));

        Action cancel = OpenEditors.Type(frame, kind);
        PageEditor editor = Joined(frame).Single(item => item.IsOpen());
        Assert.AreEqual(holder, Name(frame, editor));
        object? opened = Held(editor);
        string typed = Typed(opened!);
        Assert.AreEqual(editor.Waits, frame.Editors.WhyWaits);
        Assert.Contains(TabOf(frame, editor), editor.Waits, "The reason does not name the tab.");

        var problems = new List<string>();
        foreach ((object part, string name, ICommand command) in on.Where(item => !IsOwn(editor, item.Part, item.Name)))
        {
            string at = part.GetType().Name + "." + name;
            if (command.CanExecute(null))
            {
                problems.Add(at + " is on.");
            }

            if (WhyOf(part, name) != editor.Waits)
            {
                problems.Add($"{at} says \"{WhyOf(part, name)}\".");
            }

            // Run anyway, as a key or a menu left open could: nothing opens or closes.
            command.Execute(null);
            if (!ReferenceEquals(opened, Held(editor)) || Joined(frame).Count(item => item.IsOpen()) != 1)
            {
                problems.Add(at + " opened or closed an editor.");
                break;
            }
        }

        Assert.IsEmpty(problems, $"Beside the {kind}: " + string.Join(" ", problems));

        foreach (IManuscriptSection section in frame.Sections)
        {
            Assert.IsTrue(frame.ShowSection(section.Key));
        }

        Assert.AreSame(opened, Held(editor), "Another tab shown closed the editor.");
        Assert.AreEqual(typed, Typed(opened!), "Another tab shown changed what was typed.");

        // Leaving asks; Cancel stays with everything typed.
        page.Questions.SaveAnswers.Enqueue(SaveChoice.Cancel);
        Assert.IsFalse(await frame.ConfirmLeaveAsync(LeaveKind.Leave), "The page was left with an editor's text in it.");
        Assert.AreSame(opened, Held(editor), "The leave question's Cancel closed the editor.");
        Assert.AreEqual(typed, Typed(opened!));

        // Save: the notes are kept as they are typed, as in 1.0.x's Save &
        // Close; every other editor stops it, and stays.
        bool saved = await frame.SaveAsync();
        if (kind == "readiness notes")
        {
            Assert.IsTrue(saved);
            Assert.AreEqual("Typed.", page.Saved.ReadinessProfiles.Single().Items.Single().UserNotes, "Save dropped the notes.");
            return;
        }

        Assert.IsFalse(saved, "Save went on past the editor.");
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreSame(opened, Held(editor), "The stopped Save closed the editor.");
        Assert.AreEqual(typed, Typed(opened!), "The stopped Save changed what was typed.");
        Assert.AreEqual(ManuscriptEditorViewModel.UnkeptHint, frame.SaveBarHint);

        cancel();
        Assert.IsFalse(frame.Editors.IsAnyOpen, "Cancel left an editor open.");
        Assert.AreEqual(string.Empty, frame.Editors.WhyWaits);
        string[] off = [.. on.Where(item => !item.Command.CanExecute(null) && Shown(frame, item.Part)).Select(item => item.Part.GetType().Name + "." + item.Name)];
        Assert.IsEmpty(off, "Still off after Cancel: " + string.Join(", ", off));
        Assert.IsFalse(frame.HasUnsavedWork);
    }

    // The buttons themselves, which follow what they are told and never ask
    // again by themselves: each is told when an editor opens and when it is
    // cancelled, its words too, so none stays on over an editor or off after it.
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public async Task EveryButtonIsToldOfAnEditorThatOpensAndCloses(string holder, string kind)
    {
        SubmissionsTestPage page = await Open();
        Action<string> check = Listen(page.Frame);
        Action cancel = OpenEditors.Type(page.Frame, kind);
        Assert.AreEqual(holder, Name(page.Frame, Joined(page.Frame).Single(item => item.IsOpen())));
        check("the " + kind + " opened");
        cancel();
        Assert.IsFalse(page.Frame.Editors.IsAnyOpen);
        check("the " + kind + " closed");
    }
    // A save that could not write keeps the page's edits, and an editor
    // opened after it still stops the next one.
    [TestMethod]
    public async Task AFailedSaveKeepsTheEditAndTheNextEditor()
    {
        SubmissionsTestPage page = await Open();
        page.Overview.Shortlist.AddCommand.Execute(null);
        page.Overview.Shortlist.Editor!.JournalText = "Annals of Typing";
        page.Overview.Shortlist.Editor.OkCommand.Execute(null);
        Assert.IsFalse(page.Frame.Editors.IsAnyOpen);
        page.Store.Results.Enqueue(ManuscriptSaveResult.Failed("The disk is full.", authorLibraryWritten: false));
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.Contains("Annals of Typing", page.Working.JournalShortlist.Select(item => item.JournalName).ToArray(), "The failed save dropped the edit.");

        OpenEditors.Type(page.Frame, "version with no label");
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual("Typed.", page.Frame.Sections.OfType<VersionsSection>().Single().Editor!.Notes);
        page.Frame.Sections.OfType<VersionsSection>().Single().Editor!.Label = "Draft 2";
        Assert.IsTrue(await page.Frame.SaveAsync(), "A complete version stopped Save.");
        Assert.AreEqual("Typed.", page.Saved.Versions.Single(version => version.Label == "Draft 2").Notes);
        Assert.Contains("Annals of Typing", page.Saved.JournalShortlist.Select(item => item.JournalName).ToArray());
        Assert.IsFalse(page.Frame.Editors.IsAnyOpen);
    }

    // The title page panel of a new manuscript, whose Use takes the place
    // of the authors: it waits for the Authors section's editor and that for it.
    [TestMethod]
    public async Task TheTitlePagePanelIsOneOfThem()
    {
        NewPageShell shell = await NewPageShell.Start(new NewPageSession());
        ManuscriptEditorViewModel frame = await shell.Add();
        AuthorsSection authors = frame.Sections.OfType<AuthorsSection>().Single();
        Action<string> check = Listen(frame, shell.Overview.TitlePage);
        shell.Overview.TitlePage.OpenCommand.Execute(null);
        shell.Overview.TitlePage.SourceText = "A Study of Rules";
        check("the title page opened");
        Assert.IsFalse(authors.AddAuthorCommand.CanExecute(null), "Add Author is on over the title page.");
        Assert.AreEqual(PageEditors.FinishOrCancel(OverviewSection.SectionKey), authors.AddHint);
        Assert.IsTrue(frame.ShowSection(AuthorsSection.SectionKey));
        Assert.AreEqual("A Study of Rules", shell.Overview.TitlePage.SourceText);
        shell.Overview.TitlePage.CancelCommand.Execute(null);
        check("the title page closed");

        authors.AddAuthorCommand.Execute(null);
        Assert.IsNotNull(authors.Editor);
        check("an author's editor opened");
        Assert.IsFalse(shell.Overview.TitlePage.OpenCommand.CanExecute(null), "Paste a Title Page... is on beside an author's editor.");
        Assert.AreEqual(PageEditors.FinishOrCancel(AuthorsSection.SectionKey), shell.Overview.TitlePage.WhyOff);
        Assert.AreEqual(shell.Overview.TitlePage.WhyOff, shell.Overview.TitlePage.OpenHelp);
        authors.Editor.CancelCommand.Execute(null);
        Assert.IsTrue(shell.Overview.TitlePage.OpenCommand.CanExecute(null));
    }

    // The reading of a packet's files and the packets' export: the other
    // tabs' editors wait for both, and say what to do.
    [TestMethod]
    public async Task AReadingOfAPacketsFilesAndItsExportAreTwoOfThem()
    {
        SubmissionsTestPage page = await Open();
        PacketsList packets = page.Frame.Sections.OfType<ReadinessSection>().Single().Packets;
        Action<string> check = Listen(page.Frame);
        PacketWork work = packets.BeginWork()!;
        check("a packet's files are read");
        Assert.IsFalse(page.Section.RecordCommand.CanExecute(null));
        Assert.AreEqual(PacketTexts.WorkWaits, page.Section.WhyOff);
        Assert.AreEqual(PacketTexts.WorkWaits, packets.GoHint);
        packets.LeaveWork(work);
        check("the reading ended");
        Assert.IsTrue(page.Section.RecordCommand.CanExecute(null));

        packets.ExportPacketCommand.Execute(null);
        await packets.ExportChecked;
        Assert.IsTrue(packets.IsExporting);
        check("the export opened");
        Assert.IsFalse(page.Overview.Links.AddCommand.CanExecute(null));
        Assert.AreEqual(PageEditors.FinishOrCancelExport(ReadinessTexts.TabTitle), page.Overview.Links.WhyWaits);
        Assert.IsFalse(page.Overview.Links.HasWhyOff, "The standing line under the buttons is for a library that cannot be written.");
        packets.Export!.CancelCommand.Execute(null);
        check("the export closed");
        Assert.IsTrue(page.Overview.Links.AddCommand.CanExecute(null));
    }

    // A lookup found something while an editor is open: Apply changes
    // nothing and says why, and applies once the editor is closed.
    [TestMethod]
    public void ALookupAppliesNothingUnderAnOpenEditor()
    {
        const string doi = "10.5555/one.editor";
        Manuscript paper = OpenEditors.Paper();
        paper.Metadata.Doi = doi;
        LookupsTestPage page = LookupsTestPage.Open(paper);
        page.Crossref.Gives(doi, FakeCrossref.Work(doi));
        page.OpenCrossref();
        page.RunToReview();
        page.Do(() => OpenEditors.Type(page.Frame, "decision"));

        page.Apply();

        Assert.IsNotNull(page.Lookups.Slot!.Panel, "The panel closed on a refused apply.");
        Assert.AreEqual(PageEditors.FinishOrCancel(SubmissionsSection.SectionKey), page.Panel.StatusLine);
        Assert.AreEqual(string.Empty, page.Working.Metadata.PublicationJournal ?? string.Empty);
        DecisionsList decisions = page.Frame.Sections.OfType<SubmissionsSection>().Single().Decisions;
        Assert.AreEqual("Typed.", decisions.Editor!.Notes);

        page.Do(() => decisions.Editor.CancelCommand.Execute(null));
        page.Apply();
        Assert.AreEqual("Journal of Examples", page.Working.Metadata.PublicationJournal);

        // Find Journals... adds to the shortlist, so its button waits too.
        Assert.IsTrue(page.Lookups.OpenFindJournalsCommand.CanExecute(null));
        page.Do(() => OpenEditors.Type(page.Frame, "decision"));
        Assert.IsFalse(page.Lookups.OpenFindJournalsCommand.CanExecute(null));
        Assert.AreEqual(PageEditors.FinishOrCancel(SubmissionsSection.SectionKey), page.Lookups.FindJournalsHelp);
    }

    // Suggest a Starting Point (#422, ASSISTLETTERS) is a command of the open
    // comment editor, as its Save Comment and Cancel are: it writes only into
    // that editor's own response field, so the editor's rule, which holds every
    // other command of the page off, does not hold it.
    [TestMethod]
    public void SuggestAStartingPointWorksInsideTheOpenEditor()
    {
        using AssistantTestPage page = AssistantTestPage.Open(OpenEditors.Paper());
        page.Answers("We thank the reviewer.");
        page.Do(() => OpenEditors.Type(page.Frame, "reviewer comment"));
        ResponseEditor editor = page.Responses.Editor!;
        page.Do(() => editor.CommentText = "Typed.");
        Assert.IsFalse(page.Responses.AddFromLetterCommand.CanExecute(null) || page.Decisions.ReadLetterCommand.CanExecute(null), "A letter is read beside an open editor.");
        page.Press(editor.SuggestStartingPointCommand);
        StageViewModel panel = AssistantTestPage.PanelOf(page.Responses.StartingPoint);
        page.WaitFor(() => panel.Step == StageStep.Review, "The run did not reach its review: " + panel.StatusLine);
        page.Apply(panel);
        Assert.AreSame(editor, page.Responses.Editor);
        Assert.EndsWith("We thank the reviewer.", editor.ResponseText);
        Assert.IsTrue(page.Frame.Editors.IsAnyOpen);
    }

    // The Authors section's own rows: Add Author and another row's Edit
    // finish an editor whose every choice is in the record already, and wait
    // while New person... or New affiliation... holds typed text; Done stops
    // on it, and neither form drops the other's.
    [TestMethod]
    public async Task ANewPersonTypedIsNeverDroppedByTheAuthorsSectionItself()
    {
        SubmissionsTestPage page = await Open();
        AuthorsSection authors = page.Frame.Sections.OfType<AuthorsSection>().Single();
        AuthorRow first = authors.Rows[0];
        AuthorRow second = authors.Rows[1];
        first.EditCommand.Execute(null);
        second.EditCommand.Execute(null);
        Assert.AreSame(second, authors.Editor!.Row, "Another row's Edit no longer finishes the one before.");

        AuthorEditor editor = authors.Editor;
        editor.StartNewAffiliationCommand.Execute(null);
        editor.NewAffiliation!.Department = "Department of Typing";
        Assert.IsFalse(editor.StartNewPersonCommand.CanExecute(null), "New person... would drop the affiliation typed.");
        Assert.AreEqual(NewAffiliationForm.Unfinished, editor.NewPersonHint);
        editor.StartNewPersonCommand.Execute(null);
        foreach (ICommand command in new ICommand[] { authors.AddAuthorCommand, first.EditCommand, first.MoveDownCommand, first.RemoveCommand, second.RemoveCommand })
        {
            Assert.IsFalse(command.CanExecute(null));
            command.Execute(null);
        }

        Assert.AreEqual(PageEditors.FinishOrCancel(AuthorsSection.SectionKey), first.EditHint);
        editor.DoneCommand.Execute(null);
        Assert.AreSame(editor, authors.Editor, "Done closed the editor over the affiliation typed.");
        Assert.AreEqual(NewAffiliationForm.Unfinished, editor.NewAffiliation.UnfinishedProblem);
        Assert.AreEqual("Department of Typing", editor.NewAffiliation.Department);
        Assert.HasCount(2, page.Working.Authors);

        editor.NewAffiliation.CancelCommand.Execute(null);
        Assert.IsTrue(first.EditCommand.CanExecute(null));
        editor.DoneCommand.Execute(null);
        Assert.IsNull(authors.Editor);
    }

    // A new author's row with an affiliation ticked and no person: another
    // row's Edit would drop it, so it waits; Add Author shows it again.
    [TestMethod]
    public async Task ANewAuthorsChoicesAreNotDroppedByAnotherRow()
    {
        SubmissionsTestPage page = await Open();
        AuthorsSection authors = page.Frame.Sections.OfType<AuthorsSection>().Single();
        authors.AddAuthorCommand.Execute(null);
        AuthorEditor editor = authors.Editor!;
        Assert.IsTrue(authors.Rows[0].EditCommand.CanExecute(null), "An empty new row holds another row's Edit off.");
        editor.IsCorresponding = true;
        Assert.IsFalse(authors.Rows[0].EditCommand.CanExecute(null));
        authors.Rows[0].EditCommand.Execute(null);
        authors.AddAuthorCommand.Execute(null);
        Assert.AreSame(editor, authors.Editor);
        Assert.IsTrue(editor.IsCorresponding);
    }

    // A journal typed into the submission editor's chooser: Add Submission
    // or Save Changes stops on it, as the page's Save does, and the
    // chooser's own button keeps it.
    [TestMethod]
    public async Task AJournalTypedInTheSubmissionEditorIsNotDroppedByItsButton()
    {
        SubmissionsTestPage page = await Open();
        page.Section.EditCommand.Execute(null);
        SubmissionEditor editor = page.Section.Editor!;
        JournalChooserViewModel chooser = editor.Chooser;
        chooser.OpenCommand.Execute(null);
        if (!chooser.IsAdding)
        {
            chooser.StartAddingCommand.Execute(null);
        }

        chooser.NewName = "Annals of Typing";
        chooser.OpenCommand.Execute(null);
        Assert.AreEqual("Annals of Typing", chooser.NewName, "The field's button emptied the form.");
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.AreSame(editor, page.Section.Editor, "The editor closed over the journal typed.");
        Assert.AreEqual("Annals of Typing", chooser.NewName);
        Assert.AreEqual(OverviewSection.JournalFormUnfinished, chooser.NameProblem);

        chooser.AddCommand.Execute(null);
        await editor.SaveCommand.ExecuteAsync(null);
        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual("Annals of Typing", page.Working.Submissions.Single().JournalName);
    }

    // The stage stays free while the submission's deadline editor is open:
    // another stage closes an untouched one, and never one with a change.
    [TestMethod]
    public async Task AnotherStageDoesNotCloseADeadlineTyped()
    {
        SubmissionsTestPage page = await Open();
        page.Section.EditDeadlineCommand.Execute(null);
        page.ChooseStage(PaperStage.Draft);
        Assert.IsNull(page.Section.Deadline, "An untouched deadline editor stayed off the Revision stage.");
        page.ChooseStage(PaperStage.Revision);
        page.Section.EditDeadlineCommand.Execute(null);
        DeadlineEditor editor = page.Section.Deadline!;
        editor.IsSet = !editor.IsSet;
        page.ChooseStage(PaperStage.Draft);
        Assert.AreSame(editor, page.Section.Deadline, "Another stage closed the deadline editor with a change in it.");
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreSame(editor, page.Section.Deadline);

        // Its own button keeps the date, and the stage chosen meanwhile.
        DateTime? typed = editor.Deadline;
        Assert.IsNotNull(typed);
        editor.SaveCommand.Execute(null);
        Assert.IsNull(page.Section.Deadline);
        Assert.AreEqual(typed, page.Working.Submissions.Single().Decisions.Single().RevisionDeadline);
        Assert.AreEqual(PaperStage.Draft, page.Overview.SelectedStage?.Stage, "Save Changes on the deadline dropped the stage chosen.");
    }

    // The commands that stay on beside an open editor, each run as a person
    // could: none closes the editor or changes what was typed in it. A
    // chooser's own buttons show only in its panel.
    [TestMethod]
    [DynamicData(nameof(Kinds))]
    public async Task WhatStaysOnNeverTouchesTheOpenEditor(string holder, string kind)
    {
        Manuscript paper = Paper();
        LinkThePacket(paper);
        SubmissionsTestPage page = await Open(paper);
        ManuscriptEditorViewModel frame = page.Frame;
        OpenEditors.Type(frame, kind);
        PageEditor editor = Joined(frame).Single(item => item.IsOpen());
        Assert.AreEqual(holder, Name(frame, editor));
        object? opened = Held(editor);
        string typed = Typed(opened!);
        Guid? profile = frame.Sections.OfType<ReadinessSection>().Single().SelectedProfile?.Id;

        var ran = new List<string>();
        foreach (object part in Parts(frame).Where(part => part is not JournalChooserViewModel))
        {
            foreach ((string name, ICommand command) in Commands(part).Where(command => s_stays.TryGetValue(part.GetType(), out string[]? stays) && stays.Contains(command.Name)))
            {
                if (!command.CanExecute(null))
                {
                    continue;
                }

                string at = part.GetType().Name + "." + name;
                command.Execute(null);
                ran.Add(at);
                Assert.AreSame(opened, Held(editor), at + " closed the editor.");
                Assert.AreEqual(typed, Typed(opened!), at + " changed what was typed.");
            }
        }

        Assert.IsGreaterThan(4, ran.Count, "Too few buttons stayed on to say anything: " + string.Join(", ", ran));
        if (kind == "readiness notes")
        {
            Assert.AreEqual(profile, frame.Sections.OfType<ReadinessSection>().Single().SelectedProfile?.Id, "Another checklist shows under the open notes.");
        }
    }

    // Go to: Readiness shows another checklist in the section itself, so it
    // waits for a requirement's notes there, and says why.
    [TestMethod]
    public async Task GoToReadinessWaitsForTheOpenNotes()
    {
        Manuscript paper = Paper();
        LinkThePacket(paper);
        SubmissionsTestPage page = await Open(paper);
        ReadinessSection readiness = page.Frame.Sections.OfType<ReadinessSection>().Single();
        PacketsList packets = readiness.Packets;
        Guid linked = paper.ReadinessProfiles[1].Id;
        readiness.SelectedProfile = readiness.Profiles.Single(row => row.Id != linked);
        Assert.IsTrue(packets.GoToReadinessCommand.CanExecute(null));

        Action cancel = OpenEditors.Type(page.Frame, "readiness notes");
        Assert.IsFalse(packets.GoToReadinessCommand.CanExecute(null), "Go to: Readiness is on over the open notes.");
        Assert.AreEqual(PageEditors.FinishOrCancel(readiness.Title), packets.GoToReadinessHint);
        Assert.IsTrue(packets.GoToVersionCommand.CanExecute(null), "Another tab can be looked at.");
        Assert.AreEqual(string.Empty, packets.GoHint);
        packets.GoToReadinessCommand.Execute(null);
        Assert.AreNotEqual(linked, readiness.SelectedProfile?.Id);

        cancel();
        Assert.AreEqual(string.Empty, packets.GoToReadinessHint);
        packets.GoToReadinessCommand.Execute(null);
        Assert.AreEqual(linked, readiness.SelectedProfile?.Id);
    }

    // On a library that cannot be saved Export Markdown... stays on, so its
    // text can be changed there: Save and the leave question's Yes write
    // nothing, keep the text and say what to do with it.
    [TestMethod]
    public async Task AnExportsTextChangedInAReadOnlyLibraryIsNamedBySave()
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(Paper(), People(), canSave: false);
        ReviewerResponsesList responses = page.Section.Responses;
        responses.OpenExportCommand.Execute(null);
        ResponseExport export = responses.Export!;
        export.Markdown += "Typed.";
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        var asked = new List<string>();
        page.Frame.ProblemFocusRequested += (_, problem) => asked.Add(problem.Field);

        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(ResponseTexts.ExportUnfinished, export.Message, "Save did nothing and said nothing.");
        page.Questions.SaveAnswers.Enqueue(SaveChoice.Yes);
        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
        CollectionAssert.AreEqual(new[] { ReviewerResponsesList.ExportField, ReviewerResponsesList.ExportField }, asked);
        Assert.AreSame(export, responses.Export);
        Assert.EndsWith("Typed.", export.Markdown);
        Assert.AreEqual(0, page.Store.Writes);

        export.CloseCommand.Execute(null);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
    }

    // Export Markdown...: its text changed and not saved to a file stops
    // Save with a line; unchanged, it stays open through a Save as before.
    [TestMethod]
    public async Task AnExportsTextChangedStopsSaveUntilItIsClosed()
    {
        SubmissionsTestPage page = await Open();
        ReviewerResponsesList responses = page.Section.Responses;
        responses.OpenExportCommand.Execute(null);
        ResponseExport export = responses.Export!;
        page.Overview.TitleText.Text += " (revised)";
        Assert.IsTrue(await page.Frame.SaveAsync(), "An unchanged export stopped Save.");
        Assert.AreSame(export, responses.Export);

        export.Markdown += "Typed.";
        Assert.IsTrue(page.Frame.ShowsSaveBar);
        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(ResponseTexts.ExportUnfinished, export.Message);
        Assert.EndsWith("Typed.", responses.Export!.Markdown);
        page.Frame.DiscardCommand.Execute(null);
        Assert.IsNull(responses.Export, "Discard left the export's text.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // == The page of these tests and its parts ==

    // OpenEditors' paper with a second author, a shortlist, a link, a
    // readiness profile, two versions and an unlinked packet, so that most
    // buttons of the page are on.
    private static Manuscript Paper()
    {
        Manuscript paper = OpenEditors.Paper();
        AuthorLibraryData people = People();
        paper.Authors.AddRange(people.Authors.Take(2).Select(person => new ManuscriptAuthor { AuthorId = person.Id }));
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = "First Choice" });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = "Second Choice" });
        paper.RelatedLinks.Add(new ManuscriptExternalLink { Label = "Data", Url = "https://osf.example.org/data" });
        paper.ReadinessProfiles.Add(new ManuscriptReadiness
        {
            JournalName = "Journal of Careful Tests",
            Items = [new ReadinessItemState { Title = "Cover letter" }],
        });
        paper.Versions.Add(new ManuscriptVersion { Label = "Draft 0", CreatedDate = new DateTime(2026, 2, 1) });
        paper.CurrentVersionId = paper.Versions[0].Id;
        paper.Submissions[0].Correspondence.Add(new CorrespondenceItem { Title = "Letter", ItemDate = new DateTime(2026, 3, 3) });
        return paper;
    }

    private static readonly Guid s_first = Guid.NewGuid();
    private static readonly Guid s_second = Guid.NewGuid();

    private static AuthorLibraryData People()
    {
        var library = new AuthorLibraryData();
        library.Authors.Add(new AuthorRecord { Id = s_first, GivenName = "Avery", FamilyName = "Trial" });
        library.Authors.Add(new AuthorRecord { Id = s_second, GivenName = "Jordan", FamilyName = "Trial" });
        library.Authors.Add(new AuthorRecord { GivenName = "Casey", FamilyName = "Trial" });
        return library;
    }

    // A second checklist, and the packet linked to it and to the submission.
    private static void LinkThePacket(Manuscript paper)
    {
        paper.ReadinessProfiles.Add(new ManuscriptReadiness
        {
            JournalName = "Annals of Checklists",
            Items = [new ReadinessItemState { Title = "Word count" }],
        });
        paper.SubmissionPackets[0].ReadinessProfileId = paper.ReadinessProfiles[1].Id;
        paper.SubmissionPackets[0].SubmissionId = paper.Submissions[0].Id;
    }

    private static async Task<SubmissionsTestPage> Open(Manuscript? paper = null)
    {
        SubmissionsTestPage page = await SubmissionsTestPage.Open(paper ?? Paper(), People());
        page.Section.Decisions.SelectedRow = page.Section.Decisions.Rows[0];
        page.Section.Correspondence.SelectedRow = page.Section.Correspondence.Rows[0];
        VersionsSection versions = page.Frame.Sections.OfType<VersionsSection>().Single();
        versions.SelectedRow = versions.Rows[0];
        return page;
    }

    // The register, its lazily made cards and choosers made first.
    private static IReadOnlyList<PageEditor> Joined(ManuscriptEditorViewModel frame)
    {
        _ = Parts(frame);
        return frame.Editors.Joined;
    }

    // The sections, cards, lists and rows of the page that hold commands.
    private static List<object> Parts(ManuscriptEditorViewModel frame)
    {
        OverviewSection overview = frame.Sections.OfType<OverviewSection>().Single();
        List<object> parts = [.. frame.Sections, overview.RevisionDeadline, overview.Shortlist, .. overview.Shortlist.Rows, overview.Links, .. overview.Links.Rows, overview.Chooser];
        if (frame.Sections.OfType<AuthorsSection>().SingleOrDefault() is { } authors)
        {
            parts.AddRange(authors.Rows);
        }

        if (frame.Sections.OfType<SubmissionsSection>().SingleOrDefault() is { } submissions)
        {
            parts.AddRange([submissions.Decisions, submissions.Responses, submissions.Correspondence]);
        }

        if (frame.Sections.OfType<ReadinessSection>().SingleOrDefault() is { } readiness)
        {
            parts.AddRange([readiness.Packets, readiness.Chooser, readiness.CoverLetter]);
        }

        return parts;
    }

    private static IEnumerable<(string Name, ICommand Command)> Commands(object part) =>
        part.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => typeof(ICommand).IsAssignableFrom(property.PropertyType) && property.Name.EndsWith("Command", StringComparison.Ordinal))
            .Select(property => (property.Name[..^"Command".Length], (ICommand)property.GetValue(part)!));

    private static IEnumerable<(object Part, string Name, ICommand Command)> Waiting(ManuscriptEditorViewModel frame) =>
        Parts(frame).SelectMany(part => Commands(part).Where(command => WhyOf(part, command.Name) is not null).Select(command => (part, command.Name, command.Command)));

    // What the command's button says now; null for a command that stays.
    private static string? WhyOf(object part, string command) =>
        s_waits.TryGetValue(part.GetType(), out Dictionary<string, string>? of) && of.TryGetValue(command, out string? property)
            ? (string)(part.GetType().GetProperty(property) ?? throw new AssertFailedException($"{part.GetType().Name} has no {property}.")).GetValue(part)!
            : null;

    // Every command of the page and every line that says why one waits, as a
    // button bound to it knows them: its value when it was last told. What
    // comes back fails when one is no longer what its button was told.
    private static Action<string> Listen(ManuscriptEditorViewModel frame, params object[] more)
    {
        var known = new List<(object Part, string At, Func<object?> Now, Func<object?> Told)>();
        foreach (object part in Parts(frame).Append(frame.Sections.OfType<OverviewSection>().Single().Lookups).Concat(more))
        {
            foreach ((string name, ICommand command) in Commands(part))
            {
                bool told = command.CanExecute(null);
                command.CanExecuteChanged += (_, _) => told = command.CanExecute(null);
                known.Add((part, part.GetType().Name + "." + name, () => command.CanExecute(null), () => told));
            }

            foreach (PropertyInfo property in part.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(IsReason))
            {
                object? said = property.GetValue(part);
                ((INotifyPropertyChanged)part).PropertyChanged += (_, e) =>
                {
                    if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == property.Name)
                    {
                        said = property.GetValue(part);
                    }
                };
                known.Add((part, part.GetType().Name + "." + property.Name, () => property.GetValue(part), () => said));
            }
        }

        return when =>
        {
            List<object> shown = [.. Parts(frame)];
            string[] untold = [.. known.Where(item => (item.Part is not (AuthorRow or ShortlistRow or LinkRow) || shown.Contains(item.Part)) && !Equals(item.Now(), item.Told())).Select(item => item.At)];
            Assert.IsEmpty(untold, $"Not told that {when}: " + string.Join(", ", untold));
        };
    }

    private static bool IsReason(PropertyInfo property) =>
        property.GetIndexParameters().Length == 0 &&
        (property.PropertyType == typeof(string) && (property.Name.StartsWith("Why", StringComparison.Ordinal) || property.Name.EndsWith("Hint", StringComparison.Ordinal) ||
            property.Name.EndsWith("Tip", StringComparison.Ordinal) || property.Name.EndsWith("Help", StringComparison.Ordinal)) ||
         property.PropertyType == typeof(bool) && property.Name is "CanAct" or "CanOpenMenu");
    // The open editor's own button: the chooser's, which empties nothing
    // typed, Add Author's while a new row is open, and Edit of the row open.
    private static bool IsOwn(PageEditor editor, object part, string command) =>
        ReferenceEquals(editor.Owner, part) && part is JournalChooserViewModel or AuthorsSection ||
        editor.Owner is JournalChooserViewModel chooser && part is ReadinessSection readiness && command == "NewFromJournal" && ReferenceEquals(readiness.Chooser, chooser);

    // A row of a list that a cancelled editor put in place of another is gone.
    private static bool Shown(ManuscriptEditorViewModel frame, object part) => Parts(frame).Contains(part);

    private static string Names(IEnumerable<(object Part, string Name, ICommand Command)> items) =>
        string.Join(", ", items.Select(item => item.Part.GetType().Name + "." + item.Name));

    private static bool IsEditorType(Type type) =>
        type.Namespace?.StartsWith("PaperRoute.ViewModels", StringComparison.Ordinal) == true &&
        !typeof(IManuscriptSection).IsAssignableFrom(type) &&
        (type.GetProperty("CancelCommand") is not null || type.GetProperty("CloseCommand") is not null);

    // The property that holds the editor: of its owner, or, for a chooser
    // or a panel that is its own owner, of the section that has it.
    private static string Name(ManuscriptEditorViewModel frame, PageEditor editor)
    {
        if (editor.Property != "IsOpen")
        {
            return editor.Owner.GetType().Name + "." + editor.Property;
        }

        return frame.Sections.SelectMany(section => section.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.PropertyType == editor.Owner.GetType() && ReferenceEquals(property.GetValue(section), editor.Owner))
                .Select(property => section.GetType().Name + "." + property.Name))
            .Single();
    }

    private static string TabOf(ManuscriptEditorViewModel frame, PageEditor editor)
    {
        string holder = Name(frame, editor);
        string key = holder.StartsWith("Authors", StringComparison.Ordinal) ? AuthorsSection.SectionKey
            : holder.StartsWith("Versions", StringComparison.Ordinal) ? VersionsSection.SectionKey
            : holder.StartsWith("Readiness", StringComparison.Ordinal) || holder.StartsWith("Packets", StringComparison.Ordinal) ? ReadinessSection.SectionKey
            : holder.StartsWith("Submissions", StringComparison.Ordinal) || holder.StartsWith("Decisions", StringComparison.Ordinal) ||
              holder.StartsWith("ReviewerResponses", StringComparison.Ordinal) || holder.StartsWith("Correspondence", StringComparison.Ordinal) ? SubmissionsSection.SectionKey
            : OverviewSection.SectionKey;
        return frame.Sections.Single(section => section.Key == key).Title;
    }

    private static object? Held(PageEditor editor) =>
        editor.Property == "IsOpen" ? editor.IsOpen() ? editor.Owner : null
        : editor.Owner.GetType().GetProperty(editor.Property)!.GetValue(editor.Owner);

    // Every text and choice of the editor that a person can set, and of the
    // form open in it.
    private static string Typed(object editor)
    {
        IEnumerable<string> own = editor.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.SetMethod is { IsPublic: true } && property.GetIndexParameters().Length == 0 && !property.Name.EndsWith("Problem", StringComparison.Ordinal) && property.Name != "Message")
            .Where(property => property.PropertyType == typeof(string) || property.PropertyType == typeof(bool) || property.PropertyType == typeof(DateTime?))
            .Select(property => property.Name + "=" + property.GetValue(editor));
        return string.Join("|", editor is AuthorEditor { NewPerson: { } person } ? own.Append(Typed(person)) : own);
    }
}
