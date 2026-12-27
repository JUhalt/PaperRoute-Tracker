using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Where the keyboard is after the manuscript page takes away the control that
// had it, or the place a screen reader stood on (heard with VoiceOver on a Mac
// on 2026-12-26): the Unsaved changes bar as it goes, the page itself after an
// answer to its question, and a button that goes, or goes off, with its own
// action. A screen reader's move of the keyboard is made
// here as macOS makes it, through the control's automation peer (SetFocus).
//
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class KeyboardStaysInThePageTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-KeyboardStays-" + Guid.NewGuid().ToString("N"));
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

    // Discard, by key and by click, gives the keyboard back to the field worked
    // in, with its caret and no selection, so what is typed next is added.
    [TestMethod]
    public void DiscardGivesTheKeyboardBackToTheField()
    {
        using DiskLibrarySession session = OpenExample();
        Guid paper = Editable(session);

        List<string> found = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper);
            var rows = new List<string>();
            window.TypeInTitle(" a");
            window.Part<Button>("Discard").Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            rows.Add("key: " + Place(window));
            window.TypeInTitle(" b");
            window.Click(window.Part<Button>("Discard"));
            Dispatcher.UIThread.RunJobs();
            rows.Add("click: " + Place(window));
            return rows;
        });

        Assert.AreEqual("key: Manuscript.Title, bar False, 0 selected\nclick: Manuscript.Title, bar False, 0 selected", string.Join('\n', found));
    }

    // The bar comes with the first letters of a change and goes with a save, and
    // each time VoiceOver goes to another control with the keyboard: the field
    // has it again. The same move once more, later, or by a key, is the
    // person's own, and stays.
    [TestMethod]
    public void TheKeyboardAScreenReaderTakesFromTheFieldComesBack()
    {
        using DiskLibrarySession session = OpenExample();
        Guid paper = Editable(session);

        List<string> found = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper);
            Button back = window.Part<Button>("BackLink");
            ReaderKeyboard reader = ReaderKeyboard.Of(window.Window);
            reader.Within = TimeSpan.FromMinutes(1);
            var rows = new List<string>();
            window.TypeInTitle(" a");
            ReaderMovesTo(back);
            rows.Add("first letters: " + Place(window));
            ReaderMovesTo(back);
            rows.Add("moved again: " + Place(window));

            window.TypeInTitle("b");
            ReaderMovesTo(window.Part<Button>("ViewRoute"));
            rows.Add("to another button: " + Place(window));

            Keyboard.Chord(window.Window, "Ctrl+S");
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            ReaderMovesTo(back);
            rows.Add("saved: " + Place(window));

            window.TypeInTitle("c");
            back.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            rows.Add("by a key: " + Place(window));

            window.TypeInTitle("d");
            reader.Within = TimeSpan.FromMilliseconds(1);
            Thread.Sleep(50);
            ReaderMovesTo(back);
            rows.Add("later: " + Place(window));
            return rows;
        });

        Assert.AreEqual(
            "first letters: Manuscript.Title, bar True, 0 selected\n" +
            "moved again: Manuscript.Back, bar True\n" +
            "to another button: Manuscript.Title, bar True, 0 selected\n" +
            "saved: Manuscript.Title, bar False, 0 selected\n" +
            "by a key: Manuscript.Back, bar True\n" +
            "later: Manuscript.Back, bar True",
            string.Join('\n', found));
    }

    // VoiceOver's own keys hold Control and Option: a move with them is meant and
    // stays, also right after a letter. Nor does the keyboard go back to a
    // button: on Discard again, the next Space would throw the changes away.
    [TestMethod]
    public void AMoveWithVoiceOversOwnKeysOrFromAButtonStays()
    {
        using DiskLibrarySession session = OpenExample();
        Guid paper = Editable(session);

        List<string> found = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper);
            ReaderKeyboard.Of(window.Window).Within = TimeSpan.FromMinutes(1);
            var rows = new List<string>();
            window.TypeInTitle(" a");
            Keyboard.Press(window.Window, Key.LeftCtrl, RawInputModifiers.Control);
            Keyboard.Press(window.Window, Key.LeftAlt, RawInputModifiers.Control | RawInputModifiers.Alt);
            ReaderMovesTo(window.Part<Button>("BackLink"));
            rows.Add("Control and Option: " + Place(window));

            window.TypeInTitle("b");
            Keyboard.Press(window.Window, Key.LeftShift, RawInputModifiers.Shift);
            ReaderMovesTo(window.Part<Button>("BackLink"));
            rows.Add("Shift: " + Place(window));

            window.Part<Button>("Discard").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            ReaderMovesTo(window.Part<Button>("Save"));
            rows.Add("from Discard: " + ReferenceEquals(window.Focused, window.Part<Button>("Save")));
            return rows;
        });

        Assert.AreEqual(
            "Control and Option: Manuscript.Back, bar True\n" +
            "Shift: Manuscript.Title, bar True, 0 selected\n" +
            "from Discard: True",
            string.Join('\n', found));
    }

    // Space on a check box or a choice, as the page's first change too, keeps
    // the keyboard on it when VoiceOver goes elsewhere as the bar comes (heard
    // on a Mac on 2026-12-27: Corresponding author, and the keyboard was on
    // Back, where the next Space asked about leaving the page).
    [TestMethod]
    public void TheKeyboardComesBackToACheckBoxAndAChoice()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline
            && manuscript.Authors.Any(author => author.IsCorrespondingAuthor));
        int row = paper.Authors.FindIndex(author => author.IsCorrespondingAuthor);

        List<string> found = Headless.Run(() =>
        {
            var rows = new List<string>();
            using (PageWindow window = PageWindow.Show(session, paper.Id))
            {
                ReaderKeyboard.Of(window.Window).Within = TimeSpan.FromMinutes(1);
                window.ClickTab("Authors");
                Button edit = window.View.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.Name == "EditButton" && button.IsEffectivelyVisible).ElementAt(row);
                edit.Focus(NavigationMethod.Tab);
                window.Press(Key.Enter);
                Press(window, window.Part<CheckBox>("CorrespondingBox"), rows);
            }

            using (PageWindow window = PageWindow.Show(session, paper.Id))
            {
                ReaderKeyboard.Of(window.Window).Within = TimeSpan.FromMinutes(1);
                window.ClickTab("Versions");
                PressButton(window, "AddVersion");
                Press(window, window.Part<RadioButton>("LinkedChoice"), rows);
            }

            return rows;
        });

        Assert.AreEqual(
            "before: Manuscript.Authors.Corresponding, bar False, True\n" +
            "Space: Manuscript.Authors.Corresponding, bar True, False\n" +
            "the reader's move: Manuscript.Authors.Corresponding, bar True, False\n" +
            "Space again: Manuscript.Authors.Corresponding, bar False, True\n" +
            "before: Manuscript.Versions.Linked, bar False, False\n" +
            "Space: Manuscript.Versions.Linked, bar True, True\n" +
            "the reader's move: Manuscript.Versions.Linked, bar True, True\n" +
            "Space again: Manuscript.Versions.Linked, bar True, True",
            string.Join('\n', found));

        static void Press(PageWindow window, ToggleButton box, List<string> rows)
        {
            box.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Say("before");
            window.Press(Key.Space);
            Say("Space");
            ReaderMovesTo(window.Part<Button>("BackLink"));
            Say("the reader's move");
            if (box.IsFocused)
            {
                window.Press(Key.Space);
                Say("Space again");
            }

            void Say(string step) => rows.Add($"{step}: {Place(window)}, {box.IsChecked}");
        }
    }

    // No to the question leaves the page. While the question closes nothing in
    // the window has the keyboard, on a Mac until the window is the active one
    // again: the page arrived at takes it when the page left had it, on its
    // first stop or on the control remembered there, and the rail keeps it when
    // the rail had it.
    [TestMethod]
    public void AfterNoTheKeyboardIsInThePageArrivedAtOrStaysOnTheRail()
    {
        using DiskLibrarySession session = OpenExample();
        Guid paper = Editable(session);

        List<string> found = Headless.Run(() =>
        {
            var rows = new List<string>();
            using (PageWindow window = PageWindow.Show(session, paper))
            {
                window.TypeInTitle(" a");
                window.Press(Key.D1, RawInputModifiers.Control);
                rows.Add("shortcut: " + AfterNo(window));
            }

            using (PageWindow window = PageWindow.Show(session))
            {
                Control chip = ById(window, "Chip.RevisionDueSoon");
                chip.Focus(NavigationMethod.Tab);
                window.Go(new PageRequest(PageKey.Manuscript, paper));
                window.TypeInTitle(" b");
                window.Press(Key.D1, RawInputModifiers.Control);
                rows.Add("remembered: " + AfterNo(window));
            }

            using (PageWindow window = PageWindow.Show(session, paper))
            {
                window.TypeInTitle(" c");
                ById(window, "Rail.Library").Focus(NavigationMethod.Tab);
                window.Press(Key.Enter);
                rows.Add("rail: " + AfterNo(window));
            }

            return rows;
        });

        Assert.AreEqual(
            "shortcut: Board, BoardSearch, then BoardSearch\n" +
            "remembered: Board, Chip.RevisionDueSoon, then Chip.RevisionDueSoon\n" +
            "rail: Library, Rail.Library, then Rail.Library",
            string.Join('\n', found));
    }

    // Clear link hides itself, Set Current goes off and Delete Version goes off
    // with the last version: each gives the keyboard to its neighbour, where it
    // was given to nothing and the next Tab began at the rail. A version that a
    // submission packet uses is not deleted, and the keyboard stays on Delete.
    [TestMethod]
    public void AButtonThatGoesWithItsOwnActionGivesTheKeyboardToItsNeighbour()
    {
        using DiskLibrarySession session = OpenExample();
        Guid twoVersions = session.Manuscripts.Single(manuscript => manuscript.CurrentStage == PaperStage.Published).Id;
        Guid oneVersion = session.Manuscripts.Single(manuscript => manuscript.CurrentStage == PaperStage.Revision).Id;

        List<string> found = Headless.Run(() =>
        {
            var rows = new List<string>();
            using (PageWindow window = PageWindow.Show(session, twoVersions))
            {
                PressButton(window, "ClearLink");
                rows.Add("Clear link: " + window.FocusedId);

                window.ClickTab("Versions");
                ListBox list = window.Part<ListBox>("VersionList");
                PressButton(window, "SetCurrent");
                rows.Add($"Set Current: the selected version {OnTheSelectedRow(window, list)}");
                Delete(window);
                rows.Add($"Delete Version, {list.ItemCount} left: the selected version {OnTheSelectedRow(window, list)}");
                Delete(window);
                rows.Add($"Delete Version, {list.ItemCount} left still: {window.FocusedId}");
            }

            using (PageWindow window = PageWindow.Show(session, oneVersion))
            {
                window.ClickTab("Versions");
                Delete(window);
                rows.Add($"Delete Version, {window.Part<ListBox>("VersionList").ItemCount} left: {window.FocusedId}");
            }

            return rows;
        });

        Assert.AreEqual(
            "Clear link: Manuscript.ChooseJournal\n" +
            "Set Current: the selected version True\n" +
            "Delete Version, 1 left: the selected version True\n" +
            "Delete Version, 1 left still: Manuscript.Versions.Delete\n" +
            "Delete Version, 0 left: Manuscript.Versions.Add",
            string.Join('\n', found));
    }

    private static void Delete(PageWindow window)
    {
        PressButton(window, "DeleteVersion");
        window.Answer(Key.Y);
    }

    private static void PressButton(PageWindow window, string name)
    {
        Button button = window.Part<Button>(name);
        Assert.IsTrue(button.Focus(NavigationMethod.Tab), $"{name} cannot take the keyboard.");
        window.Press(Key.Enter);
    }

    private static bool OnTheSelectedRow(PageWindow window, ListBox list) =>
        list.SelectedItem is { } item && ReferenceEquals(window.Focused, list.ContainerFromItem(item));

    // Answers No, and says the page and what has the keyboard, then and once
    // the system has made the window the active one.
    private static string AfterNo(PageWindow window)
    {
        window.Answer(Key.N);
        string page = window.Board.Shell.Navigator.Current?.Page.ToString() ?? "nothing";
        string first = window.FocusedId;
        window.Window.Activate();
        Dispatcher.UIThread.RunJobs();
        return $"{page}, {first}, then {window.FocusedId}";
    }

    // From one choice to the next the move is the person's own, right after a
    // Space too: put back, the next Space would change the first one again.
    [TestMethod]
    public void AMoveFromOneChoiceToTheNextStays()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);

        (string After, bool OnTheNext) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            ReaderKeyboard.Of(window.Window).Within = TimeSpan.FromMinutes(1);
            window.ClickTab("Versions");
            PressButton(window, "AddVersion");
            var first = window.Part<RadioButton>("LinkedChoice");
            RadioButton next = window.View.GetVisualDescendants().OfType<RadioButton>()
                .First(choice => choice != first && choice.GroupName == first.GroupName && choice.IsEffectivelyVisible && choice.IsEffectivelyEnabled);
            first.Focus(NavigationMethod.Tab);
            window.Press(Key.Space);
            string after = Place(window);
            ReaderMovesTo(next);
            return (after, next.IsFocused);
        });

        Assert.AreEqual("Manuscript.Versions.Linked, bar True", After);
        Assert.IsTrue(OnTheNext, "The keyboard went back to the choice it had left.");
    }

    private static void ReaderMovesTo(Control control)
    {
        ControlAutomationPeer.CreatePeerForElement(control).SetFocus();
        Dispatcher.UIThread.RunJobs();
    }

    private static string Place(PageWindow window) =>
        $"{window.FocusedId}, bar {window.Part<Border>("SaveBar").IsVisible}"
        + (window.Focused is TextBox box ? $", {box.SelectedText?.Length ?? 0} selected" : string.Empty);

    private static Control ById(PageWindow window, string id) =>
        window.Window.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => AutomationProperties.GetAutomationId(control) == id)
        ?? throw new AssertFailedException($"The window has no control {id}.");

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // A manuscript whose stage needs no step, so its title can be saved.
    private static Guid Editable(DiskLibrarySession session) =>
        session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline && manuscript.CurrentStage is PaperStage.Idea or PaperStage.Draft).Id;
}