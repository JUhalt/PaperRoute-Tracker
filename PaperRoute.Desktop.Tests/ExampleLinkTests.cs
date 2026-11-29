using Avalonia.Controls;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests;

// The welcome's "Explore an example library" (Form1.Example.vb:15-30; start-up
// design 2.3, "Relaunch"; build 6, L1), headless: the link starts the example
// as a second copy through the Board's relauncher, with "--example" and this
// library's Online services choices, and the notice says what happened. The
// link shows only on an empty library that is not the example itself
// (Form1.Welcome.vb:215), so the session here is an empty read-only snapshot.
[TestClass]
public sealed class ExampleLinkTests
{
    [TestMethod]
    public void TheExampleStartsThroughTheRelauncherWithItsOnlineArguments()
    {
        var settings = new AppSettings { OnlineServices = new OnlineServicesSettings { WorkOffline = true } };
        settings.OnlineServices.TurnedOff.AddRange(["openalex", "crossref"]);
        var session = new EmptySnapshot(new MemorySession([], Papers.Today, settings));
        var relauncher = new FakeRelauncher();
        var refusing = new FakeRelauncher { Refuse = "The program file could not be found." };

        (bool shown, string opened, string refused, string withNone) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session);
            WelcomeView welcome = board.Find<WelcomeView>("Welcome");
            Button link = welcome.GetVisualDescendants().OfType<Button>().Single(button => Avalonia.Automation.AutomationProperties.GetAutomationId(button) == "ExploreExample");
            bool visible = link.IsEffectivelyVisible;

            board.Board.Relauncher = relauncher;
            board.Click(link);
            string afterOpen = board.Shell.Notice;

            board.Board.Relauncher = refusing;
            board.Click(link);
            string afterRefusal = board.Shell.Notice;

            board.Board.Relauncher = null;
            board.Click(link);
            return (visible, afterOpen, afterRefusal, board.Shell.Notice);
        });

        Assert.IsTrue(shown, "The welcome's example link is not shown on an empty snapshot.");
        Assert.HasCount(1, relauncher.Calls, "The link did not start one copy through the relauncher.");
        Assert.AreEqual("another", relauncher.Calls[0].Call, "The example was started as a replacement, not beside this copy.");
        CollectionAssert.AreEqual(new[] { "--example", "--work-offline", "--services-off=openalex,crossref" }, relauncher.Calls[0].Arguments,
            "The example was not started with \"--example\" and this library's Online services choices.");
        Assert.AreEqual(ExampleLaunch.OpensText, opened);
        Assert.AreEqual(ExampleLaunch.CouldNotOpenText + " The program file could not be found.", refused);
        Assert.AreEqual(BoardViewModel.ExampleLinkSubject + BoardViewModel.NotInTrialSuffix, withNone,
            "With no relauncher the link does not say what the trial said.");
    }

    // An empty read-only snapshot: the memory session's library, settings and
    // events, of the snapshot kind, with a folder to name.
    private sealed class EmptySnapshot(MemorySession inner) : ILibrarySession
    {
        public LibraryKind Kind => LibraryKind.Snapshot;

        public bool IsReadOnly => true;

        public DateTime Today => inner.Today;

        public LibrarySnapshot? Snapshot { get; } = new(Path.Combine(Path.GetTempPath(), "An empty library"));

        public IReadOnlyList<Manuscript> Manuscripts => inner.Manuscripts;

        public AuthorLibraryData? AuthorLibrary => inner.AuthorLibrary;

        public AuthorLibrarySearchIndex SearchIndex => inner.SearchIndex;

        public AppSettings Settings => inner.Settings;

        public string StartupNotice => inner.StartupNotice;

        public bool IsWorking => inner.IsWorking;

        public bool SaveFailed => inner.SaveFailed;

        public event EventHandler? LibraryChanged
        {
            add => inner.LibraryChanged += value;
            remove => inner.LibraryChanged -= value;
        }

        public event EventHandler? StateChanged
        {
            add => inner.StateChanged += value;
            remove => inner.StateChanged -= value;
        }

        public Task<SaveOutcome> SaveAsync(CancellationToken cancel) => inner.SaveAsync(cancel);

        public Task<bool> LoadAsync(CancellationToken cancel) => inner.LoadAsync(cancel);

        public Task<bool> SaveSettingsAsync() => inner.SaveSettingsAsync();

        public bool WaitForWork() => inner.WaitForWork();

        public void Dispose() => inner.Dispose();
    }
}
