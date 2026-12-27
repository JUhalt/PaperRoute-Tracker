using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;

// The second wave's join (P1): on the new-manuscript page the saved record's
// Target journal row and Revision deadline line are hidden, and the
// Overview's Journal Library chooser sits under the new page's Target
// journal box, so a new manuscript's journal is chosen, or added, as a saved
// one's is. Shown by the app's own shell over the example library written to
// a folder of the test's own; what Save wrote is read back from the disk.
[TestClass]
public sealed class NewManuscriptJournalTests : StorageCheckedTests
{
    private const string Methods = "Fictional Journal of Research Methods";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-NewManuscriptJournal-" + Guid.NewGuid().ToString("N"));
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

    // The saved record's rows are hidden on a new page; the chooser opens
    // under the new page's box, and the journal chosen there is saved with
    // its link.
    [TestMethod]
    public void ANewManuscriptsJournalChosenFromTheLibraryIsSavedWithItsLink()
    {
        using DiskLibrarySession session = OpenExample();
        Guid methods = session.ReadAuthorLibrary().Journals.Single(journal => journal.Name == Methods).Id;

        (string[] shown, Guid id) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(PageRequest.NewManuscript());
            Guid id = window.Page.Copy.Working.Id;
            var seen = new List<string>
            {
                Shown(window, "TargetJournalRow") + "|" + Shown(window, "TargetJournalLabel") + "|" + Shown(window, "RevisionDeadline") + "|" + Shown(window, "DeadlineLabel"),
                Shown(window, "NewJournalBox") + "|" + Shown(window, "NewChooseFromLibrary") + "|" + Shown(window, "NewChooserHost"),
            };
            window.Click(window.Part<Button>("NewChooseFromLibrary"));
            Dispatcher.UIThread.RunJobs();
            seen.Add(Shown(window, "NewChooserHost").ToString());

            OverviewSection overview = (OverviewSection)window.Page.SelectedSection!;
            overview.Chooser.SelectedMatch = overview.Chooser.Matches.Single(choice => choice.Id == methods);
            window.Click(In<Button>(window, "NewChooserHost", "ChooseJournal"));
            Dispatcher.UIThread.RunJobs();
            seen.Add(Shown(window, "NewChooserHost") + "|" + window.Part<TextBox>("NewJournalBox").Text);

            window.TypeInTitle("A Study With a Chosen Journal");
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            return (seen.ToArray(), id);
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "False|False|False|False",
                "True|True|False",
                "True",
                "False|" + Methods,
            },
            shown);
        Manuscript saved = ReadBack(id);
        Assert.AreEqual((Methods, (Guid?)methods), (saved.TargetJournal, saved.TargetJournalId));
    }

    // A journal added inline on a new page: Save writes it to the author
    // and journal file, and the new record links it.
    [TestMethod]
    public void ANewManuscriptsJournalAddedInlineIsWrittenToTheAuthorFile()
    {
        using DiskLibrarySession session = OpenExample();
        int journalsBefore = ReadAuthors().Journals.Count;

        (Guid id, int journalsBeforeSave) = Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            window.Go(PageRequest.NewManuscript());
            Guid id = window.Page.Copy.Working.Id;
            window.Click(window.Part<Button>("NewChooseFromLibrary"));
            Dispatcher.UIThread.RunJobs();
            window.Click(In<Button>(window, "NewChooserHost", "StartAdding"));
            Dispatcher.UIThread.RunJobs();
            In<TextBox>(window, "NewChooserHost", "NewName").Text = "A Review Added on the New Page";
            window.Click(In<Button>(window, "NewChooserHost", "AddJournal"));
            Dispatcher.UIThread.RunJobs();
            int before = ReadAuthors().Journals.Count;
            window.TypeInTitle("A Study With an Added Journal");
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            return (id, before);
        });

        Assert.AreEqual(journalsBefore, journalsBeforeSave, "The journal reached the author file before Save.");
        JournalRecord added = ReadAuthors().Journals.Single(journal => journal.Name == "A Review Added on the New Page");
        Assert.HasCount(journalsBefore + 1, ReadAuthors().Journals);
        Manuscript saved = ReadBack(id);
        Assert.AreEqual(("A Review Added on the New Page", (Guid?)added.Id), (saved.TargetJournal, saved.TargetJournalId));
    }

    private static bool Shown(PageWindow window, string name) =>
        window.Part<Control>(name).IsEffectivelyVisible;

    // A part of the chooser under one host: the saved record's row holds a
    // chooser view of its own, hidden on a new page.
    private static T In<T>(PageWindow window, string host, string name)
        where T : Control =>
        window.Part<Panel>(host).GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"{host} has no {typeof(T).Name} named {name}.");

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.HasCount(7, session.Manuscripts);
        return session;
    }

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using var again = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }

    private AuthorLibraryData ReadAuthors() => new AuthorLibraryRepository(Path.Combine(_root, "data")).Load();
}
