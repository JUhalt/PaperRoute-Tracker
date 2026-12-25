using System.Reflection;
using System.Runtime.CompilerServices;
using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.CoreSurface;

// The core grants its internals to test projects only: no program that ships
// depends on a friend grant (plan section 2, point 5). The compiler refuses a
// Friend use in PaperRoute.Desktop and PaperRoute.ViewModels while the core
// grants them nothing; these tests keep a grant from being added by accident,
// which would lift that without a word.
[TestClass]
public sealed class CoreGrantTests
{
    // The test projects, and the made-up libraries the tests and the start
    // measurements read. None of them ships.
    private static readonly string[] s_mayBeGranted =
        ["PaperRoute.Core.Tests", "PaperRoute.Desktop.Tests", "PaperRoute.TestFixtures"];

    // The core's starting members: they decide where every storage root lies,
    // or write the example library. They are Public because the view models
    // call them (SessionStart, TrialStartup), and were Friend, granted to the
    // view models only, until 1.1.
    private static readonly string[] s_viewModelsOnly =
    [
        "M:ManuscriptPipeline.Services.ExampleLibraryService.EndSession",
        "M:ManuscriptPipeline.Services.ExampleLibraryService.Seed(System.DateTime,ManuscriptPipeline.Models.OnlineServicesSettings)",
        "M:ManuscriptPipeline.Services.ExampleLibraryService.StartSession",
        "M:ManuscriptPipeline.Services.StorageEnvironment.ConfigureIsolatedSessionRoot(System.String)",
        "M:ManuscriptPipeline.Services.StorageEnvironment.KeepEveryRootInside(System.String)",
    ];

    [TestMethod]
    public void TheCoreGrantsItsInternalsToTestProjectsOnly()
    {
        string[] grants = [.. typeof(Manuscript).Assembly.GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(grant => grant.AssemblyName.Split(',')[0].Trim())
            .Order(StringComparer.Ordinal)];

        // The reader is live: the core's grant to this test project is read.
        CollectionAssert.Contains(grants, typeof(CoreGrantTests).Assembly.GetName().Name,
            $"The core's InternalsVisibleTo list was not read: {string.Join(", ", grants)}.");

        string[] others = [.. grants.Except(s_mayBeGranted, StringComparer.OrdinalIgnoreCase)];
        Assert.IsEmpty(others,
            $"PaperRoute.Core grants its internals to {string.Join(", ", others)} (PaperRoute.Core/Properties/AssemblyInfo.vb). " +
            "What a program that ships uses of the core is Public, with a short comment: remove the grant.");
    }

    [TestMethod]
    public void OnlyTheViewModelsStartTheCoresStorage()
    {
        string core = typeof(Manuscript).Assembly.GetName().Name
            ?? throw new InvalidOperationException("The core assembly has no name.");
        string[] Used(Assembly assembly) => [.. CoreReferenceReader.Read(assembly.Location, core)
            .Select(reference => reference.Id)
            .Intersect(s_viewModelsOnly, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

        // The list is live: the view models call every member on it.
        CollectionAssert.AreEqual(s_viewModelsOnly, Used(typeof(ILibrarySession).Assembly));

        string[] inTheApp = Used(typeof(App).Assembly);
        Assert.IsEmpty(inTheApp,
            "PaperRoute.Desktop calls what decides where the storage lies. That belongs in the view models' SessionStart " +
            "and TrialStartup (start-up design 2.1): " + string.Join(", ", inTheApp));
    }
}
