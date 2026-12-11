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
// person's own library, which stays read-only (OwnLibraryGuard), that line
// is LookOnlyLine on the Overview cards and in the Authors section, shown by
// the app's own shell over an own library written to a folder of the test's
// own; a snapshot keeps ReadOnlyLine (OverviewCardsViewTests).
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

    // The Overview's chooser button and its section line, on an own library.
    [TestMethod]
    public void TheOverviewCardsSayTheLookOnlyLineOnAnOwnLibrary()
    {
        using DiskLibrarySession session = OpenOwn();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);

        string[] shown = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session, paper.Id);
            OverviewSection overview = (OverviewSection)window.Page.SelectedSection!;
            Button choose = window.Part<Button>("ChooseFromLibrary");
            return new[]
            {
                window.Page.WhyReadOnly,
                overview.WhyNoWrite,
                overview.Chooser.WhyOff,
                choose.IsEffectivelyEnabled + "|" + ToolTip.GetTip(choose) + "|" + AutomationProperties.GetHelpText(choose),
            };
        });

        CollectionAssert.AreEqual(
            new[]
            {
                LibraryWrites.LookOnlyLine,
                LibraryWrites.LookOnlyLine,
                LibraryWrites.LookOnlyLine,
                "False|" + LibraryWrites.LookOnlyLine + "|" + LibraryWrites.LookOnlyLine,
            },
            shown);
    }

    // The Authors section's line and Add Author, on an own library.
    [TestMethod]
    public void TheAuthorsSectionSaysTheLookOnlyLineOnAnOwnLibrary()
    {
        using DiskLibrarySession session = OpenOwn();
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);

        string[] shown = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(new PageRequest(PageKey.Manuscript, paper.Id, AuthorsSection.SectionKey));
            Dispatcher.UIThread.RunJobs();
            AuthorsSection section = window.Page.Sections.OfType<AuthorsSection>().Single();
            TextBlock line = window.Part<TextBlock>("ReadOnlyLine");
            Button add = window.Part<Button>("AddAuthor");
            return new[]
            {
                section.ReadOnlyLine,
                line.IsEffectivelyVisible + "|" + line.Text,
                add.IsEffectivelyEnabled + "|" + AutomationProperties.GetHelpText(add),
            };
        });

        CollectionAssert.AreEqual(
            new[]
            {
                LibraryWrites.LookOnlyLine,
                "True|" + LibraryWrites.LookOnlyLine,
                "False|" + LibraryWrites.LookOnlyLine,
            },
            shown);
    }

    // A person's own library over the example's files, read-only as every
    // own library is until its guard is lifted.
    private DiskLibrarySession OpenOwn()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Own, LargeLibraryFixture.Today, prepare: null, snapshot: null);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.IsTrue(session.IsReadOnly, "The own library could be saved.");
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }
}
