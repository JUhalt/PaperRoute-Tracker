using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Versions;

// Build 11 (#426) in the window: the Versions section shown by the app's own
// shell over the example library, written to a folder of the test's own and
// read through the session (DiskLibrarySession). Its parts in Light and
// Dark, the edit mode's every field, the disk round trip of a version whose
// file is copied into the PaperRoute Library by the page's Save, a failed
// Save that leaves no copy behind, a library that cannot be saved (a
// snapshot), on which nothing is written, and the list's rows at the
// window's smallest size. Browse... is answered by the test (VersionInteractions),
// never by a picker. A save writes that folder only, under the assembly's
// storage guard.
[TestClass]
public sealed class VersionsViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    private string ManagedDirectory => Path.Combine(_root, "library");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialVersionsView-" + Guid.NewGuid().ToString("N"));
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

    // The section's tab, info line, buttons, list and details, in both
    // themes; then Edit Details turns the details pane into the edit mode,
    // with every field of today's window.
    [TestMethod]
    [DataRow("Light", DisplayName = "TheExampleShowsItsVersionsInLight")]
    [DataRow("Dark", DisplayName = "TheExampleShowsItsVersionsInDark")]
    public void TheExampleShowsItsVersions(string theme)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        ThemeVariant variant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;

        (string tab, string info, int rows, string details, bool addOn, string[] editorParts, bool detailsShown) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, variant);
            string tabName = AutomationProperties.GetName(window.SelectedTab()) ?? string.Empty;
            string infoText = window.Part<TextBlock>("VersionInfo").Text ?? string.Empty;
            int count = window.Part<ListBox>("VersionList").ItemCount;
            string detailsText = window.Part<SelectableTextBlock>("VersionDetails").Text ?? string.Empty;
            bool add = window.Part<Button>("AddVersion").IsEffectivelyEnabled;
            window.Click(window.Part<Button>("EditDetails"));
            window.Settle();
            string[] parts = [.. EditorParts.Where(name => Shown(window, name))];
            return (tabName, infoText, count, detailsText, add, parts, window.Part<Border>("DetailsPane").IsEffectivelyVisible);
        });

        Assert.AreEqual("Versions", tab);
        Assert.AreEqual(VersionTexts.Info(paper.Versions.Count), info);
        Assert.AreEqual(paper.Versions.Count, rows);
        StringAssert.StartsWith(details, "Version date: ");
        Assert.IsTrue(addOn, "Add Version is off on a library that saves.");
        CollectionAssert.AreEqual(EditorParts, editorParts, "The edit mode lacks a field of today's window.");
        Assert.IsFalse(detailsShown, "The details stayed beside the edit mode.");
    }

    // 1.0.x's five question marks of this window: the hint shows when the
    // pointer rests on the label's words, and goes when it leaves.
    [TestMethod]
    public void RestingOnALabelShowsItsHint()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        (string Label, string Hint)[] hints =
        [
            ("DateLabel", VersionTexts.DateHelp),
            ("SubmissionLabel", VersionTexts.SubmissionHelp),
            ("DecisionLabel", VersionTexts.DecisionHelp),
            ("RoundLabel", VersionTexts.RevisionRoundHelp),
            ("CurrentLabel", VersionTexts.CurrentVersionHelp),
        ];

        string[] wrong = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light);
            window.Click(window.Part<Button>("EditDetails"));
            window.Settle();
            var found = new List<string>();
            foreach ((string name, string hint) in hints)
            {
                TextBlock label = window.Part<TextBlock>(name);
                label.BringIntoView();
                Dispatcher.UIThread.RunJobs();
                Easing.WaitUntilSteady(window.Window);
                Point at = label.TranslatePoint(new Point(6, label.Bounds.Height / 2), window.Window) ?? throw new AssertFailedException($"{name} is not in the window.");
                window.Window.MouseMove(at, RawInputModifiers.None);
                if (!BoardWindow.WaitFor(() => ToolTip.GetIsOpen(label), PageWindow.Limit))
                {
                    found.Add($"{name} shows nothing.");
                    break;
                }

                if (ToolTip.GetTip(label) as string != hint)
                {
                    found.Add($"{name} shows \"{ToolTip.GetTip(label)}\".");
                }

                window.Window.MouseMove(new Point(2, 2), RawInputModifiers.None);
                if (!BoardWindow.WaitFor(() => !ToolTip.GetIsOpen(label), PageWindow.Limit))
                {
                    found.Add($"{name} keeps its hint after the pointer left.");
                }
            }

            return found.ToArray();
        });

        Assert.IsEmpty(wrong, string.Join(Environment.NewLine, wrong));
    }

    // The disk round trip: a version whose file Browse... chose, marked for
    // the PaperRoute Library, saved by the page's Save through the session,
    // and read back from the disk by a new one, its copy in the Library.
    [TestMethod]
    public void AManagedCopyMakesTheRoundTripToDisk()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        string source = WriteSource("Revised manuscript.docx", "The revision as sent.");

        (string pending, string saved, bool unsaved) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light);
            VersionsSection section = AddFromBrowse(window, source);
            string beforeSave = section.Rows[^1].Text;
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (beforeSave, section.Rows.Single(row => row.Text.Contains("Revised manuscript", StringComparison.Ordinal)).Text, window.Page.HasUnsavedWork);
        });

        StringAssert.EndsWith(pending, "• pending Library copy");
        StringAssert.EndsWith(saved, "   [CURRENT]   • PaperRoute Library");
        Assert.IsFalse(unsaved, "The save left the page unsaved.");
        Manuscript back = ReadBack(paper.Id);
        ManuscriptVersion version = back.Versions.Single(item => item.Label == "Revised manuscript");
        Assert.IsTrue(version.IsManagedCopy);
        Assert.AreEqual(version.Id, back.CurrentVersionId);
        Assert.AreEqual(
            Path.GetFullPath(Path.Combine(ManagedDirectory, paper.Id.ToString("N"), "versions", version.Id.ToString("N"))),
            Path.GetDirectoryName(Path.GetFullPath(version.LocalFilePath)),
            "The copy is not in the version's Library folder.");
        StringAssert.StartsWith(Path.GetFileName(version.LocalFilePath), "Revised manuscript", StringComparison.Ordinal);
        StringAssert.EndsWith(version.LocalFilePath, ".docx", StringComparison.Ordinal);
        Assert.AreEqual("The revision as sent.", File.ReadAllText(version.LocalFilePath));
        Assert.AreEqual("The revision as sent.", File.ReadAllText(source), "The source changed.");
    }

    // The frame design's A11: the repository copies a file marked for the
    // Library before it writes the library file. A Save whose write fails
    // leaves no copy behind: the Library's files are as before, the page
    // keeps the version waiting for its copy, and the next Save copies it
    // once.
    [TestMethod]
    public void AFailedPageSaveLeavesNoManagedCopyBehind()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        string source = WriteSource("Revised manuscript.docx", "The revision as sent.");
        IReadOnlyDictionary<string, string> before = LibrarySaveTests.FileState(ManagedDirectory);
        string blocker = Path.Combine(_root, "data", PageSaveOnDiskTests.LibraryTemporaryFile);

        (string[] changed, string row, bool unsaved, string kept, string[] afterRetry) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light);
            VersionsSection section = AddFromBrowse(window, source);
            Directory.CreateDirectory(blocker);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            string[] failed = LibrarySaveTests.Changed(before, LibrarySaveTests.FileState(ManagedDirectory));
            string line = section.Rows.Single(item => item.Text.Contains("Revised manuscript", StringComparison.Ordinal)).Text;
            bool stillUnsaved = window.Page.HasUnsavedWork;
            string path = window.Page.Copy.Working.Versions.Single(item => item.Label == "Revised manuscript").LocalFilePath;

            Directory.Delete(blocker);
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Dispatcher.UIThread.RunJobs();
            return (failed, line, stillUnsaved, path, LibrarySaveTests.Changed(before, LibrarySaveTests.FileState(ManagedDirectory)));
        });

        Assert.IsEmpty(changed, "A failed save left files in the Library: " + string.Join(", ", changed));
        StringAssert.EndsWith(row, "• pending Library copy");
        Assert.IsTrue(unsaved, "A failed save left the page saved.");
        Assert.AreEqual(source, kept, "The page lost the source of the copy.");
        Assert.HasCount(1, afterRetry, "The next save did not copy the file once: " + string.Join(", ", afterRetry));
        StringAssert.Contains(afterRetry[0], "/Revised manuscript", StringComparison.Ordinal);
        StringAssert.EndsWith(afterRetry[0], ".docx", StringComparison.Ordinal);
        StringAssert.StartsWith(afterRetry[0], paper.Id.ToString("N") + "/versions/");
    }

    // A library that cannot be saved, a snapshot (a person's own library
    // until 1.1.0-preview.1 lifted its guard): nothing that writes is on,
    // each says why, a command run anyway changes nothing, Save writes
    // nothing, and no file anywhere under the library is written.
    [TestMethod]
    public void ALibraryThatCannotBeSavedWritesNoFile()
    {
        using DiskLibrarySession session = OpenSnapshot();
        Manuscript paper = VersionsSurfaces.Paper(session);
        IReadOnlyDictionary<string, string> before = LibrarySaveTests.FileState(_root);

        (bool addOn, bool editOn, bool deleteOn, string line, bool opened, bool saved, int asked) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light);
            var questions = new VersionInteractions { ChosenFile = WriteSource("never.docx", "never"), DeleteAnswer = true };
            window.Page.PageInteractions = questions;
            VersionsSection section = window.Page.Sections.OfType<VersionsSection>().Single();
            bool add = window.Part<Button>("AddVersion").IsEffectivelyEnabled;
            bool edit = window.Part<Button>("EditDetails").IsEffectivelyEnabled;
            bool delete = window.Part<Button>("DeleteVersion").IsEffectivelyEnabled;
            string why = window.Part<TextBlock>("ReadOnlyLine").Text ?? string.Empty;
            section.AddVersionCommand.Execute(null);
            section.EditDetailsCommand.Execute(null);
            section.SetCurrentCommand.Execute(null);
            section.DeleteVersionCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            bool wrote = window.Page.SaveAsync().GetAwaiter().GetResult();
            return (add, edit, delete, why, section.Editor is not null, wrote, questions.Questions.Count);
        });

        Assert.IsFalse(addOn);
        Assert.IsFalse(editOn);
        Assert.IsFalse(deleteOn);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, line);
        Assert.IsFalse(opened, "The edit mode opened on a read-only library.");
        Assert.AreEqual(0, asked, "Delete Version asked on a read-only library.");
        Assert.IsFalse(saved, "Save went on over a read-only library.");
        File.Delete(Path.Combine(_root, "sources", "never.docx"));
        string[] changed = LibrarySaveTests.Changed(before, LibrarySaveTests.FileState(_root));
        Assert.IsEmpty(changed, "A read-only library was written: " + string.Join(", ", changed));
    }

    // The list's rows wrap inside the list at the window's smallest size
    // (960x680, WindowFrameTests) and at 1280x800, the sweep's picture
    // (sweep-page-manuscript-versions-list-light.png) having shown rows cut
    // off at the right ("• met..."): no row reaches past the list, the list
    // never scrolls sideways, no line of a row is cut short, and a long label
    // takes a second line. Saved as a picture for a person to look at.
    [TestMethod]
    [DataRow(960, 680, DisplayName = "EachVersionRowWrapsInsideTheListAt960x680")]
    [DataRow(1280, 800, DisplayName = "EachVersionRowWrapsInsideTheListAt1280x800")]
    public void EachVersionRowWrapsInsideTheList(int width, int height)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        paper.Versions[0].Label = "Revised manuscript after the second round of reviews, with the editor's requested changes to the methods and figures";

        (string[] problems, int shown, int wrapped) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light, width, height);
            ListBox list = window.Part<ListBox>("VersionList");
            ScrollViewer scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            List<TextBlock> lines = [.. list.GetVisualDescendants().OfType<TextBlock>().Where(line => line.Name == "VersionLine" && line.IsEffectivelyVisible)];
            var found = new List<string>();
            if (scroller.Extent.Width > scroller.Viewport.Width + 0.5)
            {
                found.Add($"The list scrolls sideways: {scroller.Extent.Width:0} wide in {scroller.Viewport.Width:0}.");
            }

            foreach (TextBlock line in lines)
            {
                double end = line.TranslatePoint(new Point(line.Bounds.Width, 0), list)?.X ?? double.PositiveInfinity;
                if (end > list.Bounds.Width + 0.5)
                {
                    found.Add($"\"{line.Text}\" reaches past the list ({end:0} in {list.Bounds.Width:0}).");
                }

                if (line.TextLayout.WidthIncludingTrailingWhitespace > line.Bounds.Width + 0.5 || line.TextLayout.TextLines.Any(text => text.HasCollapsed))
                {
                    found.Add($"\"{line.Text}\" is cut short.");
                }
            }

            Pictures.Save(window.Window, $"page-manuscript-versions-list-{width}x{height}", TestContext);
            return (found.ToArray(), lines.Count, lines.Count(line => line.TextLayout.TextLines.Count > 1));
        });

        Assert.AreEqual(paper.Versions.Count, shown, "Not every version's row is shown.");
        Assert.IsEmpty(problems, string.Join(" ", problems));
        Assert.IsGreaterThanOrEqualTo(1, wrapped, "The long label did not take a second line.");
    }

    // The storage choices keep every word in a narrow window, on a second line
    // where they need one (#602: the first one lost its end at 1000 and at 1141).
    [TestMethod]
    [DataRow(960)]
    [DataRow(1141)]
    public void EachStorageChoiceShowsEveryWord(int width)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        string[] problems = Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light, width, 717);
            window.Click(window.Part<Button>("EditDetails"));
            var found = new List<string>();
            foreach (string name in new[] { "ManagedChoice", "LinkedChoice", "MetadataChoice" })
            {
                RadioButton choice = window.Part<RadioButton>(name);
                TextBlock text = choice.GetVisualDescendants().OfType<TextBlock>().Single();
                var field = (Control)choice.Parent!;
                double end = text.TranslatePoint(new Point(text.TextLayout.WidthIncludingTrailingWhitespace, 0), field)?.X ?? double.PositiveInfinity;
                if (end > field.Bounds.Width + 0.5)
                {
                    found.Add($"\"{text.Text}\" ends at {end:0} in {field.Bounds.Width:0}.");
                }
            }

            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, $"page-manuscript-versions-storage-{width}", TestContext);
            return found.ToArray();
        });

        Assert.IsEmpty(problems, string.Join(" ", problems));
    }

    // The bar's longest sentence shows every word in a
    // narrow window, on a second line where it needs one (#602: it lost its end
    // at 1141 wide).
    [TestMethod]
    [DataRow(960)]
    [DataRow(1141)]
    public void TheUnsavedChangesBarShowsItsWholeSentence(int width)
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript paper = VersionsSurfaces.Paper(session);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, paper, ThemeVariant.Light, width, 717);
            window.Click(window.Part<Button>("EditDetails"));
            window.Part<TextBox>("LabelBox").Text = "Another label";
            Easing.WaitUntilSteady(window.Window);
            TextBlock hint = window.Window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "SaveHint");
            Assert.IsTrue(hint.IsEffectivelyVisible, "The bar shows.");
            Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, hint.Text);
            hint.SetCurrentValue(TextBlock.TextProperty, ManuscriptEditorViewModel.UnkeptHint);
            Easing.WaitUntilSteady(window.Window);
            Assert.IsFalse(hint.TextLayout.TextLines.Any(line => line.HasCollapsed), "No word is cut.");
            Assert.IsLessThanOrEqualTo(hint.Bounds.Width + 0.5, hint.TextLayout.WidthIncludingTrailingWhitespace, "The sentence stays inside its place.");
            Assert.IsLessThanOrEqualTo(hint.Bounds.Height + 0.5, hint.TextLayout.Height, "Every line is in sight.");
            Pictures.Save(window.Window, $"page-manuscript-save-bar-editor-{width}", TestContext);
        });
    }

    // The edit mode's fields, in today's order, and its two buttons.
    private static readonly string[] EditorParts =
    [
        "LabelBox", "DateBox", "FileBox", "BrowseButton", "ClearButton", "ManagedChoice", "LinkedChoice", "MetadataChoice",
        "SubmissionBox", "DecisionBox", "TrackRoundBox", "RoundBox", "MakeCurrentBox", "NotesBox", "Provenance", "CancelEdit", "DoneEdit",
    ];

    // Add Version clicked, Browse... answered with the source, and Add
    // Version in the edit mode (run as its button runs it: the edit mode may
    // be below the window's fold).
    private static VersionsSection AddFromBrowse(PageWindow window, string source)
    {
        window.Page.PageInteractions = new VersionInteractions { ChosenFile = source };
        VersionsSection section = window.Page.Sections.OfType<VersionsSection>().Single();
        window.Click(window.Part<Button>("AddVersion"));
        window.Settle();
        Assert.IsTrue(Shown(window, "BrowseButton"), "The edit mode did not open.");
        section.Editor!.BrowseCommand.Execute(null);
        window.Settle();
        Assert.AreEqual(source, section.Editor?.FilePath, "Browse... did not take the file.");
        Assert.IsTrue(section.Editor!.IsManagedCopyChosen, "A chosen file was not marked for the Library.");
        section.Editor.FinishCommand.Execute(null);
        window.Settle();
        Assert.IsNull(section.Editor, "Add Version did not close the edit mode.");
        return section;
    }

    private static PageWindow Show(ILibrarySession session, Manuscript paper, ThemeVariant variant, double width = 1280, double height = 800)
    {
        PageWindow window = PageWindow.Show(session, variant: variant, width: width, height: height);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, VersionsSection.SectionKey));
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static bool Shown(PageWindow window, string name) =>
        window.View.GetVisualDescendants().OfType<Control>().Any(control => control.Name == name && control.IsEffectivelyVisible);

    private string WriteSource(string name, string text)
    {
        string path = Path.Combine(_root, "sources", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), ManagedDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // A snapshot of the example's files, the library kind that cannot be
    // saved (a person's own library saves since 1.1.0-preview.1).
    private DiskLibrarySession OpenSnapshot()
    {
        DiskLibrarySession session = PaperRoute.Desktop.Tests.Shell.ReadOnlyLibraries.Snapshot(_root);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.IsTrue(session.IsReadOnly, "The snapshot could be saved.");
        return session;
    }

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using var again = new DiskLibrarySession(Path.Combine(_root, "data"), ManagedDirectory, _root, LibraryKind.Example, LargeLibraryFixture.Today);
        again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
    }
}
