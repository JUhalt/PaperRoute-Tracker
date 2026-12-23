using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness;

// Build 13 (#428), the readiness half, in the window: the Readiness &
// Packets section shown by the app's own shell over the example library,
// written to a folder of the test's own and read through the session
// (DiskLibrarySession). Its parts in Light and Dark, a profile begun from
// the example's journal with a checklist template, every status set by
// pointer and by keyboard, the notes written in place and kept with Enter
// and cancelled with Esc, the disk round trip of the page's Save, a library
// that cannot be saved (a snapshot), on which nothing is written, and the
// requirement rows at the window's smallest size. A save writes that folder
// only, under the assembly's storage guard.
[TestClass]
public sealed class ReadinessViewTests : StorageCheckedTests
{
    // The notes editor's parts, in today's order (ReadinessItemNotesForm.vb).
    private static readonly string[] NotesParts = ["NotesHeading", "NotesInstructions", "NotesBox", "CancelNotes", "SaveNotes"];

    // The buttons that need a profile or a requirement.
    private static readonly string[] ProfileButtons = ["AddTemplateRequirements", "DeleteProfile", "MarkComplete", "MarkNotApplicable", "ResetStatus", "EditNotes"];

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    private string ManagedDirectory => Path.Combine(_root, "library");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialReadinessView-" + Guid.NewGuid().ToString("N"));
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

