namespace PaperRoute.ViewModels.Session;

// What a session has of Your Citations (#433, build 18, CITATIONS): the
// figures saved by the last Update from OpenAlex, or none, or that the file
// that holds them could not be read (today's CreateCitationsView,
// Form1.Citations.vb:83-89, which catches the same three failures).
public sealed record SavedCitations(CitationSnapshot? Snapshot, bool Unreadable)
{
    // Nothing saved yet, and nothing that could not be read.
    public static SavedCitations None { get; } = new(null, false);

    // The file is there and neither it nor its previous save can be read.
    public static SavedCitations CouldNotBeRead { get; } = new(null, true);
}
