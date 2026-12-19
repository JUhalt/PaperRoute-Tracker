using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The second wave's join (P2): the manuscript page's frame gives the one
// line a control that writes shows when the library cannot be saved
// (ManuscriptEditorViewModel.WhyReadOnly), and every section reads it. On a
// person's own library, which saves since 1.1.0-preview.1 (OwnLibraryGuard),
// there is no such line: the Overview cards' chooser and the Authors
// section's Add Author are on. On a snapshot, which cannot be saved, the line
// is ReadOnlyLine on both (it was the own library's look-only line until the
// Preview). Shown by the app's own shell over a library written to a folder
// of the test's own.
[TestClass]
public sealed class OwnLibraryLineTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-OwnLibraryLine-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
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

    // The Overview's chooser button and its section line.
    [TestMethod]
    [DataRow("own", DisplayName = "TheOverviewCardsSayTheLibrarysLineOnAPersonsOwnLibrary")]
    [DataRow("snapshot", DisplayName = "TheOverviewCardsSayTheLibrarysLineOnASnapshot")]
    public void TheOverviewCardsSayTheLibrarysLine(string library)
    {
        using DiskLibrarySession session = Open(library);
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);

        string[] shown = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            OverviewSection overview = (OverviewSection)window.Page.SelectedSection!;
            Button choose = window.Part<Button>("ChooseFromLibrary");
            return library == "own"
                ? [window.Page.WhyReadOnly, overview.WhyNoWrite, overview.Chooser.WhyOff, choose.IsEffectivelyEnabled.ToString()]
                : new[]
                {
                    window.Page.WhyReadOnly,
                    overview.WhyNoWrite,
                    overview.Chooser.WhyOff,
                    choose.IsEffectivelyEnabled + "|" + ToolTip.GetTip(choose) + "|" + AutomationProperties.GetHelpText(choose),
                };
        });

        string[] expected = library == "own"
            ? ["", "", "", "True"]
            :
            [
                LibraryWrites.ReadOnlyLine,
                LibraryWrites.ReadOnlyLine,
                LibraryWrites.ReadOnlyLine,
                "False|" + LibraryWrites.ReadOnlyLine + "|" + LibraryWrites.ReadOnlyLine,
            ];
        CollectionAssert.AreEqual(expected, shown);
    }

    // The Authors section's line and Add Author.
    [TestMethod]
    [DataRow("own", DisplayName = "TheAuthorsSectionSaysTheLibrarysLineOnAPersonsOwnLibrary")]
    [DataRow("snapshot", DisplayName = "TheAuthorsSectionSaysTheLibrarysLineOnASnapshot")]
    public void TheAuthorsSectionSaysTheLibrarysLine(string library)
    {
        using DiskLibrarySession session = Open(library);
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);

        string[] shown = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(new PageRequest(PageKey.Manuscript, paper.Id, AuthorsSection.SectionKey));
            Dispatcher.UIThread.RunJobs();
            AuthorsSection section = window.Page.Sections.OfType<AuthorsSection>().Single();
            TextBlock line = window.Part<TextBlock>("ReadOnlyLine");
            Button add = window.Part<Button>("AddAuthor");
            return library == "own"
                ? [section.ReadOnlyLine, line.IsEffectivelyVisible.ToString(), add.IsEffectivelyEnabled.ToString()]
                : new[]
                {
                    section.ReadOnlyLine,
                    line.IsEffectivelyVisible + "|" + line.Text,
                    add.IsEffectivelyEnabled + "|" + AutomationProperties.GetHelpText(add),
                };
        });

        string[] expected = library == "own"
            ? ["", "False", "True"]
            :
            [
                LibraryWrites.ReadOnlyLine,
                "True|" + LibraryWrites.ReadOnlyLine,
                "False|" + LibraryWrites.ReadOnlyLine,
            ];
        CollectionAssert.AreEqual(expected, shown);
    }

    // A person's own library over the example's files, which saves, or a
    // snapshot copied from them, which cannot be saved.
    private DiskLibrarySession Open(string library)
    {
        DiskLibrarySession session;
        if (library == "own")
        {
            LargeLibraryFixture.WriteExample(_root);
            session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Own, LargeLibraryFixture.Today, prepare: null, snapshot: null);
        }
        else
        {
            session = PaperRoute.Desktop.Tests.Shell.ReadOnlyLibraries.Snapshot(_root);
        }

        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.AreEqual(library != "own", session.IsReadOnly, $"The {library} library's read-only state.");
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }
}
