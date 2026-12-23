using System.Globalization;
using Avalonia.Input;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.DateBoxes;

// A date typed in any date box of the window is never lost (#427, build 12,
// DATEBOXES): the toolkit's box takes typed text only when the keyboard
// leaves it, so each test types a date, keeps the keyboard in the box, and
// does one thing a person can do from there; then, if the editor is still
// open, its button and Save. A new session reads the date from the disk. On
// the example library, written to a folder of the test's own.
[TestClass]
public sealed class DateBoxKeepTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-DateBoxKeep-" + Guid.NewGuid().ToString("N"));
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

    // Ctrl+S with the keyboard in the box.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void CtrlSKeepsATypedDate(DateBoxPlace place) => Keeps(place, stage =>
    {
        stage.Window.Press(Key.S, RawInputModifiers.Control);
        stage.Settle();
    });

    // Command+S, bound as on a Mac.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void CommandSKeepsATypedDate(DateBoxPlace place) => Keeps(
        place,
        stage =>
        {
            stage.Window.Press(Key.S, RawInputModifiers.Meta);
            stage.Settle();
        },
        macKeys: true);

    // Enter in the box is the editor's button, as the old windows'
    // AcceptButton was over their date pickers: the editor closes.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void EnterKeepsATypedDate(DateBoxPlace place) => Keeps(place, stage =>
    {
        stage.Window.Press(Key.Enter);
        stage.Settle();
        if (place != DateBoxPlace.NewDeadline)
        {
            Assert.IsFalse(stage.IsEditorOpen, $"{place}: Enter did not press the editor's button; the box holds {stage.Held:d}.");
        }
    });

    // The editor's button.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void TheButtonKeepsATypedDate(DateBoxPlace place) => Keeps(place, stage => stage.ClickKeep());

    // Leaving the page by its key, the keyboard still in the box: the page
    // asks, and Yes keeps the date. The Deadlines page stays, and its notice
    // offers Save.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void LeavingThePageKeepsATypedDate(DateBoxPlace place) => Keeps(place, stage =>
    {
        PageKey page = stage.Shell.Navigator.Current!.Page;
        stage.Window.Press(Key.D1, RawInputModifiers.Control);
        if (stage.IsOnDeadlines)
        {
            Assert.AreEqual(page, stage.Shell.Navigator.Current!.Page, $"{place}: the page was left and the date dropped with no question.");
            return;
        }

        AnswerYes(stage);
    });

    // Closing the window, the keyboard still in the box: the page asks, and
    // Yes keeps the date.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void ClosingTheWindowKeepsATypedDate(DateBoxPlace place) => Keeps(place, stage =>
    {
        stage.Window.Window.Close();
        if (stage.IsOnDeadlines)
        {
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(stage.Window.Window.IsVisible, $"{place}: the window closed and the date was dropped with no question.");
            return;
        }

        AnswerYes(stage);
    });

    private static void AnswerYes(DateBoxStage stage)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => stage.Window.Question is not null, TimeSpan.FromSeconds(3)), $"{stage.Place}: the page did not ask; the date was dropped.");
        stage.Window.Answer(Key.Y);
        stage.Settle();
    }

    // Types the date, does the thing, and does what a person does with an
    // editor still open; then a new session reads the date from the disk.
    private void Keeps(DateBoxPlace place, Action<DateBoxStage> gesture, bool macKeys = false)
    {
        using (DiskLibrarySession session = Open(write: true))
        {
            DateBoxStage.Prepare(session);
            Headless.Run(() =>
            {
                using DateBoxStage stage = DateBoxStage.Open(session, place, macKeys);
                Assert.IsTrue(place == DateBoxPlace.NewDeadline || !stage.HoldsAChange(), $"{place}: an untouched box is an unsaved change.");
                stage.Type(DateBoxStage.Written(DateBoxStage.Wanted));
                gesture(stage);
                if (stage.Window.Window.IsVisible)
                {
                    stage.Finish();
                }
            });
        }

        using DiskLibrarySession again = Open(write: false);
        Assert.AreEqual(DateBoxStage.Wanted.ToString("d", CultureInfo.InvariantCulture), DateBoxStage.Read(again.Manuscripts, place)?.ToString("d", CultureInfo.InvariantCulture), $"{place}: the date typed is not on the disk.");
    }

    private DiskLibrarySession Open(bool write)
    {
        if (write)
        {
            LargeLibraryFixture.WriteExample(_root);
        }

        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
