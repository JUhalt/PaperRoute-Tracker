using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Deadlines;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Deadlines;

// The reminder and publication states of the Deadlines page in the harness's
// target catalog (TargetSurfaceCatalog, "Page/Deadlines/Reminder" and
// "Part/MarkPublished"; #432, build 17, DEADLINEREMIND): the add row open on
// the page, the editor open in the first reminder's row, and Mark Published
// open in a possible publication's row (the match added in memory, as a
// check would, to the first manuscript one may be offered for). Call on the
// interface thread.
internal static class RemindersSurfaces
{
    public static DeadlinesView Adding(ILibrarySession session)
    {
        DeadlinesViewModel page = DeadlinesSurfaces.Visit(session);
        page.AddReminderCommand.Execute(null);
        return new DeadlinesView { DataContext = page };
    }

    public static DeadlinesView Editing(ILibrarySession session)
    {
        DeadlinesViewModel page = DeadlinesSurfaces.Visit(session);
        DeadlineRowViewModel row = page.Rows.FirstOrDefault(candidate => candidate.Kind == DeadlineKind.Reminder)
            ?? throw new InvalidOperationException("The library has no reminder to edit.");
        page.OpenEditReminder(row);
        return new DeadlinesView { DataContext = page };
    }

    public static DeadlinesView Marking(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        Manuscript manuscript = session.Manuscripts.FirstOrDefault(candidate => candidate.Location == ManuscriptLocation.Pipeline && candidate.CurrentStage != PaperStage.Published)
            ?? throw new InvalidOperationException("The library has no manuscript a publication may be offered for.");
        manuscript.PublicationMatches.Add(new PublicationMatch
        {
            Title = manuscript.Title,
            Journal = "Journal of Example Studies",
            Doi = "10.5555/example",
            PublishedDate = session.Today.AddDays(-14),
            Source = PublicationMatchSource.Title,
        });
        DeadlinesViewModel page = DeadlinesSurfaces.Visit(session);
        DeadlineRowViewModel row = page.Rows.First(candidate => candidate.Kind == DeadlineKind.Publication);
        page.OpenMarkPublished(row);
        return new DeadlinesView { DataContext = page };
    }
}