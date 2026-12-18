using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Deadlines;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.Board.Papers;

namespace PaperRoute.Desktop.Tests.Deadlines;

// The Deadlines page in the app's own window (#432), shown headless: on the
// example, written to the test's own folder and read through the trial's
// session before any window is made; and on a library held in memory, for
// the keys. The list's keys are today's (Controls\DeadlineList.vb:700-793).
[TestClass]
public sealed class DeadlinesViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialDeadlinesView-" + Guid.NewGuid().ToString("N"));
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

    // The page on the example: title, line, filter, the two commands still
    // to come (off, saying so), the four counts, the chips, the four groups
    // and their rows, each named for a screen reader; in Light and in Dark.
    [TestMethod]
    public void TheExampleOpensWithEveryPartNamed()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "deadlines-example-light"), (ThemeVariant.Dark, "deadlines-example-dark") })
        {
            using DiskLibrarySession session = OpenExample();
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                DeadlinesView view = ShowDeadlines(window);

                Assert.AreEqual("Deadlines", Find<TextBlock>(view, "PageTitle").Text);
                Assert.AreEqual(1, AutomationProperties.GetHeadingLevel(Find<TextBlock>(view, "PageTitle")));
                StringAssert.EndsWith(Find<TextBlock>(view, "PageDescription").Text, DeadlineWords.DescriptionEnd);
                TextBox filter = Find<TextBox>(view, "DeadlinesFilter");
                Assert.AreEqual("Filter deadlines", AutomationProperties.GetName(filter));
                Assert.AreEqual("Filter by manuscript or journal", filter.PlaceholderText);
                Assert.IsGreaterThanOrEqualTo(240, filter.Bounds.Width, "The filter is at least 240 wide (:96).");

                foreach (string name in new[] { "ExportCalendar", "AddReminder" })
                {
                    Button command = Find<Button>(view, name);
                    Assert.IsFalse(command.IsEffectivelyEnabled, $"{name} comes with a later step.");
                    Assert.AreEqual(DeadlineWords.BeingBuilt, AutomationProperties.GetHelpText(command));
                }

                Assert.AreEqual("Add Reminder", AutomationProperties.GetName(Find<Button>(view, "AddReminder")));
                Assert.AreEqual("At a glance", AutomationProperties.GetName(Find<ItemsControl>(view, "Glance")));
                CollectionAssert.AreEqual(
                    new[] { "1 overdue", "1 due today", "1 in the next 7 days", "0 without a date" },
                    Find<ItemsControl>(view, "Glance").GetVisualDescendants().OfType<Border>()
                        .Where(tile => tile.Classes.Contains("deadlines-tile")).Select(AutomationProperties.GetName).ToArray());
                CollectionAssert.AreEqual(
                    new[] { "All  4", "Revisions  1", "Follow-ups  1", "Reminders  2", "Preparation  0" },
                    Find<ItemsControl>(view, "Chips").GetVisualDescendants().OfType<Button>()
                        .Where(chip => chip.IsEffectivelyVisible).Select(AutomationProperties.GetName).ToArray(),
                    "Publications shows only while there is one.");

                CollectionAssert.AreEqual(
                    new[] { "OVERDUE  1", "TODAY  1", "NEXT 7 DAYS  1", "LATER  1" },
                    Headings(view).Select(heading => heading.Text).ToArray());
                Assert.IsTrue(Headings(view).All(heading => AutomationProperties.GetHeadingLevel(heading) == 2));
                List<DeadlineRowView> rows = Rows(view);
                Assert.HasCount(4, rows);
                CollectionAssert.AreEqual(
                    ((DeadlinesViewModel)view.DataContext!).Rows.Select(row => row.AccessibleName).ToArray(),
                    rows.Select(AutomationProperties.GetName).ToArray());
                StringAssert.StartsWith(AutomationProperties.GetName(rows[0]), "Overdue, 4 days ago, Follow up with Fictional Assessment Quarterly");
                Assert.IsTrue(Part<Border>(rows[0], "Stripe").IsVisible, "An overdue row has its stripe.");
                Assert.IsTrue(rows[0].IsTabStop, "The first row is the list's one tab stop.");
                Assert.IsFalse(rows.Skip(1).Any(row => row.IsTabStop));
                Assert.IsFalse(rows.SelectMany(row => row.GetVisualDescendants().OfType<Button>()).Any(button => button.IsTabStop), "A row's buttons are no tab stops.");
                Assert.AreEqual("More actions for Follow up with Fictional Assessment Quarterly", AutomationProperties.GetName(Part<Button>(rows[0], "More")));

                Easing.WaitUntilSteady(window.Window);
                Pictures.Save(window.Window, picture, TestContext);
                return true;
            });
        }
    }

    // The list's one tab stop and its keys: Tab reaches the current row;
    // Down, Up, End, Home, Right and Left move it; Tab leaves the list and
    // Shift+Tab comes back to the same row.
    [TestMethod]
    public void TheKeyboardRovesTheListAsToday()
    {
        using MemorySession session = Session();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            DeadlinesView view = ShowDeadlines(window);
            var page = (DeadlinesViewModel)view.DataContext!;

            Find<ItemsControl>(view, "Chips").GetVisualDescendants().OfType<Button>().Last(chip => chip.IsEffectivelyVisible).Focus(NavigationMethod.Tab);
            window.Press(Key.Tab);
            Assert.AreSame(page.Rows.First(), RowOf(window), "Tab goes from the chips to the list's current row.");

            window.Press(Key.Down);
            Assert.AreSame(page.Rows.ElementAt(1), RowOf(window));
            Assert.AreSame(page.Rows.ElementAt(1), page.Current);
            Assert.IsTrue(Rows(view)[1].IsTabStop && !Rows(view)[0].IsTabStop, "The tab stop moved with it.");
            window.Press(Key.End);
            Assert.AreEqual("DoneLink", (window.Focused() as Button)?.Name, "End: the Done line.");
            window.Press(Key.Home);
            Assert.AreSame(page.Rows.First(), RowOf(window));
            window.Press(Key.Up);
            Assert.AreSame(page.Rows.First(), RowOf(window), "Up stops at the first row.");
            window.Press(Key.Left);
            Assert.AreEqual("DoneLink", (window.Focused() as Button)?.Name, "Left wraps to the Done line.");
            window.Press(Key.Right);
            Assert.AreSame(page.Rows.First(), RowOf(window), "Right wraps back.");
            window.Press(Key.Down);
            window.Press(Key.Down);

            window.Press(Key.Tab);
            Assert.IsNull(RowOf(window), "Tab leaves the list.");
            window.Press(Key.Tab, RawInputModifiers.Shift);
            Assert.AreSame(page.Rows.ElementAt(2), RowOf(window), "Shift+Tab comes back to the same row.");
            return true;
        });
    }

    // Enter runs a row's first action; Space marks a reminder done, saved;
    // the keyboard stays on the row's place in the list filled again.
    [TestMethod]
    public void EnterOpensAndSpaceMarksDone()
    {
        using MemorySession session = Session();
        session.Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            DeadlinesView view = ShowDeadlines(window);
            var page = (DeadlinesViewModel)view.DataContext!;

            FocusRow(view, "Draft the cover letter");
            window.Press(Key.Space);
            Assert.IsTrue(BoardWindow.WaitFor(() => session.Library[1].Reminders[0].IsCompleted, TimeSpan.FromSeconds(10)), "Space marked the reminder done.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(1, session.SavesAsked);
            Assert.AreEqual("Marked \"Draft the cover letter\" done.", window.Shell.Notice);
            Assert.IsInstanceOfType<DeadlineRowView>(window.Focused(), "The keyboard stays in the list.");
            Assert.AreSame(page.Current, RowOf(window));

            FocusRow(view, "Follow up with Journal of Tests");
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Shell.Navigator.Current?.Page == PageKey.Manuscript, TimeSpan.FromSeconds(10)), "Enter opened the manuscript.");
            Assert.AreEqual(PageRequest.ManuscriptAt(session.Library[0].Id), window.Shell.Navigator.Current);
            return true;
        });
    }

    // The menu key opens the row's menu with every action, the first item
    // taking the keyboard; Esc gives it back to the row. Shift+F10 too.
    [TestMethod]
    public void TheMenuKeyOpensEveryActionOfTheRow()
    {
        using MemorySession session = Session();
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            DeadlinesView view = ShowDeadlines(window);
            DeadlineRowView row = FocusRow(view, "Follow up with Journal of Tests");

            window.Press(Key.Apps);
            Assert.IsTrue(row.MoreMenu.IsOpen, "The menu key opened the row's menu.");
            CollectionAssert.AreEqual(
                new[] { "Open", "Postpone...", "Clear Follow-up..." },
                row.MoreMenu.Items.OfType<MenuItem>().Select(item => item.Header as string).ToArray());
            List<MenuItem> items = [.. row.MoreMenu.Items.OfType<MenuItem>()];
            Assert.IsFalse(items[1].IsEnabled, "Postpone is off on a library that cannot be saved.");
            Assert.AreEqual(LibraryWrites.ReadOnlyLine, AutomationProperties.GetHelpText(items[1]));
            Assert.AreSame(items[0], window.Focused(), "The first item that can act takes the keyboard, not " + Describe(window.Focused()) + ".");

            window.Press(Key.Escape);
            Assert.IsFalse(row.MoreMenu.IsOpen);
            Assert.AreSame(row, window.Focused(), "Esc gives the keyboard back to the row, not " + Describe(window.Focused()) + ".");

            window.Press(Key.F10, RawInputModifiers.Shift);
            Assert.IsTrue(row.MoreMenu.IsOpen, "Shift+F10 opens it too.");
            Assert.AreSame(row.MoreMenu.Items.OfType<MenuItem>().First(), window.Focused(), "Shift+F10's menu takes the keyboard too, not " + Describe(window.Focused()) + ".");
            window.Press(Key.Escape);
            return true;
        });
    }

    // Postpone opens its date choices inside the row and takes the keyboard
    // to the chosen date; Esc closes them, changing nothing; Enter applies,
    // saves, and gives the keyboard back to the row.
    [TestMethod]
    public void PostponeOpensInTheRowAndEnterApplies()
    {
        using MemorySession session = Session();
        session.Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            DeadlinesView view = ShowDeadlines(window);
            var page = (DeadlinesViewModel)view.DataContext!;
            DeadlineRowView row = FocusRow(view, "Draft the cover letter");

            window.Click(Part<ItemsControl>(row, "Buttons").GetVisualDescendants().OfType<Button>().Single(button => (string?)button.Content == "Postpone..."));
            Dispatcher.UIThread.RunJobs();
            DeadlinePostponeView choices = row.GetVisualDescendants().OfType<DeadlinePostponeView>().Single();
            Assert.IsTrue(choices.IsEffectivelyVisible, "The date choices open in the row.");
            Assert.AreEqual("In 1 week  ·  Fri, Oct 23", (window.Focused() as RadioButton)?.Content as string, "The chosen date takes the keyboard.");
            Assert.AreEqual("Postpone to Oct 23", AutomationProperties.GetName(Part<Button>(choices, "PostponeApply")));

            window.Press(Key.Escape);
            Assert.IsFalse(page.Rows.Any(candidate => candidate.IsPostponing), "Esc closes the choices.");
            Assert.AreEqual(0, session.SavesAsked);
            Assert.IsInstanceOfType<DeadlineRowView>(window.Focused(), "And gives the keyboard back to the row.");

            page.OpenPostpone(page.Rows.Single(candidate => candidate.Title == "Draft the cover letter"));
            Dispatcher.UIThread.RunJobs();
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => session.SavesAsked == 1, TimeSpan.FromSeconds(10)), "Enter applied the date and saved.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(Today.AddDays(7), session.Library[1].Reminders[0].DueDate);
            Assert.AreEqual("Moved \"Draft the cover letter\" to Oct 23.", window.Shell.Notice);
            Assert.IsInstanceOfType<DeadlineRowView>(window.Focused(), "The keyboard is back in the list.");
            Easing.WaitUntilSteady(window.Window);
            return true;
        });
    }

    // Enter in the date field applies the date typed there, as the window's
    // AcceptButton did over its date picker (DeadlineDateForm.vb:120-142);
    // text that is no date applies nothing.
    [TestMethod]
    public void EnterInTheDateFieldAppliesTheTypedDate()
    {
        using MemorySession session = Session();
        session.Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        Headless.Run(() =>
        {
            using BoardWindow window = BoardWindow.Show(session);
            DeadlinesView view = ShowDeadlines(window);
            var page = (DeadlinesViewModel)view.DataContext!;
            page.OpenPostpone(page.Rows.Single(candidate => candidate.Title == "Draft the cover letter"));
            Dispatcher.UIThread.RunJobs();
            DeadlineRowView row = Rows(view).Single(candidate => ((DeadlineRowViewModel)candidate.DataContext!).Title == "Draft the cover letter");
            TextBox field = Part<CalendarDatePicker>(row.GetVisualDescendants().OfType<DeadlinePostponeView>().Single(), "PickedDate")
                .GetVisualDescendants().OfType<TextBox>().First();

            Assert.IsTrue(field.Focus(NavigationMethod.Tab), "The date field takes the keyboard.");
            field.Text = "no date at all";
            window.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(0, session.SavesAsked, "Text that is no date applies nothing.");
            Assert.IsTrue(page.Rows.Single(candidate => candidate.Title == "Draft the cover letter").IsPostponing, "The choices stay open.");

            field.Text = "12/1/2026";
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => session.SavesAsked == 1, TimeSpan.FromSeconds(10)), "Enter in the field applied the date and saved.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual(new DateTime(2026, 12, 1), session.Library[1].Reminders[0].DueDate);
            Assert.AreEqual("Moved \"Draft the cover letter\" to Dec 1.", window.Shell.Notice);
            return true;
        });
    }

    // On a library that cannot be saved the buttons that write are off,
    // shown, and say why.
    [TestMethod]
    public void AReadOnlyLibraryShowsTheWritesOff()
    {
        foreach ((ThemeVariant variant, string picture) in new[] { (ThemeVariant.Light, "deadlines-postpone-light"), (ThemeVariant.Dark, "deadlines-postpone-dark") })
        {
            using MemorySession session = Session();
            Headless.Run(() =>
            {
                using BoardWindow window = BoardWindow.Show(session, variant);
                DeadlinesView view = ShowDeadlines(window);
                var page = (DeadlinesViewModel)view.DataContext!;
                DeadlineRowView row = Rows(view).Single(candidate => ((DeadlineRowViewModel)candidate.DataContext!).Title == "Draft the cover letter");
                List<Button> buttons = [.. Part<ItemsControl>(row, "Buttons").GetVisualDescendants().OfType<Button>()];
                CollectionAssert.AreEqual(new[] { "Done", "Postpone..." }, buttons.Select(button => button.Content as string).ToArray());
                foreach (Button button in buttons)
                {
                    Assert.IsTrue(button.IsVisible, "Off, not hidden.");
                    Assert.IsFalse(button.IsEffectivelyEnabled);
                    Assert.AreEqual(LibraryWrites.ReadOnlyLine, ToolTip.GetTip(button));
                    Assert.AreEqual(LibraryWrites.ReadOnlyLine, AutomationProperties.GetHelpText(button));
                }

                page.OpenPostpone(page.Rows.Single(candidate => candidate.Title == "Draft the cover letter"));
                Dispatcher.UIThread.RunJobs();
                Button apply = Part<Button>(row.GetVisualDescendants().OfType<DeadlinePostponeView>().Single(), "PostponeApply");
                Assert.IsFalse(apply.IsEffectivelyEnabled, "The choices cannot apply.");
                Assert.AreEqual(LibraryWrites.ReadOnlyLine, AutomationProperties.GetHelpText(apply));
                Easing.WaitUntilSteady(window.Window);
                Pictures.Save(window.Window, picture, TestContext);
                return true;
            });
        }
    }

    // A library held in memory: an overdue follow-up, a reminder due today,
    // a revision due in ten days, and one reminder done.
    private static MemorySession Session()
    {
        Manuscript waiting = Waiting("Waiting paper", 60);
        waiting.Submissions[0].JournalName = "Journal of Tests";
        waiting.Submissions[0].FollowUpDate = Today.AddDays(-4);
        Manuscript letter = Paper("Letter paper");
        letter.Reminders.Add(new ManuscriptReminder { Title = "Draft the cover letter", DueDate = Today });
        letter.Reminders.Add(new ManuscriptReminder { Title = "Thank the reviewers", DueDate = Today.AddDays(-20), IsCompleted = true, CompletedDate = Today.AddDays(-1) });
        return new MemorySession([waiting, letter, Revision("Revision paper", 10)], Today);
    }

    // The example, written to this test's folder and read through the
    // trial's session on the test thread, before any window is made.
    private DiskLibrarySession OpenExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    // The Deadlines page, opened as the rail opens it.
    private static DeadlinesView ShowDeadlines(BoardWindow window)
    {
        Task<bool> go = window.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result, "The navigator showed the Deadlines page.");
        return window.Window.GetVisualDescendants().OfType<DeadlinesView>().Single(view => view.IsEffectivelyVisible);
    }

    private static DeadlineRowView FocusRow(DeadlinesView view, string title)
    {
        var page = (DeadlinesViewModel)view.DataContext!;
        DeadlineRowViewModel row = page.Rows.Single(candidate => candidate.Title == title);
        Assert.IsTrue(view.FocusStop(row), $"The keyboard went to \"{title}\".");
        Dispatcher.UIThread.RunJobs();
        return (DeadlineRowView)view.StopControl(row)!;
    }

    private static DeadlineRowViewModel? RowOf(BoardWindow window) => (window.Focused() as DeadlineRowView)?.DataContext as DeadlineRowViewModel;

    private static T Find<T>(DeadlinesView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Deadlines page has no {typeof(T).Name} named {name}.");

    // A focused element and its ancestors, for a failure's message.
    private static string Describe(object? focused) =>
        focused is Visual visual
            ? string.Join(" < ", new[] { visual }.Concat(visual.GetVisualAncestors()).Take(8).Select(part => part.GetType().Name + (part is Control { Name: { Length: > 0 } name } ? "#" + name : string.Empty)))
            : focused?.ToString() ?? "nothing";

    private static T Part<T>(Control control, string name)
        where T : Control =>
        control.FindControl<T>(name) ?? throw new AssertFailedException($"{control.GetType().Name} has no {typeof(T).Name} named {name}.");

    private static List<TextBlock> Headings(DeadlinesView view) =>
        [.. Find<ItemsControl>(view, "EntriesList").GetVisualDescendants().OfType<TextBlock>().Where(block => block.Classes.Contains("deadlines-heading"))];

    private static List<DeadlineRowView> Rows(DeadlinesView view) =>
        [.. Find<ItemsControl>(view, "EntriesList").GetVisualDescendants().OfType<DeadlineRowView>()];
}
