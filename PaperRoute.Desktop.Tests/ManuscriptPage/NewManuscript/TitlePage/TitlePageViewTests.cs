using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript.TitlePage;

// TITLEPAGE (#425, build 10) in the window, over the example library written
// to a folder of the test's own: the From a draft row sits between the
// starting stage and the first deadline; Paste a Title Page... opens the
// panel with the keyboard in its text box; every part is named for a screen
// reader; the keyboard reaches each cell of the authors' grid in order; Enter
// is Use These Details and Esc Cancel; the welcome's chip opens the page
// with the panel ready; and the save key stops on text in the open panel.
[TestClass]
public sealed class TitlePageViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TitlePageView-" + Guid.NewGuid().ToString("N"));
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

    // The new page's parts on the example: the row in today's order, the
    // panel's parts and their names, the grid's cells by keyboard, and
    // Enter using the details.
    [TestMethod]
    public void ThePanelOpensFindsItsPartsAndUsesTheDetails()
    {
        using DiskLibrarySession session = OpenExample();

        Dictionary<string, string> facts = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(PageRequest.NewManuscript());
            var facts = new Dictionary<string, string>();
            TextBlock rowLabel = window.Part<TextBlock>("TitlePageLabel");
            facts["Row"] = rowLabel.IsEffectivelyVisible + " " + rowLabel.Text + " " + Grid.GetRow(rowLabel)
                + " stage " + Grid.GetRow(window.Part<TextBlock>("StartingStageLabel"))
                + " deadline " + Grid.GetRow(window.Part<TextBlock>("FirstDeadlineLabel"));
            Button paste = window.Part<Button>("PasteTitlePage");
            facts["Paste"] = paste.IsEffectivelyEnabled + " " + paste.Content + " | " + window.Part<TextBlock>("ProposalLine").Text;
            facts["Clear"] = window.Part<Button>("ClearProposal").IsEffectivelyVisible.ToString();
            facts["Panel.Before"] = window.Part<Border>("TitlePagePanelBox").IsEffectivelyVisible.ToString();

            window.Click(paste);
            Settle(window);
            facts["Panel"] = window.Part<Border>("TitlePagePanelBox").IsEffectivelyVisible + " " + AutomationProperties.GetName(window.Part<Border>("TitlePagePanelBox"));
            facts["Focus.Open"] = window.FocusedId;
            facts["Summary.Empty"] = window.Part<TextBlock>("TitlePageSummary").Text ?? string.Empty;

            TitlePagePanel panel = window.Part<Button>("PasteTitlePage").DataContext as TitlePagePanel ?? throw new AssertFailedException("The row's data context is not the panel.");
            panel.SourceText = TitlePageModelTests.WordTitlePage;
            Settle(window);

            foreach (string name in new[] { "SourceBox", "ProposedTitleBox", "AbstractBox", "KeywordsBox", "UnplacedBox" })
            {
                TextBox box = window.Part<TextBox>(name);
                facts["Name." + name] = box.IsEffectivelyVisible + " " + AutomationProperties.GetName(box);
            }

            facts["Grid"] = AutomationProperties.GetName(window.Part<ItemsControl>("AuthorGrid")) + " " + window.View.GetVisualDescendants().OfType<Grid>().Count(grid => grid.Name == "AuthorRow");
            facts["Headings"] = string.Join(",", window.Part<Grid>("AuthorColumns").Children.OfType<TextBlock>().Select(block => block.Text));
            facts["Summary"] = window.Part<TextBlock>("TitlePageSummary").Text ?? string.Empty;

            // The keyboard walks the first row's cells in the columns' order,
            // then the second row's first; each is named for a screen reader.
            CheckBox firstUse = window.View.GetVisualDescendants().OfType<CheckBox>().First(box => box.Name == "UseBox");
            firstUse.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            var walk = new List<string> { FocusedName(window) };
            for (int i = 0; i < 4; i++)
            {
                window.Press(Key.Tab);
                walk.Add(FocusedName(window));
            }

            facts["Walk"] = string.Join(" | ", walk);
            facts["Library.Name"] = AutomationProperties.GetName(window.View.GetVisualDescendants().OfType<TextBlock>().First(block => block.Name == "LibraryCell")) ?? string.Empty;

            // The Library cell is no keyboard stop: the Author cell's help
            // text carries it. Enter in a cell of the grid does not use the
            // details, as today's grid kept Enter for itself.
            TextBox firstAuthor = window.View.GetVisualDescendants().OfType<TextBox>().First(box => box.Name == "AuthorBox");
            facts["Author.Help"] = AutomationProperties.GetHelpText(firstAuthor) ?? string.Empty;
            firstAuthor.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Settle(window);
            facts["Panel.AfterGridEnter"] = window.Part<Border>("TitlePagePanelBox").IsEffectivelyVisible + " " + window.Page.Copy.Working.Authors.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);

            // Enter in the keywords box is Use These Details.
            TextBox keywords = window.Part<TextBox>("KeywordsBox");
            keywords.Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Settle(window);
            facts["Panel.AfterUse"] = window.Part<Border>("TitlePagePanelBox").IsEffectivelyVisible.ToString();
            facts["Title.AfterUse"] = window.TitleBox.Text ?? string.Empty;
            facts["Line.AfterUse"] = window.Part<TextBlock>("ProposalLine").Text + " | " + window.Part<Button>("ClearProposal").IsEffectivelyVisible;
            facts["Focus.AfterUse"] = window.FocusedId;
            facts["Bar"] = window.Part<Border>("SaveBar").IsEffectivelyVisible.ToString();

            // Esc closes a panel opened again, changing nothing.
            window.Click(window.Part<Button>("PasteTitlePage"));
            Settle(window);
            window.Press(Key.Escape);
            Settle(window);
            facts["Panel.AfterEsc"] = window.Part<Border>("TitlePagePanelBox").IsEffectivelyVisible.ToString();
            facts["Authors.AfterEsc"] = window.Page.Copy.Working.Authors.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return facts;
        });

        void Expect(string key, string expected) => Assert.AreEqual(expected, facts[key], key);

        Expect("Row", "True From a draft 3 stage 2 deadline 4");
        Expect("Paste", "True Paste a Title Page... | " + TitlePagePanel.NoProposal);
        Expect("Clear", "False");
        Expect("Panel.Before", "False");
        Expect("Panel", "True Paste a title page");
        Expect("Focus.Open", "Manuscript.New.TitlePage.Source");
        Expect("Summary.Empty", TitlePagePanel.PasteFirst);
        Expect("Name.SourceBox", "True Title page text");
        Expect("Name.ProposedTitleBox", "True Proposed title");
        Expect("Name.AbstractBox", "True Proposed abstract");
        Expect("Name.KeywordsBox", "True Proposed keywords");
        Expect("Name.UnplacedBox", "True Text that was not placed");
        Expect("Grid", "Proposed authors 3");
        Expect("Headings", "Use,Author,Affiliations,Corresponding,Library");
        StringAssert.StartsWith(facts["Summary"], "Found: title · 3 authors");
        Expect("Walk", "Use, author 1 | Author, author 1 | Affiliations, author 1 | Corresponding, author 1 | Use, author 2");
        Expect("Library.Name", "Library, author 1: New author");
        Expect("Author.Help", "Library, author 1: New author");
        Expect("Panel.AfterGridEnter", "True 0");
        Expect("Panel.AfterUse", "False");
        Expect("Title.AfterUse", TitlePageModelTests.Title);
        Expect("Line.AfterUse", "Will add 3 authors, the abstract, and 3 keywords. | True");
        Expect("Focus.AfterUse", "Manuscript.New.PasteTitlePage");
        Expect("Bar", "True");
        Expect("Panel.AfterEsc", "False");
        Expect("Authors.AfterEsc", "3");
    }

    // The welcome's Paste a title page chip opens the new page with the
    // panel open and the keyboard in its text box.
    [TestMethod]
    public void TheWelcomeChipOpensThePanelWithTheKeyboardInIt()
    {
        var session = new NewPageSession();

        (bool open, string focused) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            Button chip = window.Board.Find<WelcomeView>("Welcome").FindControl<Button>("WelcomePasteTitlePage")!;
            window.Click(chip);
            BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit);
            Settle(window);
            return (window.Part<Border>("TitlePagePanelBox").IsEffectivelyVisible, window.FocusedId);
        });

        Assert.IsTrue(open, "The chip did not open the panel.");
        Assert.AreEqual("Manuscript.New.TitlePage.Source", focused, "The keyboard is not in the panel's text box.");
    }

    // The save key with text in the open panel writes nothing: the line under
    // the panel's buttons says why, and Use These Details takes the keyboard.
    [TestMethod]
    public void TheSaveKeyStopsOnTextInTheOpenPanel()
    {
        using DiskLibrarySession session = OpenExample();

        Dictionary<string, string> facts = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(PageRequest.NewManuscript());
            window.TypeInTitle("A Study Typed First");
            window.Click(window.Part<Button>("PasteTitlePage"));
            Settle(window);
            TitlePagePanel panel = window.Part<Button>("PasteTitlePage").DataContext as TitlePagePanel ?? throw new AssertFailedException("The row's data context is not the panel.");
            panel.SourceText = TitlePageModelTests.WordTitlePage;
            Settle(window);
            window.Part<TextBox>("SourceBox").Focus(NavigationMethod.Tab);
            Dispatcher.UIThread.RunJobs();
            Control view = window.View;
            TextBlock unfinished = window.Part<TextBlock>("TitlePageUnfinished");
            var facts = new Dictionary<string, string>
            {
                ["Before"] = unfinished.IsEffectivelyVisible + " " + panel.HasInput + " " + window.Page.HasUnsavedWork,
            };

            window.Press(Key.S, RawInputModifiers.Control);
            window.WaitForSave();
            Settle(window);
            facts["Page"] = window.Page.IsNewManuscript + " " + session.Manuscripts.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + ReferenceEquals(view, window.View);
            facts["Problems"] = string.Join(" | ", window.Page.Problems.Select(problem => problem.Field + ": " + problem.Message));
            facts["Panel"] = window.Part<Border>("TitlePagePanelBox").IsEffectivelyVisible + " " + panel.IsOpen + " " + panel.HasInput;
            facts["Line"] = unfinished.IsEffectivelyVisible + " " + unfinished.Text;
            facts["Focus"] = window.FocusedId;
            return facts;
        });

        void Expect(string key, string expected) => Assert.AreEqual(expected, facts[key], key);

        Expect("Before", "False True True");
        Expect("Page", "True 7 True");
        Expect("Problems", TitlePagePanel.EditorField + ": " + TitlePagePanel.Unfinished);
        Expect("Panel", "True True True");
        Expect("Line", "True " + TitlePagePanel.Unfinished);
        Expect("Focus", "Manuscript.New.TitlePage.Use");
    }

    // ---- Pictures for people to look at ----

    [TestMethod]
    public void ThePanelIsSavedInLight() => SavePicture(ThemeVariant.Light, "light");

    [TestMethod]
    public void ThePanelIsSavedInDark() => SavePicture(ThemeVariant.Dark, "dark");

    private void SavePicture(ThemeVariant variant, string theme)
    {
        using DiskLibrarySession session = OpenExample();

        string path = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, variant: variant, height: 1100);
            window.Go(PageRequest.NewManuscript() with { Section = TitlePagePanel.RequestKey });
            TitlePagePanel panel = window.Page.Sections.OfType<OverviewSection>().Single().TitlePage;
            panel.SourceText = TitlePageModelTests.WordTitlePage;
            Settle(window);
            Easing.WaitUntilSteady(window.Window);
            return Pictures.Save(window.Window, "manuscript-page-new-title-page-" + theme, TestContext);
        });

        Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
        TestContext.WriteLine(path);
    }

    private static string FocusedName(PageWindow window) =>
        window.Focused is Control control ? AutomationProperties.GetName(control) ?? control.Name ?? control.GetType().Name : "nothing";

    // The panel's keyboard moves wait for the layout (TitlePageRow.axaml.cs).
    private static void Settle(PageWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        window.Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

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
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }
}
