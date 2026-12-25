namespace PaperRoute.ViewModels.Session;

// What ILibrarySession.AddManuscriptsAsync ended in (#430, build 15,
// LIBORCID): the library write's outcome, and the folder that holds the copy
// of the library's files made before the records were added (empty when the
// write was refused, when it failed, or when there was no library file to
// copy yet).
public sealed record AddedManuscripts(SaveOutcome Outcome, string CopiesFolder)
{
    public static AddedManuscripts Refused { get; } = new(SaveOutcome.Refused, string.Empty);
}