    // The section's tab and its two cards with no profile yet, in both
    // themes; then New from Journal... opens the chooser, the journal chosen
    // gives its checklist, and Notes... turns the details box into the notes
    // editor, with every part of today's Readiness Notes window. Saved as a
    // picture for a person to look at.
    [TestMethod]
    [DataRow("Light", DisplayName = "TheExampleShowsItsReadinessInLight")]
    [DataRow("Dark", DisplayName = "TheExampleShowsItsReadinessInDark")]
    public void TheExampleShowsItsReadiness(string theme)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ReadinessSurfaces.Paper(session);
        ThemeVariant variant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        (Dictionary<string, string> said, string[] onAtFirst, bool chooser, JournalRecord journal, string profile, string[] rows, string[] names, string[] onWithProfile, string[] notesParts, bool detailsShown) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, variant);
            ReadinessSection section = Section(window);
            var texts = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["tab"] = AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty,
                ["description"] = window.Part<TextBlock>("TabDescription").Text ?? string.Empty,
                ["tab summary"] = window.Part<TextBlock>("TabSummary").Text ?? string.Empty,
                ["packets"] = window.Part<TextBlock>("PacketsEmpty").Text ?? string.Empty,
                ["intro"] = window.Part<TextBlock>("ReadinessIntro").Text ?? string.Empty,
                ["label"] = window.Part<TextBlock>("ProfileLabel").Text ?? string.Empty,
                ["summary"] = window.Part<TextBlock>("SummaryLine").Text ?? string.Empty,
                ["details"] = window.Part<SelectableTextBlock>("RequirementDetails").Text ?? string.Empty,
            };
            string[] first = [.. ProfileButtons.Append("NewFromJournal").Append("OpenPortal").Where(name => window.Part<Button>(name).IsEffectivelyEnabled)];

            Click(window, window.Part<Button>("NewFromJournal"));
            bool open = Shown(window, "ChooserHost");
            JournalRecord chosen = Choose(window, section);
            ListBox list = window.Part<ListBox>("RequirementList");
            string box = PageWindow.Shown(window.Part<ComboBox>("ProfileBox"));
            string[] lines = [.. Items(list).Select(item => item.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(line => line.Name == "RequirementLine")?.Text ?? string.Empty)];
            string[] spoken = [.. Items(list).Select(item => AutomationProperties.GetName(item) ?? string.Empty)];
            texts["summary with profile"] = window.Part<TextBlock>("SummaryLine").Text ?? string.Empty;
            texts["details with profile"] = window.Part<SelectableTextBlock>("RequirementDetails").Text ?? string.Empty;
            texts["tab summary with profile"] = window.Part<TextBlock>("TabSummary").Text ?? string.Empty;
            string[] second = [.. ProfileButtons.Where(name => window.Part<Button>(name).IsEffectivelyEnabled)];
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "page-manuscript-readiness-checklist-" + theme.ToLowerInvariant(), TestContext);

            Click(window, window.Part<Button>("EditNotes"));
            string[] parts = [.. NotesParts.Where(name => Shown(window, name))];
            bool details = window.Part<Border>("DetailsPane").IsEffectivelyVisible;
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "page-manuscript-readiness-notes-" + theme.ToLowerInvariant(), TestContext);
            return (texts, first, open, chosen, box, lines, spoken, second, parts, details);
        });

        Assert.AreEqual("Readiness & Packets", said["tab"]);
        Assert.AreEqual(ReadinessTexts.TabDescription, said["description"]);
        Assert.AreEqual("No readiness checklist yet. Start one from the target journal in Submission Readiness." + Environment.NewLine + "No submission packets yet.", said["tab summary"]);
        Assert.AreEqual(PacketTexts.NoPackets, said["packets"]);
        Assert.AreEqual(ReadinessTexts.Intro, said["intro"]);
        Assert.AreEqual("Journal profile:", said["label"]);
        Assert.AreEqual("No readiness profile yet. Choose New from Journal to begin.", said["summary"]);
        Assert.AreEqual("Readiness profiles are journal-specific snapshots. They do not create submission records.", said["details"]);
        CollectionAssert.AreEqual(new[] { "NewFromJournal" }, onAtFirst, "With no profile only New from Journal... is on.");
        Assert.IsTrue(chooser, "New from Journal... did not show the Journal Library chooser.");
        StringAssert.StartsWith(profile, journal.Name);
        string[] titles = [.. journal.ReadinessChecklistTemplate.OrderBy(item => item.SortOrder).Select(item => item.Title)];
        CollectionAssert.AreEqual(titles.Select(title => "○  Required  •  General  —  " + title).ToArray(), rows);
        CollectionAssert.AreEqual(titles.Select(title => "Unresolved, Required, General, " + title).ToArray(), names, "A row's item does not say its status in a word.");
        Assert.AreEqual("Required: 0/3 resolved (0 complete, 0 N/A)   •   Optional: 0/0 resolved   •   Needs attention", said["summary with profile"]);
        StringAssert.StartsWith(said["details with profile"], titles[0] + Environment.NewLine + Environment.NewLine + "No additional instructions.");
        StringAssert.StartsWith(said["tab summary with profile"], "1 readiness checklist.");
        CollectionAssert.AreEqual(ProfileButtons, onWithProfile, "A button is off with a profile and a requirement selected.");
        CollectionAssert.AreEqual(NotesParts, notesParts, "The notes editor lacks a part of today's window.");
        Assert.IsFalse(detailsShown, "The details stayed beside the notes editor.");
    }

    // Every status by pointer and by keyboard, the notes typed in place and
    // kept with Enter, a second edit cancelled with Esc, and the page's Save
    // through the session: a new session reads it all back from the disk.
    [TestMethod]
    public void StatusesAndNotesMakeTheRoundTripToDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ReadinessSurfaces.Paper(session);

        (List<string> steps, string[] stops, JournalRecord journal, bool unsaved) = Headless.Run(() =>
        {
            var seen = new List<string>();
            using PageWindow window = Show(session, paper, ThemeVariant.Light);
            ReadinessSection section = Section(window);
            Click(window, window.Part<Button>("NewFromJournal"));
            JournalRecord chosen = Choose(window, section);
            ListBox list = window.Part<ListBox>("RequirementList");

            // By pointer: the second requirement, then Mark Complete.
            Click(window, Items(list)[1]);
            Click(window, window.Part<Button>("MarkComplete"));
            seen.Add("pointer: " + section.Rows[1].Text);

            // By keyboard: Down to the third requirement, Tab to the buttons,
            // then each status with Enter or Space on its button.
            Items(list)[1].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Down);
            seen.Add("down: " + (section.SelectedRow?.Text ?? "nothing"));
            string[] walk = [.. FocusWalk.Tab(window.Window, 12).Select(PageWindow.Id)];
            Use(window, "MarkNotApplicable", Key.Enter);
            seen.Add("enter: " + section.Rows[2].Text);
            Use(window, "MarkComplete", Key.Space);
            seen.Add("space: " + section.Rows[2].Text);
            Use(window, "ResetStatus", Key.Enter);
            seen.Add("reset: " + section.Rows[2].Text);
            Use(window, "MarkNotApplicable", Key.Space);
            seen.Add("space: " + section.Rows[2].Text);

            // The notes: Enter on Notes..., typed, Enter keeps; again, Enter with
            // Shift held starts a new line, and Esc cancels.
            Use(window, "EditNotes", Key.Enter);
            seen.Add("notes: " + window.FocusedId);
            Keyboard.Type(window.Window, "Not collected for this study.");
            window.Press(Key.Enter);
            seen.Add((section.Editor is null ? "kept: " : "open: ") + window.FocusedId);
            window.Press(Key.Enter);
            seen.Add("again: " + window.FocusedId + " " + (window.Focused as TextBox)?.Text);
            window.Press(Key.Enter, RawInputModifiers.Shift);
            seen.Add("with shift: " + (section.Editor is null ? "closed" : "open") + ((window.Focused as TextBox)?.Text?.Contains('\n', StringComparison.Ordinal) == true ? ", a new line" : ", no new line"));
            Keyboard.Type(window.Window, " Never kept.");
            window.Press(Key.Escape);
            seen.Add((section.Editor is null ? "cancelled: " : "open: ") + window.FocusedId);
            seen.Add("details: " + (window.Part<SelectableTextBlock>("RequirementDetails").Text ?? string.Empty).Split(Environment.NewLine)[^1]);

            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            seen.Add("saved: " + section.Rows.Count + " rows, " + section.SelectedRow?.Text);
            return (seen, walk, chosen, window.Page.HasUnsavedWork);
        });

        string[] titles = [.. journal.ReadinessChecklistTemplate.OrderBy(item => item.SortOrder).Select(item => item.Title)];
        CollectionAssert.AreEqual(
            new[]
            {
                "pointer: ✓  Required  •  General  —  " + titles[1],
                "down: ○  Required  •  General  —  " + titles[2],
                "enter: N/A  Required  •  General  —  " + titles[2],
                "space: ✓  Required  •  General  —  " + titles[2],
                "reset: ○  Required  •  General  —  " + titles[2],
                "space: N/A  Required  •  General  —  " + titles[2],
                "notes: " + ReadinessSection.NotesBoxId,
                "kept: " + ReadinessSection.NotesButtonId,
                "again: " + ReadinessSection.NotesBoxId + " Not collected for this study.",
                "with shift: open, a new line",
                "cancelled: " + ReadinessSection.NotesButtonId,
                "details: Notes: Not collected for this study.",
                "saved: 3 rows, N/A  Required  •  General  —  " + titles[2],
            },
            steps,
            string.Join(Environment.NewLine, steps));
        string[] buttons = ["Manuscript.Readiness.MarkComplete", "Manuscript.Readiness.NotApplicable", "Manuscript.Readiness.Reset", "Manuscript.Readiness.Notes"];
        CollectionAssert.AreEqual(buttons, stops.Where(buttons.Contains).ToArray(), "Tab from the list does not reach the four buttons in order: " + string.Join(", ", stops));
        Assert.IsFalse(unsaved, "The save left the page unsaved.");

        Manuscript back = ReadBack(paper.Id);
        ManuscriptReadiness profile = back.ReadinessProfiles.Single();
        Assert.AreEqual(journal.Id, profile.JournalId);
        Assert.AreEqual(journal.Name, profile.JournalName);
        CollectionAssert.AreEqual(titles, profile.Items.OrderBy(item => item.SortOrder).Select(item => item.Title).ToArray());
        CollectionAssert.AreEqual(
            new[] { ReadinessItemStatus.Unresolved, ReadinessItemStatus.Complete, ReadinessItemStatus.NotApplicable },
            profile.Items.OrderBy(item => item.SortOrder).Select(item => item.Status).ToArray());
        ReadinessItemState[] items = [.. profile.Items.OrderBy(item => item.SortOrder)];
        Assert.IsNotNull(items[1].CompletedAtUtc, "The completed requirement lost its completion time.");
        Assert.AreEqual("Not collected for this study.", items[2].UserNotes);
        Assert.AreEqual(string.Empty, items[0].UserNotes);
        ReadinessSummary summary = SubmissionReadinessService.GetSummary(profile);
        Assert.AreEqual((3, 1, 1, 1), (summary.RequiredTotal, summary.RequiredComplete, summary.RequiredNotApplicable, summary.RequiredUnresolved));
    }

    // Delete Profile from the keyboard asks in the question window, in
    // today's words, with No for Enter: Enter keeps the profile and gives the
    // keyboard back to the button; Yes takes it out, the keyboard goes to
    // New from Journal..., and the page's Save writes that to the disk.
    [TestMethod]
    public void ADeletedProfileIsGoneFromTheDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ReadinessSurfaces.Paper(session);

        (string caption, string asked, int saved, int afterNo, string focusNo, int afterYes, string focusYes) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light);
            ReadinessSection section = Section(window);
            ReadinessSurfaces.Begin(window.Page, section);
            window.Settle();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            int kept = session.Manuscripts.Single(item => item.Id == paper.Id).ReadinessProfiles.Count;

            window.Part<Button>("DeleteProfile").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Window question = window.WaitForQuestion() ?? throw new AssertFailedException("Delete Profile did not ask.");
            string title = question.Title ?? string.Empty;
            string text = question.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(line => line.Name == "Message")?.Text ?? string.Empty;
            window.Answer(Key.Enter);
            (int Count, string Focus) no = (section.Profiles.Count, window.FocusedId);

            window.Press(Key.Enter);
            window.Answer(Key.Y);
            (int Count, string Focus) yes = (section.Profiles.Count, window.FocusedId);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (title, text, kept, no.Count, no.Focus, yes.Count, yes.Focus);
        });

        Assert.AreEqual("Delete Readiness Profile", caption);
        StringAssert.StartsWith(asked, "Delete the readiness profile for '");
        Assert.AreEqual(1, saved, "The profile was not saved before it was deleted.");
        Assert.AreEqual(1, afterNo, "Enter on the question deleted the profile.");
        Assert.AreEqual(ReadinessSection.DeleteProfileId, focusNo);
        Assert.AreEqual(0, afterYes, "Yes did not delete the profile.");
        Assert.AreEqual(ReadinessSection.NewFromJournalId, focusYes);
        Assert.IsEmpty(ReadBack(paper.Id).ReadinessProfiles, "The profile deleted is still on the disk.");
    }

    // Notes... shows the notes with Save Notes and Cancel under them, none of
    // it below the pane's edge, at the window's first size and its smallest.
    [TestMethod]
    [DataRow(1280, 800, DisplayName = "TheNotesOpenWithTheirButtonsInViewAt1280x800")]
    [DataRow(960, 680, DisplayName = "TheNotesOpenWithTheirButtonsInViewAt960x680")]
    public void TheNotesOpenWithTheirButtonsInView(int width, int height)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ReadinessSurfaces.Paper(session);

        (string focused, string[] hidden) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light, width, height);
            ReadinessSurfaces.Begin(window.Page, Section(window));
            window.Settle();
            Use(window, "EditNotes", Key.Enter);
            string focus = window.FocusedId;
            ScrollViewer pane = window.Part<Button>("SaveNotes").GetVisualAncestors().OfType<ScrollViewer>().First();
            var outside = new List<string>();
            foreach (string name in new[] { "NotesBox", "CancelNotes", "SaveNotes" })
            {
                Control part = window.Part<Control>(name);
                double top = part.TranslatePoint(default, pane)?.Y ?? double.NaN;
                if (!(top >= -0.5 && top + part.Bounds.Height <= pane.Viewport.Height + 0.5))
                {
                    outside.Add($"{name} is at {top:0} to {top + part.Bounds.Height:0} in {pane.Viewport.Height:0}.");
                }
            }

            return (focus, outside.ToArray());
        });

        Assert.AreEqual(ReadinessSection.NotesBoxId, focused);
        Assert.IsEmpty(hidden, string.Join(" ", hidden));
    }

    // A library that cannot be saved, a snapshot: nothing that writes is on,
    // each says why, a command run anyway changes nothing, Save writes
    // nothing, and no file anywhere under the library is written.
    [TestMethod]
    public void ALibraryThatCannotBeSavedWritesNoFile()
    {
        using DiskLibrarySession session = OpenSnapshot();
        Manuscript paper = ReadinessSurfaces.Paper(session);
        IReadOnlyDictionary<string, string> before = LibrarySaveTests.FileState(_root);

        (bool newOn, string tip, string help, string line, bool opened, bool editing, int asked, bool saved) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light);
            var questions = new ReadinessInteractions { DeleteAnswer = true };
            window.Page.PageInteractions = questions;
            ReadinessSection section = Section(window);
            Button start = window.Part<Button>("NewFromJournal");
            bool on = start.IsEffectivelyEnabled;
            string shown = ToolTip.GetTip(start) as string ?? string.Empty;
            string spoken = AutomationProperties.GetHelpText(start) ?? string.Empty;
            string why = window.Part<TextBlock>("ReadOnlyLine").Text ?? string.Empty;
            section.NewFromJournalCommand.Execute(null);
            section.AddTemplateRequirementsCommand.Execute(null);
            section.MarkCompleteCommand.Execute(null);
            section.EditNotesCommand.Execute(null);
            section.DeleteProfileCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            bool wrote = window.Page.SaveAsync().GetAwaiter().GetResult();
            return (on, shown, spoken, why, section.Chooser.IsOpen, section.Editor is not null, questions.Questions.Count, wrote);
        });

        Assert.IsFalse(newOn, "New from Journal... is on over a read-only library.");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, tip);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, help);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, line);
        Assert.IsFalse(opened, "The chooser opened on a read-only library.");
        Assert.IsFalse(editing, "The notes opened on a read-only library.");
        Assert.AreEqual(0, asked, "Delete Profile asked on a read-only library.");
        Assert.IsFalse(saved, "Save went on over a read-only library.");
        string[] changed = LibrarySaveTests.Changed(before, LibrarySaveTests.FileState(_root));
        Assert.IsEmpty(changed, "A read-only library was written: " + string.Join(", ", changed));
    }

    // The requirement rows wrap inside the list at the window's smallest
    // size (960x680, WindowFrameTests): no row reaches past the list, the
    // list never scrolls sideways, no line of a row is cut short, and a long
    // title takes a second line. Saved as a picture for a person to look at.
    [TestMethod]
    public void EachRequirementRowWrapsInsideTheListAt960x680()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ReadinessSurfaces.Paper(session);

        (string[] problems, int shown, int wrapped) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light, 960, 680);
            ReadinessSection section = Section(window);
            ReadinessSurfaces.Begin(window.Page, section);
            window.Page.Copy.Edit(working => working.ReadinessProfiles[0].Items[0].Title =
                "A cover letter that names every author, states that the work is original and under review nowhere else, and says where the data and the analysis code are kept for readers");
            window.Settle();
            ListBox list = window.Part<ListBox>("RequirementList");
            list.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            ScrollViewer scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            List<TextBlock> lines = [.. Items(list).SelectMany(item => item.GetVisualDescendants().OfType<TextBlock>()).Where(line => line.Name == "RequirementLine" && line.IsEffectivelyVisible)];
            var found = new List<string>();
            if (scroller.Extent.Width > scroller.Viewport.Width + 0.5)
            {
                found.Add($"The list scrolls sideways: {scroller.Extent.Width:0} wide in {scroller.Viewport.Width:0}.");
            }

            foreach (TextBlock line in lines)
            {
                double end = line.TranslatePoint(new Point(line.Bounds.Width, 0), list)?.X ?? double.PositiveInfinity;
                if (end > list.Bounds.Width + 0.5)
                {
                    found.Add($"\"{line.Text}\" reaches past the list ({end:0} in {list.Bounds.Width:0}).");
                }

                if (line.TextLayout.WidthIncludingTrailingWhitespace > line.Bounds.Width + 0.5 || line.TextLayout.TextLines.Any(text => text.HasCollapsed))
                {
                    found.Add($"\"{line.Text}\" is cut short.");
                }
            }

            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "page-manuscript-readiness-checklist-960x680", TestContext);
            return (found.ToArray(), lines.Count, lines.Count(line => line.TextLayout.TextLines.Count > 1));
        });

        Assert.AreEqual(3, shown, "Not every requirement's row is shown.");
        Assert.IsEmpty(problems, string.Join(" ", problems));
        Assert.IsGreaterThanOrEqualTo(1, wrapped, "The long title did not take a second line.");
    }

    private static ReadinessSection Section(PageWindow window) => window.Page.Sections.OfType<ReadinessSection>().Single();

    // The chooser open, the page's journal with a checklist template chosen.
    private static JournalRecord Choose(PageWindow window, ReadinessSection section)
    {
        JournalRecord journal = window.Page.Copy.Library.Journals.First(item => item.ReadinessChecklistTemplate.Count > 0);
        Assert.IsTrue(section.Chooser.IsOpen, "New from Journal... did not open the chooser.");
        section.Chooser.SelectedMatch = section.Chooser.Matches.First(match => match.Id == journal.Id);
        section.Chooser.ChooseCommand.Execute(null);
        window.Settle();
        Assert.IsFalse(section.Chooser.IsOpen, "Choose left the chooser open.");
        Assert.HasCount(journal.ReadinessChecklistTemplate.Count, section.Rows, "The journal's checklist is not the profile's.");
        window.Part<ListBox>("RequirementList").BringIntoView();
        Dispatcher.UIThread.RunJobs();
        return journal;
    }

    // The list's rows in the list's order, whatever order they were drawn in.
    private static List<ListBoxItem> Items(ListBox list) =>
        [.. Enumerable.Range(0, list.ItemCount).Select(index => list.ContainerFromIndex(index)).OfType<ListBoxItem>()];

    // The control scrolled into the window, then clicked as a person does.
    private static void Click(PageWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        window.Click(control);
        window.Settle();
    }

    // The button given the keyboard, then the key.
    private static void Use(PageWindow window, string button, Key key)
    {
        window.Part<Button>(button).Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
        window.Press(key);
        window.Settle();
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper, ThemeVariant variant, double width = 1280, double height = 800)
    {
        PageWindow window = PageWindow.Show(session, variant: variant, width: width, height: height);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, ReadinessSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static bool Shown(PageWindow window, string name) =>
        window.View.GetVisualDescendants().OfType<Control>().Any(control => control.Name == name && control.IsEffectivelyVisible);

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), ManagedDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // A snapshot of the example's files, the library kind that cannot be saved.
    private DiskLibrarySession OpenSnapshot()
    {
        DiskLibrarySession session = PaperRoute.Desktop.Tests.Shell.ReadOnlyLibraries.Snapshot(_root);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.IsTrue(session.IsReadOnly, "The snapshot could be saved.");
        return session;
    }

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using var again = new DiskLibrarySession(Path.Combine(_root, "data"), ManagedDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }
}
