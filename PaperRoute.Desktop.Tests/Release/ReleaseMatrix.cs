using System.Text.Json;

namespace PaperRoute.Desktop.Tests.Release;

// packaging/release-matrix.json as the tests read it (release design 2.2,
// build 22 / MT1): the rows a release builds and the two identities. Every
// value is read with GetProperty and GetString, so a missing or empty key
// fails the reading test with its name and a value of another kind fails it
// too, never a quiet default.
internal sealed record ReleaseIdentity(string PackId, string Title, string BundleId);

// PreviewIdentity is the row's own identity on the Preview track, when it
// has one (the Windows Preview of 1.1, which installs beside 1.0.x): its
// packId and title, with the release identity's bundle id.
internal sealed record ReleaseMatrixRow(string Rid, string Runner, string Stable, string Preview, string Download, ReleaseIdentity? PreviewIdentity);

internal sealed record ReleaseMatrix(
    ReleaseIdentity Release,
    ReleaseIdentity Rehearsal,
    string PackAuthors,
    string Program,
    string Velopack,
    IReadOnlyList<ReleaseMatrixRow> Rows)
{
    public const string RelativePath = "packaging/release-matrix.json";

    public static ReleaseMatrix Load() => Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), RelativePath)));

    public static ReleaseMatrix Parse(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        JsonElement identities = root.GetProperty("identities");
        ReleaseIdentity release = Identity(identities.GetProperty("release"));
        return new ReleaseMatrix(
            release,
            Identity(identities.GetProperty("rehearsal")),
            Text(root, "packAuthors"),
            Text(root, "program"),
            Text(root, "velopack"),
            [.. root.GetProperty("rows").EnumerateArray().Select(row => new ReleaseMatrixRow(
                Text(row, "rid"), Text(row, "runner"), Text(row, "stable"), Text(row, "preview"), Text(row, "download"),
                row.TryGetProperty("previewIdentity", out JsonElement preview)
                    ? new ReleaseIdentity(Text(preview, "packId"), Text(preview, "title"), release.BundleId)
                    : null))]);
    }

    // A file of the repository, by its path from the root, with plain line
    // endings.
    public static string ReadRepositoryFile(string relativePath) =>
        File.ReadAllText(Path.Combine(RepositoryRoot(), relativePath)).Replace("\r\n", "\n", StringComparison.Ordinal);

    // The folder that holds PaperRoute.Desktop.slnx, above the test output.
    public static string RepositoryRoot()
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PaperRoute.Desktop.slnx")))
        {
            folder = folder.Parent;
        }

        Assert.IsNotNull(folder, $"No PaperRoute.Desktop.slnx above {AppContext.BaseDirectory}.");
        return folder.FullName;
    }

    private static ReleaseIdentity Identity(JsonElement identity) =>
        new(Text(identity, "packId"), Text(identity, "title"), Text(identity, "bundleId"));

    private static string Text(JsonElement element, string name) =>
        element.GetProperty(name).GetString() is { Length: > 0 } value
            ? value
            : throw new InvalidDataException($"{RelativePath}: \"{name}\" is empty.");
}
