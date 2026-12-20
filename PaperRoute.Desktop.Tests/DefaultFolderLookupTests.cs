using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests;

// The two lookups of the real profile's folders that the new interface makes
// itself (#413): the roots a snapshot or a JSON file may not be taken from or
// written into (ReadOnlySnapshot.DefaultStorageRoots), and the default
// locations the self-check keeps the session out of
// (TrialStartup.DefaultLocations). Each asks the system without its check
// that the folder exists (SpecialFolderOption.DoNotVerify), so a folder not
// made yet is still named. A fake system answers as macOS and Linux do: an
// empty string for a folder asked for with the check, a path without it, on
// a Mac's layout (the data folder under ~/Library/Application Support). The
// fake profile's folders are never made; nothing is read or written.
[TestClass]
public sealed class DefaultFolderLookupTests
{
    private static readonly string s_home = Path.Combine(Path.GetTempPath(), "PaperRoute-FakeHome-" + Guid.NewGuid().ToString("N"));
    private static readonly string s_localData = Path.Combine(s_home, "Library", "Application Support");
    private static readonly string s_documents = Path.Combine(s_home, "Documents");

    // The snapshot's refused roots: the four data roots under the local data
    // folder and the four managed-library roots under Documents, though
    // neither folder exists, each asked for without the check.
    [TestMethod]
    public void TheRefusedRootsIncludeFoldersNotMadeYet()
    {
        var asked = new List<(Environment.SpecialFolder, Environment.SpecialFolderOption)>();

        IReadOnlyList<string> roots = ReadOnlySnapshot.DefaultStorageRoots(Fake(asked));

        Assert.HasCount(8, roots);
        Assert.AreEqual(4, roots.Count(root => Path.GetDirectoryName(root) == s_localData), string.Join(Environment.NewLine, roots));
        Assert.AreEqual(4, roots.Count(root => Path.GetDirectoryName(root) == s_documents), string.Join(Environment.NewLine, roots));
        CollectionAssert.Contains(roots.ToArray(), Path.Combine(s_localData, "PaperRoute"));
        CollectionAssert.Contains(roots.ToArray(), Path.Combine(s_documents, "PaperRoute Library"));
        CollectionAssert.AreEqual(Expected, asked);
        Assert.IsFalse(Directory.Exists(s_home), "The fake profile was made.");
    }

    // The self-check's default locations: the current and the legacy data
    // folder, and the current and the legacy managed library, under folders
    // not made yet, each asked for without the check.
    [TestMethod]
    public void TheSelfChecksDefaultLocationsIncludeFoldersNotMadeYet()
    {
        var asked = new List<(Environment.SpecialFolder, Environment.SpecialFolderOption)>();

        string[] locations = TrialStartup.DefaultLocations(Fake(asked));

        Assert.HasCount(4, locations);
        Assert.AreEqual(2, locations.Count(location => Path.GetDirectoryName(location) == s_localData), string.Join(Environment.NewLine, locations));
        Assert.AreEqual(2, locations.Count(location => Path.GetDirectoryName(location) == s_documents), string.Join(Environment.NewLine, locations));
        CollectionAssert.AreEqual(Expected, asked);
        Assert.IsFalse(Directory.Exists(s_home), "The fake profile was made.");
    }

    // Each lookup asks for the local data folder, then Documents, both without the check.
    private static List<(Environment.SpecialFolder, Environment.SpecialFolderOption)> Expected =>
    [
        (Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        (Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify),
    ];

    // A Mac or Linux profile whose folders are not made yet: asked with the
    // check, the system answers nothing; asked without it, the path.
    private static Func<Environment.SpecialFolder, Environment.SpecialFolderOption, string> Fake(
        List<(Environment.SpecialFolder, Environment.SpecialFolderOption)> asked) =>
        (folder, option) =>
        {
            asked.Add((folder, option));
            if (option != Environment.SpecialFolderOption.DoNotVerify)
            {
                return string.Empty;
            }

            return folder switch
            {
                Environment.SpecialFolder.LocalApplicationData => s_localData,
                Environment.SpecialFolder.MyDocuments => s_documents,
                _ => string.Empty,
            };
        };
}
