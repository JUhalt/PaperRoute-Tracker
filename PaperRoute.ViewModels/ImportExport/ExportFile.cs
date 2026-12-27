namespace PaperRoute.ViewModels.ImportExport;

// How an export reaches the file the person chose (#434, build 19, EXPORT):
// written whole to a new file beside it, then moved over it, so that a write
// that fails part way leaves the chosen file as it was, or absent, and no
// half-written export behind. Today's exports wrote the chosen file directly
// (File.WriteAllText, LibraryExcelExporter.Export); the bytes are the same.
// Nothing here reads or changes the library.
public static class ExportFile
{
    // Writes text as today's File.WriteAllText(path, content) did: UTF-8
    // without a byte order mark.
    public static void WriteText(string path, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Write(path, partial => File.WriteAllText(partial, text));
    }

    // Has write make the file at the path it is given, then puts that file
    // in place of the chosen one. The new file keeps the chosen extension
    // (the Excel writer refuses another), and goes if anything fails.
    public static void Write(string path, Action<string> write)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(write);
        string full = Path.GetFullPath(path);
        string folder = Path.GetDirectoryName(full) ?? throw new ArgumentException("The export needs a folder.", nameof(path));
        string partial = Path.Combine(folder, "." + Path.GetFileNameWithoutExtension(full) + "." + Guid.NewGuid().ToString("N")[..8] + ".partial" + Path.GetExtension(full));
        try
        {
            write(partial);
            File.Move(partial, full, overwrite: true);
        }
        catch
        {
            TryDelete(partial);
            throw;
        }
    }

    private static void TryDelete(string partial)
    {
        try
        {
            File.Delete(partial);
        }
        catch (IOException)
        {
            // Left where it is; the failure is what the person is told.
        }
        catch (UnauthorizedAccessException)
        {
            // Left where it is; the failure is what the person is told.
        }
    }
}
