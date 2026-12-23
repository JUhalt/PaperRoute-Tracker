using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness;

// Build 13 (#428), the readiness half, with no window: the Readiness &
// Packets section of the manuscript page as the shell makes it (the
// catalog's row over the shell's services, shown through the navigator),
// over a library in memory that saves through the store in memory
// (AuthorsTestSession). The tab's and the window's words as today's forms
// write them, a profile made from a journal's checklist template and the
// rules of making one twice and of Add New Template Requirements, every
// status, the notes kept and cancelled, each line a message box said, Delete
// Profile and its question, Open Submission Portal, the page's Save and
// Discard, the editors that wait for each other, and the read-only and busy
// rules. The page's questions are answered by the test (ReadinessInteractions).
[TestClass]
public sealed class ReadinessSectionTests : StorageCheckedTests
{
    private static readonly Guid PaperId = Guid.Parse("c3c00000-0000-4000-8000-000000000001");
    private static readonly Guid JournalId = Guid.Parse("c3c00000-0000-4000-8000-000000000011");
    private static readonly Guid OtherJournalId = Guid.Parse("c3c00000-0000-4000-8000-000000000012");
    private static readonly Guid CoverId = Guid.Parse("c3c00000-0000-4000-8000-000000000021");
    private static readonly Guid WordsId = Guid.Parse("c3c00000-0000-4000-8000-000000000022");
    private static readonly Guid DataId = Guid.Parse("c3c00000-0000-4000-8000-000000000023");
    private static readonly Guid FiguresId = Guid.Parse("c3c00000-0000-4000-8000-000000000024");

    private const string Portal = "https://submit.example.org/tests";

    private static readonly string Blank = Environment.NewLine + Environment.NewLine;

    // The section is the fifth tab, between Submissions and Route, with
    // today's tab name, and with no profile it says what today's tab and
    // window say (EditManuscriptForm.Readiness.vb RefreshReadinessSummary;
    // ManuscriptReadinessForm.vb RefreshItems).
    [TestMethod]
    public async Task TheSectionIsTheFifthTabAndStartsWithTodaysWords()
    {
        Page page = await Page.Open(Paper(), LibraryOf(Journal()));

        CollectionAssert.AreEqual(
            new[] { "Overview", "Authors", "Versions", "Submissions", "Readiness", "Route" },
            page.Frame.Sections.Select(section => section.Key).ToArray());
        Assert.AreEqual("Readiness & Packets", page.Section.Title);
        Assert.AreEqual("Submission Readiness", page.Section.CardTitle);
        Assert.AreEqual(
            "No readiness checklist yet. Start one from the target journal in Submission Readiness." + Environment.NewLine + "No submission packets yet.",
            page.Section.TabSummary);
        Assert.IsEmpty(page.Section.Profiles);
        Assert.IsFalse(page.Section.HasProfile);
        Assert.AreEqual("No readiness profile yet. Choose New from Journal to begin.", page.Section.SummaryText);
        Assert.AreEqual("Readiness profiles are journal-specific snapshots. They do not create submission records.", page.Section.DetailsText);
        Assert.IsEmpty(page.Section.Rows);
        Assert.IsTrue(page.Section.NewFromJournalCommand.CanExecute(null));
        Assert.IsFalse(page.Section.AddTemplateRequirementsCommand.CanExecute(null));
        Assert.IsFalse(page.Section.DeleteProfileCommand.CanExecute(null));
        Assert.IsFalse(page.Section.OpenPortalCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkCompleteCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkNotApplicableCommand.CanExecute(null));
        Assert.IsFalse(page.Section.ResetCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null));
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Each word of the section that today's forms write is in their source,
    // read from the repository, as a whole string.
    [TestMethod]
    public void TheSectionsWordsAreTodaysForms()
    {
        string forms = Path.Combine(ReleaseMatrix.RepositoryRoot(), "ManuscriptPipeline", "Forms");
        string source = string.Concat(
            new[] { "ManuscriptReadinessForm.vb", "ManuscriptReadinessForm.Workflow.vb", "ReadinessItemNotesForm.vb", "EditManuscriptForm.Readiness.vb", "EditManuscriptForm.vb" }
                .Select(name => File.ReadAllText(Path.Combine(forms, name))));
        string[] words =
        [
            ReadinessTexts.TabTitle, ReadinessTexts.CardTitle, ReadinessTexts.ProfileLabel, ReadinessTexts.NewFromJournal,
            ReadinessTexts.AddTemplateRequirements, ReadinessTexts.DeleteProfile, ReadinessTexts.OpenPortal, ReadinessTexts.OpenPortalName,
            ReadinessTexts.UnnamedJournal, ReadinessTexts.CurrentTargetMark, ReadinessTexts.NoProfileSummary, ReadinessTexts.NoProfileDetail,
            ReadinessTexts.NoRequirements, ReadinessTexts.ListName, ReadinessTexts.DetailsName, ReadinessTexts.CompleteMark,
            ReadinessTexts.NotApplicableMark, ReadinessTexts.UnresolvedMark, ReadinessTexts.Required, ReadinessTexts.Optional,
            ReadinessTexts.GeneralCategory, ReadinessTexts.AiSuggestionMark, ReadinessTexts.AiFoundNote, ReadinessTexts.NoInstructions,
            ReadinessTexts.NoNotes, ReadinessTexts.NotesPrefix, ReadinessTexts.MarkComplete, ReadinessTexts.NotApplicable,
            ReadinessTexts.Reset, ReadinessTexts.Notes, ReadinessTexts.NotesHeading, ReadinessTexts.InstructionsName,
            ReadinessTexts.NotesName, ReadinessTexts.NotesPrompt, ReadinessTexts.SaveNotes, ReadinessTexts.Cancel,
            ReadinessTexts.ProfileExists, ReadinessTexts.NotLinked, ReadinessTexts.JournalGone, ReadinessTexts.NothingNew,
            ReadinessTexts.DeleteCaption, ReadinessTexts.PortalNotOpened,
        ];

        string[] missing = [.. words.Where(word => !source.Contains("\"" + word + "\"", StringComparison.Ordinal))];

        Assert.IsEmpty(missing, "Not written so in today's forms: " + string.Join(" | ", missing));
        Assert.Contains("\"Journal-specific checklists and the exact files you prepare for each submission. \"", source);
        StringAssert.StartsWith(ReadinessTexts.TabDescription, "Journal-specific checklists and the exact files you prepare for each submission. ");
        Assert.Contains("\"Track journal-specific requirements for this manuscript. Readiness is advisory: \"", source);
        StringAssert.StartsWith(ReadinessTexts.Intro, "Track journal-specific requirements for this manuscript. Readiness is advisory: ");
    }

