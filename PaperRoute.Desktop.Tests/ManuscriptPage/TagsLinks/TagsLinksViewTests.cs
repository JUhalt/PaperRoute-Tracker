using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.TagsLinks;

// Build 9 (#424, TAGSLINKS) in the window: the Overview's Type and tags card
// and its Links card shown by the app's own shell over the example library,
// written to a folder of the test's own and read through the session
// (DiskLibrarySession). Both cards are edited with the keyboard, and with the
// pointer where 1.0.x takes it, saved, and read back from the disk by a new
// session. A link opened is recorded and never reaches a browser. A save
// writes that folder only, under the assembly's storage guard.
[TestClass]
public sealed class TagsLinksViewTests : StorageCheckedTests
{
    private const string Osf = "OSF Project";
    private const string OsfUrl = "https://example.org/osf/headless";
    private const string Prereg = "Preregistration";
    private const string PreregUrl = "https://example.org/prereg/headless";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialTagsLinks-" + Guid.NewGuid().ToString("N"));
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

    // The cards are in 1.0.x's order, Type and tags under the shortlist, with
    // Links between the manuscript's own card and the shortlist; the example's
    // preprint shows its type, its tag, its DOI and its address, and every
    // control has a name.
    [TestMethod]
    public void TheExampleShowsBothCardsInTheirPlaces()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);

        (double[] tops, string type, string[] chips, string doi, string address, string[] names, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            double Top(string name) => window.Part<Control>(name).TranslatePoint(default, window.View)!.Value.Y;
            double[] at = [Top("LinksCard"), Top("JournalShortlistHost"), Top("TypeAndTagsCard")];
            string[] shown = [.. window.View.GetVisualDescendants().OfType<TagChipView>().Select(chip => AutomationProperties.GetName(chip.FindControl<Button>("TagButton")!) ?? string.Empty)];
            string[] called = [.. new[] { "TypeBox", "TagBox", "ManuscriptUrlBox", "PreprintDoiBox", "PreprintUrlBox" }.Select(name => AutomationProperties.GetName(window.Part<Control>(name)) ?? string.Empty)];
            return (at, PageWindow.Shown(window.Part<ComboBox>("TypeBox")), shown, window.Part<TextBox>("PreprintDoiBox").Text ?? string.Empty, window.Part<TextBox>("PreprintUrlBox").Text ?? string.Empty, called, window.Page.HasUnsavedWork);
        });

        CollectionAssert.AreEqual(tops.Order().ToArray(), tops, "The cards are not in their order.");
        Assert.AreEqual("Preprint", type);
        CollectionAssert.AreEqual(paper.Tags.Select(tag => "Tag " + tag).ToArray(), chips);
        Assert.AreEqual(paper.Metadata.PreprintDoi, doi);
        Assert.AreEqual(paper.Metadata.PreprintUrl, address);
        CollectionAssert.AreEqual(new[] { "Type of work", "Add a tag", "Manuscript URL", "Preprint DOI", "Preprint URL" }, names);
        Assert.IsFalse(unsaved, "Showing the cards changed the manuscript.");
    }

    // The type is chosen with the arrow keys; tags are added with a comma, a
    // semicolon and Enter, not twice in another capitalization; Backspace in
    // the empty box removes the last one and Delete on a chip that one, after
    // which the keyboard is in the box; the text left in the box joins at
    // Ctrl+S; and all of it is read back from the disk.
    [TestMethod]
    public void TheTypeAndTagsAreEditedWithTheKeyboardAndReadBack()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);
        string[] own = [.. paper.Tags];

        (WorkType chosen, string[] added, string[] afterBack, string[] afterDelete, bool boxFocused, string[] stops) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            Manuscript Working() => window.Page.Copy.Working;
            ComboBox type = window.Part<ComboBox>("TypeBox");
            Focus(type);
            window.Press(Key.Down);
            WorkType picked = Working().WorkType;

            AutoCompleteBox box = window.Part<AutoCompleteBox>("TagBox");
            Focus(box);
            Keyboard.Type(window.Window, "zebra one,");
            Keyboard.Type(window.Window, " #Zebra   two ;");
            Keyboard.Type(window.Window, "ZEBRA ONE");
            window.Press(Key.Enter);
            Keyboard.Type(window.Window, "zebra three");
            window.Press(Key.Enter);
            string[] four = [.. Working().Tags];
            window.Press(Key.Back);
            string[] back = [.. Working().Tags];

            // Shift+Tab from the box goes to the last chip; its x is for the pointer and is no stop.
            window.Press(Key.Tab, RawInputModifiers.Shift);
            string last = AutomationProperties.GetName((Control)window.Focused!) ?? string.Empty;
            window.Press(Key.Tab, RawInputModifiers.Shift);
            string before = AutomationProperties.GetName((Control)window.Focused!) ?? string.Empty;
            window.Press(Key.Delete);
            string[] deleted = [.. Working().Tags];
            bool inBox = box.IsKeyboardFocusWithin;
            Keyboard.Type(window.Window, "left in the box");
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (picked, four, back, deleted, inBox, new[] { last, before });
        });

        Assert.AreEqual(WorkType.ConferencePaper, chosen, "The Down key did not choose the next type.");
        CollectionAssert.AreEqual((string[])[.. own, "zebra one", "Zebra two", "zebra three"], added);
        CollectionAssert.AreEqual((string[])[.. own, "zebra one", "Zebra two"], afterBack, "Backspace in the empty box did not remove the last tag.");
        CollectionAssert.AreEqual(new[] { "Tag Zebra two", "Tag zebra one" }, stops, "Shift+Tab does not go from the box to the chips.");
        CollectionAssert.AreEqual((string[])[.. own, "Zebra two"], afterDelete, "Delete did not remove the chip's tag.");
        Assert.IsTrue(boxFocused, "The keyboard is not in the box after a chip went.");
        Manuscript read = ReadBack(paper.Id, out _);
        Assert.AreEqual(WorkType.ConferencePaper, read.WorkType);
        CollectionAssert.AreEqual((string[])[.. own, "Zebra two", "left in the box"], read.Tags.ToArray());
    }

    // With the pointer: a chip's x removes its tag; leaving the box adds
    // what is typed. The menu key opens the chip's menu with its colour
    // checked, and a colour chosen there is saved with the author library.
    [TestMethod]
    public void AChipsMenuItsXAndLeavingTheBox()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);
        string[] own = [.. paper.Tags];

        (string[] left, bool opened, string[] items, string[] ticked, TagPalette palette, string[] afterX) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            AutoCompleteBox box = window.Part<AutoCompleteBox>("TagBox");
            Focus(box);
            Keyboard.Type(window.Window, "zebra one,zebra two");
            Focus(window.Part<ComboBox>("TypeBox"));
            string[] typed = [.. window.Page.Copy.Working.Tags];

            TagChipView chip = Chip(window, "zebra two");
            Focus(chip.FindControl<Button>("TagButton")!);
            window.Press(Key.Apps);
            bool open = chip.ChipMenu.IsOpen;
            string[] headers = [.. chip.ChipMenu.Items.OfType<MenuItem>().Select(item => item.Header as string ?? string.Empty)];
            MenuItem[] colors = [.. ((MenuItem)chip.ChipMenu.Items[0]!).Items.OfType<MenuItem>()];
            TagPalette shown = ((TagChip)chip.DataContext!).Palette;
            string[] check = [shown.ToString(), .. colors.Where(item => item.IsChecked).Select(item => item.Header as string ?? string.Empty)];
            TagPalette other = shown == TagPalette.Orange ? TagPalette.Rose : TagPalette.Orange;
            colors.Single(item => (string?)item.Header == other.ToString()).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            chip.ChipMenu.Hide();
            Dispatcher.UIThread.RunJobs();

            Button remove = Chip(window, "zebra one").FindControl<Button>("RemoveTagButton")!;
            remove.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            window.Click(remove);
            Dispatcher.UIThread.RunJobs();
            string[] after = [.. window.Page.Copy.Working.Tags];
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (typed, open, headers, check, other, after);
        });

        CollectionAssert.AreEqual((string[])[.. own, "zebra one", "zebra two"], left, "Leaving the box did not add what was typed.");
        Assert.IsTrue(opened, "The menu key did not open the chip's menu.");
        CollectionAssert.AreEqual(new[] { "Color", "Remove Tag" }, items);
        Assert.HasCount(2, ticked);
        Assert.AreEqual(ticked[0], ticked[1], "The chip's own colour is not the one checked.");
        CollectionAssert.AreEqual((string[])[.. own, "zebra two"], afterX, "The x did not remove its tag.");
        Manuscript read = ReadBack(paper.Id, out AuthorLibraryData library);
        CollectionAssert.AreEqual((string[])[.. own, "zebra two"], read.Tags.ToArray());
        Assert.AreEqual(palette, WorkTypeService.ColorOf("zebra two", library), "The colour chosen was not saved.");
    }

    // The three boxes, and two related links added, with the keyboard alone:
    // a check's message shows under its box; Enter in the editor keeps, Esc
    // cancels; a double-click on a row edits it; Delete removes a link; and
    // the rest is read back from the disk.
    [TestMethod]
    public void TheLinksAreEditedWithTheKeyboardAndReadBack()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);
        paper.RelatedLinks.Clear();

        (string problem, bool problemFocused, string labelProblem, bool[] steps, string[] rows, bool unfinished, string opened) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            var questions = new TagsLinksInteractions();
            window.Page.PageInteractions = questions;
            ManuscriptLinks card = ((OverviewSection)window.Page.SelectedSection!).Links;
            List<bool> went = [];

            Replace(window, "ManuscriptUrlBox", "https://example.org/submissions/headless");
            Replace(window, "PreprintUrlBox", string.Empty);
            Replace(window, "PreprintDoiBox", "not a doi");
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            TextBlock line = window.Part<TextBlock>("PreprintDoiProblem");
            string stopped = line.IsEffectivelyVisible ? line.Text ?? string.Empty : string.Empty;
            bool there = window.Part<TextBox>("PreprintDoiBox").IsKeyboardFocusWithin;
            Replace(window, "PreprintDoiBox", "doi:10.5555/headless.42");

            // Add Link, its first check, then the label, the address and the notes by Tab, and Enter.
            Focus(window.Part<Button>("AddLinkButton"));
            window.Press(Key.Enter);
            Control host = window.Part<ContentControl>("NewLinkEditorHost");
            went.Add(host.IsEffectivelyVisible && Within<TextBox>(host, "LinkLabelBox").IsKeyboardFocusWithin);
            window.Press(Key.Enter);
            string first = Within<TextBlock>(host, "LinkLabelProblem").Text ?? string.Empty;
            Keyboard.Type(window.Window, Osf);
            window.Press(Key.Tab);
            Keyboard.Type(window.Window, OsfUrl);
            window.Press(Key.Tab);
            Keyboard.Type(window.Window, "Materials and data.");
            window.Press(Key.Enter);
            went.Add(card.Editor is null && card.Rows.Count == 1 && ReferenceEquals(window.Focused, RowButton(window, Osf, "EditLinkButton")));

            Add(window, "Data", "https://example.org/data/headless");
            Add(window, "Draft label", PreregUrl);

            // Esc in the editor cancels; a double-click on the row opens it again.
            window.Press(Key.Enter);
            Keyboard.Type(window.Window, "x");
            window.Press(Key.Escape);
            went.Add(card.Editor is null && card.Rows[2].Text.StartsWith("Draft label", StringComparison.Ordinal));
            TextBlock text = window.Part<ItemsControl>("RelatedLinks").GetVisualDescendants().OfType<TextBlock>()
                .Last(block => block.Name == "LinkText");
            ClickAtItsEnd(window, text);
            bool afterOne = card.Editor is null;
            ClickAtItsEnd(window, text);
            Dispatcher.UIThread.RunJobs();
            went.Add(afterOne && card.Editor?.LinkId == card.Rows[2].Id);
            TextBox label = window.Part<TextBox>("LinkLabelBox");
            label.SelectAll();
            Keyboard.Type(window.Window, Prereg);

            // Save stops on what the editor holds and goes to its Done, which Enter presses.
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            bool said = window.Part<TextBlock>("LinkUnfinished").IsEffectivelyVisible && ReferenceEquals(window.Focused, window.Part<Button>("LinkDone"));
            window.Press(Key.Enter);
            went.Add(card.Editor is null);

            Focus(RowButton(window, "Data", "DeleteLinkButton"));
            window.Press(Key.Enter);
            string[] left = [.. card.Rows.Select(row => row.Text)];
            Focus(RowButton(window, Osf, "OpenLinkButton"));
            window.Press(Key.Enter);
            string address = questions.Opened.SingleOrDefault()?.OriginalString ?? string.Empty;
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (stopped, there, first, went.ToArray(), left, said, address);
        });

        Assert.AreEqual("Enter a valid preprint DOI or leave it blank.", problem);
        Assert.IsTrue(problemFocused, "The keyboard is not in the box Save stopped on.");
        Assert.AreEqual(TagsLinksTexts.LabelRequired, labelProblem);
        CollectionAssert.AreEqual(
            new[] { true, true, true, true, true },
            steps,
            "In order: Add Link shows the editor with the keyboard in its label; Enter keeps the link and goes to its Edit; Esc cancels; a double-click edits; Done keeps.");
        Assert.IsTrue(unfinished, "Save did not stop on the open editor with the keyboard on Done.");
        CollectionAssert.AreEqual(new[] { Osf + " \u2014 " + OsfUrl, Prereg + " \u2014 " + PreregUrl }, rows);
        Assert.AreEqual(OsfUrl, opened, "Open did not hand the link to the page.");
        Manuscript read = ReadBack(paper.Id, out _);
        Assert.AreEqual("https://example.org/submissions/headless", read.ManuscriptUrl);
        Assert.AreEqual("10.5555/headless.42", read.Metadata.PreprintDoi);
        Assert.AreEqual(string.Empty, read.Metadata.PreprintUrl);
        CollectionAssert.AreEqual(new[] { Osf, Prereg }, read.RelatedLinks.Select(link => link.Label).ToArray());
        CollectionAssert.AreEqual(new[] { OsfUrl, PreregUrl }, read.RelatedLinks.Select(link => link.Url).ToArray());
        Assert.AreEqual("Materials and data.", read.RelatedLinks[0].Notes);
    }

    // Notes written in 1.0.x with line breaks (its box took them with
    // Ctrl+Enter): the editor opens with nothing changed, and keeping
    // another change keeps the notes as they were.
    [TestMethod]
    public void NotesWithLineBreaksOpenUnchangedAndAreKept()
    {
        const string Notes = "First line.\r\nSecond line.";
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);
        paper.RelatedLinks.Clear();
        paper.RelatedLinks.Add(new ManuscriptExternalLink { Label = Osf, Url = OsfUrl, Notes = Notes });

        bool unchanged = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ManuscriptLinks card = ((OverviewSection)window.Page.SelectedSection!).Links;
            Focus(RowButton(window, Osf, "EditLinkButton"));
            window.Press(Key.Enter);
            Focus(window.Part<TextBox>("LinkNotesBox"));
            bool clean = card.Editor is { HasInput: false } && !window.Page.HasUnsavedWork;
            window.Part<TextBox>("LinkLabelBox").Text = Prereg;
            window.Press(Key.Enter);
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return clean;
        });

        Assert.IsTrue(unchanged, "An editor just opened holds a change: the box rewrote the notes.");
        ManuscriptExternalLink read = ReadBack(paper.Id, out _).RelatedLinks.Single();
        Assert.AreEqual(Prereg, read.Label);
        Assert.AreEqual(Notes, read.Notes, "The notes' line break was lost.");
    }

    // The box completes a tag of the library as it is typed, as 1.0.x's does
    // (SuggestAppend, TagChips.vb:184): a comma keeps the completed tag;
    // Delete or Backspace drops the completion, so a shorter tag of the same
    // beginning can be added too; Down and Enter add one chosen in the list;
    // and Save adds a completed tag. Each time the box shows nothing after,
    // so the next tag starts afresh.
    [TestMethod]
    public void ASuggestionIsCompletedAndCanBeRefused()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);
        paper.Tags.Clear();
        session.Manuscripts.First(item => item.Id != paper.Id).Tags.AddRange(["zebra project", "zebu herd", "quokka study"]);

        (string[] completed, string[] refused, string[] rubbed, string[] chosen, string[] saved, string shown) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            string[] Tags() => [.. window.Page.Copy.Working.Tags];
            Focus(window.Part<AutoCompleteBox>("TagBox"));
            Keyboard.Type(window.Window, "zeb,");
            string[] first = Tags();
            Keyboard.Type(window.Window, "zebra");
            window.Press(Key.Delete);
            window.Press(Key.Enter);
            string[] second = Tags();
            Keyboard.Type(window.Window, "zeb");
            window.Press(Key.Back);
            window.Press(Key.Enter);
            string[] third = Tags();
            AutoCompleteBox box = window.Part<AutoCompleteBox>("TagBox");
            Keyboard.Type(window.Window, "zeb");
            for (int step = 0; step < 3 && box.Text != "zebu herd"; step++)
            {
                window.Press(Key.Down);
            }

            window.Press(Key.Enter);
            string[] fourth = Tags();
            Keyboard.Type(window.Window, "quo");
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            string left = Within<TextBox>(box, "PART_TextBox").Text ?? string.Empty;
            return (first, second, third, fourth, Tags(), left);
        });

        CollectionAssert.AreEqual(new[] { "zebra project" }, completed, "A comma did not keep the completed tag.");
        CollectionAssert.AreEqual(new[] { "zebra project", "zebra" }, refused, "Delete did not drop the completion.");
        CollectionAssert.AreEqual(new[] { "zebra project", "zebra", "zeb" }, rubbed, "Backspace did not drop the completion.");
        CollectionAssert.AreEqual(new[] { "zebra project", "zebra", "zeb", "zebu herd" }, chosen, "The tag chosen in the list was not added.");
        CollectionAssert.AreEqual(new[] { "zebra project", "zebra", "zeb", "zebu herd", "quokka study" }, saved, "Save did not add the completed tag.");
        Assert.AreEqual(string.Empty, shown, "The box still shows the tag Save added.");
    }

    // Going to another program while a tag is half typed leaves it in the
    // box, as in 1.0.x, whose box commits only when the keyboard goes
    // elsewhere in the window.
    [TestMethod]
    public void GoingToAnotherProgramLeavesTheTypedTagInTheBox()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);
        string[] own = [.. paper.Tags];

        (bool active, bool left, string[] tags, string text) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Window.Activate();
            Dispatcher.UIThread.RunJobs();
            bool before = window.Window.IsActive;
            AutoCompleteBox box = window.Part<AutoCompleteBox>("TagBox");
            Focus(box);
            Keyboard.Type(window.Window, "half a ta");
            LeaveForAnotherProgram(window.Window);
            return (before, !window.Window.IsActive && !box.IsKeyboardFocusWithin, window.Page.Copy.Working.Tags.ToArray(), box.Text ?? string.Empty);
        });

        Assert.IsTrue(active, "The window was not active.");
        Assert.IsTrue(left, "The window did not lose the keyboard.");
        CollectionAssert.AreEqual(own, tags, "A half-typed tag was added.");
        Assert.AreEqual("half a ta", text);
    }

    // Notes take several lines, pasted or with Ctrl+Enter, as 1.0.x's box
    // does; Enter alone keeps the link.
    [TestMethod]
    public void NotesTakeSeveralLines()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = Preprint(session);
        paper.RelatedLinks.Clear();
        paper.RelatedLinks.Add(new ManuscriptExternalLink { Label = Osf, Url = OsfUrl });

        bool kept = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            ManuscriptLinks card = ((OverviewSection)window.Page.SelectedSection!).Links;
            Focus(RowButton(window, Osf, "EditLinkButton"));
            window.Press(Key.Enter);
            TextBox notes = window.Part<TextBox>("LinkNotesBox");
            Focus(notes);
            Task copied = window.Window.Clipboard!.SetTextAsync("One.\nTwo.");
            Assert.IsTrue(BoardWindow.WaitFor(() => copied.IsCompleted, PageWindow.Limit), "The clipboard took nothing.");
            notes.Paste();
            BoardWindow.WaitFor(() => notes.Text is { Length: > 8 }, TimeSpan.FromSeconds(2));
            window.Press(Key.Enter, RawInputModifiers.Control);
            Keyboard.Type(window.Window, "Three.");
            window.Press(Key.Enter);
            bool closed = card.Editor is null;
            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return closed;
        });

        Assert.IsTrue(kept, "Enter did not keep the link.");
        string read = ReadBack(paper.Id, out _).RelatedLinks.Single().Notes;
        CollectionAssert.AreEqual(new[] { "One.", "Two.", "Three." }, read.ReplaceLineEndings("\n").Split('\n'));
    }

    // Add Link with the keyboard: the label, the address, Enter.
    private static void Add(PageWindow window, string label, string url)
    {
        Focus(window.Part<Button>("AddLinkButton"));
        window.Press(Key.Enter);
        Keyboard.Type(window.Window, label);
        window.Press(Key.Tab);
        Keyboard.Type(window.Window, url);
        window.Press(Key.Enter);
    }

    // Puts the keyboard in the box, and types the text over what it holds.
    private static void Replace(PageWindow window, string name, string text)
    {
        TextBox box = window.Part<TextBox>(name);
        Focus(box);
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();
        if (text.Length == 0)
        {
            window.Press(Key.Delete);
        }

        Keyboard.Type(window.Window, text);
    }

    private static void Focus(Control control)
    {
        control.BringIntoView();
        control.Focus(NavigationMethod.Tab);
        Dispatcher.UIThread.RunJobs();
    }

    // The system's word that another program has the keyboard: the window
    // is no longer active and its focus is taken away, as each platform's
    // window says it (WindowBase.Deactivated, TopLevel.LostFocus).
    private static void LeaveForAnotherProgram(Window window)
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        object system = typeof(TopLevel).GetProperty("PlatformImpl", Any)?.GetValue(window)
            ?? throw new AssertFailedException("The window has no system window.");
        foreach (string word in new[] { "Deactivated", "LostFocus" })
        {
            ((Action?)system.GetType().GetProperty(word, Any)?.GetValue(system))?.Invoke();
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, OverviewSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static TagChipView Chip(PageWindow window, string tag) =>
        window.View.GetVisualDescendants().OfType<TagChipView>().FirstOrDefault(view => view.DataContext is TagChip chip && chip.Text == tag)
        ?? throw new AssertFailedException($"No chip shows {tag}.");

    // The button of that name on the row of the link with that label.
    private static Button RowButton(PageWindow window, string label, string name) =>
        window.Part<ItemsControl>("RelatedLinks").GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(button => button.Name == name && button.DataContext is LinkRow row && row.Text.StartsWith(label, StringComparison.Ordinal))
        ?? throw new AssertFailedException($"No {name} shows for {label}.");

    // A press and release of the left button just inside the control's right
    // edge, where a short text leaves its line empty.
    private static void ClickAtItsEnd(PageWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Point at = control.TranslatePoint(new Point(control.Bounds.Width - 6, control.Bounds.Height / 2), window.Window)
            ?? throw new AssertFailedException($"{control.Name} is not in the window.");
        window.Window.MouseMove(at, RawInputModifiers.None);
        window.Window.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
        window.Window.MouseUp(at, MouseButton.Left, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    // A control of that name under the part given.
    private static T Within<T>(Control part, string name)
        where T : Control =>
        part.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"{part.Name} has no {typeof(T).Name} named {name}.");

    // The example's preprint with a tag, a preprint DOI and its address.
    private static Manuscript Preprint(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.WorkType == WorkType.Preprint && item.Tags.Count > 0 && !string.IsNullOrWhiteSpace(item.Metadata?.PreprintUrl) && !string.IsNullOrWhiteSpace(item.Metadata.PreprintDoi))
        ?? throw new AssertFailedException("The example has no preprint with a tag, a DOI and an address.");

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        return Open();
    }

    private DiskLibrarySession Open()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // The record, and the author library, as a new session reads them from the disk.
    private Manuscript ReadBack(Guid id, out AuthorLibraryData library)
    {
        using DiskLibrarySession again = Open();
        library = again.AuthorLibrary ?? throw new AssertFailedException("The author library was not read back.");
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }
}
