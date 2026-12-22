using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Library;

// The Library page's Authors & Affiliations view in the app's own window
// (#430, build 15, LIBAUTHORS), shown headless on the example written to the
// test's own folder: every part named for a screen reader in Light and in
// Dark, the panels' fields in today's order; the keyboard (Add Author, Enter
// saves, Esc cancels) with the person saved to the disk and read back; and
// the manuscript page showing the edited names and affiliations the next
// time it opens.
[TestClass]
public sealed class AuthorsAffiliationsViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialAuthorsView-" + Guid.NewGuid().ToString("N"));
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

    // The view on the example: the intro, the two tabs, the three people
    // and the one affiliation named for a screen reader; Edit opens the
    // person's fields in today's order with their names under a level-2
    // heading; the Affiliations tab's panel likewise.
    [TestMethod]
    public void TheExampleShowsItsPeopleAndAffiliationsInLightAndDark()
    {
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            string root = WriteExample();
            using DiskLibrarySession session = Open(root);
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                AuthorsAffiliationsView view = ShowAuthors(window);
                var model = (AuthorsAffiliationsViewModel)view.DataContext!;

                Assert.AreEqual(AuthorsAffiliationsViewModel.Intro, Find<TextBlock>(view, "AuthorsIntro").Text);
                Assert.AreEqual("Authors", AutomationProperties.GetName(Find<TabItem>(view, "AuthorsTab")));
                Assert.AreEqual("Affiliations", AutomationProperties.GetName(Find<TabItem>(view, "AffiliationsTab")));
                ListBox people = Find<ListBox>(view, "AuthorList");
                Assert.AreEqual("Authors", AutomationProperties.GetName(people));
                List<ListBoxItem> rows = [.. people.GetVisualDescendants().OfType<ListBoxItem>()];
                Assert.HasCount(3, rows);
                StringAssert.StartsWith(AutomationProperties.GetName(rows[0]), "Avery Example  •  Me, ");
                foreach (string id in new[] { "AddAuthor", "EditAuthor", "DeleteAuthor" })
                {
                    Assert.IsTrue(Find<Button>(view, id).IsEffectivelyVisible, id + " is shown.");
                }

                Assert.IsFalse(view.GetVisualDescendants().OfType<Button>().Any(button => (button.Content as string)?.StartsWith("ORCID", StringComparison.Ordinal) == true), "No ORCID... button that cannot work.");
                Assert.AreEqual(AuthorsAffiliationsViewModel.AuthorNothing, Find<TextBlock>(view, "AuthorNothing").Text);

                model.SelectedAuthor = model.Authors[1];
                window.Click(Find<Button>(view, "EditAuthor"));
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(Find<StackPanel>(view, "AuthorFields").IsEffectivelyVisible);
                Assert.AreEqual(2, AutomationProperties.GetHeadingLevel(Find<TextBlock>(view, "AuthorHeading")));
                Assert.AreEqual("Edit Author", Find<TextBlock>(view, "AuthorHeading").Text);
                Assert.AreEqual("Jordan", Find<TextBox>(view, "GivenBox").Text);
                CollectionAssert.AreEqual(
                    new[] { "Given name", "Middle name", "Family name", "Suffix", "Display override", "ORCID iD", "Notes" },
                    Find<StackPanel>(view, "AuthorFields").GetVisualDescendants().OfType<TextBox>().Select(box => AutomationProperties.GetName(box) ?? string.Empty).ToArray());
                Assert.AreEqual("This is me", Find<CheckBox>(view, "IsMeBox").Content);
                Assert.IsTrue(Find<Button>(view, "SaveAuthor").IsEffectivelyEnabled);
                Assert.AreSame(Find<TextBox>(view, "GivenBox"), window.Focused(), "Edit puts the keyboard in the first box.");

                window.Press(Key.Escape);
                Dispatcher.UIThread.RunJobs();
                Assert.IsFalse(model.IsAuthorOpen, "Esc closes the panel.");

                model.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
                Dispatcher.UIThread.RunJobs();
                ListBox places = Find<ListBox>(view, "AffiliationList");
                Assert.AreEqual("Affiliations", AutomationProperties.GetName(places));
                ListBoxItem place = places.GetVisualDescendants().OfType<ListBoxItem>().Single();
                Assert.AreEqual("Department of Psychology — Example University — Exampleton, Used by 0 manuscript authors", AutomationProperties.GetName(place));
                model.SelectedAffiliation = model.Affiliations[0];
                window.Click(Find<Button>(view, "EditAffiliation"));
                Dispatcher.UIThread.RunJobs();
                CollectionAssert.AreEqual(
                    new[] { "Institution", "Department", "City", "State / region", "Country", "Notes" },
                    Find<StackPanel>(view, "AffiliationFields").GetVisualDescendants().OfType<TextBox>().Select(box => AutomationProperties.GetName(box) ?? string.Empty).ToArray());
                Assert.AreEqual(2, AutomationProperties.GetHeadingLevel(Find<TextBlock>(view, "AffiliationHeading")));
                return true;
            });
        }
    }

    // The keyboard: Add Author puts it in Given name; Enter with no name
    // keeps it there with today's words; Enter with a name saves the person
    // to the disk, the panel closes and the keyboard is back on the list.
    [TestMethod]
    public void TheKeyboardAddsAPersonAndTheDiskHoldsIt()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            AuthorsAffiliationsView view = ShowAuthors(window);
            var model = (AuthorsAffiliationsViewModel)view.DataContext!;

            window.Click(Find<Button>(view, "AddAuthor"));
            Dispatcher.UIThread.RunJobs();
            TextBox given = Find<TextBox>(view, "GivenBox");
            Assert.AreSame(given, window.Focused(), "Add Author puts the keyboard in Given name.");
            Assert.AreEqual("Add Author", Find<TextBlock>(view, "AuthorHeading").Text);

            Find<TextBox>(view, "MiddleBox").Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "Q");
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Enter a name or a display-name override.", Find<TextBlock>(view, "NameProblem").Text);
            Assert.IsTrue(Find<TextBlock>(view, "NameProblem").IsEffectivelyVisible);
            Assert.AreSame(given, window.Focused(), "Save gives the keyboard to Given name.");
            Assert.IsFalse(Find<ListBox>(view, "AuthorList").IsEffectivelyEnabled, "The list waits while the panel holds edits.");

            Keyboard.Type(window.Window, "Morgan");
            Find<TextBox>(view, "OrcidBox").Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "0000-0002-1825-0097");
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking && !model.IsSaving && !model.IsAuthorOpen, TimeSpan.FromSeconds(30)), "Enter saved the person.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Morgan Q", model.SelectedAuthor?.Name);
            Assert.IsInstanceOfType<ListBoxItem>(window.Focused(), "The keyboard is back on the list.");
            return true;
        });

        using DiskLibrarySession again = Open(root);
        AuthorRecord morgan = again.AuthorLibrary!.Authors.Single(author => author.GivenName == "Morgan");
        Assert.AreEqual("Q", morgan.MiddleName);
        Assert.AreEqual("0000-0002-1825-0097", morgan.Orcid);
    }

    // A double-click on a row opens its panel on that record, as today's
    // lists' DoubleClick does (AuthorLibraryForm.vb:255-256, 350-351); one
    // click selects the row and opens nothing.
    [TestMethod]
    public void ADoubleClickOnARowOpensItsPanel()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            AuthorsAffiliationsView view = ShowAuthors(window);
            var model = (AuthorsAffiliationsViewModel)view.DataContext!;
            ListBoxItem person = Find<ListBox>(view, "AuthorList").GetVisualDescendants().OfType<ListBoxItem>().ElementAt(1);

            window.Click(person);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Jordan Sample", model.SelectedAuthor?.Name);
            Assert.IsFalse(model.IsAuthorOpen, "One click selects, and opens nothing.");
            window.Click(person);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(model.IsAuthorOpen, "The double-click opened the person.");
            Assert.AreEqual("Edit Author", Find<TextBlock>(view, "AuthorHeading").Text);
            Assert.AreEqual("Jordan", Find<TextBox>(view, "GivenBox").Text);
            window.Press(Key.Escape);
            Dispatcher.UIThread.RunJobs();

            window.Click(Find<TabItem>(view, "AffiliationsTab"));
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(AuthorsAffiliationsViewModel.AffiliationsTab, model.SelectedTabIndex, "A click chose the Affiliations tab.");
            ListBoxItem place = Find<ListBox>(view, "AffiliationList").GetVisualDescendants().OfType<ListBoxItem>().Single();
            window.Click(place);
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(model.IsAffiliationOpen, "One click selects, and opens nothing.");
            window.Click(place);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(model.IsAffiliationOpen, "The double-click opened the affiliation.");
            Assert.AreEqual("Example University", Find<TextBox>(view, "InstitutionBox").Text);
            return true;
        });
    }

    // The manuscript page shows a person's and an affiliation's new names
    // the next time a manuscript opens: its Authors section reads the
    // session's author library as the Library page saved it.
    [TestMethod]
    public void TheManuscriptPageShowsTheEditedNamesNextTimeItOpens()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Authors.Count > 0 && manuscript.Location == ManuscriptLocation.Pipeline);
        AuthorRecord lead = session.AuthorLibrary!.Authors.Single(author => author.Id == paper.Authors[0].AuthorId);
        AffiliationRecord lab = session.AuthorLibrary.Affiliations[0];
        Manuscript assigned = Cloned(paper);
        assigned.Authors[0].AffiliationIds = [lab.Id];
        Assert.AreEqual(
            ManuscriptSaveOutcome.Saved,
            session.SaveManuscriptAsync(assigned, new LibraryChanges(), CancellationToken.None).GetAwaiter().GetResult().Outcome);

        (string name, string affiliations) = Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            AuthorsAffiliationsView view = ShowAuthors(window);
            var model = (AuthorsAffiliationsViewModel)view.DataContext!;
            model.SelectedAuthor = model.Authors.Single(row => row.Id == lead.Id);
            model.EditAuthorCommand.Execute(null);
            model.AuthorEditor.DisplayNameOverride = "A. Renamed";
            Saved(model.SaveAuthorCommand.ExecuteAsync(null));
            model.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
            model.SelectedAffiliation = model.Affiliations.Single(row => row.Id == lab.Id);
            model.EditAffiliationCommand.Execute(null);
            model.AffiliationEditor.Institution = "Renamed University";
            Saved(model.SaveAffiliationCommand.ExecuteAsync(null));
            Assert.IsFalse(model.HoldsEdits, "Both saves went through.");

            Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id));
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The manuscript page showed.");
            var page = (ManuscriptEditorViewModel)window.Shell.CurrentPage!;
            AuthorRow row = page.Sections.OfType<AuthorsSection>().Single().Rows[0];
            return (row.Name, row.AffiliationsText);
        });

        StringAssert.Contains(name, "A. Renamed");
        StringAssert.Contains(affiliations, "Renamed University");
    }

    // A save started on the interface thread, waited for there: its end
    // runs on this thread's dispatcher, which the wait keeps running.
    private static void Saved(Task save) =>
        Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, TimeSpan.FromSeconds(30)) && save.IsCompletedSuccessfully, "The save ended.");

    private static Manuscript Cloned(Manuscript manuscript) =>
        System.Text.Json.JsonSerializer.Deserialize<Manuscript>(System.Text.Json.JsonSerializer.Serialize(manuscript))
        ?? throw new AssertFailedException("The manuscript could not be copied.");

    private string WriteExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        return root;
    }

    // The example, read through the trial's session on the test thread,
    // before any window is made.
    private static DiskLibrarySession Open(string root)
    {
        var session = new DiskLibrarySession(
            Path.Combine(root, "data"),
            Path.Combine(root, "library"),
            root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // The Library page, opened as the rail opens it, on its Authors &
    // Affiliations tab, clicked as a person would.
    private static AuthorsAffiliationsView ShowAuthors(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Library));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator showed the Library page.");
        LibraryView library = window.Window.GetVisualDescendants().OfType<LibraryView>().Single(view => view.IsEffectivelyVisible);
        TabStripItem tab = library.GetVisualDescendants().OfType<TabStripItem>().Single(item => AutomationProperties.GetAutomationId(item) == "View.Authors");
        window.Click(tab);
        Dispatcher.UIThread.RunJobs();
        return library.GetVisualDescendants().OfType<AuthorsAffiliationsView>().Single(view => view.IsEffectivelyVisible);
    }

    private static T Find<T>(AuthorsAffiliationsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Authors & Affiliations view has no {typeof(T).Name} named {name}.");
}
