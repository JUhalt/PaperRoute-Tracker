using System.Text;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Startup.OwnLibrary;

// A person's own library as a folder of its own in the temporary folder
// (build 6 W1a), with the four roots the core's resolvers would name
// (current-data, legacy-data, managed-library, legacy-managed-library) and an
// in-memory hold on its data root. The storage step runs over it through the
// core's four-root EnsureCurrentStorage overload, and the own session opens
// it through OpenOwn's form for named folders: nothing here resolves or
// touches a default root, and the folder is deleted at the end.
internal sealed class OwnLibraryFolder : IDisposable
{
    // Two manuscripts, as today's repository saves them.
    public static readonly string[] Titles = ["Coastal Erosion in Winter", "Notes on Estuary Sediment"];

    private OwnLibraryFolder()
    {
        Root = Path.Combine(Path.GetTempPath(), "PaperRoute-OwnLibrary-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Instances = new FakeSingleInstance();
        Hold = Instances.TryHold(DataRoot) ?? throw new InvalidOperationException("The fake held nothing.");
    }

    public string Root { get; }

    public string DataRoot => Path.Combine(Root, "current-data");

    public string LegacyDataRoot => Path.Combine(Root, "legacy-data");

    public string ManagedLibraryRoot => Path.Combine(Root, "managed-library");

    public string LegacyManagedLibraryRoot => Path.Combine(Root, "legacy-managed-library");

    public string DataFolder => Path.Combine(DataRoot, "data");

    public string SchemaFilePath => Path.Combine(DataFolder, "schema.json");

    public string LibraryFile => Path.Combine(DataFolder, "manuscripts.json");

    public FakeSingleInstance Instances { get; }

    public IInstanceHold Hold { get; }

    // The bytes of the whole library before Damage cut it (Damage only).
    public byte[] WholeLibrary { get; private set; } = [];

    // A profile with no library at all: a first start.
    public static OwnLibraryFolder Empty() => new();

    // A library of two manuscripts at the schema the storage step writes.
    public static OwnLibraryFolder WithLibrary()
    {
        var folder = new OwnLibraryFolder();
        try
        {
            folder.SaveLibrary();
            return folder;
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    // A library 1.0.x's Author Library or Journals window saved before any
    // manuscript: authors.json, with a person and a journal, and no
    // manuscripts.json.
    public static OwnLibraryFolder AuthorsOnly()
    {
        var folder = new OwnLibraryFolder();
        try
        {
            folder.Ready();
            folder.SaveAuthors();
            return folder;
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    // Every record file a library keeps: the two manuscripts, the first
    // with a version stored in the managed library (StoredVersionFile), the
    // author file and saved citations.
    public static OwnLibraryFolder WithStoredVersion()
    {
        var folder = new OwnLibraryFolder();
        try
        {
            folder.SaveLibrary(storedVersion: true);
            folder.SaveAuthors();
            new CitationStore(folder.DataFolder).Save(new CitationSnapshot { Orcid = "0000-0002-1825-0097", Source = "Example" });
            return folder;
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    // A library whose data folder was lost or reset while the managed library
    // kept its stored files: the storage marker alone in the data folder, and
    // one stored file under the managed library root (StoredVersionFile).
    public static OwnLibraryFolder StoredFilesOnly()
    {
        var folder = new OwnLibraryFolder();
        try
        {
            folder.Ready();
            string stored = Path.Combine(folder.ManagedLibraryRoot, Guid.NewGuid().ToString("N"), "versions", Guid.NewGuid().ToString("N"), "Draft 1.docx");
            Directory.CreateDirectory(Path.GetDirectoryName(stored)!);
            File.WriteAllText(stored, "The first draft, stored in the library before its data folder was lost.");
            folder.StoredVersionFile = stored;
            return folder;
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    public string AuthorsFile => Path.Combine(DataFolder, "authors.json");

    // The stored copy of the first manuscript's version (WithStoredVersion),
    // or the stored file a lost data folder left (StoredFilesOnly).
    public string StoredVersionFile { get; private set; } = string.Empty;

    // A library whose manuscripts.json is cut in half, with no previous save
    // to fall back on, at a storage marker the storage step accepts: the
    // storage step passes and the library's own load fails, as today's
    // Form1_Load meets it (Form1.vb:187-215).
    public static OwnLibraryFolder Damaged()
    {
        var folder = new OwnLibraryFolder();
        try
        {
            folder.SaveLibrary();
            folder.WholeLibrary = File.ReadAllBytes(folder.LibraryFile);
            File.Delete(Path.Combine(folder.DataFolder, "manuscripts.bak"));
            File.WriteAllBytes(folder.LibraryFile, folder.WholeLibrary[..(folder.WholeLibrary.Length / 2)]);
            return folder;
        }
        catch
        {
            folder.Dispose();
            throw;
        }
    }

    // How many times a storage step over the folder has run.
    public int StorageRuns { get; private set; }

    // The storage step over the folder's four roots.
    public StorageStep Step() => new(
        () =>
        {
            StorageRuns++;
            StorageMigrationService.EnsureCurrentStorage(DataRoot, LegacyDataRoot, ManagedLibraryRoot, LegacyManagedLibraryRoot);
        },
        () => SchemaFilePath);

    // The storage step run to its end, failing the test on a failure.
    public StorageReady Ready() =>
        Step().RunAsync(failure => throw new AssertFailedException($"The storage step failed: {failure.Heading}"))
            .WaitAsync(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult()
        ?? throw new AssertFailedException("The storage step passed nothing.");

    // The own session over the folder, as a plain start opens it, which saves
    // since 1.1.0-preview.1; held to the temporary folder, so a test's own
    // session can never write outside it.
    public DiskLibrarySession Open(StorageReady ready) =>
        DiskLibrarySession.OpenOwn(Hold, ready, DataRoot, ManagedLibraryRoot, LargeLibraryFixture.Today, confineToTemporaryFolder: true);

    // Every file under the folder with its SHA-256.
    public SortedDictionary<string, string> Hashes() => StorageFixture.HashesOf(Root);

    // The storage marker's schema, as the core reads it.
    public string SchemaText() => File.ReadAllText(SchemaFilePath, Encoding.UTF8);

    public void Dispose()
    {
        Hold.Dispose();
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

    private void SaveLibrary(bool storedVersion = false)
    {
        // The storage step first, so the library is saved under the marker
        // it writes, as a library the 1.0 app has used is.
        Ready();
        var repository = new ManuscriptRepository(DataFolder, ManagedLibraryRoot);
        List<Manuscript> library = [.. Titles.Select(title => new Manuscript { Title = title })];
        if (storedVersion)
        {
            string source = Path.Combine(Root, "Draft 1.docx");
            File.WriteAllText(source, "The first draft, stored in the library.");
            library[0].Versions.Add(new ManuscriptVersion { Label = "Draft 1", IsManagedCopy = true, LocalFilePath = source });
        }

        repository.Save(library);
        repository.Save(library);
        if (storedVersion)
        {
            StoredVersionFile = library[0].Versions[0].LocalFilePath;
            Assert.IsTrue(
                File.Exists(StoredVersionFile) && StoredVersionFile.StartsWith(ManagedLibraryRoot, StringComparison.Ordinal),
                "The version was not stored in the managed library.");
        }
    }

    private void SaveAuthors()
    {
        var authors = new AuthorLibraryData();
        authors.Authors.Add(new AuthorRecord { GivenName = "Avery", FamilyName = "Example", IsMe = true });
        authors.Journals.Add(new JournalRecord { Name = "Journal of Coastal Notes" });
        new AuthorLibraryRepository(DataFolder).Save(authors);
    }
}