    // New from Journal... (NewProfile): the journal chosen in the Journal
    // Library chooser gives its checklist template as the profile's
    // requirements, each unresolved, in the template's order; the profile is
    // selected, with its first requirement.
    [TestMethod]
    public async Task NewFromJournalMakesAProfileFromTheJournalsTemplate()
    {
        Page page = await Page.Open(Paper(), LibraryOf(Journal(), Other()));

        Choose(page, JournalId);

        ManuscriptReadiness profile = page.Working.ReadinessProfiles.Single();
        Assert.AreEqual(JournalId, profile.JournalId);
        Assert.AreEqual("Journal of Tests", profile.JournalName);
        CollectionAssert.AreEqual(new Guid?[] { CoverId, WordsId, DataId }, profile.Items.Select(item => item.TemplateItemId).ToArray());
        Assert.AreEqual("Journal of Tests  •  Current target", page.Section.Profiles.Single().Text);
        Assert.AreSame(page.Section.Profiles[0], page.Section.SelectedProfile);
        CollectionAssert.AreEqual(
            new[]
            {
                "○  Required  •  General  —  Cover letter",
                "○  Required  •  Format  —  Word count",
                "○  Optional  •  General  —  Data statement",
            },
            page.Section.Rows.Select(row => row.Text).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                "Unresolved, Required, General, Cover letter",
                "Unresolved, Required, Format, Word count",
                "Unresolved, Optional, General, Data statement",
            },
            page.Section.Rows.Select(row => row.AutomationName).ToArray());
        Assert.AreSame(page.Section.Rows[0], page.Section.SelectedRow);
        Assert.AreEqual("Required: 0/2 resolved (0 complete, 0 N/A)   •   Optional: 0/1 resolved   •   Needs attention", page.Section.SummaryText);
        Assert.AreEqual("Cover letter" + Blank + "No additional instructions." + Blank + "No manuscript-specific notes.", page.Section.DetailsText);
        Assert.AreEqual("1 readiness checklist." + Environment.NewLine + "No submission packets yet.", page.Section.TabSummary);
        Assert.AreEqual(string.Empty, page.Section.Message);
        Assert.IsTrue(page.Frame.HasUnsavedWork, "The new profile waits for the page's Save.");
        Assert.AreEqual(0, page.Store.Saves);

        page.Section.SelectedRow = page.Section.Rows[1];

