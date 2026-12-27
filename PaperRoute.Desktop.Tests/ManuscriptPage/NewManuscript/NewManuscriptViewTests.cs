using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;

// #425 in the window: "+ Add Manuscript" on the Board of the example library
// (written to a folder of the test's own) opens the manuscript page in its
// new state, with the dialog's heading and note, its fields in today's order
// and the saved record's header and Current stage hidden; Save there adds
// the record to the Board. On a read-only library Add is off on the Board
// and on the welcome and says why.
[TestClass]
public sealed class NewManuscriptViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-NewManuscriptView-" + Guid.NewGuid().ToString("N"));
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

    // Add on the Board opens the new page and its main parts show; Save adds
    // the record, the notice says so, and the Board shows its card.
    [TestMethod]
    public void AddOnTheBoardOpensTheNewPageAndSaveAddsItsCard()
    {
        using DiskLibrarySession session = OpenExample();

        Dictionary<string, string> facts = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            var facts = new Dictionary<string, string>();
            Button add = window.Board.Find<Button>("AddButton");
            facts["Add.Enabled"] = add.IsEffectivelyEnabled.ToString();
            window.Click(add);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit), "Add did not open the manuscript page.");
            Dispatcher.UIThread.RunJobs();

            facts["NewHeader"] = window.Part<StackPanel>("NewHeader").IsEffectivelyVisible.ToString();
            facts["NewTitle"] = window.Part<TextBlock>("NewTitle").Text ?? string.Empty;
            facts["NewTitle.Heading"] = AutomationProperties.GetHeadingLevel(window.Part<TextBlock>("NewTitle")).ToString(System.Globalization.CultureInfo.InvariantCulture);
            facts["NewHelp"] = window.Part<TextBlock>("NewHelp").Text ?? string.Empty;
            facts["Header"] = window.Part<Grid>("Header").IsEffectivelyVisible.ToString();
            facts["Title"] = window.TitleBox.IsEffectivelyVisible.ToString();
            facts["Journal"] = window.Part<TextBox>("NewJournalBox").IsEffectivelyVisible.ToString();
            facts["Journal.Name"] = AutomationProperties.GetName(window.Part<TextBox>("NewJournalBox")) ?? string.Empty;
            facts["CurrentStage"] = window.Part<ComboBox>("StageBox").IsEffectivelyVisible.ToString();
            ComboBox starting = window.Part<ComboBox>("StartingStageBox");
            facts["Starting"] = starting.IsEffectivelyVisible + " " + string.Join(",", starting.Items.Select(item => item?.ToString())) + " " + starting.SelectedItem;
            facts["Starting.Name"] = AutomationProperties.GetName(starting) ?? string.Empty;
            facts["RemindMe"] = window.Part<CheckBox>("RemindMeBox").IsEffectivelyVisible + " " + window.Part<CheckBox>("RemindMeBox").Content;
            TextBox deadline = window.Part<TextBox>("DeadlineBox");
            facts["Deadline"] = deadline.IsEffectivelyVisible + " " + deadline.IsEffectivelyEnabled + " " + deadline.PlaceholderText;
            facts["Deadline.Name"] = AutomationProperties.GetName(deadline) ?? string.Empty;
            CalendarDatePicker date = window.Part<CalendarDatePicker>("DeadlineDateBox");
            facts["Date"] = date.IsEffectivelyVisible + " " + date.IsEffectivelyEnabled;
            facts["Date.Name"] = AutomationProperties.GetName(date) ?? string.Empty;
            facts["Bar.Before"] = window.Part<Border>("SaveBar").IsEffectivelyVisible.ToString();

            window.Click(window.Part<CheckBox>("RemindMeBox"));
            facts["Deadline.AfterCheck"] = deadline.IsEffectivelyEnabled + " " + date.IsEffectivelyEnabled;
            window.TypeInTitle("A Study Begun in the Window");
            facts["Bar.After"] = window.Part<Border>("SaveBar").IsEffectivelyVisible.ToString();
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            window.Settle();
            facts["Notice"] = window.Board.Shell.Notice;
            facts["HeaderAfter"] = window.Part<Grid>("Header").IsEffectivelyVisible + " " + window.Part<TextBlock>("PageTitle").Text;
            facts["NewHeaderAfter"] = window.Part<StackPanel>("NewHeader").IsEffectivelyVisible.ToString();
            return facts;
        });

        void Expect(string key, string expected) => Assert.AreEqual(expected, facts[key], key);

        Expect("Add.Enabled", "True");
        Expect("NewHeader", "True");
        Expect("NewTitle", "Add Manuscript");
        Expect("NewTitle.Heading", "1");
        Expect("NewHelp", ManuscriptEditorViewModel.NewManuscriptHelp);
        Expect("Header", "False");
        Expect("Title", "True");
        Expect("Journal", "True");
        Expect("Journal.Name", "Target journal");
        Expect("CurrentStage", "False");
        Expect("Starting", "True Idea,Draft Draft");
        Expect("Starting.Name", "Starting stage");
        Expect("RemindMe", "True Remind me");
        Expect("Deadline", "True False e.g. Send draft to coauthors");
        Expect("Deadline.Name", "First deadline");
        Expect("Date", "True False");
        Expect("Date.Name", "First deadline due date");
        Expect("Bar.Before", "False");
        Expect("Deadline.AfterCheck", "True True");
        Expect("Bar.After", "True");
        Expect("Notice", "Added \"A Study Begun in the Window\".");
        Expect("HeaderAfter", "True A Study Begun in the Window");
        Expect("NewHeaderAfter", "False");

        Manuscript created = session.Manuscripts.Single(manuscript => manuscript.Title == "A Study Begun in the Window");
        Assert.AreEqual(ManuscriptLocation.Pipeline, created.Location);
        Assert.AreEqual("First deadline", created.Reminders.Single().Title);
        Assert.HasCount(8, session.Manuscripts);
    }

    // The new page starts in its Title box, as today's Add Manuscript dialog
    // did (AddManuscriptForm.vb: Title its first stop), by the keyboard and by
    // a click on Add. A saved record's page still starts on its section's tab
    // (ManuscriptRouteTests).
    [TestMethod]
    [DataRow("Enter")]
    [DataRow("Click")]
    public void TheNewPageStartsInItsTitleBox(string how)
    {
        using DiskLibrarySession session = OpenExample();

        string onNew = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            Button add = window.Board.Find<Button>("AddButton");
            if (how == "Enter")
            {
                add.Focus(Avalonia.Input.NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                window.Press(Avalonia.Input.Key.Enter);
            }
            else
            {
                window.Click(add);
            }

            Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit), "Add did not open the manuscript page.");
            Dispatcher.UIThread.RunJobs();
            return window.FocusedId;
        });

        Assert.AreEqual("Manuscript.Title", onNew, $"{how}: the new page did not start in its Title box.");
    }

    // On a read-only library Add is off on the Board and on the welcome,
    // and says why in its tooltip and its description (LibraryWrites).
    [TestMethod]
    public void AddIsOffOnAReadOnlyLibraryOnTheBoardAndTheWelcome()
    {
        var full = new MemorySession([Papers.Paper("A Study Already Saved")], Papers.Today);
        var empty = new MemorySession([], Papers.Today) { Kind = LibraryKind.Snapshot };

        (string board, string welcome) = Headless.Run(() =>
        {
            string Describe(Button button) =>
                button.IsEffectivelyEnabled + " | " + (ToolTip.GetTip(button) as string) + " | " + AutomationProperties.GetHelpText(button) + " | " + ToolTip.GetShowOnDisabled(button);

            string onBoard;
            using (BoardWindow window = BoardWindow.Show(full))
            {
                onBoard = Describe(window.Find<Button>("AddButton"));
            }

            using BoardWindow emptyWindow = BoardWindow.Show(empty);
            WelcomeView view = emptyWindow.Find<WelcomeView>("Welcome");
            return (onBoard, Describe(view.FindControl<Button>("WelcomeAdd")!));
        });

        Assert.AreEqual($"False | {LibraryWrites.ReadOnlyLine} | {LibraryWrites.ReadOnlyLine} | True", board);
        Assert.AreEqual($"False | {LibraryWrites.ReadOnlyLine} | {LibraryWrites.ReadOnlyLine} | True", welcome);
    }

    // Add on the welcome of an empty library that can be saved opens the new page.
    [TestMethod]
    public void AddOnTheWelcomeOpensTheNewPage()
    {
        var session = new NewPageSession();

        (bool enabled, bool isNew) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            Button add = window.Board.Find<WelcomeView>("Welcome").FindControl<Button>("WelcomeAdd")!;
            bool enabled = add.IsEffectivelyEnabled;
            window.Click(add);
            BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit);
            return (enabled, window.Page.IsNewManuscript);
        });

        Assert.IsTrue(enabled, "Add is off on the welcome of a library that can be saved.");
        Assert.IsTrue(isNew, "Add on the welcome did not open a new page.");
    }

    // The welcome's "Paste a title page" chip, as today's (Form1.Welcome.vb:124),
    // with its panel ready (TitlePageViewTests): it opens the new page on a library that can be
    // saved, and is off, saying why, on a library that cannot be saved (a
    // snapshot; a person's own library until 1.1.0-preview.1).
    [TestMethod]
    public void PasteATitlePageOnTheWelcomeOpensTheNewPage()
    {
        var session = new NewPageSession();
        var own = new MemorySession([], Papers.Today) { Kind = LibraryKind.Snapshot };

        (string off, bool enabled, bool isNew) = Headless.Run(() =>
        {
            string described;
            using (BoardWindow ownWindow = BoardWindow.Show(own))
            {
                Button offChip = ownWindow.Find<WelcomeView>("Welcome").FindControl<Button>("WelcomePasteTitlePage")!;
                described = offChip.IsEffectivelyEnabled + " | " + (ToolTip.GetTip(offChip) as string) + " | " + ToolTip.GetShowOnDisabled(offChip);
            }

            using PageWindow window = PageWindow.Show(session);
            Button chip = window.Board.Find<WelcomeView>("Welcome").FindControl<Button>("WelcomePasteTitlePage")!;
            bool on = chip.IsEffectivelyEnabled;
            window.Click(chip);
            BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit);
            return (described, on, window.Page.IsNewManuscript);
        });

        Assert.AreEqual($"False | {LibraryWrites.ReadOnlyLine} | True", off);
        Assert.IsTrue(enabled, "Paste a title page is off on the welcome of a library that can be saved.");
        Assert.IsTrue(isNew, "Paste a title page on the welcome did not open a new page.");
    }

    // ---- Pictures for people to look at ----

    [TestMethod]
    public void TheNewPageIsSavedInLight() => SavePicture(ThemeVariant.Light, "light");

    [TestMethod]
    public void TheNewPageIsSavedInDark() => SavePicture(ThemeVariant.Dark, "dark");

    private void SavePicture(ThemeVariant variant, string theme)
    {
        using DiskLibrarySession session = OpenExample();

        string path = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, variant: variant);
            window.Go(PageRequest.NewManuscript());
            window.Click(window.Part<CheckBox>("RemindMeBox"));
            window.TypeInTitle(NewManuscriptSurfaces.Title);
            Easing.WaitUntilSteady(window.Window);
            return Pictures.Save(window.Window, "manuscript-page-new-" + theme, TestContext);
        });

        Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
        TestContext.WriteLine(path);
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
