using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ImportExport;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The Import & Export page and the Restore confirmation's main-window route
// in the real window, headless (#434, build 19): the page from the rail over
// the example, its sections and commands with their words and names, in
// Light and in Dark; and the confirmation with the backup's preview and the
// typed RESTORE, which keeps the window open until RESTORE is typed. Each
// test builds the example in a temporary folder of its own.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ImportExportViewTests : StorageCheckedTests
{
    // The main window's own size (MainWindow.axaml).
    private const double DefaultWidth = 1280;
    private const double DefaultHeight = 840;

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialImportExport-" + Guid.NewGuid().ToString("N"));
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

    // The page from the rail (its sixth item) over the example: its title
    // as a heading, its line, the sections the example has, each command
    // named for a screen reader with what it does as its help, Backup and
    // Restore on, a later build's command off with its issue, and pictures in
    // Light and in Dark.
    [TestMethod]
    public void ThePageOpensOnTheExampleWithItsParts()
    {
        using DiskLibrarySession session = OpenSession();

        foreach (ThemeVariant theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            (List<string> problems, string picture) = Headless.Run(() =>
            {
                var found = new List<string>();
                using BoardWindow board = BoardWindow.Show(session, theme, DefaultWidth, DefaultHeight);
                Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)).GetAwaiter().GetResult(), "The page did not open.");
                Dispatcher.UIThread.RunJobs();
                ImportExportView view = PageView(board);

                TextBlock title = view.FindControl<TextBlock>("ImportExportTitle") ?? throw new AssertFailedException("No title.");
                if (title.Text != "Import & Export" || AutomationProperties.GetHeadingLevel(title) != 1)
                {
                    found.Add($"The title is \"{title.Text}\", heading {AutomationProperties.GetHeadingLevel(title)}");
                }

                found.AddRange(Shows(view, ImportExportViewModel.PageDescription, "BRING WORK IN", "TAKE WORK OUT", "KEEP RECORDS CURRENT", "KEEP IT SAFE",
                    ImportExportViewModel.BackupDescription, ImportExportViewModel.RestoreDescription, "This is being built in issue #434."));
                if (Drawn(view).Contains("LEARN AND TEACH"))
                {
                    found.Add("The example's own window offers the example.");
                }

                Button backup = Command(view, "ImportExport.Backup");
                Button restore = Command(view, "ImportExport.Restore");
                Button orcid = Command(view, "ImportExport.OrcidWorks");
                if (!backup.IsEffectivelyEnabled || !restore.IsEffectivelyEnabled)
                {
                    found.Add("Backup or Restore is off in the example.");
                }

                if (!orcid.IsEffectivelyEnabled)
                {
                    found.Add("ORCID Works... is off, though it only opens the Library (LIBORCID).");
                }

                if (AutomationProperties.GetName(backup) != "Backup Library..." || AutomationProperties.GetHelpText(backup) != ImportExportViewModel.BackupDescription)
                {
                    found.Add($"Backup is named \"{AutomationProperties.GetName(backup)}\" with help \"{AutomationProperties.GetHelpText(backup)}\".");
                }

                Easing.WaitUntilSteady(board.Window);
                string saved = Pictures.Save(board.Window, "import-export-" + (theme == ThemeVariant.Dark ? "dark" : "light"), TestContext);
                return (found, saved);
            });

            Assert.IsEmpty(problems, theme + ": " + string.Join(Environment.NewLine, problems));
            Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
        }
    }

    // The main window's route of the one confirmation: today's preview and
    // the RESTORE box, which has the keyboard; Yes without RESTORE keeps the
    // window open and says why beside the box; Yes with it answers yes. The
    // start-up route keeps its own words (StartupFailureWindowTests).
    [TestMethod]
    public void TheConfirmationAsksForTheTypedWord()
    {
        var backup = new BackupInspection
        {
            ManuscriptCount = 2, SubmissionCount = 4, DecisionCount = 3, CorrespondenceCount = 5, ManagedFileCount = 1,
            ArchiveEntryCount = 9, UncompressedBytes = 3 * 1024 * 1024, AppVersion = "1.0.1",
        };
        var confirmation = new RestoreConfirmationViewModel(backup, currentManuscriptCount: 3);

        (List<string> problems, bool answer, string picture) = Headless.Run(() =>
        {
            var found = new List<string>();
            var owner = new Window { Width = 800, Height = 600 };
            owner.Show();
            var window = new RestoreConfirmationWindow(confirmation);
            Task<bool> answered = window.ShowDialog<bool>(owner);
            Dispatcher.UIThread.RunJobs();

            HashSet<string> drawn = Drawn(window);
            foreach (string text in new[]
            {
                "Restore this PaperRoute backup?", "Manuscripts: 2", "Submissions: 4", "Editorial decisions: 3", "Correspondence records: 5",
                "Managed files: 1", "Archive entries: 9", "Expanded size: " + 3.0.ToString("N1", System.Globalization.CultureInfo.CurrentCulture) + " MB",
                "Your library now: 3 manuscripts." + Environment.NewLine + "This backup has 1 fewer manuscript than your library now.",
                "Type RESTORE to replace your current PaperRoute library.",
            })
            {
                if (!drawn.Contains(text))
                {
                    found.Add($"The confirmation does not show \"{text}\".");
                }
            }

            TextBox box = window.FindControl<RestoreConfirmationView>("View")!.FindControl<TextBox>("TypedWord")!;
            if (!box.IsFocused)
            {
                found.Add("The RESTORE box does not have the keyboard first.");
            }

            Button yes = window.FindControl<RestoreConfirmationView>("View")!.FindControl<Button>("Yes")!;
            box.Text = "restore";
            yes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            if (answered.IsCompleted || !window.IsVisible)
            {
                found.Add("Yes without RESTORE closed the confirmation.");
            }

            if (!Drawn(window).Contains("The confirmation text did not match RESTORE."))
            {
                found.Add("The mismatch is not said beside the box.");
            }

            Easing.WaitUntilSteady(window);
            string saved = Pictures.Save(window, "restore-confirmation-typed-light", TestContext);

            box.Text = "RESTORE";
            yes.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            bool result = answered.IsCompleted && answered.Result;
            owner.Close();
            return (found, result, saved);
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.IsTrue(answer && confirmation.IsConfirmed, "Yes with RESTORE did not answer yes.");
        Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
    }

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // The one Import & Export view the page host shows.
    private static ImportExportView PageView(BoardWindow board) =>
        board.Window.GetVisualDescendants().OfType<ImportExportView>().SingleOrDefault(view => view.IsEffectivelyVisible)
        ?? throw new AssertFailedException("The window shows no Import & Export page.");

    private static Button Command(Control view, string automationId) =>
        view.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => AutomationProperties.GetAutomationId(button) == automationId)
        ?? throw new AssertFailedException($"The page has no command {automationId}.");

    // Each text the view should draw, that it does not.
    private static IEnumerable<string> Shows(Visual view, params string[] texts)
    {
        HashSet<string> drawn = Drawn(view);
        return texts.Where(text => !drawn.Contains(text)).Select(text => $"\"{text}\" is not shown");
    }

    private static HashSet<string> Drawn(Visual view)
    {
        Dispatcher.UIThread.RunJobs();
        return [.. view.GetVisualDescendants().Where(visual => visual is Visual { IsEffectivelyVisible: true }).SelectMany(TextsOf)];
    }

    private static IEnumerable<string> TextsOf(Visual visual) => visual switch
    {
        AccessText { Text: { Length: > 0 } text } => [text.Replace("_", string.Empty, StringComparison.Ordinal)],
        TextBlock { Text: { Length: > 0 } text } => [text],
        ContentPresenter { Content: string text } => [text],
        _ => [],
    };
}