        Assert.AreEqual("Word count" + Blank + "Under 5,000 words." + Blank + "No manuscript-specific notes.", page.Section.DetailsText);
    }

    // NewProfile: a journal that has a profile keeps it, is selected, and
    // the section says what today's message box said. The profiles are
    // listed with the target journal's first, then by name.
    [TestMethod]
    public async Task ChoosingAJournalThatHasAProfileSelectsItAndSaysSo()
    {
        Page page = await Page.Open(Paper(), LibraryOf(Journal(), Other()));
        Choose(page, JournalId);
        page.Section.MarkCompleteCommand.Execute(null);

        Choose(page, OtherJournalId);

        CollectionAssert.AreEqual(new[] { "Journal of Tests  •  Current target", "Annals of Checks" }, page.Section.Profiles.Select(row => row.Text).ToArray());
        Assert.AreEqual("Annals of Checks", page.Section.SelectedProfile?.Text);
        Assert.IsEmpty(page.Section.Rows);
        Assert.AreEqual("This journal profile currently has no checklist requirements.", page.Section.DetailsText);
        Assert.AreEqual("Required: 0/0 resolved (0 complete, 0 N/A)   •   Optional: 0/0 resolved   •   Required items resolved", page.Section.SummaryText);
        Assert.AreEqual(string.Empty, page.Section.Message);
        Assert.IsFalse(page.Section.MarkCompleteCommand.CanExecute(null), "Mark Complete is on with no requirement.");
        Assert.AreEqual("2 readiness checklists." + Environment.NewLine + "No submission packets yet.", page.Section.TabSummary);

        Choose(page, JournalId);

        Assert.HasCount(2, page.Working.ReadinessProfiles, "A second profile was made for the journal.");
        Assert.AreEqual("Journal of Tests  •  Current target", page.Section.SelectedProfile?.Text);
        Assert.AreEqual(
            "A readiness profile for this journal already exists. PaperRoute selected the existing profile instead of creating a duplicate.",
            page.Section.Message);
        Assert.IsTrue(page.Section.HasNotice);
        Assert.IsFalse(page.Section.HasFailure);
        Assert.AreEqual(ReadinessItemStatus.Complete, page.Section.Rows[0].Status, "The profile kept lost a status.");

        page.Section.SelectedProfile = page.Section.Profiles[1];

        Assert.AreEqual(string.Empty, page.Section.Message, "Selecting another profile kept the line.");
        Assert.IsEmpty(page.Section.Rows);
    }

    // Add New Template Requirements (RefreshFromTemplate): only what the
    // journal's template gained joins; a requirement answered keeps its
    // status, its notes and its own words, and nothing is added twice.
    [TestMethod]
    public async Task AddNewTemplateRequirementsKeepsWhatWasAnswered()
    {
        JournalRecord before = Journal();
        before.ReadinessChecklistTemplate.RemoveAt(2);
        Manuscript paper = Paper();
        ManuscriptReadiness made = SubmissionReadinessService.CreateProfileFromJournal(paper, before);
        SubmissionReadinessService.SetStatus(made.Items[0], ReadinessItemStatus.Complete);
        SubmissionReadinessService.SetItemNotes(made.Items[0], "Signed by all authors.");
        SubmissionReadinessService.SetStatus(made.Items[1], ReadinessItemStatus.NotApplicable);
        JournalRecord now = Journal();
        now.ReadinessChecklistTemplate[0].Title = "Cover letter, signed";
        now.ReadinessChecklistTemplate.Add(new JournalChecklistTemplateItem { Id = FiguresId, Title = "Figures as separate files", SortOrder = 4 });
        Page page = await Page.Open(paper, LibraryOf(now));

        Assert.AreEqual(ReadinessTexts.TemplateRefreshHelp, page.Section.TemplateRefreshHint);
        page.Section.AddTemplateRequirementsCommand.Execute(null);

        Assert.AreEqual("2 new requirements were added from the journal template. Existing readiness items were not rewritten.", page.Section.Message);
        Assert.IsTrue(page.Section.HasNotice);
        CollectionAssert.AreEqual(
            new[]
            {
                "✓  Required  •  General  —  Cover letter",
                "N/A  Required  •  Format  —  Word count",
                "○  Optional  •  General  —  Data statement",
                "○  Required  •  General  —  Figures as separate files",
            },
            page.Section.Rows.Select(row => row.Text).ToArray());
        ReadinessItemState cover = page.Working.ReadinessProfiles.Single().Items[0];
        Assert.AreEqual("Signed by all authors.", cover.UserNotes);
        Assert.IsNotNull(cover.CompletedAtUtc);
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        page.Section.AddTemplateRequirementsCommand.Execute(null);

        Assert.AreEqual("No new requirements were found. Existing snapshot text and statuses were left unchanged.", page.Section.Message);
        Assert.HasCount(4, page.Section.Rows);
    }

    // One requirement added reads "1 new requirement was added".
    [TestMethod]
    public async Task OneNewTemplateRequirementIsCountedInTheSingular()
    {
        JournalRecord before = Journal();
        before.ReadinessChecklistTemplate.RemoveAt(2);
        Manuscript paper = Paper();
        SubmissionReadinessService.CreateProfileFromJournal(paper, before);
        Page page = await Page.Open(paper, LibraryOf(Journal()));

        page.Section.AddTemplateRequirementsCommand.Execute(null);

        Assert.AreEqual("1 new requirement was added from the journal template. Existing readiness items were not rewritten.", page.Section.Message);
        Assert.HasCount(3, page.Section.Rows);
    }

    // RefreshFromTemplate's two refusals, as lines: a profile with no
    // journal link, and one whose journal left the Journal Library. Nothing
    // changes.
    [TestMethod]
    public async Task AProfileWithoutItsJournalSaysWhyItCannotBeChecked()
    {
        Manuscript unlinked = Paper();
        unlinked.ReadinessProfiles.Add(new ManuscriptReadiness { JournalId = null, JournalName = "An Older Journal" });
        Page first = await Page.Open(unlinked, LibraryOf(Journal()));

        first.Section.AddTemplateRequirementsCommand.Execute(null);

        Assert.AreEqual(
            "This readiness snapshot is no longer linked to a reusable journal, so PaperRoute cannot check it for newly added requirements.",
            first.Section.Message);
        Assert.AreEqual("An Older Journal", first.Section.Profiles.Single().Text);
        Assert.IsFalse(first.Frame.HasUnsavedWork);
        Assert.IsFalse(first.Section.OpenPortalCommand.CanExecute(null), "Open Submission Portal is on with no journal.");

        Manuscript gone = Paper();
        gone.ReadinessProfiles.Add(new ManuscriptReadiness { JournalId = OtherJournalId, JournalName = "  " });
        Page second = await Page.Open(gone, LibraryOf(Journal()));

        second.Section.AddTemplateRequirementsCommand.Execute(null);

        Assert.AreEqual(
            "The reusable journal record is no longer available. The existing readiness snapshot remains valid, but it cannot be refreshed from the template.",
            second.Section.Message);
        Assert.AreEqual("(Unnamed journal)", second.Section.Profiles.Single().Text);
        Assert.IsFalse(second.Frame.HasUnsavedWork);
    }

    // Mark Complete, Not Applicable and Reset (SetSelectedStatus): every
    // status the core has, each shown in the row, the summary and the
    // row's spoken name; the requirement stays selected.
    [TestMethod]
    public async Task EachStatusIsSetAndShown()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal()));
        Guid first = page.Section.Rows[0].Id;

        page.Section.MarkCompleteCommand.Execute(null);

        ReadinessItemState cover = page.Working.ReadinessProfiles.Single().Items[0];
        Assert.AreEqual(ReadinessItemStatus.Complete, cover.Status);
        Assert.IsNotNull(cover.CompletedAtUtc);
        Assert.AreEqual("✓  Required  •  General  —  Cover letter", page.Section.Rows[0].Text);
        Assert.AreEqual("Complete, Required, General, Cover letter", page.Section.Rows[0].AutomationName);
        Assert.AreEqual(first, page.Section.SelectedRow?.Id, "The requirement did not stay selected.");
        Assert.AreEqual("Required: 1/2 resolved (1 complete, 0 N/A)   •   Optional: 0/1 resolved   •   Needs attention", page.Section.SummaryText);

        page.Section.SelectedRow = page.Section.Rows[1];
        Assert.AreEqual(ReadinessTexts.NotApplicableHelp, page.Section.NotApplicableHint);
        page.Section.MarkNotApplicableCommand.Execute(null);

        Assert.AreEqual(ReadinessItemStatus.NotApplicable, page.Working.ReadinessProfiles.Single().Items[1].Status);
        Assert.AreEqual("N/A  Required  •  Format  —  Word count", page.Section.Rows[1].Text);
        Assert.AreEqual("Not applicable, Required, Format, Word count", page.Section.Rows[1].AutomationName);
        Assert.AreEqual("Required: 2/2 resolved (1 complete, 1 N/A)   •   Optional: 0/1 resolved   •   Required items resolved", page.Section.SummaryText);

        page.Section.SelectedRow = page.Section.Rows[2];
        page.Section.MarkCompleteCommand.Execute(null);

        Assert.AreEqual("✓  Optional  •  General  —  Data statement", page.Section.Rows[2].Text);
        Assert.AreEqual("Required: 2/2 resolved (1 complete, 1 N/A)   •   Optional: 1/1 resolved   •   Required items resolved", page.Section.SummaryText);

        page.Section.SelectedRow = page.Section.Rows[0];
        page.Section.ResetCommand.Execute(null);

        cover = page.Working.ReadinessProfiles.Single().Items[0];
        Assert.AreEqual(ReadinessItemStatus.Unresolved, cover.Status);
        Assert.IsNull(cover.CompletedAtUtc);
        Assert.AreEqual("○  Required  •  General  —  Cover letter", page.Section.Rows[0].Text);
        Assert.AreEqual("Unresolved, Required, General, Cover letter", page.Section.Rows[0].AutomationName);
        CollectionAssert.AreEquivalent(
            Enum.GetValues<ReadinessItemStatus>(),
            new[] { ReadinessItemStatus.Complete, ReadinessItemStatus.NotApplicable, ReadinessItemStatus.Unresolved },
            "The core has a status the section has no button for.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual(0, page.Store.Saves, "A status was written before the page's Save.");
    }

    // The summary is the core's (SubmissionReadinessService.GetSummary) in
    // today's words (FormatSummary), on the example library: a profile made
    // there from the example's journal with a checklist template.
    [TestMethod]
    public async Task TheSummaryIsTheCoresOnTheExampleLibrary()
    {
        (List<Manuscript> manuscripts, AuthorLibraryData library) = ExampleLibraryService.Create(Papers.Today);
        JournalRecord journal = library.Journals.Single(item => item.ReadinessChecklistTemplate.Count > 0);
        Manuscript paper = manuscripts.First(item => item.Location == ManuscriptLocation.Pipeline);
        Assert.IsEmpty(manuscripts.SelectMany(item => item.ReadinessProfiles), "The example has a readiness profile; read its summary too.");
        Page page = await Page.Open(manuscripts, paper, library);

        Choose(page, journal.Id);
        page.Section.MarkCompleteCommand.Execute(null);
        page.Section.SelectedRow = page.Section.Rows[^1];
        page.Section.MarkNotApplicableCommand.Execute(null);

        ManuscriptReadiness profile = page.Working.ReadinessProfiles.Single();
        ReadinessSummary summary = SubmissionReadinessService.GetSummary(profile);
        Assert.HasCount(journal.ReadinessChecklistTemplate.Count, page.Section.Rows);
        CollectionAssert.AreEqual(
            journal.ReadinessChecklistTemplate.OrderBy(item => item.SortOrder).Select(item => item.Title).ToArray(),
            profile.Items.Select(item => item.Title).ToArray());
        Assert.AreEqual((3, 2, 1, 1, 1), (summary.RequiredTotal, summary.RequiredResolved, summary.RequiredComplete, summary.RequiredNotApplicable, summary.RequiredUnresolved));
        Assert.AreEqual(ReadinessTexts.Summary(summary, includesSuggestions: false), page.Section.SummaryText);
        Assert.AreEqual("Required: 2/3 resolved (1 complete, 1 N/A)   •   Optional: 0/0 resolved   •   Needs attention", page.Section.SummaryText);
    }

    // A requirement that began as an AI suggestion is marked in its row, and
    // the summary and the details say so (AiFoundNote, DescribeRequirement).
    [TestMethod]
    public async Task ARequirementFoundByTheAssistantIsMarked()
    {
        Manuscript paper = PaperWithProfile();
        paper.ReadinessProfiles[0].Items[1].Suggestion = new AssistantSuggestion();
        Page page = await Page.Open(paper, LibraryOf(Journal()));

        Assert.AreEqual("○  Required  •  Format  —  Word count  •  AI suggestion", page.Section.Rows[1].Text);
        Assert.AreEqual("Unresolved, Required, Format, Word count, AI suggestion", page.Section.Rows[1].AutomationName);
        StringAssert.EndsWith(
            page.Section.SummaryText,
            Environment.NewLine + "Includes requirements found by the AI assistant. It can miss some, so check the journal's instructions.");

        page.Section.SelectedRow = page.Section.Rows[1];

        StringAssert.Contains(page.Section.DetailsText, Blank + "Began as an AI suggestion from the journal's author instructions");
        StringAssert.StartsWith(page.Section.DetailsText, "Word count" + Blank + "Under 5,000 words." + Blank);
        StringAssert.EndsWith(page.Section.DetailsText, Blank + "No manuscript-specific notes.");
    }

    // Notes... opens the notes in place of the details box (today's
    // Readiness Notes window): the requirement and its instructions, the
    // notes, Save Notes and Cancel. While it is open the section's other
    // commands are off, as the window was modal. Save Notes keeps the notes
    // trimmed, and they wait for the page's Save.
    [TestMethod]
    public async Task NotesAreWrittenInPlaceAndKept()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal()));
        page.Section.SelectedRow = page.Section.Rows[1];

        page.Section.EditNotesCommand.Execute(null);

        ReadinessNotesEditor editor = page.Section.Editor ?? throw new AssertFailedException("Notes... did not open the notes.");
        Assert.IsTrue(page.Section.IsEditing);
        Assert.IsFalse(page.Section.IsShowingDetails, "The details box stayed beside the notes.");
        Assert.IsTrue(page.Frame.IsReadinessEditing);
        Assert.AreEqual(ReadinessSection.NotesBoxId, page.Focus[^1]);
        Assert.AreEqual("Readiness Notes", editor.Heading);
        Assert.AreEqual("Word count" + Environment.NewLine + "Under 5,000 words.", editor.Instructions);
        Assert.AreEqual(string.Empty, editor.Notes);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An open editor with nothing typed is unsaved work.");
        Assert.IsFalse(page.Section.NewFromJournalCommand.CanExecute(null));
        Assert.IsFalse(page.Section.AddTemplateRequirementsCommand.CanExecute(null));
        Assert.IsFalse(page.Section.DeleteProfileCommand.CanExecute(null));
        Assert.IsFalse(page.Section.OpenPortalCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkCompleteCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkNotApplicableCommand.CanExecute(null));
        Assert.IsFalse(page.Section.ResetCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null));

        editor.Notes = "  The count is 4,812 words.  ";

        Assert.IsTrue(editor.HasChanges);
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Typed notes are not unsaved work.");
        Assert.AreEqual(string.Empty, page.Working.ReadinessProfiles.Single().Items[1].UserNotes, "The notes joined the record before Save Notes.");

        editor.SaveCommand.Execute(null);

        Assert.IsNull(page.Section.Editor);
        Assert.IsTrue(page.Section.IsShowingDetails);
        Assert.IsFalse(page.Frame.IsReadinessEditing);
        Assert.AreEqual(ReadinessSection.NotesButtonId, page.Focus[^1]);
        Assert.AreEqual("The count is 4,812 words.", page.Working.ReadinessProfiles.Single().Items[1].UserNotes);
        Assert.AreEqual("Word count" + Blank + "Under 5,000 words." + Blank + "Notes: The count is 4,812 words.", page.Section.DetailsText);
        Assert.AreSame(page.Section.Rows[1], page.Section.SelectedRow);
        Assert.IsTrue(page.Section.EditNotesCommand.CanExecute(null));
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.AreEqual(0, page.Store.Saves, "The notes were written before the page's Save.");

        page.Section.EditNotesCommand.Execute(null);

        Assert.AreEqual("The count is 4,812 words.", page.Section.Editor?.Notes, "The notes kept are not the notes edited.");
    }

    // A requirement with no instructions shows today's prompt in their place
    // (ReadinessItemNotesForm.vb); Cancel closes the notes and nothing changes.
    [TestMethod]
    public async Task CancelLeavesTheNotesAsTheyWere()
    {
        Manuscript paper = PaperWithProfile();
        SubmissionReadinessService.SetItemNotes(paper.ReadinessProfiles[0].Items[0], "Sent with the first draft.");
        Page page = await Page.Open(paper, LibraryOf(Journal()));

        page.Section.EditNotesCommand.Execute(null);
        ReadinessNotesEditor editor = page.Section.Editor ?? throw new AssertFailedException("Notes... did not open the notes.");

        Assert.AreEqual("Cover letter" + Environment.NewLine + "Add manuscript-specific notes for this requirement.", editor.Instructions);
        Assert.AreEqual("Sent with the first draft.", editor.Notes);

        editor.Notes = "Never kept.";
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        editor.CancelCommand.Execute(null);

        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual(ReadinessSection.NotesButtonId, page.Focus[^1]);
        Assert.AreEqual("Sent with the first draft.", page.Working.ReadinessProfiles.Single().Items[0].UserNotes);
        Assert.AreEqual("Cover letter" + Blank + "No additional instructions." + Blank + "Notes: Sent with the first draft.", page.Section.DetailsText);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Cancel left something unsaved.");
    }

    // Delete Profile (DeleteProfile) asks first, in today's words; No keeps
    // the profile, Yes removes it from the working copy. The keyboard goes
    // back to the button after No, to the profile list while a profile is
    // left, and to New from Journal... when none is.
    [TestMethod]
    public async Task DeleteProfileAsksFirst()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal(), Other()));

        await page.Section.DeleteProfileCommand.ExecuteAsync(null);

        Assert.AreEqual(
            "Delete the readiness profile for 'Journal of Tests'?" + Blank +
            "This removes the manuscript-specific checklist snapshot. It does not change the manuscript stage or delete the reusable journal template.",
            page.Questions.Questions.Single());
        Assert.HasCount(1, page.Working.ReadinessProfiles, "No removed the profile.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(ReadinessSection.DeleteProfileId, page.Focus[^1]);

        page.Questions.DeleteAnswer = true;
        Choose(page, OtherJournalId);
        await page.Section.DeleteProfileCommand.ExecuteAsync(null);

        Assert.AreEqual(JournalId, page.Working.ReadinessProfiles.Single().JournalId, "Yes did not remove the profile selected.");
        Assert.AreEqual("Journal of Tests  •  Current target", page.Section.SelectedProfile?.Text);
        Assert.AreEqual(ReadinessSection.ProfileBoxId, page.Focus[^1]);

        await page.Section.DeleteProfileCommand.ExecuteAsync(null);

        Assert.HasCount(3, page.Questions.Questions);
        Assert.AreEqual(ReadinessSection.NewFromJournalId, page.Focus[^1]);
        Assert.IsEmpty(page.Working.ReadinessProfiles);
        Assert.IsEmpty(page.Section.Profiles);
        Assert.IsNull(page.Section.SelectedProfile);
        Assert.IsEmpty(page.Section.Rows);
        Assert.AreEqual("No readiness profile yet. Choose New from Journal to begin.", page.Section.SummaryText);
        Assert.AreEqual(string.Empty, page.Section.Message);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.IsFalse(page.Section.DeleteProfileCommand.CanExecute(null));
    }

    // A profile a Submission Packet uses stays, and the section says why in
    // the core's words (SubmissionReadinessService.RemoveProfile), as today's
    // message box did.
    [TestMethod]
    public async Task AProfileAPacketUsesIsNotDeleted()
    {
        Manuscript paper = PaperWithProfile();
        paper.SubmissionPackets.Add(new SubmissionPacket { ReadinessProfileId = paper.ReadinessProfiles[0].Id, JournalName = "Journal of Tests" });
        Page page = await Page.Open(paper, LibraryOf(Journal()));
        page.Questions.DeleteAnswer = true;

        await page.Section.DeleteProfileCommand.ExecuteAsync(null);

        Assert.HasCount(1, page.Questions.Questions);
        Assert.HasCount(1, page.Working.ReadinessProfiles);
        Assert.AreEqual("This readiness profile is linked to a Submission Packet and cannot be removed.", page.Section.Message);
        Assert.IsTrue(page.Section.HasFailure);
        Assert.IsFalse(page.Section.HasNotice);
        Assert.AreEqual(ReadinessSection.DeleteProfileId, page.Focus[^1]);
        Assert.AreEqual("1 readiness checklist." + Environment.NewLine + "1 packet, 0 linked to a recorded submission.", page.Section.TabSummary);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Open Submission Portal (OpenReadinessPortal): the profile's journal's
    // portal goes to the page's launcher; a launcher that fails gives
    // today's line; a journal with no portal has the button off.
    [TestMethod]
    public async Task OpenSubmissionPortalOpensTheJournalsPortal()
    {
        Manuscript paper = PaperWithProfile();
        SubmissionReadinessService.CreateProfileFromJournal(paper, Other());
        Page page = await Page.Open(paper, LibraryOf(Journal(), Other()));

        Assert.IsTrue(page.Section.OpenPortalCommand.CanExecute(null));
        await page.Section.OpenPortalCommand.ExecuteAsync(null);

        Assert.AreEqual(new Uri(Portal), page.Questions.Opened.Single());
        Assert.AreEqual(string.Empty, page.Section.Message);

        page.Questions.Opens = false;
        await page.Section.OpenPortalCommand.ExecuteAsync(null);

        Assert.HasCount(2, page.Questions.Opened);
        Assert.AreEqual("PaperRoute could not open the submission portal.", page.Section.Message);
        Assert.IsTrue(page.Section.HasFailure);

        page.Section.SelectedProfile = page.Section.Profiles.Single(row => row.Text == "Annals of Checks");

        Assert.IsFalse(page.Section.OpenPortalCommand.CanExecute(null), "Open Submission Portal is on for a journal with no portal.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "Opening the portal changed the record.");
    }

    // The page's Save writes the profile, its statuses and its notes, the
    // notes typed in an open editor too (as Save Notes keeps them), and the
    // editor closes; the selection stays.
    [TestMethod]
    public async Task ThePagesSaveWritesStatusesAndNotes()
    {
        Page page = await Page.Open(Paper(), LibraryOf(Journal()));
        Choose(page, JournalId);
        page.Section.MarkCompleteCommand.Execute(null);
        page.Section.SelectedRow = page.Section.Rows[2];
        page.Section.MarkNotApplicableCommand.Execute(null);
        page.Section.EditNotesCommand.Execute(null);
        page.Section.Editor!.Notes = " Not collected for this study. ";

        Assert.IsTrue(await page.Frame.SaveAsync(), "Save did not go on.");

        Assert.IsNull(page.Section.Editor, "Save left the notes open.");
        Assert.AreEqual(1, page.Store.Saves);
        ManuscriptReadiness saved = page.Saved.ReadinessProfiles.Single();
        Assert.AreEqual(JournalId, saved.JournalId);
        CollectionAssert.AreEqual(
            new[] { ReadinessItemStatus.Complete, ReadinessItemStatus.Unresolved, ReadinessItemStatus.NotApplicable },
            saved.Items.Select(item => item.Status).ToArray());
        Assert.AreEqual("Not collected for this study.", saved.Items[2].UserNotes);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual("Journal of Tests  •  Current target", page.Section.SelectedProfile?.Text);
        Assert.AreEqual("N/A  Optional  •  General  —  Data statement", page.Section.SelectedRow?.Text, "The requirement did not stay selected across the save.");
        StringAssert.EndsWith(page.Section.DetailsText, "Notes: Not collected for this study.");
    }

    // Save with the notes open and nothing typed closes them and writes
    // nothing of them.
    [TestMethod]
    public async Task ThePagesSaveClosesNotesWithNothingTyped()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal()));
        page.Section.MarkCompleteCommand.Execute(null);
        page.Section.EditNotesCommand.Execute(null);

        Assert.IsTrue(await page.Frame.SaveAsync(), "Save did not go on.");

        Assert.IsNull(page.Section.Editor);
        Assert.AreEqual(string.Empty, page.Saved.ReadinessProfiles.Single().Items[0].UserNotes);
        Assert.AreEqual(ReadinessItemStatus.Complete, page.Saved.ReadinessProfiles.Single().Items[0].Status);
    }

    // Discard drops the profile made, the statuses set and the notes typed,
    // and closes the notes: the record is the saved one again.
    [TestMethod]
    public async Task DiscardDropsWhatWasChanged()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal(), Other()));
        Choose(page, OtherJournalId);
        page.Section.SelectedProfile = page.Section.Profiles[0];
        page.Section.MarkCompleteCommand.Execute(null);
        page.Section.EditNotesCommand.Execute(null);
        page.Section.Editor!.Notes = "Dropped.";

        page.Frame.Discard();

        Assert.IsNull(page.Section.Editor);
        ManuscriptReadiness profile = page.Working.ReadinessProfiles.Single();
        Assert.AreEqual(ReadinessItemStatus.Unresolved, profile.Items[0].Status);
        Assert.AreEqual(string.Empty, profile.Items[0].UserNotes);
        Assert.AreEqual("Journal of Tests  •  Current target", page.Section.Profiles.Single().Text);
        Assert.AreEqual("○  Required  •  General  —  Cover letter", page.Section.Rows[0].Text);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(0, page.Store.Saves);
        Assert.IsTrue(page.Section.EditNotesCommand.CanExecute(null));
    }

    // A recovery draft takes the notes typed in an open editor, and the
    // page keeps the editor and its record as they are.
    [TestMethod]
    public async Task ARecoveryDraftTakesTheTypedNotes()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal()));
        page.Section.EditNotesCommand.Execute(null);
        page.Section.Editor!.Notes = "Typed before the power went.";

        RecoveryDraft draft = page.Frame.Copy.ToRecoveryDraft(PaperId, "test", DateTime.UtcNow, target => page.Section.ApplyPending(target, PendingUse.Draft));

        Assert.AreEqual("Typed before the power went.", draft.Manuscript.ReadinessProfiles.Single().Items[0].UserNotes);
        Assert.IsNotNull(page.Section.Editor, "A draft closed the notes.");
        Assert.AreEqual(string.Empty, page.Working.ReadinessProfiles.Single().Items[0].UserNotes, "A draft changed the page's record.");
    }

    // New from Journal... over an empty Journal Library opens the chooser at
    // its "Add a journal" form, where today's window sent the person to the
    // Journal Library. Text typed there stops the page's Save, as on the
    // Overview; Add makes the journal and its profile, and Save writes both.
    [TestMethod]
    public async Task AJournalTypedButNotAddedStopsSave()
    {
        Page page = await Page.Open(Papers.Paper("A Study of Tests"), new AuthorLibraryData());

        page.Section.NewFromJournalCommand.Execute(null);
        JournalChooserViewModel chooser = page.Section.Chooser;

        Assert.IsTrue(chooser.IsOpen && chooser.IsAdding, "The chooser did not open at its form.");
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null));

        chooser.NewName = "Quarterly of Typed Journals";

        Assert.IsTrue(page.Frame.HasUnsavedWork, "The typed form left nothing unsaved.");
        Assert.IsFalse(await page.Frame.SaveAsync(), "Save went on past the typed form.");
        Assert.AreEqual(0, page.Store.Saves);
        Assert.AreEqual(new FieldProblem(ReadinessTexts.JournalFormField, OverviewSection.JournalFormUnfinished), page.Frame.Problems.Single());
        Assert.AreEqual(OverviewSection.JournalFormUnfinished, chooser.NameProblem);
        Assert.AreSame(page.Section, page.Frame.SelectedSection);
        Assert.IsTrue(chooser.IsOpen && chooser.IsAdding, "Save closed the form.");

        chooser.AddCommand.Execute(null);

        Assert.IsFalse(chooser.IsOpen);
        Assert.AreEqual("Quarterly of Typed Journals", page.Section.Profiles.Single().Text);
        Assert.IsEmpty(page.Section.Rows);
        Assert.AreEqual("This journal profile currently has no checklist requirements.", page.Section.DetailsText);

        Assert.IsTrue(await page.Frame.SaveAsync(), "Save did not go on once the journal was added.");

        Assert.AreEqual("Quarterly of Typed Journals", page.Store.Deltas.Single().Journals.Single().Name);
        Assert.AreEqual(page.Store.Deltas.Single().Journals.Single().Id, page.Saved.ReadinessProfiles.Single().JournalId);
    }

    // Discard closes the chooser with what was typed in its form.
    [TestMethod]
    public async Task DiscardClosesTheChooser()
    {
        Page page = await Page.Open(Papers.Paper("A Study of Tests"), new AuthorLibraryData());
        page.Section.NewFromJournalCommand.Execute(null);
        page.Section.Chooser.NewName = "Never Added";

        page.Frame.Discard();

        Assert.IsFalse(page.Section.Chooser.IsOpen, "Discard left the chooser open.");
        Assert.AreEqual(string.Empty, page.Section.Chooser.NewName);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // One inline editor at a time: Notes... is off while an editor of the
    // Submissions section or the Overview's revision deadline editor is
    // open, and on again when it closes; and those editors wait for the
    // notes the same way, their buttons told when the notes open and close.
    [TestMethod]
    public async Task TheNotesWaitForTheOtherEditors()
    {
        Manuscript paper = Papers.Revision("A Study of Tests", 10);
        paper.Id = PaperId;
        SubmissionReadinessService.CreateProfileFromJournal(paper, Journal());
        Page page = await Page.Open(paper, LibraryOf(Journal()));
        SubmissionsSection submissions = page.Frame.Sections.OfType<SubmissionsSection>().Single();
        OverviewSection overview = page.Frame.Sections.OfType<OverviewSection>().Single();
        Assert.IsTrue(page.Section.EditNotesCommand.CanExecute(null));

        submissions.RecordCommand.Execute(null);

        Assert.IsFalse(submissions.IsListEnabled, "Record Submission opened no editor.");
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null), "Notes... is on beside the submission editor.");
        page.Section.EditNotesCommand.Execute(null);
        Assert.IsNull(page.Section.Editor);

        submissions.Editor!.CancelCommand.Execute(null);

        Assert.IsTrue(submissions.IsListEnabled);
        Assert.IsTrue(page.Section.EditNotesCommand.CanExecute(null));

        submissions.Correspondence.AddCommand.Execute(null);

        Assert.IsTrue(submissions.Correspondence.IsEditing, "Add Item opened no editor.");
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null), "Notes... is on beside the correspondence editor.");

        submissions.Correspondence.Editor!.CancelCommand.Execute(null);

        Assert.IsTrue(page.Section.EditNotesCommand.CanExecute(null));

        overview.RevisionDeadline.OpenCommand.Execute(null);

        Assert.IsTrue(overview.RevisionDeadline.IsEditing, "Set / Edit... opened no editor.");
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null), "Notes... is on beside the revision deadline editor.");

        overview.RevisionDeadline.Editor!.CancelCommand.Execute(null);

        Assert.IsFalse(overview.RevisionDeadline.IsEditing);
        Assert.IsFalse(page.Frame.IsReadinessEditing);

        // The other way round: every button that opens an editor there, with a decision selected.
        submissions.Decisions.SelectedRow = submissions.Decisions.Rows[0];
        (string Name, IRelayCommand Command)[] others =
        [
            ("Record Submission...", submissions.RecordCommand),
            ("Edit submission", submissions.EditCommand),
            ("Add decision", submissions.Decisions.AddCommand),
            ("Edit decision", submissions.Decisions.EditCommand),
            ("Add comment", submissions.Responses.AddCommand),
            ("Add correspondence", submissions.Correspondence.AddCommand),
            ("the revision deadline", overview.RevisionDeadline.OpenCommand),
            ("the shortlist", overview.Shortlist.AddCommand),
        ];
        string[] onBefore = [.. others.Where(other => other.Command.CanExecute(null)).Select(other => other.Name)];
        CollectionAssert.AreEqual(others.Select(other => other.Name).ToArray(), onBefore, "Only these are on with no editor open: " + string.Join(", ", onBefore));
        var told = new HashSet<string>();
        foreach ((string name, IRelayCommand command) in others)
        {
            command.CanExecuteChanged += (_, _) => told.Add(name);
        }

        page.Section.EditNotesCommand.Execute(null);

        Assert.IsNotNull(page.Section.Editor);
        Assert.IsTrue(page.Frame.IsReadinessEditing);
        string[] onBeside = [.. others.Where(other => other.Command.CanExecute(null)).Select(other => other.Name)];
        Assert.IsEmpty(onBeside, "On beside the notes: " + string.Join(", ", onBeside));
        Assert.HasCount(others.Length, told, "Told that the notes opened: " + string.Join(", ", told));
        submissions.RecordCommand.Execute(null);
        submissions.Decisions.AddCommand.Execute(null);
        overview.RevisionDeadline.OpenCommand.Execute(null);
        Assert.IsTrue(submissions.IsListEnabled, "An editor of the Submissions section opened beside the notes.");
        Assert.IsFalse(overview.RevisionDeadline.IsEditing, "The revision deadline editor opened beside the notes.");
        told.Clear();

        page.Section.Editor!.CancelCommand.Execute(null);

        Assert.IsFalse(page.Frame.IsReadinessEditing);
        CollectionAssert.AreEqual(onBefore, others.Where(other => other.Command.CanExecute(null)).Select(other => other.Name).ToArray(), "A button stayed off after the notes closed.");
        Assert.HasCount(others.Length, told, "Told that the notes closed: " + string.Join(", ", told));
    }

    // On a library that saves nothing, nothing that changes the record is
    // offered, and each control says why; Open Submission Portal, which
    // changes nothing, stays. A command run anyway changes nothing.
    [TestMethod]
    public async Task OnALibraryThatSavesNothingTheSectionIsOffAndSaysWhy()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal()), canSave: false);

        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Section.ReadOnlyLine);
        Assert.IsTrue(page.Section.HasReadOnlyLine);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Section.WhyNoWrite);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Section.TemplateRefreshHint);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Section.NotApplicableHint);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, page.Section.Chooser.WhyOff);
        Assert.IsFalse(page.Section.NewFromJournalCommand.CanExecute(null));
        Assert.IsFalse(page.Section.AddTemplateRequirementsCommand.CanExecute(null));
        Assert.IsFalse(page.Section.DeleteProfileCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkCompleteCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkNotApplicableCommand.CanExecute(null));
        Assert.IsFalse(page.Section.ResetCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null));
        Assert.IsTrue(page.Section.OpenPortalCommand.CanExecute(null));
        Assert.HasCount(3, page.Section.Rows, "The checklist is not shown on a read-only library.");
        StringAssert.StartsWith(page.Section.SummaryText, "Required: 0/2 resolved");

        page.Questions.DeleteAnswer = true;
        page.Section.NewFromJournalCommand.Execute(null);
        page.Section.AddTemplateRequirementsCommand.Execute(null);
        page.Section.MarkCompleteCommand.Execute(null);
        page.Section.MarkNotApplicableCommand.Execute(null);
        page.Section.ResetCommand.Execute(null);
        page.Section.EditNotesCommand.Execute(null);
        await page.Section.DeleteProfileCommand.ExecuteAsync(null);

        Assert.IsFalse(page.Section.Chooser.IsOpen);
        Assert.IsNull(page.Section.Editor);
        Assert.IsEmpty(page.Questions.Questions);
        Assert.AreEqual(ReadinessItemStatus.Unresolved, page.Working.ReadinessProfiles.Single().Items[0].Status);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual(0, page.Store.Writes);
    }

    // While library work runs the commands that change the record are off
    // and say why, Save Notes too, and all come back.
    [TestMethod]
    public async Task WhileLibraryWorkRunsTheCommandsAreOff()
    {
        Page page = await Page.Open(PaperWithProfile(), LibraryOf(Journal()));
        page.Section.EditNotesCommand.Execute(null);
        ReadinessNotesEditor editor = page.Section.Editor!;
        editor.Notes = "Waiting.";

        page.Session.SetWorking(true);

        Assert.IsTrue(page.Frame.IsInputBlocked);
        Assert.AreEqual(LibrarySaveReport.SavingText, page.Section.WhyNoWrite);
        Assert.AreEqual(LibrarySaveReport.SavingText, editor.WhyNoWrite);
        Assert.IsFalse(editor.SaveCommand.CanExecute(null));
        editor.SaveCommand.Execute(null);
        Assert.IsNotNull(page.Section.Editor, "Save Notes kept the notes while library work ran.");
        Assert.AreEqual(string.Empty, page.Working.ReadinessProfiles.Single().Items[0].UserNotes);

        page.Session.SetWorking(false);

        Assert.AreEqual(string.Empty, page.Section.WhyNoWrite);
        Assert.IsTrue(editor.SaveCommand.CanExecute(null));
        editor.SaveCommand.Execute(null);
        Assert.AreEqual("Waiting.", page.Working.ReadinessProfiles.Single().Items[0].UserNotes);

        page.Session.SetWorking(true);

        Assert.IsFalse(page.Section.NewFromJournalCommand.CanExecute(null));
        Assert.IsFalse(page.Section.AddTemplateRequirementsCommand.CanExecute(null));
        Assert.IsFalse(page.Section.DeleteProfileCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkCompleteCommand.CanExecute(null));
        Assert.IsFalse(page.Section.MarkNotApplicableCommand.CanExecute(null));
        Assert.IsFalse(page.Section.ResetCommand.CanExecute(null));
        Assert.IsFalse(page.Section.EditNotesCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, page.Section.NotApplicableHint);
        Assert.AreEqual(LibrarySaveReport.SavingText, page.Section.TemplateRefreshHint);
        page.Section.MarkCompleteCommand.Execute(null);
        Assert.AreEqual(ReadinessItemStatus.Unresolved, page.Working.ReadinessProfiles.Single().Items[0].Status, "A status was set while library work ran.");

        page.Session.SetWorking(false);

        Assert.IsTrue(page.Section.MarkCompleteCommand.CanExecute(null));
        Assert.IsTrue(page.Section.EditNotesCommand.CanExecute(null));
        Assert.AreEqual(ReadinessTexts.NotApplicableHelp, page.Section.NotApplicableHint);
        page.Section.MarkCompleteCommand.Execute(null);
        Assert.AreEqual(ReadinessItemStatus.Complete, page.Working.ReadinessProfiles.Single().Items[0].Status);
    }

    // OpenDeadline (Form1.Deadlines.vb:374-375, ShowReadinessAndPackets): a
    // preparation row of the Deadlines page opens the manuscript at its
    // Readiness & Packets section.
    [TestMethod]
    public async Task APreparationRowOfDeadlinesOpensTheSection()
    {
        Manuscript paper = PaperWithProfile();
        paper.SubmissionPackets.Add(new SubmissionPacket { ReadinessProfileId = paper.ReadinessProfiles[0].Id, JournalName = "Journal of Tests" });
        var session = new MemorySession([paper], Papers.Today);
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines)), "The navigator did not show the Deadlines page.");
        var deadlines = (DeadlinesViewModel)navigator.CurrentPage!;
        DeadlineRowViewModel row = deadlines.Rows.Single(item => item.Title == "Packet for Journal of Tests: 2 checklist items open");

        await row.Action(DeadlineActionKind.OpenReadiness).RunCommand.ExecuteAsync(null);

        var page = navigator.CurrentPage as ManuscriptEditorViewModel
            ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
        Assert.AreEqual(paper.Id, navigator.Current?.ManuscriptId);
        Assert.AreEqual(ManuscriptSectionKeys.Readiness, page.SelectedSection?.Key, "Open Readiness did not land on Readiness & Packets.");
        ReadinessSection section = page.Sections.OfType<ReadinessSection>().Single();
        StringAssert.StartsWith(section.SelectedProfile?.Text, "Journal of Tests");
        Assert.HasCount(3, section.Rows);
    }

    // The journal the tests' profiles come from: three requirements, the
    // second with instructions and a category, the third optional, and a
    // submission portal.
    private static JournalRecord Journal()
    {
        var journal = new JournalRecord { Id = JournalId, Name = "Journal of Tests", SubmissionPortalUrl = Portal };
        journal.ReadinessChecklistTemplate.Add(new JournalChecklistTemplateItem { Id = CoverId, Title = "Cover letter", SortOrder = 1 });
        journal.ReadinessChecklistTemplate.Add(new JournalChecklistTemplateItem { Id = WordsId, Title = "Word count", Description = "Under 5,000 words.", Category = "Format", SortOrder = 2 });
        journal.ReadinessChecklistTemplate.Add(new JournalChecklistTemplateItem { Id = DataId, Title = "Data statement", SortOrder = 3, IsRequired = false });
        return journal;
    }

    // A journal with no checklist template and no portal.
    private static JournalRecord Other() => new() { Id = OtherJournalId, Name = "Annals of Checks" };

    private static AuthorLibraryData LibraryOf(params JournalRecord[] journals)
    {
        var library = new AuthorLibraryData();
        library.Journals.AddRange(journals);
        return library;
    }

    // A Pipeline manuscript whose target is the tests' journal.
    private static Manuscript Paper()
    {
        Manuscript paper = Papers.Paper("A Study of Tests", journal: "Journal of Tests");
        paper.Id = PaperId;
        paper.TargetJournalId = JournalId;
        return paper;
    }

    // The same with a saved profile made from the tests' journal.
    private static Manuscript PaperWithProfile()
    {
        Manuscript paper = Paper();
        SubmissionReadinessService.CreateProfileFromJournal(paper, Journal());
        return paper;
    }

    // New from Journal..., and the journal chosen in the chooser.
    private static void Choose(Page page, Guid journalId)
    {
        page.Section.NewFromJournalCommand.Execute(null);
        JournalChooserViewModel chooser = page.Section.Chooser;
        Assert.IsTrue(chooser.IsOpen, "New from Journal... did not open the chooser.");
        chooser.SelectedMatch = chooser.Matches.Single(match => match.Id == journalId);
        chooser.ChooseCommand.Execute(null);
        Assert.IsFalse(chooser.IsOpen, "Choose left the chooser open.");
    }

    // The shell's manuscript page at the paper's Readiness & Packets
    // section, its questions answered by the test.
    private sealed class Page
    {
        private readonly Guid _paperId;

        private Page(AuthorsTestSession session, ManuscriptEditorViewModel frame, Guid paperId)
        {
            Session = session;
            Frame = frame;
            _paperId = paperId;
            Section = frame.Sections.OfType<ReadinessSection>().Single();
            Section.FocusRequested += (_, id) => Focus.Add(id);
            frame.PageInteractions = Questions;
        }

        public AuthorsTestSession Session { get; }

        public FakeManuscriptStore Store => Session.Store;

        public ManuscriptEditorViewModel Frame { get; }

        public ReadinessSection Section { get; }

        public ReadinessInteractions Questions { get; } = new();

        public List<string> Focus { get; } = [];

        public Manuscript Working => Frame.Copy.Working;

        public Manuscript Saved => Store.Find(_paperId) ?? throw new AssertFailedException("The store lost the manuscript.");

        public static Task<Page> Open(Manuscript paper, AuthorLibraryData library, bool canSave = true) =>
            Open([paper], paper, library, canSave);

        public static async Task<Page> Open(IEnumerable<Manuscript> manuscripts, Manuscript paper, AuthorLibraryData library, bool canSave = true)
        {
            var session = new AuthorsTestSession(manuscripts, library);
            session.Store.CanSave = canSave;
            var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
            Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey)), "The navigator did not show the manuscript page.");
            var frame = navigator.CurrentPage as ManuscriptEditorViewModel
                ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
            Assert.AreEqual(ReadinessSection.SectionKey, frame.SelectedSection?.Key, "The page did not open at Readiness & Packets.");
            return new Page(session, frame, paper.Id);
        }
    }
}
