using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Deadlines;

// Postpone and Done on a copy of the example written to the test's own
// folder (#432): each writes the record that owns the row, saves the library
// through the trial's session, and a new session reading the folder back
// finds the change; the rail's Deadlines badge follows. (The read-only case
// is the view model's and the view's tests': the trial opens no read-only
// library from a folder of a test's own.)
[TestClass]
public sealed class DeadlinesDiskTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialDeadlinesDisk-" + Guid.NewGuid().ToString("N"));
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

    [TestMethod]
    public void PostponeAndDoneAreSavedAndReadBack()
    {
        string root = WriteExample();
        Guid letterId = Guid.Empty;
        Guid pilotId = Guid.Empty;
        using (DiskLibrarySession session = Open(root, LibraryKind.Example))
        {
            Assert.IsFalse(session.IsReadOnly, "The example's copy may be saved.");
            Headless.Run(() =>
            {
                ShellViewModel shell = App.CreateShell(session);
                shell.Board.Render();
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(2, shell.DeadlinesItem.Count, "The badge counts the overdue follow-up and today's reminder.");

                DeadlinesViewModel page = Visit(shell);
                DeadlineRowViewModel letter = page.Rows.Single(row => row.Title == "Draft the cover letter");
                letterId = letter.Item.ReminderId!.Value;
                Run(letter.Action(DeadlineActionKind.Postpone).RunCommand.ExecuteAsync(null));
                DeadlinePostponeViewModel choices = page.Rows.Single(row => row.Title == "Draft the cover letter").Postpone!;
                Assert.AreEqual("Postpone to Oct 23", choices.ApplyText);
                Run(choices.ApplyCommand.ExecuteAsync(null));
                Assert.AreEqual("Moved \"Draft the cover letter\" to Oct 23.", shell.Notice);
                Assert.IsTrue(BoardWindow.WaitFor(() => shell.DeadlinesItem.Count == 1, TimeSpan.FromSeconds(10)), "The badge follows the saved change.");
                Assert.AreEqual("in 7 days", page.Rows.Single(row => row.Title == "Draft the cover letter").WhenText);

                DeadlineRowViewModel pilot = page.Rows.Single(row => row.Title == "Outline the pilot study");
                pilotId = pilot.Item.ReminderId!.Value;
                Run(pilot.Action(DeadlineActionKind.Done).RunCommand.ExecuteAsync(null));
                Assert.AreEqual("Marked \"Outline the pilot study\" done.", shell.Notice);
                Assert.IsFalse(page.Rows.Any(row => row.Title == "Outline the pilot study"), "Done leaves the open groups.");
                return true;
            });
        }

        using DiskLibrarySession again = Open(root, LibraryKind.Example);
        ManuscriptReminder moved = Reminder(again, letterId);
        Assert.AreEqual(LargeLibraryFixture.Today.AddDays(7), moved.DueDate, "The new date was written to the disk.");
        ManuscriptReminder done = Reminder(again, pilotId);
        Assert.IsTrue(done.IsCompleted, "Done was written to the disk.");
        Assert.AreEqual(LargeLibraryFixture.Today, done.CompletedDate);
    }

    // The two other records a row's date lives on: Postpone on a revision
    // writes the editorial decision's deadline, and Clear Follow-up, answered
    // Yes, removes the submission's follow-up date; a new session reading the
    // folder back finds both.
    [TestMethod]
    public void ARevisionAndAFollowUpAreSavedAndReadBack()
    {
        string root = WriteExample();
        Guid decisionId = Guid.Empty;
        Guid submissionId = Guid.Empty;
        using (DiskLibrarySession session = Open(root, LibraryKind.Example))
        {
            Headless.Run(() =>
            {
                ShellViewModel shell = App.CreateShell(session);
                shell.WindowDialogs = new AnswerYes();
                DeadlinesViewModel page = Visit(shell);

                DeadlineRowViewModel revision = page.Rows.First(row => row.Kind == DeadlineKind.Revision && row.Item.DueDate.HasValue);
                decisionId = revision.Item.DecisionId!.Value;
                string title = revision.Title;
                Run(revision.Action(DeadlineActionKind.Postpone).RunCommand.ExecuteAsync(null));
                DeadlinePostponeViewModel choices = page.Rows.Single(row => row.Key == revision.Key).Postpone!;
                choices.Choices[2].IsChecked = true;
                Run(choices.ApplyCommand.ExecuteAsync(null));
                Assert.AreEqual("Moved \"" + title + "\" to Oct 30.", shell.Notice);

                DeadlineRowViewModel followUp = page.Rows.First(row => row.Kind == DeadlineKind.FollowUp);
                submissionId = followUp.Item.SubmissionId!.Value;
                Run(followUp.Action(DeadlineActionKind.ClearFollowUp).RunCommand.ExecuteAsync(null));
                Assert.AreEqual(DeadlineWords.ClearedFollowUp(followUp.Item.JournalName), shell.Notice);
                Assert.IsFalse(page.Rows.Any(row => row.Kind == DeadlineKind.FollowUp && row.Item.SubmissionId == submissionId), "The follow-up left the list.");
                return true;
            });
        }

        using DiskLibrarySession again = Open(root, LibraryKind.Example);
        List<JournalSubmission> submissions = [.. again.Manuscripts.SelectMany(manuscript => manuscript.Submissions)];
        EditorialDecisionEvent decision = submissions.SelectMany(submission => submission.Decisions).Single(candidate => candidate.Id == decisionId);
        Assert.AreEqual(LargeLibraryFixture.Today.AddDays(14), decision.RevisionDeadline, "The decision's new deadline was written to the disk.");
        Assert.IsNull(submissions.Single(submission => submission.Id == submissionId).FollowUpDate, "The cleared follow-up was written to the disk.");
    }

    // Answers Yes to every question.
    private sealed class AnswerYes : IWindowDialogs
    {
        public Task<int> AskAsync(WindowQuestion question) => Task.FromResult(0);
    }

    private static void Run(Task task) =>
        Assert.IsTrue(BoardWindow.WaitFor(() => task.IsCompleted, TimeSpan.FromSeconds(30)) && task.IsCompletedSuccessfully, "The action ended.");

    private static DeadlinesViewModel Visit(ShellViewModel shell)
    {
        Task<bool> go = shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines));
        Dispatcher.UIThread.RunJobs();
        Assert.IsTrue(go.IsCompletedSuccessfully && go.Result);
        return (DeadlinesViewModel)shell.CurrentPage!;
    }

    private static ManuscriptReminder Reminder(ILibrarySession session, Guid id) =>
        session.Manuscripts.SelectMany(manuscript => manuscript.Reminders).Single(reminder => reminder.Id == id);

    private string WriteExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        return root;
    }

    private static DiskLibrarySession Open(string root, LibraryKind kind)
    {
        var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, kind, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }
}
