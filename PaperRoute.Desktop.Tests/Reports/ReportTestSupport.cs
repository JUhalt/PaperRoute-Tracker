using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Reports;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Reports;

// The window's two report dialogs as a test scripts them (IWindowDialogs,
// #433 build 18): the save picker answers the path set, or none, or fails;
// opening the saved page is only recorded, so no test starts a browser.
internal sealed class ReportDialogs : IWindowDialogs
{
    // The picker's answer; null is Cancel.
    public string? Path { get; set; }

    public Exception? PickerFault { get; set; }

    public bool OpenFails { get; set; }

    // Each time the picker was asked: the title and the name suggested.
    public List<(string Title, string Name)> Asked { get; } = [];

    // Each saved page the panel asked the system to open.
    public List<string> Opened { get; } = [];

    // Each question asked, and its answer: No, as a closed window's.
    public List<WindowQuestion> Questions { get; } = [];

    public int Answer { get; set; } = 1;

    public Task<int> AskAsync(WindowQuestion question)
    {
        Questions.Add(question);
        return Task.FromResult(Answer);
    }

    public Task<string?> ChooseReportPageAsync(string title, string suggestedName)
    {
        Asked.Add((title, suggestedName));
        return PickerFault is { } fault ? Task.FromException<string?>(fault) : Task.FromResult(Path);
    }

    public Task<bool> OpenReportPageAsync(string path)
    {
        Opened.Add(path);
        return OpenFails ? Task.FromException<bool>(new InvalidOperationException("No program opens web pages.")) : Task.FromResult(true);
    }
}

// The notices a report says, kept, over the scripted dialogs.
internal sealed class ReportDesk(ReportDialogs dialogs) : IInteractions
{
    public List<string> Notices { get; } = [];

    public IWindowDialogs Dialogs { get; } = dialogs;

    public void Notice(string text) => Notices.Add(text);

    public void Show(StandingNotice notice)
    {
    }

    public void Withdraw(string key)
    {
    }
}

// The two pages a report opens from, with no window: the shell's navigator
// over a library held in memory, the manuscript page the real one (the
// catalog's row) and every other page a fake, with the scripted dialogs; the
// Insights page is made over the same services, as the catalog makes it.
// The library in memory saves nothing (MemorySession); a test that types on
// the manuscript page gives one whose page store is the fake store
// (NewPageSession), which takes edits and counts every write.
internal sealed class ReportHarness
{
    public ReportHarness(IEnumerable<Manuscript> manuscripts, AuthorLibraryData? authors = null)
        : this(new MemorySession(manuscripts, Papers.Today, authorLibrary: authors))
    {
    }

    public ReportHarness(ILibrarySession library)
    {
        Library = library;
        Desk = new ReportDesk(Dialogs);
        var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row =>
            row.Key == PageKey.Manuscript ? row : row with { Make = _ => new FakePage(row.Key) }));
        Navigator = new Navigator(catalog, library, Desk, new QueuedUiDispatcher(), PreviewWait);
        Insights = new InsightsViewModel(Navigator.Services);
    }

    public ILibrarySession Library { get; }

    public MemorySession Session => Library as MemorySession ?? throw new AssertFailedException("This harness is not over the library held in memory.");

    public FakeManuscriptStore Store => (Library as NewPageSession)?.Store ?? throw new AssertFailedException("This harness is not over the fake store.");

    public ReportDialogs Dialogs { get; } = new();

    public ReportDesk Desk { get; }

    // The wait before a changed choice shows in the preview, fired by hand.
    public ManualDebouncer PreviewWait { get; } = new();

    public Navigator Navigator { get; }

    public InsightsViewModel Insights { get; }

    public ManuscriptEditorViewModel Page =>
        Navigator.CurrentPage as ManuscriptEditorViewModel
        ?? throw new AssertFailedException($"The page shown is {Navigator.CurrentPage?.GetType().Name}, not the manuscript page.");

    public RouteSection Route => Page.Sections.OfType<RouteSection>().Single();

    // The Insights page as a visit shows it, and its Pipeline Report opened.
    public ReportPanelViewModel OpenPipeline()
    {
        Insights.Shown(PageRequest.ForPage(PageKey.Insights));
        Assert.IsTrue(Insights.OpenPipelineReportCommand.CanExecute(null), "Pipeline Report... is off.");
        Insights.OpenPipelineReportCommand.Execute(null);
        return Insights.Report ?? throw new AssertFailedException("Pipeline Report... opened no panel.");
    }

    // The manuscript page at this manuscript's Overview, as a card opens it.
    public async Task<ManuscriptEditorViewModel> ShowPage(Manuscript manuscript)
    {
        Assert.IsTrue(await Navigator.GoAsync(new PageRequest(PageKey.Board)), "The navigator did not show the Board.");
        Assert.IsTrue(await Navigator.GoAsync(new PageRequest(PageKey.Manuscript, manuscript.Id)), "The navigator did not show the manuscript page.");
        return Page;
    }

    // Route Report... of the page's More menu, as a press runs it.
    public async Task<ReportPanelViewModel> OpenRoute(Manuscript manuscript)
    {
        ManuscriptEditorViewModel page = await ShowPage(manuscript);
        Assert.IsTrue(page.RouteReportCommand.CanExecute(null), "Route Report... is off.");
        await page.RouteReportCommand.ExecuteAsync(null);
        return Route.Report ?? throw new AssertFailedException("Route Report... opened no panel.");
    }
}

internal static partial class ReportPages
{
    // What a browser shows of a saved report, as one line: the body's text
    // with every tag taken out, entities read, and each run of white space
    // one space. The preview's texts, joined the same way, must equal it.
    public static string BodyText(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        int start = html.IndexOf("<body>", StringComparison.Ordinal);
        int end = html.LastIndexOf("</body>", StringComparison.Ordinal);
        Assert.IsTrue(start >= 0 && end > start, "The report has no body.");
        string body = html[(start + "<body>".Length)..end];
        return OneLine(WebUtility.HtmlDecode(TagPattern().Replace(body, " ")));
    }

    public static string OneLine(string text) => SpacePattern().Replace(text, " ").Trim();

    public static string OneLine(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return OneLine(string.Join(" ", document.Texts));
    }

    // The file as a save writes it: UTF-8 with no byte order mark.
    public static byte[] Bytes(string html) => new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(html);

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpacePattern();
}
