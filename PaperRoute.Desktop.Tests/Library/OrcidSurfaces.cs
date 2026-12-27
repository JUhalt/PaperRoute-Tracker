using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.Library;

// The Library page with the ORCID public-profile import open beside its
// first author, as the surface catalog makes it (TargetSurfaceCatalog,
// "Stage/OrcidImport"; #430, build 15, LIBORCID): before the lookup, with an
// iD typed, and in review of what the test's own ORCID gave. Nothing goes
// online. Call on the interface thread.
internal static class OrcidSurfaces
{
    public static Control Before(ILibrarySession? session) => new LibraryView { DataContext = Opened(session) };

    public static Control Review(ILibrarySession? session)
    {
        LibraryViewModel page = Opened(session);
        StageViewModel panel = page.Authors.Stage.Panel!;
        panel.RunCommand.Execute(null);
        if (!BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true }, StageMachineTests.Limit))
        {
            throw new InvalidOperationException("The catalog's ORCID lookup did not reach its review: " + panel.StatusLine);
        }

        return new LibraryView { DataContext = page };
    }

    private static LibraryViewModel Opened(ILibrarySession? session)
    {
        LibraryViewModel page = LibrarySurfaces.Visit(session ?? throw new InvalidOperationException("The ORCID import needs a library."));
        page.SelectedViewIndex = LibraryViewModel.AuthorsView;
        Dispatcher.UIThread.RunJobs();
        AuthorsAffiliationsViewModel view = page.Authors;
        view.OrcidLookup = new FakeOrcid().LookupAsync;
        view.SelectedAuthor = view.Authors.FirstOrDefault();
        view.OpenOrcidCommand.Execute(null);
        if (view.Stage.Panel is not { } panel)
        {
            throw new InvalidOperationException("The catalog's ORCID panel did not open: " + view.WhyNotLine + view.OrcidWhyOff);
        }

        ((OrcidLookupInput)panel.Adapter.InputPart!).Orcid = FakeOrcid.Id;
        return page;
    }
}
