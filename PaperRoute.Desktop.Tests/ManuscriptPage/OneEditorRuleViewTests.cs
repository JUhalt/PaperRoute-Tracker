using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The page's one rule for its editors in the app's own window (#424): what a
// waiting button says to the eye and to a screen reader, an editor kept over
// a tab change and a stopped Ctrl+S, then kept, saved and read back from the
// disk of an example library of the test's own; and the keyboard after
// Cancel, for every editor of the page.
[TestClass]
public sealed class OneEditorRuleViewTests : StorageCheckedTests
{
    private const string Address = "https://osf.example.org/one-editor";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-OneEditor-" + Guid.NewGuid().ToString("N"));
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

    [TestMethod]
    public void ALinkTypedOutlastsAnotherTabAndAStoppedSaveAndReachesTheDisk()
    {
        LargeLibraryFixture.WriteExample(_root);
        Guid id;
        using (DiskLibrarySession session = Library())
        {
            id = session.Manuscripts.First(item => item.Location == ManuscriptLocation.Pipeline && item.Authors.Count == 3).Id;
            string reason = PageEditors.FinishOrCancel(OverviewSection.SectionKey);
            string file = Path.Combine(_root, "data", "manuscripts.json");
            byte[] before = File.ReadAllBytes(file);
            Headless.Run(() =>
            {
                using PageWindow window = PageWindow.Show(session, id);
                Button add = window.Part<Button>("AddLinkButton");
                add.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                window.Click(add);
                window.Part<TextBox>("LinkLabelBox").Focus(NavigationMethod.Tab);
                Keyboard.Type(window.Window, "Data");
                window.Part<TextBox>("LinkUrlBox").Focus(NavigationMethod.Tab);
                Keyboard.Type(window.Window, Address);

                window.ClickTab("Authors");
                Button addAuthor = window.Part<Button>("AddAuthor");
                Assert.IsFalse(addAuthor.IsEffectivelyEnabled, "Add Author is on while the link is open.");
                Assert.AreEqual(reason, ToolTip.GetTip(addAuthor), "The tooltip does not say why.");
                Assert.IsTrue(ToolTip.GetShowOnDisabled(addAuthor) && ToolTip.GetServiceEnabled(addAuthor), "The tooltip of the waiting button is not shown.");
                Assert.AreEqual(reason, AutomationProperties.GetHelpText(addAuthor), "A screen reader is not told why.");
                Button edit = window.Part<Button>("EditButton");
                Assert.IsFalse(edit.IsEffectivelyEnabled);
                Assert.AreEqual(reason, AutomationProperties.GetHelpText(edit));

                window.Press(Key.S, RawInputModifiers.Control);
                window.WaitForSave();
                Dispatcher.UIThread.RunJobs();
                Assert.AreEqual(OverviewSection.SectionKey, window.Page.SelectedSection?.Key, "The stopped Save did not show the tab of the editor.");
                Assert.AreEqual("Manuscript.Links.Done", window.FocusedId);
                Assert.AreEqual(Address, window.Part<TextBox>("LinkUrlBox").Text);
                CollectionAssert.AreEqual(before, File.ReadAllBytes(file), "The stopped Save wrote the library.");

                window.Press(Key.Enter);
                Assert.IsFalse(window.Page.Editors.IsAnyOpen, "Done did not close the link's editor.");
                Assert.AreEqual("Manuscript.Links.Edit", window.FocusedId);
                window.ClickTab("Authors");
                Assert.IsTrue(window.Part<Button>("AddAuthor").IsEffectivelyEnabled, "Add Author stayed off.");
                Assert.IsTrue(string.IsNullOrEmpty(AutomationProperties.GetHelpText(window.Part<Button>("AddAuthor"))));
                window.Press(Key.S, RawInputModifiers.Control);
                window.WaitForSave();
                Dispatcher.UIThread.RunJobs();
                Assert.IsFalse(window.Page.HasUnsavedWork, "Ctrl+S left the link unsaved: " + window.Page.SaveBarHint);
            });
        }

        using DiskLibrarySession again = Library();
        Assert.IsTrue(again.Find(id)!.RelatedLinks.Any(link => link.Url == Address), "The link is not on the disk.");
    }

    // Cancel, for every editor of the page's register: the keyboard is on a
    // button of the page that is there and on, never lost to the window.
    [TestMethod]
    public void CancelGivesTheKeyboardBackFromEveryEditor()
    {
        var problems = new List<string>();
        foreach ((string holder, string kind) in OneEditorRuleTests.s_kinds)
        {
            Manuscript paper = OpenEditors.Paper();
            paper.ReadinessProfiles.Add(new ManuscriptReadiness
            {
                JournalName = "Journal of Careful Tests",
                Items = [new ReadinessItemState { Title = "Cover letter" }],
            });
            using var session = new AuthorsTestSession([paper], OpenEditors.People());
            string? problem = Headless.Run(() =>
            {
                using PageWindow window = PageWindow.Show(session);
                (string section, string? tab) = Place(holder);
                window.Go(new PageRequest(PageKey.Manuscript, paper.Id, section));
                if (tab is not null)
                {
                    TabStripItem item = window.Part<TabStripItem>(tab);
                    item.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    window.Click(item);
                }

                Action cancel = OpenEditors.Type(window.Page, kind);
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(window.Page.Editors.IsAnyOpen);
                cancel();
                Dispatcher.UIThread.RunJobs();
                if (window.Page.Editors.IsAnyOpen)
                {
                    return $"The {kind} is open after Cancel.";
                }

                return window.Focused is Control { IsEffectivelyEnabled: true, IsEffectivelyVisible: true } focused && window.View.IsVisualAncestorOf(focused)
                    ? null
                    : $"After the {kind} the keyboard is on {window.Focused?.GetType().Name ?? "nothing"} \"{window.FocusedId}\".";
            });
            if (problem is not null)
            {
                problems.Add(problem);
            }
        }

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // The section and the submission's tab that show the holder's editor.
    private static (string Section, string? Tab) Place(string holder) => holder[..holder.IndexOf('.', StringComparison.Ordinal)] switch
    {
        nameof(AuthorsSection) => (AuthorsSection.SectionKey, null),
        nameof(VersionsSection) => (VersionsSection.SectionKey, null),
        nameof(ReadinessSection) or "PacketsList" => (ReadinessSection.SectionKey, null),
        nameof(SubmissionsSection) => (SubmissionsSection.SectionKey, null),
        "DecisionsList" => (SubmissionsSection.SectionKey, "DecisionsTab"),
        "ReviewerResponsesList" => (SubmissionsSection.SectionKey, "ReviewerResponsesTab"),
        "CorrespondenceList" => (SubmissionsSection.SectionKey, "CorrespondenceTab"),
        _ => (OverviewSection.SectionKey, null),
    };

    private DiskLibrarySession Library()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
