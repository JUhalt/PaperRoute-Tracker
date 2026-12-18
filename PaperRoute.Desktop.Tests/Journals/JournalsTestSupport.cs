using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// Notices kept for a test to read, and a window question answered as the
// test says (the cancel choice unless it names one), each question kept.
internal sealed class JournalNotices : IInteractions, IWindowDialogs
{
    public List<string> Notices { get; } = [];

    public List<StandingNotice> Shown { get; } = [];

    public List<string> Withdrawn { get; } = [];

    public List<WindowQuestion> Asked { get; } = [];

    public int? Answer { get; set; }

    public IWindowDialogs Dialogs => this;

    public void Notice(string text) => Notices.Add(text);

    public void Show(StandingNotice notice) => Shown.Add(notice);

    public void Withdraw(string key) => Withdrawn.Add(key);

    public Task<int> AskAsync(WindowQuestion question)
    {
        Asked.Add(question);
        return Task.FromResult(Answer ?? question.CancelChoice);
    }
}

// A launcher that opens nothing and records what it was asked to open.
internal sealed class RecordingLauncher : IPlatformActions
{
    public List<Uri> Opened { get; } = [];

    public bool Answer { get; set; } = true;

    public bool CanOpenFileDialog => false;

    public Task<IReadOnlyList<string>> OpenFileDialogAsync() => Task.FromResult<IReadOnlyList<string>>([]);

    public Task<bool> LaunchAsync(Uri address)
    {
        Opened.Add(address);
        return Task.FromResult(Answer);
    }

    public IStartedProgram StartProgram(string fileName, IReadOnlyList<string> arguments) =>
        throw new InvalidOperationException("No program is started by the Journals page.");
}

// The Journals page as the shell makes it: from the standard catalog's row,
// through a navigator over the session, shown after the Board.
internal sealed class JournalsHarness
{
    public JournalsHarness(ILibrarySession session)
    {
        Session = session;
        Navigator = new Navigator(PageCatalog.Standard, session, Notices, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
        Assert.IsTrue(Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals)).GetAwaiter().GetResult(), "Journals did not show.");
        Page = Navigator.CurrentPage as JournalsViewModel
            ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Journals page.");
        Page.Platform = Launcher;
    }

    public ILibrarySession Session { get; }

    public JournalNotices Notices { get; } = new();

    public RecordingLauncher Launcher { get; } = new();

    public Navigator Navigator { get; }

    public JournalsViewModel Page { get; }

    public List<string> Names => [.. Page.Rows.Select(row => row.Text)];

    public void Select(string name) => Page.SelectedRow = Page.Rows.Single(row => row.Text.EndsWith(name, StringComparison.Ordinal));

    public void Save() => Page.SaveJournalCommand.ExecuteAsync(null).GetAwaiter().GetResult();

    public void Delete() => Page.DeleteCommand.ExecuteAsync(null).GetAwaiter().GetResult();
}

// Journals and a library for the rule tests.
internal static class JournalBooks
{
    public static JournalRecord Journal(string name, string publisher = "", bool favorite = false, bool watch = false, params string[] issns) => new()
    {
        Name = name,
        Publisher = publisher,
        IsFavorite = favorite,
        IsShortlisted = watch,
        Issns = [.. issns],
    };

    // Four journals and one person, over two manuscripts: one targets
    // Beta, one was submitted to Gamma.
    public static MemorySession Library(out AuthorLibraryData library)
    {
        library = new AuthorLibraryData();
        library.Authors.Add(new AuthorRecord { GivenName = "Avery", FamilyName = "Example", IsMe = true });
        library.Journals.Add(Journal("Delta Letters", "Delta Press"));
        library.Journals.Add(Journal("Alpha Review", "Alpha Press", watch: true));
        library.Journals.Add(Journal("Gamma Quarterly"));
        library.Journals.Add(Journal("Beta Journal", "Beta Society", favorite: true, issns: "1932-6203"));
        JournalRecord beta = library.Journals[3];
        JournalRecord gamma = library.Journals[2];
        Manuscript targeting = Papers.Paper("Targets Beta");
        targeting.TargetJournalId = beta.Id;
        Manuscript submitted = Papers.Paper("Went to Gamma").With(new JournalSubmission { JournalName = gamma.Name, JournalId = gamma.Id, SubmittedDate = Papers.Today.AddDays(-20) });
        return new MemorySession([targeting, submitted], Papers.Today, authorLibrary: library);
    }
}

// The pages the harness's catalog shows (TargetSurfaceCatalog): the Journals
// page over a library, its list as each visit begins, or with the first
// journal open in the panel.
internal static class JournalsSurfaces
{
    public static JournalsViewModel Model(ILibrarySession session, bool detail)
    {
        var navigator = new Navigator(PageCatalog.Standard, session, new JournalNotices(), new QueuedUiDispatcher(), new ManualDebouncer());
        var page = new JournalsViewModel(navigator.Services);
        page.Shown(PageRequest.ForPage(PageKey.Journals));
        if (detail && page.Rows.Count > 0)
        {
            page.SelectedRow = page.Rows[0];
        }

        return page;
    }

    public static Desktop.Journals.JournalsView View(ILibrarySession? session, bool detail) =>
        new() { DataContext = Model(session ?? throw new InvalidOperationException("The Journals page needs a library."), detail) };
}
