using Avalonia.Controls;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The page with Check for Publications open, as the surface catalog makes it
// (#422, build 7, PUBCHECK): before the start, and in review of what the
// test's own source found, one match answered with Ignore so that a settled
// row is among those swept.
internal static class PublicationCheckSurfaces
{
    public static Control Before(ILibrarySession? session) => new Desktop.ImportExport.ImportExportView { DataContext = Opened(session) };

    public static Control Review(ILibrarySession? session)
    {
        ImportExportViewModel page = Opened(session);
        StageViewModel panel = page.Stage.Panel!;
        panel.RunCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true, IsInputBlocked: false }, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's check did not reach its review: " + panel.StatusLine);
        }

        UseRow last = panel.Review!.Rows[^1];
        Task ignored = panel.PressRowActionAsync(last, last.Actions.Single(action => action.Label == "Ignore"));
        if (!BoardWindow.WaitFor(() => ignored.IsCompleted && !panel.IsInputBlocked, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's Ignore did not end: " + panel.StatusLine);
        }

        return new Desktop.ImportExport.ImportExportView { DataContext = page };
    }

    // A source that finds a published article for each manuscript the
    // library has sent to a journal, by its title.
    public static FakePublications Source(ILibrarySession session)
    {
        var source = new FakePublications();
        int number = 0;
        foreach (Manuscript sent in session.Manuscripts.Where(item => PublicationMatchService.IsSuggested(item)))
        {
            number++;
            source.Finds(sent.Title, FakePublications.Article(sent.Title, "10.5555/example.found" + number.ToString(System.Globalization.CultureInfo.InvariantCulture), session.Today.AddDays(-7)));
        }

        return source;
    }

    private static ImportExportViewModel Opened(ILibrarySession? session)
    {
        ImportExportViewModel page = ImportExportSurfaces.Model(session ?? throw new InvalidOperationException("Check for Publications needs a library."));
        FakePublications source = Source(session);
        page.PublicationSource = () => source;
        page.LookupPause = TimeSpan.Zero;
        page.OpenPublicationCheckCommand.Execute(null);
        return page.Stage.Panel is not null ? page : throw new InvalidOperationException("The catalog's Check for Publications panel did not open: " + page.PublicationCheckRow.WhyOff);
    }
}
