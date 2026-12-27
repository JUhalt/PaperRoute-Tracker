using Avalonia.Controls;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The page with Fill Blanks from Crossref open, as the surface catalog makes
// it: before the start, and in review of what the test's own Crossref gave.
internal static class FillBlanksSurfaces
{
    public static Control Before(ILibrarySession? session) => new Desktop.ImportExport.ImportExportView { DataContext = Opened(session) };

    public static Control Review(ILibrarySession? session)
    {
        ImportExportViewModel page = Opened(session);
        StageViewModel panel = page.Stage.Panel!;
        panel.RunCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true }, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's lookup did not reach its review: " + panel.StatusLine);
        }

        return new Desktop.ImportExport.ImportExportView { DataContext = page };
    }

    private static ImportExportViewModel Opened(ILibrarySession? session)
    {
        ImportExportViewModel page = ImportExportSurfaces.Model(session ?? throw new InvalidOperationException("Fill Blanks needs a library."));
        page.PublicationSource = () => new FakeCrossref();
        page.LookupPause = TimeSpan.Zero;
        page.OpenFillBlanksCommand.Execute(null);
        return page.Stage.Panel is not null ? page : throw new InvalidOperationException("The catalog's Fill Blanks panel did not open: " + page.FillBlanksRow.WhyOff);
    }
}
