using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;

// #425 on disk: the new-manuscript page of the shell's own catalog over
// DiskLibrarySession, on a library each test writes in a temporary folder of
// its own. Discard and No on leaving leave every file byte for byte as it
// was; Save appends the new record, which a new session then reads back
// whole, its first deadline where today's app keeps it (Reminders). A
// snapshot offers no Add and writes nothing.
[TestClass]
public sealed class NewManuscriptOnDiskTests : StorageCheckedTests
{
    private string _root = string.Empty;

    private string DataDirectory => Path.Combine(_root, "data");

    private string ManagedDirectory => Path.Combine(_root, "library");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-NewManuscript-" + Guid.NewGuid().ToString("N"));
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
    public async Task SaveCreatesAndDiscardLeavesNothingOnDisk()
    {
        Manuscript first = Paper("A Study Already Saved");
        Manuscript second = Paper("Another Study Already Saved");
        WriteLibrary(first, second);
        IReadOnlyDictionary<string, string> before = FileState(_root);
        using DiskLibrarySession session = await LoadedSession();
        NewPageShell shell = await NewPageShell.Start(session);

        // Discard: an empty new page again, and not a byte written.
        ManuscriptEditorViewModel page = await shell.Add();
        shell.Overview.TitleText.Text = "A Study Thrown Away";
        shell.Overview.RemindMe = true;
        page.DiscardCommand.Execute(null);
        Assert.IsTrue(page.IsNewManuscript);
        Assert.IsEmpty(Changed(before, FileState(_root)), "Discard on a new page wrote a file.");

        // No on leaving: the page goes, and not a byte written.
        shell.Overview.TitleText.Text = "A Study Left Unsaved";
        shell.Questions.Answers.Enqueue(SaveChoice.No);
        await shell.Go(PageKey.Settings);
        Assert.IsEmpty(Changed(before, FileState(_root)), "No on leaving a new page wrote a file.");
        Assert.HasCount(2, session.Manuscripts);

        // Save: the record is appended, and every other record's text in the
        // file is as it was.
        (_, Dictionary<Guid, string> records) = Records(Path.Combine(DataDirectory, "manuscripts.json"));
        page = await shell.Add();
        Guid id = page.Copy.Working.Id;
        shell.Overview.TitleText.Text = "A Study Begun on the New Page";
        shell.Overview.NewTargetJournal.Text = "Journal of New Work";
        shell.Overview.SelectedStartingStage = shell.Overview.StartingStages[0];
        shell.Overview.RemindMe = true;
        shell.Overview.DeadlineText = "Send draft to coauthors";
        shell.Overview.DeadlineDate = new DateTime(2026, 12, 28);
        Assert.IsTrue(await page.SaveAsync(), "The new manuscript was not saved.");
        Assert.AreEqual("Added \"A Study Begun on the New Page\".", shell.Notices.Notices[^1]);

        (Guid[] order, Dictionary<Guid, string> after) = Records(Path.Combine(DataDirectory, "manuscripts.json"));
        CollectionAssert.AreEqual(new[] { first.Id, second.Id, id }, order, "The new record is not after the last one on disk.");
        Assert.AreEqual(records[first.Id], after[first.Id], "The save changed the text of a record it did not add.");
        Assert.AreEqual(records[second.Id], after[second.Id], "The save changed the text of a record it did not add.");

        using DiskLibrarySession reread = await LoadedSession();
        Manuscript created = reread.Manuscripts.Single(manuscript => manuscript.Id == id);
        Assert.AreEqual("A Study Begun on the New Page", created.Title);
        Assert.AreEqual("Journal of New Work", created.TargetJournal);
        Assert.AreEqual(PaperStage.Idea, created.CurrentStage);
        Assert.AreEqual(ManuscriptLocation.Pipeline, created.Location);
        Assert.AreEqual(WorkingCopy.AddedNote, created.History.Single().Note);
        Assert.AreEqual(PaperStage.Idea, created.History.Single().Stage);
        ManuscriptReminder deadline = created.Reminders.Single();
        Assert.AreEqual("Send draft to coauthors", deadline.Title);
        Assert.AreEqual(new DateTime(2026, 12, 28), deadline.DueDate.Date);
        Assert.IsFalse(deadline.IsCompleted);
    }

    // A snapshot: Add is off on the Board and says why, a new page asked for
    // directly shows the read-only line, and no file of the copy changes.
    [TestMethod]
    public async Task ASnapshotOffersNoAddAndWritesNothing()
    {
        string source = Path.Combine(_root, "source");
        string standIn = Path.Combine(_root, "session");
        string destination = Path.Combine(standIn, "current-data");
        LargeLibraryFixture.WriteExample(source);
        SnapshotCopy copy = ReadOnlySnapshot.Copy(source, destination, standIn);
        using var session = new DiskLibrarySession(copy, Path.Combine(standIn, "managed-library"), LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        IReadOnlyDictionary<string, string> before = FileState(_root);
        NewPageShell shell = await NewPageShell.Start(session);

        Assert.IsFalse(shell.Board.AddManuscriptCommand.CanExecute(null), "Add is on over a snapshot.");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, shell.Board.AddManuscriptHelp);
        Assert.IsTrue(await shell.Navigator.GoAsync(PageRequest.NewManuscript()));
        Assert.IsFalse(shell.Page.IsLoaded, "A new page opened over a snapshot.");
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, shell.Page.LoadProblem);

        Assert.IsEmpty(Changed(before, FileState(_root)), "A new page over a snapshot wrote a file.");
    }

    private async Task<DiskLibrarySession> LoadedSession()
    {
        var session = new DiskLibrarySession(DataDirectory, ManagedDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        return session;
    }

    // A library of the given records and an empty author file, written by the
    // core's own repositories.
    private void WriteLibrary(params Manuscript[] manuscripts)
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ManagedDirectory);
        new AuthorLibraryRepository(DataDirectory).Save(new AuthorLibraryData());
        new ManuscriptRepository(DataDirectory, ManagedDirectory).Save([.. manuscripts]);
    }

    private static Manuscript Paper(string title) => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        CurrentStage = PaperStage.Draft,
        StageEnteredDate = new DateTime(2026, 3, 2),
        TargetJournal = "Journal of Tests",
    };

    // The library file's records in order, and each record's own text.
    private static (Guid[] Order, Dictionary<Guid, string> Records) Records(string file)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(file));
        JsonElement[] records = [.. document.RootElement.EnumerateArray()];
        return (
            [.. records.Select(record => record.GetProperty(nameof(Manuscript.Id)).GetGuid())],
            records.ToDictionary(record => record.GetProperty(nameof(Manuscript.Id)).GetGuid(), record => record.GetRawText()));
    }
}
