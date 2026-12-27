using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.ImportExport;

// What an import's one write ended in (#434, build 19, IMPORTBIB;
// ILibrarySession.ImportAsync): the write as a library save ends (Saved with
// the repository's warning, Refused, or Failed with the message), and the
// folder that holds the copy of the library's two files made before the
// write (ManuscriptRepository.CreatePreImportBackup), which 1.0.x's result
// box names (Form1.Bibliography.vb:222-232); empty when the library had no
// file to copy yet, and when the write was refused. CopyFailed says that the
// write stopped because that copy could not be made (IMPORTSHEET).
public sealed record ImportOutcome(SaveOutcome Write, string CopiesFolder)
{
    public bool CopyFailed { get; init; }

    public static ImportOutcome Refused { get; } = new(SaveOutcome.Refused, string.Empty);
}
