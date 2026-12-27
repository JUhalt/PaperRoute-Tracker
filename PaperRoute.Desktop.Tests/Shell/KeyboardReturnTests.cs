using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.ImportExport;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Journals;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Journals;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.Readiness.Packets;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The keyboard after a system file window or a question closes (#587, MACKEYS
// 2): back on the button that opened it, though its command turned it off
// meanwhile, so Tab goes on from there and Esc still closes a panel. The
// window's own dialogs (WindowDialogs) on the example written to the test's
// own folder, the system's pickers stood in for (KeyboardReturn.SavePicker
// and OpenPicker): no system window opens.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed partial class KeyboardReturnTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-KeyboardReturn-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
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

    // BibTeX: Export Selected, Esc in the save window; the keyboard is on
    // Export Selected, and Esc then closes the list.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheBibTeXListHasTheKeyboardAgainAfterACancelledSave(bool byKeyboard)
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var picker = new Picker(board.Window);
            ImportExportView view = ShowImportExport(board);
            board.Click(ById(view, "ImportExport.ExportBibTeX"));
            Button export = ById(view, "Export.Export");
            Press(board, export, byKeyboard);
            Assert.IsNotNull(picker.Save, "Export Selected asked for no file.");
            Assert.IsFalse(export.IsEffectivelyEnabled, "The button stayed on while the window is open: this test shows nothing.");
            picker.CancelSave();
            Assert.AreSame(export, board.Focused(), "No control, or another, has the keyboard after the save window.");
            Assert.AreEqual(byKeyboard, export.Classes.Contains(":focus-visible"), "The focus ring is not as it was.");

            board.Press(Key.Escape);
            Assert.IsNull(((ImportExportViewModel)view.DataContext!).ExportPanel, "Esc did not close the list.");
            return true;
        });
    }

    // Excel: the page's own command, cancelled and then saved.
    [TestMethod]
    public void TheExcelCommandHasTheKeyboardAgainCancelledOrSaved()
    {
        using DiskLibrarySession session = Open();
        string file = Path.Combine(_root, "library.xlsx");
        File.WriteAllText(file, string.Empty);
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var picker = new Picker(board.Window);
            ImportExportView view = ShowImportExport(board);
            Button excel = ById(view, "ImportExport.ExportExcel");
            Press(board, excel, byKeyboard: true);
            Assert.IsNotNull(picker.Save, "Export Library asked for no file.");
            picker.CancelSave();
            Assert.AreSame(excel, board.Focused(), "After Esc in the save window.");

            Press(board, excel, byKeyboard: true);
            Assert.IsNotNull(picker.Save);
            picker.EndSave(file);
            Assert.IsTrue(BoardWindow.WaitFor(() => excel.IsEffectivelyEnabled && new FileInfo(file).Length > 0, TimeSpan.FromSeconds(30)), "The export did not end.");
            Dispatcher.UIThread.RunJobs();
            Assert.AreSame(excel, board.Focused(), "After the export was saved.");
            return true;
        });
    }

    // Pipeline Report: Save Report..., Esc in the save window.
    [TestMethod]
    public void SaveReportHasTheKeyboardAgainAfterACancelledSave()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var picker = new Picker(board.Window);
            Go(board, PageRequest.ForPage(PageKey.Insights));
            InsightsView view = Shown<InsightsView>(board);
            board.Click(ByName<Button>(view, "PipelineReport"));
            Dispatcher.UIThread.RunJobs();
            Button save = ByName<Button>(view, "ReportSave");
            Press(board, save, byKeyboard: true);
            Assert.IsNotNull(picker.Save, "Save Report... asked for no file.");
            picker.CancelSave();
            Assert.AreSame(save, board.Focused());
            board.Press(Key.Escape);
            Assert.IsFalse(((InsightsViewModel)view.DataContext!).HasReport, "Esc did not close the report.");
            return true;
        });
    }

    // Backup Library... and Restore Backup... on the same page.
    [TestMethod]
    public void BackupAndRestoreHaveTheKeyboardAgainAfterACancel()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var picker = new Picker(board.Window);
            ImportExportView view = ShowImportExport(board);
            Button backup = ById(view, "ImportExport.Backup");
            Press(board, backup, byKeyboard: true);
            Assert.IsTrue(BoardWindow.WaitFor(() => picker.Save is not null, TimeSpan.FromSeconds(30)), "Backup asked for no file.");
            picker.CancelSave();
            Assert.IsTrue(BoardWindow.WaitFor(() => backup.IsEffectivelyEnabled, TimeSpan.FromSeconds(30)));
            Dispatcher.UIThread.RunJobs();
            Assert.AreSame(backup, board.Focused(), "Backup Library...");

            Button restore = ById(view, "ImportExport.Restore");
            Press(board, restore, byKeyboard: true);
            Assert.IsTrue(BoardWindow.WaitFor(() => picker.Open is not null, TimeSpan.FromSeconds(30)), "Restore asked for no file.");
            picker.CancelOpen();
            Assert.IsTrue(BoardWindow.WaitFor(() => restore.IsEffectivelyEnabled, TimeSpan.FromSeconds(30)));
            Dispatcher.UIThread.RunJobs();
            Assert.AreSame(restore, board.Focused(), "Restore Backup...");
            return true;
        });
    }

    // The manuscript page's open windows: Browse... of a correspondence item
    // and of a version, cancelled.
    [TestMethod]
    public void BrowseHasTheKeyboardAgainAfterACancel()
    {
        using DiskLibrarySession session = Open();
        Guid paper = session.Manuscripts.First(item => item.Location == ManuscriptPipeline.Models.ManuscriptLocation.Pipeline && item.Submissions.Count > 0).Id;
        Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            var picker = new Picker(window.Window);
            window.Go(new PageRequest(PageKey.Manuscript, paper, SubmissionsSection.SectionKey));
            var submissions = (SubmissionsSection)window.Page.SelectedSection!;
            submissions.DetailTab = SubmissionsSection.CorrespondenceTab;
            submissions.Correspondence.AddCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Button browse = window.Part<Button>("CorrespondenceBrowse");
            Press(window.Board, browse, byKeyboard: true);
            Assert.IsNotNull(picker.Open, "Browse... of the correspondence item asked for no file.");
            picker.CancelOpen();
            Assert.AreSame(browse, window.Focused, "Browse... of the correspondence item.");
            submissions.Correspondence.Editor!.CancelCommand.Execute(null);

            window.Go(new PageRequest(PageKey.Manuscript, paper, VersionsSection.SectionKey));
            var versions = (VersionsSection)window.Page.SelectedSection!;
            versions.AddVersionCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            browse = window.Part<Button>("BrowseButton");
            Press(window.Board, browse, byKeyboard: true);
            Assert.IsNotNull(picker.Open, "Browse... of the version asked for no file.");
            picker.CancelOpen();
            Assert.AreSame(browse, window.Focused, "Browse... of the version.");
            return true;
        });
    }

    // A submission packet's file: Browse..., cancelled.
    [TestMethod]
    public void BrowseForAPacketFileHasTheKeyboardAgainAfterACancel()
    {
        using DiskLibrarySession session = Open();
        Guid paper = PacketsSurfaces.WithPacket(session).Id;
        Headless.Run(() =>
        {
            using PageWindow window = PageWindow.Show(session);
            var picker = new Picker(window.Window);
            window.Go(new PageRequest(PageKey.Manuscript, paper, ReadinessSection.SectionKey));
            PacketsList packets = ((ReadinessSection)window.Page.SelectedSection!).Packets;
            packets.SelectedRow = packets.Rows[0];
            packets.AddFileCommand.Execute(null);
            packets.FileEditor!.SelectedStorage = PacketTexts.Storages.Single(choice => choice.Mode == ManuscriptPipeline.Models.SubmissionPacketFileStorageMode.LinkedExternal);
            Dispatcher.UIThread.RunJobs();
            Button browse = window.Part<Button>("PacketFileBrowse");
            Press(window.Board, browse, byKeyboard: true);
            Assert.IsNotNull(picker.Open, "Browse... asked for no file, or not through KeyboardReturn.");
            picker.CancelOpen();
            Assert.AreSame(browse, window.Focused);
            return true;
        });
    }

    // Every file window of the app is opened through KeyboardReturn. The
    // platform check's own window is no page's.
    [TestMethod]
    public void EveryFileWindowGivesTheKeyboardBack()
    {
        string[] allowed = ["KeyboardReturn.cs", "AvaloniaPlatformActions.cs"];
        var found = new List<string>();
        int seen = 0;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Source"), "*.cs", SearchOption.AllDirectories))
        {
            int calls = FilePickers().Count(File.ReadAllText(file));
            if (allowed.Contains(Path.GetFileName(file), StringComparer.Ordinal))
            {
                seen += calls;
            }
            else if (calls > 0)
            {
                found.Add($"{Path.GetFileName(file)}: {calls}");
            }
        }

        Assert.IsGreaterThanOrEqualTo(3, seen, "The scan found too few file windows to be right.");
        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    [GeneratedRegex(@"\b(Save|Open)(File|Folder)PickerAsync\(")]
    private static partial Regex FilePickers();

    // A question: Delete on the Journals page, answered No.
    [TestMethod]
    public void DeleteHasTheKeyboardAgainAfterNo()
    {
        using DiskLibrarySession session = Open();
        session.AuthorLibrary!.Journals.Add(JournalBooks.Journal("Annals of Typing"));
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Go(board, PageRequest.ForPage(PageKey.Journals));
            JournalsView view = Shown<JournalsView>(board);
            var page = (JournalsViewModel)view.DataContext!;
            page.SelectedRow = page.Rows.First(row => !JournalRules.IsInUse(session.Manuscripts, row.Id));
            Dispatcher.UIThread.RunJobs();
            Button delete = ByName<Button>(view, "DeleteJournal");
            Press(board, delete, byKeyboard: true);
            Window question = board.Window.OwnedWindows.Single(owned => owned.IsVisible);
            PageWindow.KeyDown(question, Key.Escape);
            Assert.AreSame(delete, board.Focused());
            return true;
        });
    }

    // A text box that gets the keyboard back shows its ring and keeps its
    // caret: Tab's selection of all its text let the next letter replace it.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ATextBoxGivenTheKeyboardBackKeepsItsCaret(bool shown)
    {
        string text = Headless.Run(() =>
        {
            var box = new TextBox { Text = "A title" };
            var other = new Button { Content = "Other" };
            var window = new Window { Content = new StackPanel { Children = { box, other } } };
            window.Show();
            try
            {
                box.Focus(NavigationMethod.Tab);
                box.CaretIndex = 1;
                other.Focus(NavigationMethod.Tab);
                Assert.IsTrue(KeyboardReturn.Give(box, shown));
                Assert.AreEqual(shown, box.Classes.Contains(":focus-visible"));
                Keyboard.Type(window, "n old");
                return box.Text;
            }
            finally
            {
                window.Close();
            }
        });

        Assert.AreEqual("An old title", text);
    }

    // A control that took the keyboard meanwhile keeps it.
    [TestMethod]
    public void AControlThatTookTheKeyboardMeanwhileKeepsIt()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            var picker = new Picker(board.Window);
            ImportExportView view = ShowImportExport(board);
            Press(board, ById(view, "ImportExport.ExportExcel"), byKeyboard: true);
            Button other = ById(view, "ImportExport.ExportRis");
            other.Focus(NavigationMethod.Tab);
            picker.CancelSave();
            Assert.AreSame(other, board.Focused());
            return true;
        });
    }

    // A second question asked as soon as the first closes, by a command that
    // ends while it shows: the keyboard stays in the second question, and is
    // on the button again after it.
    [TestMethod]
    public void ASecondQuestionKeepsTheKeyboardUntilItCloses()
    {
        using DiskLibrarySession session = Open();
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            Button button = ById(ShowImportExport(board), "ImportExport.ExportRis");
            button.Focus(NavigationMethod.Tab);
            button.IsEnabled = false;
            Task asked = AskTwice(board.Window);
            Dispatcher.UIThread.RunJobs();
            PageWindow.KeyDown(Question("First"), Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Window second = Question("Second");
            object? had = FocusWalk.Focused(second);
            Assert.IsNotNull(had, "The second question has no keyboard.");
            button.IsEnabled = true;
            Dispatcher.UIThread.RunJobs();
            Assert.AreSame(had, FocusWalk.Focused(second), "The button took the keyboard from the second question.");
            PageWindow.KeyDown(second, Key.Escape);
            Dispatcher.UIThread.RunJobs();
            Assert.IsTrue(asked.IsCompletedSuccessfully, "Esc did not reach the second question.");
            Assert.AreSame(button, board.Focused(), "After the second question.");
            return true;

            Window Question(string caption) => board.Window.OwnedWindows.Single(owned => owned.IsVisible && owned.Title == caption);
        });

        static async Task AskTwice(Window owner)
        {
            await QuestionWindow.AskAsync(owner, new AskedQuestion("First", "One?", [new QuestionChoice("_No")], 0, 0));
            await QuestionWindow.AskAsync(owner, new AskedQuestion("Second", "Two?", [new QuestionChoice("_No")], 0, 0));
        }
    }

    private DiskLibrarySession Open()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    private static void Go(BoardWindow board, PageRequest request)
    {
        Assert.IsTrue(board.Shell.Navigator.GoAsync(request).GetAwaiter().GetResult(), "The page did not open.");
        Dispatcher.UIThread.RunJobs();
    }

    private static ImportExportView ShowImportExport(BoardWindow board)
    {
        Go(board, new PageRequest(PageKey.ImportExport));
        return Shown<ImportExportView>(board);
    }

    private static T Shown<T>(BoardWindow board)
        where T : Control =>
        board.Window.GetVisualDescendants().OfType<T>().Single(view => view.IsEffectivelyVisible);

    private static Button ById(Control view, string id) =>
        view.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => AutomationProperties.GetAutomationId(button) == id)
        ?? throw new AssertFailedException($"The page has no button {id}.");

    private static T ByName<T>(Control view, string name)
        where T : Control =>
        view.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The page has no {typeof(T).Name} named {name}.");

    // Presses a button with Enter, the keyboard on it, or with a click.
    private static void Press(BoardWindow board, Button button, bool byKeyboard)
    {
        button.BringIntoView();
        board.Window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        if (byKeyboard)
        {
            button.Focus(NavigationMethod.Tab);
            Assert.AreSame(button, board.Focused(), $"{button.Name} does not take the keyboard.");
            board.Press(Key.Enter);
        }
        else
        {
            board.Click(button);
        }

        Dispatcher.UIThread.RunJobs();
    }

    // The system's file windows, open until the test closes them.
    private sealed class Picker
    {
        private readonly Window _window;

        public Picker(Window window)
        {
            _window = window;
            KeyboardReturn windows = KeyboardReturn.Of(window);
            windows.SavePicker = _ => (Save = new TaskCompletionSource<IStorageFile?>()).Task;
            windows.OpenPicker = _ => (Open = new TaskCompletionSource<IReadOnlyList<IStorageFile>>()).Task;
        }

        public TaskCompletionSource<IStorageFile?>? Save { get; private set; }

        public TaskCompletionSource<IReadOnlyList<IStorageFile>>? Open { get; private set; }

        public void CancelSave()
        {
            Save!.SetResult(null);
            Save = null;
            Dispatcher.UIThread.RunJobs();
        }

        public void CancelOpen()
        {
            Open!.SetResult([]);
            Open = null;
            Dispatcher.UIThread.RunJobs();
        }

        public void EndSave(string path)
        {
            Save!.SetResult(_window.StorageProvider.TryGetFileFromPathAsync(path).GetAwaiter().GetResult());
            Save = null;
            Dispatcher.UIThread.RunJobs();
        }
    }
}
