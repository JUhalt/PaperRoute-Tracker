using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Settings;
using PaperRoute.Desktop.Startup.OwnLibrary;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Shell;

// A walk through the first wave's joined app, the way a person goes through
// it, across the pieces: a person's start (DesktopWindowStartup, the real
// window steps) over a library on disk in a temporary folder, the Board, a
// card opening the manuscript page, its save, the Library table and the
// Settings page. The example saves, and so does a person's own library, a
// copy of the example's files (since 1.1.0-preview.1); a snapshot opens to
// look at and keeps its files as they were; an empty profile reaches the
// welcome. Headless; the app's lifetime is a
// recording stand-in and no default root is resolved.
[TestClass]
public sealed class WaveOneWalkTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-WaveOneWalk-" + Guid.NewGuid().ToString("N"));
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

    // The example: the Board shows; a card's title opens its manuscript; its
    // title and stage are changed on the page and saved; Back shows the Board
    // with the new title and stage on the card; the Library table lists the
    // new title; and the library file on disk holds it.
    [TestMethod]
    public void TheExamplesManuscriptIsEditedSavedAndShownEverywhere()
    {
        LargeLibraryFixture.WriteExample(_root);
        using OwnLibraryFolder profile = OwnLibraryFolder.Empty();
        using DiskLibrarySession example = Example();

        (string title, PaperStage stage, Guid id, string[] facts) = Headless.Run(() =>
        {
            using Walk walk = Walk.Start(new DesktopWindowStartup(new RecordingHost(), profile.Hold, _ => example, profile.Step(),
                failure => throw new AssertFailedException(failure.Heading), () => false), isExample: true);
            var facts = new List<string> { "window " + walk.Window.Title, "page " + walk.Page };
            CardViewModel card = walk.BoardCards().Select(view => (CardViewModel)view.DataContext!)
                .First(candidate => candidate.Location == ManuscriptLocation.Pipeline && candidate.Stage is PaperStage.Idea or PaperStage.Draft);
            string newTitle = card.Title + " (walked)";
            PaperStage newStage = card.Stage == PaperStage.Idea ? PaperStage.Draft : PaperStage.Idea;

            walk.Click(walk.BoardCard(card.Title).FindControl<Button>("Title")!);
            ManuscriptEditorViewModel page = walk.ManuscriptPage();
            facts.Add("opened " + page.Copy.Working.Title);
            walk.TypeInTitle(" (walked)");
            ComboBox stageBox = walk.PagePart<ComboBox>("StageBox");
            stageBox.SelectedItem = ((OverviewSection)page.SelectedSection!).Stages.Single(choice => choice.Stage == newStage);
            Dispatcher.UIThread.RunJobs();
            walk.Click(walk.PagePart<Button>("Save"));
            Assert.IsTrue(BoardWindow.WaitFor(() => !page.IsSaving, s_limit), "The save did not end.");
            facts.Add("unsaved " + page.HasUnsavedWork);

            walk.Press(Key.Left, RawInputModifiers.Alt);
            facts.Add("back on " + walk.Page);
            CardViewModel moved = (CardViewModel)walk.BoardCard(newTitle).DataContext!;
            facts.Add($"card {moved.Location} {moved.Stage}");

            LibraryViewModel library = walk.ShowLibrary();
            Assert.IsTrue(BoardWindow.WaitFor(() => library.Rows.Any(row => row.Title == newTitle), s_limit), "The Library table does not list the new title.");
            facts.Add("library rows " + library.Rows.Count);
            return (newTitle, newStage, card.Id, facts.ToArray());
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "window " + ShellViewModel.ExampleWindowTitle, "page Board", "opened " + title.Replace(" (walked)", string.Empty, StringComparison.Ordinal),
                "unsaved False", "back on Board", $"card Pipeline {stage}", "library rows 7",
            },
            facts);
        StringAssert.Contains(File.ReadAllText(Path.Combine(_root, "data", "manuscripts.json")), title, "The library file does not hold the new title.");
        using DiskLibrarySession reread = ReadBack();
        Manuscript read = reread.Manuscripts.Single(manuscript => manuscript.Id == id);
        Assert.AreEqual((title, stage), (read.Title, read.CurrentStage), "A new session does not read the saved title and stage.");
    }

    // The example's Settings: a Needs Attention threshold changed and saved
    // on the Settings page reaches the Board's chip with no library change,
    // and the settings file on disk.
    [TestMethod]
    public void ASavedThresholdOnTheSettingsPageReachesTheBoard()
    {
        LargeLibraryFixture.WriteExample(_root);
        using OwnLibraryFolder profile = OwnLibraryFolder.Empty();
        using DiskLibrarySession example = Example();

        (string before, string after, string notice) = Headless.Run(() =>
        {
            using Walk walk = Walk.Start(new DesktopWindowStartup(new RecordingHost(), profile.Hold, _ => example, profile.Step(),
                failure => throw new AssertFailedException(failure.Heading), () => false), isExample: true);
            ChipViewModel chip = walk.Shell.Board.Chips.Single(candidate => candidate.Filter == AttentionFilter.LongReview);
            string chipBefore = chip.Text;

            SettingsPageView view = walk.ShowSettings();
            walk.Press(Key.A, RawInputModifiers.Alt);
            NumericUpDown box = view.GetVisualDescendants().OfType<NumericUpDown>()
                .Single(candidate => candidate.IsEffectivelyVisible && AutomationProperties.GetAutomationId(candidate) == "Settings.LongReviewDays");
            box.Value = 33;
            Dispatcher.UIThread.RunJobs();
            walk.Click(view.FindControl<Button>("SaveButton")!);
            Assert.IsTrue(BoardWindow.WaitFor(() => walk.Shell.Notice == SettingsPageViewModel.SavedNotice, s_limit), $"The save gave \"{walk.Shell.Notice}\".");
            string saved = walk.Shell.Notice;

            walk.Go(new PageRequest(PageKey.Board));
            return (chipBefore, walk.Shell.Board.Chips.Single(candidate => candidate.Filter == AttentionFilter.LongReview).Text, saved);
        });

        Assert.AreEqual(SettingsPageViewModel.SavedNotice, notice);
        StringAssert.EndsWith(before, " waiting 90+ days", "Today's default threshold.");
        StringAssert.EndsWith(after, " waiting 33+ days", "The Board did not follow the saved threshold.");
        using DiskLibrarySession reread = ReadBack();
        Assert.AreEqual(33, reread.Settings.LongReviewThresholdDays, "The settings file does not hold the saved threshold.");
    }

    // A person's own library, a copy of the example's files in a profile of
    // its own, which this build saves since 1.1.0-preview.1 (OwnLibraryGuard):
    // it opens titled PaperRoute Tracker with no banner and no standing line;
    // the Board and the Library table show its manuscripts; a title typed on
    // the manuscript page is saved with Ctrl+S, and a threshold on the
    // Settings page; the core reads both back from the profile, whose
    // data/schema.json still holds 1.0's storage version.
    [TestMethod]
    public void APersonsOwnLibraryOpensAndSavesItsEdits()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        folder.Ready();
        string source = Path.Combine(_root, "example");
        LargeLibraryFixture.WriteExample(source);
        CopyExample(source, folder);
        string schema = folder.SchemaText();

        ILibrarySession? opened = null;
        string[] facts;
        string saved = string.Empty;
        try
        {
            facts = Headless.Run(() =>
            {
                var steps = new DesktopWindowStartup(new RecordingHost(), folder.Hold, ready => folder.Open(ready), folder.Step(),
                    failure => throw new AssertFailedException(failure.Heading), () => false);
                using Walk walk = Walk.Start(steps, isExample: false);
                opened = steps.Session;
                var facts = new List<string>
                {
                    "window " + walk.Window.Title,
                    "banner " + walk.Window.FindControl<Border>("Banner")!.IsVisible,
                    "board cards " + walk.Shell.Board.Shelves.Sum(shelf => shelf.Cards.Count),
                    "standing " + string.Join(" | ", walk.Shell.NoticeStrip.StandingNotices.Select(notice => notice.Text)),
                };

                CardView first = walk.BoardCards().First();
                string title = ((CardViewModel)first.DataContext!).Title;
                saved = title + " (saved)";
                walk.Click(first.FindControl<Button>("Title")!);
                ManuscriptEditorViewModel page = walk.ManuscriptPage();
                facts.Add($"read only {page.IsReadOnly}");
                walk.TypeInTitle(" (saved)");
                Keyboard.Chord(walk.Window, "Ctrl+S");
                Assert.IsTrue(BoardWindow.WaitFor(() => !page.IsSaving && !page.HasUnsavedWork, s_limit), "The page's save did not end.");
                facts.Add($"manuscript {page.Copy.Working.Title == saved}, unsaved {page.HasUnsavedWork}");

                LibraryViewModel library = walk.ShowLibrary();
                Assert.IsTrue(BoardWindow.WaitFor(() => library.Rows.Count == 7, s_limit), "The Library table does not list the own library.");
                facts.Add("library rows " + library.Rows.Count);

                SettingsPageView settingsView = walk.ShowSettings();
                var settings = (SettingsPageViewModel)settingsView.DataContext!;
                facts.Add($"settings editable {settings.IsEditable}, save {settings.CanSave}, save button {settingsView.FindControl<Button>("SaveButton")!.IsEffectivelyEnabled}");
                settings.LongReview.Value = 33;
                settings.SaveAsync().GetAwaiter().GetResult();
                facts.Add("threshold in use " + steps.Session!.Settings.LongReviewThresholdDays);
                return facts.ToArray();
            });
        }
        finally
        {
            SessionStart.EndLibrary(opened);
        }

        CollectionAssert.AreEqual(
            new[]
            {
                "window " + LibraryWindowIdentity.OwnTitle, "banner False", "board cards 7", "standing ",
                "read only False", "manuscript True, unsaved False", "library rows 7",
                "settings editable True, save True, save button True", "threshold in use 33",
            },
            facts);
        CollectionAssert.Contains(new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot).Load().Select(manuscript => manuscript.Title).ToList(), saved,
            "The core does not read the saved title back from the own library.");
        Assert.AreEqual(33, new AppSettingsService(folder.DataRoot).Load().LongReviewThresholdDays, "The core does not read the saved threshold back.");
        Assert.AreEqual(schema, folder.SchemaText(), "A save changed the storage marker.");
        Assert.AreEqual(OwnLibraryGuard.SchemaOf1_0, System.Text.Json.JsonDocument.Parse(schema).RootElement.GetProperty("SchemaVersion").GetInt32(), "data/schema.json does not hold 1.0's storage version.");
    }

    // A library that cannot be saved, a snapshot of the example's files, in
    // the app's own window (until 1.1.0-preview.1 this was a person's own
    // library opened by a person's start, which this build only looked at; a
    // person's start never shows a snapshot): it opens with its banner; the Board and the Library table
    // show its manuscripts; a manuscript opens; the manuscript page takes no
    // edit and saves nothing, the Settings page's save keeps nothing; and
    // every file of the snapshot is unchanged at the end.
    [TestMethod]
    public void ALibraryThatCannotBeSavedOpensToLookAtAndKeepsItsFiles()
    {
        string snapshotRoot = Path.Combine(_root, "snapshot");
        using DiskLibrarySession snapshot = ReadOnlyLibraries.Snapshot(snapshotRoot);
        Assert.IsTrue(snapshot.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The snapshot did not load.");
        string expectedTitle = string.Empty;
        SortedDictionary<string, string> snapshotBefore = StorageFixture.HashesOf(snapshotRoot);
        Assert.IsTrue(snapshotBefore.Keys.Any(path => path.EndsWith("manuscripts.json", StringComparison.Ordinal)), "The copy holds no library file.");
        string[] facts = Headless.Run(() =>
            {
                using Walk walk = Walk.Over(snapshot);
                expectedTitle = walk.Shell.WindowTitle;
                var facts = new List<string>
                {
                    "window " + walk.Window.Title,
                    "banner " + walk.Window.FindControl<Border>("Banner")!.IsVisible,
                    "board cards " + walk.Shell.Board.Shelves.Sum(shelf => shelf.Cards.Count),
                    "standing " + string.Join(" | ", walk.Shell.NoticeStrip.StandingNotices.Select(notice => notice.Text)),
                };

                CardView first = walk.BoardCards().First();
                string title = ((CardViewModel)first.DataContext!).Title;
                walk.Click(first.FindControl<Button>("Title")!);
                ManuscriptEditorViewModel page = walk.ManuscriptPage();
                walk.TypeInTitle(" not kept");
                Keyboard.Chord(walk.Window, "Ctrl+S");
                Dispatcher.UIThread.RunJobs();
                facts.Add($"manuscript {page.Copy.Working.Title == title}, box {walk.PagePart<TextBox>("TitleBox").Text == title}, read only {page.IsReadOnly}, save {page.CanSave}, unsaved {page.HasUnsavedWork}");
                facts.Add("save answers " + page.SaveAsync().GetAwaiter().GetResult());

                LibraryViewModel library = walk.ShowLibrary();
                Assert.IsTrue(BoardWindow.WaitFor(() => library.Rows.Count == 7, s_limit), "The Library table does not list the snapshot.");
                facts.Add("library rows " + library.Rows.Count);

                SettingsPageView settingsView = walk.ShowSettings();
                var settings = (SettingsPageViewModel)settingsView.DataContext!;
                settings.LongReview.Value = 33;
                settings.SaveAsync().GetAwaiter().GetResult();
                facts.Add("settings said " + walk.Shell.Notice);
                facts.Add("threshold in use " + snapshot.Settings.LongReviewThresholdDays);
                return facts.ToArray();
            });

        StringAssert.StartsWith(expectedTitle, ProductInfo.ProductName, "The snapshot's window is not named by the shell.");
        CollectionAssert.AreEqual(
            new[]
            {
                "window " + expectedTitle, "banner True", "board cards 7", "standing ",
                "manuscript True, box True, read only True, save False, unsaved False", "save answers False", "library rows 7",
                "settings said " + SettingsPageViewModel.ReadOnlyNotice, "threshold in use 90",
            },
            facts);
        StorageFixture.AssertSame(snapshotBefore, StorageFixture.HashesOf(snapshotRoot), "The snapshot's files changed.");
    }

    // The example's data and managed files, copied into a profile's folders as
    // a person's own library holds them.
    private static void CopyExample(string source, OwnLibraryFolder folder)
    {
        foreach (string file in Directory.GetFiles(Path.Combine(source, "data")))
        {
            File.Copy(file, Path.Combine(folder.DataFolder, Path.GetFileName(file)));
        }

        string managed = Path.Combine(source, "library");
        if (Directory.Exists(managed))
        {
            foreach (string file in Directory.GetFiles(managed, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(folder.ManagedLibraryRoot, Path.GetRelativePath(managed, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }
    }

    // An empty profile, a first start: the Board shows the welcome.
    [TestMethod]
    public void AnEmptyProfileReachesTheWelcome()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        ILibrarySession? opened = null;
        (string title, bool welcome, bool empty) = (string.Empty, false, false);
        try
        {
            (title, welcome, empty) = Headless.Run(() =>
            {
                var steps = new DesktopWindowStartup(new RecordingHost(), folder.Hold, ready => folder.Open(ready), folder.Step(),
                    failure => throw new AssertFailedException(failure.Heading), () => false);
                using Walk walk = Walk.Start(steps, isExample: false);
                opened = steps.Session;
                WelcomeView view = walk.Window.GetVisualDescendants().OfType<WelcomeView>().Single(control => control.Name == "Welcome");
                return (walk.Window.Title ?? string.Empty, view.IsEffectivelyVisible, walk.Shell.Board.IsLibraryEmpty);
            });
        }
        finally
        {
            SessionStart.EndLibrary(opened);
        }

        Assert.AreEqual(LibraryWindowIdentity.OwnTitle, title);
        Assert.IsTrue(empty, "An empty profile read as a library.");
        Assert.IsTrue(welcome, "The welcome is not shown.");
    }

    // The example as the trial writes it, in this test's folder; the window's
    // start reads it.
    private DiskLibrarySession Example() =>
        new(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);

    // The example as a new session reads it from the disk.
    private DiskLibrarySession ReadBack()
    {
        DiskLibrarySession session = Example();
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The example could not be read back.");
        return session;
    }

    // The person's start run to its main window, with the lookups, clicks and
    // keys the walk uses. Made and closed inside Headless.Run.
    private sealed class Walk : IDisposable
    {
        private Walk(MainWindow window, ShellViewModel shell)
        {
            Window = window;
            Shell = shell;
        }

        public MainWindow Window { get; }

        public ShellViewModel Shell { get; }

        public string Page => Shell.Navigator.Current?.Page.ToString() ?? "nothing";

        public static Walk Start(DesktopWindowStartup steps, bool isExample)
        {
            Task<bool> run = WindowStartup.RunAsync(steps, isExample);
            Assert.IsTrue(BoardWindow.WaitFor(() => run.IsCompleted, s_limit), "Start-up did not end.");
            Assert.IsTrue(run.Result, "Start-up ended without its main window.");
            MainWindow window = steps.Window ?? throw new AssertFailedException("No main window was shown.");
            Dispatcher.UIThread.RunJobs();
            return new Walk(window, steps.Shell!);
        }

        // The app's own window over a library opened already, as the trial's
        // snapshot is shown (BoardWindow.Show), in Light.
        public static Walk Over(ILibrarySession session)
        {
            BoardWindow shown = BoardWindow.Show(session, ThemeVariant.Light);
            return new Walk(shown.Window, shown.Shell);
        }

        // The card views of the shelf shown.
        public IReadOnlyList<CardView> BoardCards() =>
            [.. Window.GetVisualDescendants().OfType<ShelfView>().Where(shelf => shelf.IsEffectivelyVisible).SelectMany(shelf => shelf.CardViews())];

        public CardView BoardCard(string title) =>
            BoardCards().SingleOrDefault(card => (card.DataContext as CardViewModel)?.Title == title)
            ?? throw new AssertFailedException($"The Board shows no card titled \"{title}\".");

        public ManuscriptEditorViewModel ManuscriptPage()
        {
            Assert.IsTrue(BoardWindow.WaitFor(() => Shell.Navigator.CurrentPage is ManuscriptEditorViewModel { IsLoaded: true }, s_limit),
                $"The manuscript page did not show; the page is {Page}.");
            Dispatcher.UIThread.RunJobs();
            return (ManuscriptEditorViewModel)Shell.Navigator.CurrentPage!;
        }

        public T PagePart<T>(string name)
            where T : Control =>
            Window.GetVisualDescendants().OfType<ManuscriptPageView>().Single(view => view.IsVisible)
                .GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name)
            ?? throw new AssertFailedException($"The manuscript page has no {typeof(T).Name} named {name}.");

        // Types into the manuscript page's title box with the caret at its end.
        public void TypeInTitle(string text)
        {
            TextBox box = PagePart<TextBox>("TitleBox");
            box.Focus(NavigationMethod.Tab);
            box.CaretIndex = box.Text?.Length ?? 0;
            box.ClearSelection();
            Dispatcher.UIThread.RunJobs();
            Keyboard.Type(Window, text);
            Dispatcher.UIThread.RunJobs();
        }

        public void Go(PageRequest request)
        {
            Task<bool> moved = Shell.Navigator.GoAsync(request);
            Assert.IsTrue(BoardWindow.WaitFor(() => moved.IsCompleted, s_limit), $"The navigator did not finish showing {request}.");
            Assert.IsTrue(moved.Result, $"The navigator did not show {request}.");
            Dispatcher.UIThread.RunJobs();
        }

        public LibraryViewModel ShowLibrary()
        {
            Go(new PageRequest(PageKey.Library));
            return (LibraryViewModel)Window.GetVisualDescendants().OfType<LibraryView>().Single(view => view.IsEffectivelyVisible).DataContext!;
        }

        public SettingsPageView ShowSettings()
        {
            Go(new PageRequest(PageKey.Settings));
            SettingsPageView view = Window.GetVisualDescendants().OfType<SettingsPageView>().Single(candidate => candidate.IsEffectivelyVisible);
            Assert.IsTrue(BoardWindow.WaitFor(() => ((SettingsPageViewModel)view.DataContext!).IsLoaded, s_limit), "The Settings page did not read the settings.");
            return view;
        }

        public void Press(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Keyboard.Press(Window, key, modifiers);
            Dispatcher.UIThread.RunJobs();
        }

        public void Click(Control control)
        {
            Assert.IsTrue(control.IsEffectivelyEnabled, $"{control.Name} is off.");
            Point centre = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), Window)
                ?? throw new AssertFailedException($"{control} is not in the window.");
            Window.MouseMove(centre, RawInputModifiers.None);
            Window.MouseDown(centre, MouseButton.Left, RawInputModifiers.None);
            Window.MouseUp(centre, MouseButton.Left, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
        }

        public void Dispose()
        {
            if (Shell.Navigator.CurrentPage is ManuscriptEditorViewModel { IsSaving: false, HasUnsavedWork: true } page)
            {
                page.Abandon();
            }

            Window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    // The app's lifetime as a recording stand-in: the main window is shown in
    // Light, and an end is recorded, not made.
    private sealed class RecordingHost : IWindowStartupHost
    {
        public void ShowMainWindow(Window window)
        {
            window.RequestedThemeVariant = ThemeVariant.Light;
            window.Show();
        }

        public void Shutdown(int exitCode)
        {
        }
    }
}
