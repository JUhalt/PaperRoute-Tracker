using System.Globalization;

namespace PaperRoute.ViewModels.Startup;

// What a person must be told about a library that opened all the same (#421,
// build 6, LOADFAIL): a damaged file whose previous save was opened in its
// place, so the last save's changes are missing, or stored files whose
// recovery did not end. 1.0.x says each in a message box (Form1.vb:1319-1402,
// 1470-1500); here it is a notice that stays until dismissed. Key names the
// notice, so a later one about the same file replaces it.
public sealed record LibraryWarning(string Key, string Text)
{
    public const string ManuscriptsKey = "Library.PreviousSave.Manuscripts";

    public const string AuthorsKey = "Library.PreviousSave.Authors";

    public const string StoredFilesKey = "Library.StoredFiles";

    // The notice's one button, as the update notice's failure has it.
    public const string DismissLabel = "Dismiss";

    // The box "Previous Save Opened" for the manuscripts (Form1.vb:1323-1361).
    // keptAt is where the file that could not be read lies now, and
    // keptFolders the core's own words on staged folders it kept; either may
    // be empty.
    public static LibraryWarning ForManuscripts(int count, string keptAt, string keptFolders) => new(
        ManuscriptsKey,
        Joined(
            "PaperRoute could not read the manuscript data file, so it opened the previous save instead: your library as it was before the last save. Changes made in that last save are not in it.",
            count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " manuscript was" : " manuscripts were") + " loaded from the previous save.",
            KeptAt(keptAt),
            keptFolders,
            "Check your most recent changes before going on."));

    // The same box for the author library (Form1.vb:1470-1500).
    public static LibraryWarning ForAuthors(string keptAt) => new(
        AuthorsKey,
        Joined(
            "PaperRoute could not read the author library, so it opened the previous save instead: your people, affiliations and journals as they were before the last save. Changes made in that last save are not in it.",
            KeptAt(keptAt)));

    // The box "Managed Version Recovery Warning" (Form1.vb:1381-1398), with
    // the core's own words on what went wrong.
    public static LibraryWarning ForStoredFiles(string warning) => new(
        StoredFilesKey,
        Joined(
            "Your manuscripts loaded, but PaperRoute could not finish recovery or cleanup of an internal folder for stored versions. Some stored files in Version History may show as not found until that is put right.",
            warning));

    private static string KeptAt(string path) =>
        string.IsNullOrWhiteSpace(path) ? string.Empty : "The file PaperRoute could not read was kept at: " + path;

    // One paragraph: a notice has no line breaks, as a screen reader says it
    // in one piece.
    private static string Joined(params string[] parts) => string.Join(" ", parts
        .SelectMany(part => part.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
}
