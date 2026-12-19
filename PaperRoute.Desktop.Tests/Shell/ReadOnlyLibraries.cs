using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Shell;

// A library that cannot be saved, for the read-only tests: a snapshot of the
// example's files, written into <root>\source and copied into
// <root>\session as the app copies one (ReadOnlySnapshot). Before
// 1.1.0-preview.1 these tests opened a person's own library, which this
// build only looked at; it saves now (OwnLibraryGuard), so the snapshot is
// the library whose every write stays refused, and the same writes are
// listed over it.
internal static class ReadOnlyLibraries
{
    public static DiskLibrarySession Snapshot(string root)
    {
        string source = Path.Combine(root, "source");
        LargeLibraryFixture.WriteExample(source);
        SnapshotCopy copy = ReadOnlySnapshot.Copy(source, Path.Combine(root, "session", "copy"), Path.Combine(root, "session"));
        return new DiskLibrarySession(copy, Path.Combine(root, "session", "managed-library"), LargeLibraryFixture.Today);
    }
}

// A snapshot in a folder of its own in the temporary folder, loaded, with
// its files' hashes; the folder is deleted at the end.
internal sealed class SnapshotFolder : IDisposable
{
    public SnapshotFolder()
    {
        Root = Path.Combine(Path.GetTempPath(), "PaperRoute-Snapshot-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Session = ReadOnlyLibraries.Snapshot(Root);
        Assert.IsTrue(Session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The snapshot did not load.");
        Assert.IsTrue(Session.IsReadOnly, "The snapshot could be saved.");
    }

    public string Root { get; }

    public DiskLibrarySession Session { get; }

    public SortedDictionary<string, string> Hashes() => StorageFixture.HashesOf(Root);

    public void Dispose()
    {
        Session.Dispose();
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }
}
