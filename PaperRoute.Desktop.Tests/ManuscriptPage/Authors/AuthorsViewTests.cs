using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Authors;

// Build 9's A1a and A1b in the window: the Authors section shown by the
// app's own shell over the example library, written to a folder of the
// test's own and read through the session (DiskLibrarySession). Its parts,
// the keys that move a row and where the keyboard goes after a move, a
// Remove and an editor's Esc, Enter in New person..., the disk round trip of
// an order, a corresponding flag, a page-made person and affiliation, and
// the read-only case. A save writes that folder only, under the assembly's
// storage guard.
[TestClass]
public sealed class AuthorsViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialAuthors-" + Guid.NewGuid().ToString("N"));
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

    // The section's tab, info line, Add Author and a row group per author,
    // each with its Edit and more button, named for screen readers.
    [TestMethod]
    public void TheExampleShowsItsAuthorRows()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (string tab, string info, string[] lines, string[] edits, string[] groups, bool addOn) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            return (
                AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty,
                window.Part<TextBlock>("AuthorInfo").Text ?? string.Empty,
                Shown<TextBlock>(window, "AuthorLine").Select(line => line.Text ?? string.Empty).ToArray(),
                Shown<Button>(window, "EditButton").Select(button => AutomationProperties.GetName(button) ?? string.Empty).ToArray(),
                window.Part<ItemsControl>("AuthorRows").GetVisualDescendants().OfType<Border>()
                    .Where(border => border.Classes.Contains("authors-row"))
                    .Select(border => AutomationProperties.GetName(border) ?? string.Empty).ToArray(),
                window.Part<Button>("AddAuthor").IsEffectivelyEnabled);
        });

        Assert.AreEqual("Authors", tab);
        Assert.AreEqual("3 structured authors. Order is manuscript-specific.", info);
        CollectionAssert.AreEqual(new[] { "1. Avery Example  •  Me  •  Corresponding", "2. Jordan Sample", "3. Riley Placeholder" }, lines);
        CollectionAssert.AreEqual(new[] { "Edit Avery Example", "Edit Jordan Sample", "Edit Riley Placeholder" }, edits);
        CollectionAssert.AreEqual(new[] { "1. Avery Example  •  Me  •  Corresponding", "2. Jordan Sample", "3. Riley Placeholder" }, groups);
        Assert.IsTrue(addOn, "Add Author is off on a library that saves.");
    }

    // The two keys on a row move it, and the keyboard stays on its Edit.
    [TestMethod]
    public void AltDownAndAltUpMoveTheFocusedAuthorAndKeepFocus()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (string[] afterDown, string focusedDown, string[] afterUp, string focusedUp) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            Shown<Button>(window, "EditButton")[0].Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();

            window.Press(Key.Down, RawInputModifiers.Alt);
            string[] down = Lines(window);
            string downFocus = FocusedEdit(window);
            window.Press(Key.Up, RawInputModifiers.Alt);
            return (down, downFocus, Lines(window), FocusedEdit(window));
        });

        CollectionAssert.AreEqual(new[] { "1. Jordan Sample", "2. Avery Example  •  Me  •  Corresponding", "3. Riley Placeholder" }, afterDown);
        Assert.AreEqual("Edit Avery Example", focusedDown);
        CollectionAssert.AreEqual(new[] { "1. Avery Example  •  Me  •  Corresponding", "2. Jordan Sample", "3. Riley Placeholder" }, afterUp);
        Assert.AreEqual("Edit Avery Example", focusedUp);
    }

    // Remove from a row's menu asks nothing, and the keyboard goes to the
    // next row's Edit.
    [TestMethod]
    public void RemoveFocusesTheNextRowsEdit()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (string[] lines, string focused, bool question) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            Button edit = Shown<Button>(window, "EditButton")[1];
            edit.Focus(NavigationMethod.Tab);
            ((AuthorRow)edit.DataContext!).RemoveCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            return (Lines(window), FocusedEdit(window), window.Question is not null);
        });

        CollectionAssert.AreEqual(new[] { "1. Avery Example  •  Me  •  Corresponding", "2. Riley Placeholder" }, lines);
        Assert.AreEqual("Edit Riley Placeholder", focused);
        Assert.IsFalse(question, "Remove asked a question.");
    }

    // The context-menu key on a row opens the row's more menu (D12).
    [TestMethod]
    public void TheMenuKeyOpensTheRowsMenu()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (bool before, bool opened) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            Button edit = Shown<Button>(window, "EditButton")[1];
            Button more = Shown<Button>(window, "MoreButton")[1];
            edit.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            bool wasOpen = more.Flyout!.IsOpen;

            window.Press(Key.Apps);
            bool isOpen = more.Flyout.IsOpen;
            more.Flyout.Hide();
            Dispatcher.UIThread.RunJobs();
            return (wasOpen, isOpen);
        });

        Assert.IsFalse(before);
        Assert.IsTrue(opened, "The context-menu key did not open the row's menu.");
    }

    // Enter held down on a row's more button opens its menu and moves nobody:
    // the order of the authors is not left to how long a key was pressed.
    [TestMethod]
    public void AHeldEnterOnTheMoreButtonMovesNoAuthor()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (string[] before, List<string> after) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            string[] first = [.. Lines(window)];
            Button more = Shown<Button>(window, "MoreButton")[1];
            more.Focus(NavigationMethod.Tab);
            var seen = new List<string>();
            for (int i = 0; i < 6; i++)
            {
                window.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                Dispatcher.UIThread.RunJobs();
                seen.Add(string.Join(" | ", Lines(window)));
            }

            window.Window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
            Dispatcher.UIThread.RunJobs();
            more.Flyout!.Hide();
            return (first, seen);
        });

        Assert.AreEqual(string.Join(Environment.NewLine, Enumerable.Repeat(string.Join(" | ", before), 6)), string.Join(Environment.NewLine, after));
    }

    // A double-click on a row's line opens its editor, as today's list did.
    [TestMethod]
    public void ADoubleClickOnARowOpensItsEditor()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (bool afterOne, string editing) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            AuthorsSection section = window.Page.Sections.OfType<AuthorsSection>().Single();
            TextBlock line = Shown<TextBlock>(window, "AuthorLine")[1];
            window.Click(line);
            Dispatcher.UIThread.RunJobs();
            bool one = section.Editor is not null;
            window.Click(line);
            Dispatcher.UIThread.RunJobs();
            return (one, section.Editor?.Row.Line ?? string.Empty);
        });

        Assert.IsFalse(afterOne, "One click opened the editor.");
        Assert.AreEqual("2. Jordan Sample", editing);
    }

    // Add Author opens the empty row with the keyboard in it (every person
    // is on this manuscript, so on New person...); Esc takes the row out and
    // the keyboard goes back to Add Author.
    [TestMethod]
    public void AddAuthorOpensARowAndEscTakesItOut()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (string message, string opened, int rowsOpen, string closed, int rowsAfter) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Click(window.Part<Button>("AddAuthor"));
            Dispatcher.UIThread.RunJobs();
            string said = window.Part<TextBlock>("PeopleMessage").Text ?? string.Empty;
            string first = window.FocusedId;
            int open = Lines(window).Length;
            window.Press(Key.Escape);
            return (said, first, open, window.FocusedId, Lines(window).Length);
        });

        Assert.AreEqual("Every author in the reusable library is already assigned to this manuscript.", message);
        Assert.AreEqual("Manuscript.Authors.NewPerson", opened);
        Assert.AreEqual(4, rowsOpen);
        Assert.AreEqual("Manuscript.Authors.Add", closed);
        Assert.AreEqual(3, rowsAfter);
    }

    // Enter in New person... adds the person, who joins the row; the
    // keyboard goes to the person picker.
    [TestMethod]
    public void EnterInNewPersonAddsThePerson()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);

        (string[] lines, string focused, bool formOpen) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            window.Click(window.Part<Button>("AddAuthor"));
            window.Click(window.Part<Button>("NewPersonButton"));
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("GivenNameBox", window.FocusedId, "The keyboard is not in New person's first box.");
            Keyboard.Type(window.Window, "Casey");
            window.Press(Key.Enter);
            return (Lines(window), window.FocusedId, window.Page.Sections.OfType<AuthorsSection>().Single().Editor?.NewPerson is not null);
        });

        Assert.AreEqual("4. Casey", lines[^1]);
        Assert.AreEqual("Manuscript.Authors.Person", focused);
        Assert.IsFalse(formOpen, "New person stayed open.");
    }

    // The disk round trip: an order, a corresponding flag, and a person and
    // an affiliation made on the page, saved through the session and read
    // back from the disk by a new one.
    [TestMethod]
    public void AuthorsMakeTheRoundTripToDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = ThreeAuthors(session);
        Guid[] before = [.. paper.Authors.Select(author => author.AuthorId)];

        (Guid person, Guid place) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            AuthorsSection section = window.Page.Sections.OfType<AuthorsSection>().Single();
            section.Rows[2].MoveUpCommand.Execute(null);
            section.Rows[2].EditCommand.Execute(null);
            section.Editor!.IsCorresponding = true;
            section.Editor.DoneCommand.Execute(null);
            section.AddAuthorCommand.Execute(null);
            AuthorEditor editor = section.Editor!;
            editor.StartNewPersonCommand.Execute(null);
            editor.NewPerson!.GivenName = "Casey";
            editor.NewPerson.FamilyName = "Trial";
            editor.NewPerson.AddCommand.Execute(null);
            editor.StartNewAffiliationCommand.Execute(null);
            editor.NewAffiliation!.Institution = "Trial Institute";
            editor.NewAffiliation.AddCommand.Execute(null);
            Guid made = editor.SelectedPerson!.Id;
            Guid madePlace = editor.Affiliations.Single(choice => choice.IsChecked).Id;
            Dispatcher.UIThread.RunJobs();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (made, madePlace);
        });

        Manuscript back = ReadBack(paper.Id);
        CollectionAssert.AreEqual(new[] { before[0], before[2], before[1], person }, back.Authors.Select(author => author.AuthorId).ToArray());
        CollectionAssert.AreEqual(new[] { false, false, true, false }, back.Authors.Select(author => author.IsCorrespondingAuthor).ToArray());
        CollectionAssert.AreEqual(new[] { place }, back.Authors[3].AffiliationIds);
        AuthorLibraryData file = new AuthorLibraryRepository(Path.Combine(_root, "data")).Load();
        Assert.AreEqual("Casey Trial", file.Authors.Single(item => item.Id == person).DisplayName);
        Assert.AreEqual("Trial Institute", file.Affiliations.Single(item => item.Id == place).Institution);
    }

    // On a library that saves nothing Add Author and every row's buttons are
    // off, and the section says why.
    [TestMethod]
    public void OnALibraryThatSavesNothingTheSectionIsOffAndSaysWhy()
    {
        (List<Manuscript> manuscripts, AuthorLibraryData library) = ExampleLibraryService.Create(Papers.Today);
        using var session = new MemorySession(manuscripts, Papers.Today, authorLibrary: library);
        Manuscript paper = ThreeAuthors(session);

        (bool addOn, bool editOn, bool moreOn, string line) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper);
            return (
                window.Part<Button>("AddAuthor").IsEffectivelyEnabled,
                Shown<Button>(window, "EditButton").Any(button => button.IsEffectivelyEnabled),
                Shown<Button>(window, "MoreButton").Any(button => button.IsEffectivelyEnabled),
                window.Part<TextBlock>("ReadOnlyLine").IsEffectivelyVisible ? window.Part<TextBlock>("ReadOnlyLine").Text ?? string.Empty : string.Empty);
        });

        Assert.IsFalse(addOn, "Add Author is on.");
        Assert.IsFalse(editOn, "A row's Edit is on.");
        Assert.IsFalse(moreOn, "A row's more button is on.");
        Assert.AreEqual("This library is read-only: nothing changed here is saved.", line);
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper)
    {
        PageWindow window = PageWindow.Show(session);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, AuthorsSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static List<T> Shown<T>(PageWindow window, string name)
        where T : Control =>
        [.. window.View.GetVisualDescendants().OfType<T>().Where(control => control.Name == name && control.IsEffectivelyVisible)];

    private static string[] Lines(PageWindow window) =>
        [.. Shown<TextBlock>(window, "AuthorLine").Select(line => line.Text ?? string.Empty)];

    // The Edit the keyboard is on, by its name, or what the keyboard is on.
    private static string FocusedEdit(PageWindow window) =>
        window.Focused is Button { Name: "EditButton" } edit ? AutomationProperties.GetName(edit) ?? string.Empty : window.FocusedId;

    private static Manuscript ThreeAuthors(ILibrarySession session) =>
        session.Manuscripts.FirstOrDefault(item => item.Location == ManuscriptLocation.Pipeline && item.Authors.Count == 3)
        ?? throw new AssertFailedException("The example has no Pipeline manuscript with three authors.");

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

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using var again = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }
}
