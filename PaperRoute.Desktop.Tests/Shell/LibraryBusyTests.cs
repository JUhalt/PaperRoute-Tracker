using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The shell's one busy flag (shell design 2.6): LibraryBusy.IsLibraryBusy,
// the session's IsWorking, read by every page through ShellServices.Busy and
// said when it changes. What the window does while it is true (the busy
// line, the input wait, the refused close) is LibrarySaveWindowTests'.
[TestClass]
public sealed class LibraryBusyTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialBusy-" + Guid.NewGuid().ToString("N"));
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
    }

    // A page's services carry the shell's one flag, the shell's own, and it
    // reads the session's IsWorking as it stands.
    [TestMethod]
    public void EveryPageReadsTheShellsOneFlag()
    {
        var session = new MemorySession([], Papers.Today);
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        var shell = new ShellViewModel(session, board, PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer());
        ShellServices services = ((Navigator)shell.Navigator).Services;

        Assert.AreSame(shell.Busy, services.Busy, "The pages are not given the shell's flag.");
        Assert.IsFalse(services.Busy.IsLibraryBusy, "Busy with no library work.");
        session.IsWorking = true;
        Assert.IsTrue(services.Busy.IsLibraryBusy, "Not busy while the session works.");
        session.IsWorking = false;
        Assert.IsFalse(services.Busy.IsLibraryBusy, "Still busy once the session's work ended.");
    }

    // A library save says busy as it starts and not busy once it has ended,
    // each once, on the session's StateChanged; the flag is true in between.
    [TestMethod]
    public async Task ASaveIsSaidAsItStartsAndEnds()
    {
        LargeLibraryFixture.WriteExample(_root);
        using var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        var busy = new LibraryBusy(session);
        var said = new List<string>();
        busy.PropertyChanged += (_, e) => said.Add($"{e.PropertyName} {busy.IsLibraryBusy}");

        SaveOutcome outcome = await session.SaveAsync(CancellationToken.None);

        Assert.AreEqual(SaveOutcomeKind.Saved, outcome.Kind, outcome.Message);
        CollectionAssert.AreEqual(new[] { "IsLibraryBusy True", "IsLibraryBusy False" }, said, string.Join(", ", said));
        Assert.IsFalse(busy.IsLibraryBusy);
    }
}
