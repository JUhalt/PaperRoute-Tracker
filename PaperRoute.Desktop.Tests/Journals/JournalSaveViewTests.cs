using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Journals;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// Saving on the Journals page (#587, MACKEYS 3, 4 and 5), in the app's own
// window on the example written to the test's own folder: the keyboard stays
// on the button it was on, though the checklist's and the metrics' rows are
// built anew; a row kept with Enter is said to be unsaved where the person
// is, with Save in view; and a save that stops shows the box and its line
// together.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class JournalSaveViewTests : StorageCheckedTests
{
    private const string Letters = "Fictional Psychological Letters";
    private const string OpenPsychology = "Fictional Open Psychology";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-JournalSave-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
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

    [TestMethod]
    [DataRow(Letters, "RequirementList", "EditRequirement", 1)]
    [DataRow(Letters, "RequirementList", "RemoveRequirement", 2)]
    [DataRow(Letters, "RequirementList", "MoveRequirementDown", 0)]
    [DataRow(OpenPsychology, "YourFactList", "EditMetric", 1)]
    [DataRow(OpenPsychology, "OpenFactList", "RemoveFact", 2)]
    public void SaveLeavesTheKeyboardOnTheSameRowsSameButton(string journal, string list, string button, int row)
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            (JournalsView view, JournalsViewModel page) = Show(board, journal);
            ItemsControl rows = Find<ItemsControl>(view, list);
            page.Editor.Notes = "Changed before the save.";
            Button before = Named<Button>(rows, button)[row];
            before.Focus(NavigationMethod.Tab);
            Assert.AreSame(before, board.Focused());

            Save(board, session, page);
            Button after = Named<Button>(rows, button)[row];
            Assert.AreNotSame(before, after, "The rows were not built anew: this test shows nothing.");
            Assert.AreSame(after, board.Focused(), "The save took the keyboard from the row.");
            Assert.IsNull(StoppedSaveViewTests.OutOfView(after));
            return true;
        });
    }

    // The buttons outside the rows, and a row still open, which Save keeps
    // first: its Edit has the keyboard, as after Enter.
    [TestMethod]
    public void SaveLeavesTheKeyboardOnAddAndOnTheRowItKept()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            (JournalsView view, JournalsViewModel page) = Show(board, Letters);
            foreach (string name in new[] { "AddRequirement", "AddMetric", "SaveJournal" })
            {
                page.Editor.Notes += " Changed.";
                Button button = Find<Button>(view, name);
                button.Focus(NavigationMethod.Tab);
                Save(board, session, page);
                Assert.AreSame(button, board.Focused(), $"After a save from {name}.");
            }

            ItemsControl rows = Find<ItemsControl>(view, "RequirementList");
            Named<Button>(rows, "EditRequirement")[1].Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(board.Window, " (signed)");
            Save(board, session, page);
            Assert.AreSame(Named<Button>(rows, "EditRequirement")[1], board.Focused(), "After a save with a row open.");
            return true;
        });
    }

    // A name being typed goes on after a save: the box has the keyboard with
    // its caret where it was, and the next letters replace nothing.
    [TestMethod]
    public void SaveLeavesTheCaretInTheNameBeingTyped()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            (JournalsView view, JournalsViewModel page) = Show(board, Letters);
            TextBox name = Find<TextBox>(view, "NameBox");
            name.Focus(NavigationMethod.Tab);
            name.CaretIndex = name.Text!.Length;
            Keyboard.Type(board.Window, " and");
            Save(board, session, page);
            Assert.AreSame(name, board.Focused(), "The save took the keyboard from the name.");
            Keyboard.Type(board.Window, " Notes");
            Assert.AreEqual(Letters + " and Notes", name.Text);
            return true;
        });
    }

    [TestMethod]
    [DataRow(1208.0, 726.0)]
    [DataRow(960.0, 680.0)]
    public void ARowKeptWithEnterIsSaidToBeUnsavedInView(double width, double height)
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, width: width, height: height);
            (JournalsView view, JournalsViewModel page) = Show(board, Letters);
            TextBlock unsaved = Find<TextBlock>(view, "UnsavedLine");
            Assert.IsFalse(unsaved.IsEffectivelyVisible, "The line shows with nothing changed.");
            double fields = Find<ScrollViewer>(view, "DetailScroller").Bounds.Height;

            Button add = Find<Button>(view, "AddRequirement");
            add.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(board.Window, "Ethics statement");
            board.Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.IsNull(page.Editor.Requirements.Open, "Enter did not keep the row.");
            Assert.IsTrue(unsaved.IsEffectivelyVisible, "Nothing says that the requirement still has to be saved.");
            Assert.AreEqual("Unsaved changes. Save keeps them.", unsaved.Text);
            Assert.AreEqual(fields, Find<ScrollViewer>(view, "DetailScroller").Bounds.Height, 0.5, "The line moved the fields.");
            Assert.AreEqual(AutomationLiveSetting.Polite, PaperRoute.Desktop.Shared.WindowVoice.LiveSettingOf(unsaved));
            foreach (Control control in new Control[] { unsaved, Find<Button>(view, "SaveJournal"), Find<Button>(view, "CancelJournal"), Named<Button>(Find<ItemsControl>(view, "RequirementList"), "EditRequirement")[^1] })
            {
                Assert.IsNull(StoppedSaveViewTests.OutOfView(control));
            }

            Save(board, session, page);
            Assert.IsFalse(unsaved.IsEffectivelyVisible, "The line stayed after the save.");

            page.AddCommand.Execute(null);
            page.Editor.Name = "Annals of Typing";
            Dispatcher.UIThread.RunJobs();
            Assert.AreEqual("Unsaved changes. Save adds the journal.", unsaved.Text);
            Assert.AreEqual(fields, Find<ScrollViewer>(view, "DetailScroller").Bounds.Height, 0.5, "The line of a new journal moved the fields.");
            page.CancelCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(unsaved.IsEffectivelyVisible);
            return true;
        });
    }

    // Save stopped on a box: the box has the keyboard and its line is in
    // view with it, also the line at the foot of an open metric.
    [TestMethod]
    [DataRow(1208.0, 726.0, DisplayName = "StoppedAt1208")]
    [DataRow(960.0, 680.0, DisplayName = "StoppedAt960")]
    public void AStoppedSaveShowsTheBoxAndItsLineTogether(double width, double height)
    {
        var problems = new List<string>();
        foreach (string stop in new[] { "name", "homepage", "portal", "requirement", "metric value", "metric link" })
        {
            using DiskLibrarySession session = Open();
            problems.AddRange(Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, width: width, height: height);
                (JournalsView view, JournalsViewModel page) = Show(board, Letters);
                Find<Button>(view, "AddMetric").Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                (string box, string line) = Stop(page, stop);
                Dispatcher.UIThread.RunJobs();
                board.Press(Key.S, RawInputModifiers.Control);
                Dispatcher.UIThread.RunJobs();

                Control shown = Shown<TextBox>(view, box);
                var found = new List<string>();
                if (!ReferenceEquals(shown, board.Focused()))
                {
                    found.Add($"{stop}: the keyboard is on {board.Focused()}.");
                }

                found.AddRange(new[] { StoppedSaveViewTests.OutOfView(shown), StoppedSaveViewTests.OutOfView(Shown<TextBlock>(view, line)) }
                    .OfType<string>().Select(problem => stop + ": " + problem));
                return found;
            }));
        }

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    private static (string Box, string Line) Stop(JournalsViewModel page, string stop)
    {
        switch (stop)
        {
            case "name":
                page.Editor.Name = string.Empty;
                return ("NameBox", "NameProblem");

            case "homepage":
                page.Editor.HomepageUrl = "ftp://example.org";
                return ("HomepageBox", "HomepageProblem");

            case "portal":
                page.Editor.SubmissionPortalUrl = "ftp://example.org";
                return ("PortalBox", "PortalProblem");

            case "requirement":
                page.Editor.Requirements.AddCommand.Execute(null);
                return ("RequirementTitleBox", "RequirementProblem");

            case "metric value":
                page.Editor.Metrics.AddCommand.Execute(null);
                return ("MetricValueBox", "MetricProblem");

            default:
                page.Editor.Metrics.AddCommand.Execute(null);
                page.Editor.Metrics.OpenRow!.Value = "2.5";
                page.Editor.Metrics.OpenRow.Url = "ftp://example.org";
                return ("MetricUrlBox", "MetricProblem");
        }
    }

    // Ctrl+S, and the page once the save has ended.
    private static void Save(BoardWindow board, DiskLibrarySession session, JournalsViewModel page)
    {
        board.Press(Key.S, RawInputModifiers.Control);
        Assert.IsTrue(BoardWindow.WaitFor(() => !session.IsWorking && !page.IsSaving && !page.Editor.IsEdited, TimeSpan.FromSeconds(30)), "Save did not write the journal.");
        Dispatcher.UIThread.RunJobs();
    }

    private DiskLibrarySession Open()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    private static (JournalsView View, JournalsViewModel Page) Show(BoardWindow board, string journal)
    {
        Assert.IsTrue(board.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals)).GetAwaiter().GetResult(), "The page did not open.");
        Dispatcher.UIThread.RunJobs();
        JournalsView view = board.Window.GetVisualDescendants().OfType<JournalsView>().Single(shown => shown.IsEffectivelyVisible);
        var page = (JournalsViewModel)view.DataContext!;
        page.SelectedRow = page.Rows.Single(row => row.Text.EndsWith(journal, StringComparison.Ordinal));
        Dispatcher.UIThread.RunJobs();
        return (view, page);
    }

    private static T Find<T>(JournalsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Journals page has no {typeof(T).Name} named {name}.");

    private static T Shown<T>(JournalsView view, string name)
        where T : Control =>
        view.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"The Journals page shows no {typeof(T).Name} named {name}.");

    private static List<T> Named<T>(ItemsControl list, string name)
        where T : Control =>
        [.. list.GetVisualDescendants().OfType<T>().Where(control => control.Name == name)];
}
