using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using static PaperRoute.Desktop.Tests.Startup.MidSession.RecoveryPanelHarness;

namespace PaperRoute.Desktop.Tests.Startup.MidSession;

// The recovery panel over the main window (#421, build 6, LOADFAIL; start-up
// design 3.2 rows 24 and 25, and 6), headless: it covers the window and takes
// the keyboard, is named for a screen reader with nothing behind it in the
// tree, follows the close rules, restarts after a recovery, offers nothing
// on a library that may not be written to and says why, and shows a later
// read's failure with nothing offered. The recovery, the questions and the
// relauncher are stand-ins, and the one library on disk is a folder of its
// own in the temporary folder: no library of a person's is touched, and no
// picker, folder, browser or second copy is opened.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class RecoveryPanelWindowTests : StorageCheckedTests
{
    private static readonly string[] s_stops = ["Details", "GuideLink", "UsePreviousSave", "RestoreFromBackup", "CopyDetails", "OpenDataFolder", "CloseButton", "Explanation"];

    public TestContext TestContext { get; set; } = null!;

    // The panel covers the window (design 3.2 row 24): the banner, the rail,
    // the page and the notice strip cannot be seen, the explanation has the
    // keyboard, Tab goes round inside the panel in the failure window's
    // order, and none of the window's keys acts.
    [TestMethod]
    public void ThePanelTakesTheKeyboardAndKeepsItUntilAnswered()
    {
        using var recovery = new FakeStartupRecovery();
        (bool shows, string[] behind, string first, string[] stops, bool allInside, int keys, int keysOn) = Headless.Run(() =>
        {
            (MainWindow window, ShellViewModel shell) = Show(Writable(), given => Give(given, recovery));
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            bool shown = window.RecoveryPanel is not null;
            string[] seen = [.. new[] { "Rail", "PageHost", "NoticeStrip" }.Where(name => Shows(window, name))];
            string focus = NameOf(FocusWalk.Focused(window));
            IReadOnlyList<Control> walk = FocusWalk.Tab(window, 20);
            bool inside = walk.All(stop => window.RecoveryPanel!.IsVisualAncestorOf(stop));
            int on = window.KeyBindings.Count(binding => binding.Command?.CanExecute(binding.CommandParameter) == true);
            int count = window.KeyBindings.Count;
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return (shown, seen, focus, walk.Select(stop => NameOf(stop)).ToArray(), inside, count, on);
        });

        Assert.IsTrue(shows, "A failure the shell was given shows the panel.");
        Assert.IsEmpty(behind, "Parts of the window can be seen behind the panel: " + string.Join(", ", behind));
        Assert.AreEqual("Explanation", first, "The explanation has the keyboard first, so Enter cannot recover by habit.");
        CollectionAssert.AreEqual(s_stops, stops, "Tab goes round the panel in the failure window's order.");
        Assert.IsTrue(allInside, "Tab left the panel.");
        Assert.IsGreaterThan(0, keys, "The window has its keys.");
        Assert.AreEqual(0, keysOn, "A window key would act behind the panel.");
    }

    // For a screen reader (design 6): the panel is the Main landmark, a group
    // named as the window was; every control in it the keyboard reaches has a
    // name; and neither the rail, the page nor the notice strip is in the tree.
    [TestMethod]
    public void ThePanelIsNamedAndNothingBehindItIsInTheAccessibilityTree()
    {
        using var recovery = new FakeStartupRecovery();
        (string[] ids, string name, AutomationControlType type, AutomationLandmarkType? landmark, string[] unnamed, string[] names) = Headless.Run(() =>
        {
            (MainWindow window, ShellViewModel shell) = Show(Writable(), given => Give(given, recovery));
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            List<(AutomationPeer Peer, Control? Owner)> tree = Tree(window);
            (AutomationPeer panel, _) = tree.Single(node => node.Peer.GetAutomationId() == "RecoveryPanel");
            string[] nameless = [.. tree
                .Where(node => node.Owner is { Focusable: true } owner && window.RecoveryPanel!.IsVisualAncestorOf(owner) && string.IsNullOrWhiteSpace(node.Peer.GetName()))
                .Select(node => NameOf(node.Owner))];
            var result = (
                tree.Select(node => node.Peer.GetAutomationId() ?? string.Empty).Where(id => id.Length > 0).ToArray(),
                panel.GetName(),
                panel.GetAutomationControlType(),
                AutomationProperties.GetLandmarkType(window.RecoveryPanel!),
                nameless,
                tree.Select(node => node.Peer.GetName()).Where(text => !string.IsNullOrEmpty(text)).ToArray());
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return result;
        });

        Assert.AreEqual(StartupFailureViewModel.TitleText, name, "The panel is named as the window was.");
        Assert.AreEqual(AutomationControlType.Group, type);
        Assert.AreEqual(AutomationLandmarkType.Main, landmark, "The panel is the Main landmark while it shows.");
        Assert.IsEmpty(unnamed, "Controls the keyboard reaches have no name: " + string.Join(", ", unnamed));
        foreach (string behind in new[] { "PageHost", "Rail.Toggle", "Banner", "BoardView" })
        {
            CollectionAssert.DoesNotContain(ids, behind, $"{behind} is in the tree behind the panel.");
        }

        foreach (string part in new[] { "Technical details", "Use the Previous Save", "Restore From Backup...", "Copy Details", "Open Data Folder", "Close", StartupFailureViewModel.GuideLinkText })
        {
            CollectionAssert.Contains(names, part, $"The tree has no \"{part}\".");
        }
    }

    // After a load's failure, Close without a recovery closes the window
    // (today's EndFailedStartup, Form1.vb:1574-1584), by Esc and by the
    // window's own close alike (design 3.2 row 25).
    [TestMethod]
    [DataRow(true, DisplayName = "Esc")]
    [DataRow(false, DisplayName = "the window's close")]
    public void CloseAfterAFailedLoadClosesTheWindow(bool byEscape)
    {
        using var recovery = new FakeStartupRecovery();
        (bool closed, string[] calls) = Headless.Run(() =>
        {
            (MainWindow window, ShellViewModel shell) = Show(Writable(), given => Give(given, recovery));
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            if (byEscape)
            {
                PressEscape(window);
            }
            else
            {
                window.Close();
            }

            return (BoardWindow.WaitFor(() => !window.IsVisible, Limit), recovery.Log.Names);
        });

        Assert.IsTrue(closed, "The window stayed open after the panel's Close.");
        Assert.IsEmpty(calls, "Closing put something in place: " + string.Join(", ", calls));
    }

    // While the panel's work runs, a close of the window is refused and the
    // status line says why; once the backup is in place the button reads
    // Open PaperRoute and has the keyboard.
    [TestMethod]
    public void AWindowCloseWhileRestoringIsRefused()
    {
        using var recovery = new FakeStartupRecovery();
        recovery.HoldRestore();
        (bool open, string status, bool recovered, string closeText, string focus) = Headless.Run(() =>
        {
            (MainWindow window, ShellViewModel shell) = Show(Writable(), given => Give(given, recovery));
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            StartupFailureViewModel model = shell.RecoveryPanel!;
            Click(Part<Button>(window, "RestoreFromBackup"));
            Assert.IsTrue(BoardWindow.WaitFor(() => recovery.RestoreStarted.IsSet, Limit), "The restore began on its worker.");

            window.Close();
            Dispatcher.UIThread.RunJobs();
            PressEscape(window);
            bool stayed = window.IsVisible && window.RecoveryPanel is not null;
            string said = model.Status;

            recovery.ReleaseRestore();
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Recovered, Limit), $"The backup was not put in place: {model.Status}");
            Dispatcher.UIThread.RunJobs();
            var result = (stayed, said, model.Recovered, AutomationProperties.GetName(Part<Button>(window, "CloseButton")) ?? string.Empty, NameOf(FocusWalk.Focused(window)));
            shell.HandOver();
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return result;
        });

        Assert.IsTrue(open, "A close was not refused while the backup was restored.");
        Assert.AreEqual(StartupFailureViewModel.StillWorking, status, "A refused close says why.");
        Assert.IsTrue(recovered);
        Assert.AreEqual(StartupFailureViewModel.OpenPaperRouteText, closeText, "After a recovery the button reads Open PaperRoute.");
        Assert.AreEqual("CloseButton", focus, "Open PaperRoute has the keyboard, so Enter goes on.");
    }

    // After a recovery, Open PaperRoute restarts PaperRoute on the library on
    // disk (today's RestartOnTheLibraryOnDisk): the replacement is started
    // once, with this start's arguments, and this copy ends, asking nothing.
    [TestMethod]
    public void OpenPaperRouteRestartsAfterARecovery()
    {
        using var recovery = new FakeStartupRecovery();
        var relauncher = new FakeRelauncher();
        int shutdowns = 0;
        (bool handingOver, bool failed) = Headless.Run(() =>
        {
            (MainWindow window, ShellViewModel shell) = Show(Writable(), given =>
            {
                Give(given, recovery);
                given.RestoreRestart = new RestoreRestart(new HandOver(relauncher), ["--development-profile"], () => shutdowns++);
            });
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            Click(Part<Button>(window, "UsePreviousSave"));
            Assert.IsTrue(shell.RecoveryPanel!.Recovered, $"The previous save was not put in place: {shell.RecoveryPanel.Status}");
            Click(Part<Button>(window, "CloseButton"));
            Assert.IsTrue(BoardWindow.WaitFor(() => shutdowns > 0, Limit), $"This copy was not ended: {shell.RecoveryPanel?.Status}");
            var result = (shell.IsHandingOver, shell.RestartFailed);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.IsFalse(window.IsVisible, "A copy handing over closes at once.");
            return result;
        });

        Assert.AreEqual(1, shutdowns, "This copy ended once.");
        Assert.AreEqual("replacement", relauncher.Calls.Single().Call);
        CollectionAssert.AreEqual(new[] { "--development-profile" }, relauncher.Calls.Single().Arguments);
        Assert.IsTrue(handingOver, "The close of a copy handing over asks nothing.");
        Assert.IsFalse(failed);
        CollectionAssert.AreEqual(new[] { "use-previous-save" }, recovery.Log.Names);
    }

    // A restart that cannot happen says so in the panel, which stays; with
    // no restart given at all, the same words. The window then closes when
    // asked, as the library on disk is no longer the one in memory.
    [TestMethod]
    [DataRow(true, DisplayName = "a relauncher that starts nothing")]
    [DataRow(false, DisplayName = "no restart given")]
    public void ARestartThatCannotHappenSaysSoAndThePanelStays(bool withRelauncher)
    {
        using var recovery = new FakeStartupRecovery();
        int shutdowns = 0;
        (string status, bool stays, bool failed, bool closed) = Headless.Run(() =>
        {
            (MainWindow window, ShellViewModel shell) = Show(Writable(), given =>
            {
                Give(given, recovery);
                given.RestoreRestart = withRelauncher
                    ? new RestoreRestart(new HandOver(new FakeRelauncher { Refuse = "No program." }), [], () => shutdowns++)
                    : null;
            });
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            StartupFailureViewModel model = shell.RecoveryPanel!;
            Click(Part<Button>(window, "UsePreviousSave"));
            Click(Part<Button>(window, "CloseButton"));
            Assert.IsTrue(BoardWindow.WaitFor(() => shell.RestartFailed && !model.IsWorking, Limit), $"The restart did not end: {model.Status}");
            var result = (model.Status, window.RecoveryPanel is not null, shell.RestartFailed);
            window.Close();
            return (result.Status, result.Item2, result.RestartFailed, BoardWindow.WaitFor(() => !window.IsVisible, Limit));
        });

        Assert.AreEqual(HandOver.CouldNotRestartText + (withRelauncher ? " No program." : string.Empty), status);
        Assert.IsTrue(stays, "The panel went although PaperRoute did not restart.");
        Assert.IsTrue(failed);
        Assert.AreEqual(0, shutdowns, "This copy was ended although no replacement started.");
        Assert.IsTrue(closed, "The window did not close when asked after the failed restart.");
    }

    // The session's write rule (LibraryWrites): on a library that may not be
    // written to, neither the previous save nor a backup is offered, the
    // recovery is never made, and the panel says why.
    [TestMethod]
    public void ALibraryThatMayNotBeWrittenToOffersNothingAndSaysWhy()
    {
        int made = 0;
        (bool previous, bool restore, string why, bool whyShown, string[] offers, bool closed) = Headless.Run(() =>
        {
            var session = new MemorySession([], LargeLibraryFixture.Today);
            (MainWindow window, ShellViewModel shell) = Show(session, given =>
            {
                given.LoadRecovery = () =>
                {
                    made++;
                    return new FakeStartupRecovery();
                };
                given.RecoveryQuestions = new RecordingStartupQuestions();
            });
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            StartupFailureViewModel model = shell.RecoveryPanel!;
            TextBlock line = Part<TextBlock>(window, "WhyNot");
            string[] shown = [.. new[] { "UsePreviousSave", "RestoreFromBackup" }.Where(name => Part<Button>(window, name).IsEffectivelyVisible)];
            var result = (model.OffersPreviousSave, model.OffersRestore, model.WhyNot, line.IsEffectivelyVisible && line.Text == model.WhyNot, shown);
            Click(Part<Button>(window, "CloseButton"));
            return (result.OffersPreviousSave, result.OffersRestore, result.WhyNot, result.Item4, result.shown, BoardWindow.WaitFor(() => !window.IsVisible, Limit));
        });

        Assert.IsFalse(previous, "Use the Previous Save was offered on a library that may not be written to.");
        Assert.IsFalse(restore, "Restore From Backup... was offered on a library that may not be written to.");
        Assert.AreEqual(ShellViewModel.NothingRestoredHere + " " + LibraryWrites.ReadOnlyLine, why);
        Assert.IsTrue(whyShown, "The panel does not show why nothing is offered.");
        Assert.IsEmpty(offers, "Offers can be seen: " + string.Join(", ", offers));
        Assert.AreEqual(0, made, "A recovery was made for a library that may not be written to.");
        Assert.IsTrue(closed, "Close did not close the window.");
    }

    // While library work runs, writes wait: the offers are off and the panel
    // says so with the busy line; they come back when the work ends.
    [TestMethod]
    public void WhileLibraryWorkRunsTheOffersAreOffWithTheBusyLine()
    {
        using var recovery = new FakeStartupRecovery();
        (string before, string during, bool canDuring, string after, bool canAfter) = Headless.Run(() =>
        {
            MemorySession session = Writable();
            (MainWindow window, ShellViewModel shell) = Show(session, given => Give(given, recovery));
            shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
            Dispatcher.UIThread.RunJobs();
            StartupFailureViewModel model = shell.RecoveryPanel!;
            string idle = model.WhyNot;
            session.SetWorking(true);
            (string busy, bool can) = (model.WhyNot, model.CanRecover);
            session.SetWorking(false);
            var result = (idle, busy, can, model.WhyNot, model.CanRecover);
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return result;
        });

        Assert.AreEqual(string.Empty, before);
        Assert.AreEqual(LibrarySaveReport.SavingText, during, "The panel does not say why the offers are off.");
        Assert.IsFalse(canDuring, "A recovery may begin while library work runs.");
        Assert.AreEqual(string.Empty, after);
        Assert.IsTrue(canAfter, "The offers stayed off after the work ended.");
        Assert.IsEmpty(recovery.Log.Names);
    }

    // An author file that cannot be read once start-up is over (the page's
    // read after a save) shows the panel with nothing offered, as today's
    // window (Form1.vb:1526-1541); Close gives the window back, with the
    // keyboard in it, and the read's own error still reaches its caller.
    [TestMethod]
    public void AnAuthorLibraryFailureAfterStartupOffersNoRecovery()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        int made = 0;
        // Opened here, off the interface thread: the storage step's wait would hold the thread its end comes back on.
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            Assert.IsTrue(opened.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
            (StartupFailureKind kind, bool threw, bool previous, bool restore, string why, string closeText, bool panelGone, bool windowOpen, string[] back, bool focused) = Headless.Run(() =>
            {
                DiskLibrarySession session = opened;
                (MainWindow window, ShellViewModel shell) = Show(session, given =>
                {
                    given.LoadRecovery = () =>
                    {
                        made++;
                        return new FakeStartupRecovery();
                    };
                    given.RecoveryQuestions = new RecordingStartupQuestions();
                });
                Assert.IsNull(window.RecoveryPanel, "A library that was read shows no panel.");

                File.WriteAllText(folder.AuthorsFile, "{ these are not authors");
                bool raised = false;
                try
                {
                    _ = session.ReadAuthorLibrary();
                }
                catch (InvalidDataException)
                {
                    raised = true;
                }

                Assert.IsTrue(BoardWindow.WaitFor(() => window.RecoveryPanel is not null, Limit), "The failed read showed no panel.");
                StartupFailureViewModel model = shell.RecoveryPanel!;
                var shown = (model.Failure.Kind, model.OffersPreviousSave, model.OffersRestore, model.WhyNot, AutomationProperties.GetName(Part<Button>(window, "CloseButton")) ?? string.Empty);
                Click(Part<Button>(window, "CloseButton"));
                Dispatcher.UIThread.RunJobs();
                string[] parts = [.. new[] { "Rail", "PageHost", "NoticeStrip" }.Where(name => Shows(window, name))];
                var result = (shown.Kind, raised, shown.OffersPreviousSave, shown.OffersRestore, shown.WhyNot, shown.Item5,
                    window.RecoveryPanel is null && shell.RecoveryPanel is null, window.IsVisible, parts, FocusWalk.Focused(window) is not null);
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return result;
            });

            Assert.AreEqual(StartupFailureKind.AuthorLibrary, kind);
            Assert.IsTrue(threw, "The read's own error did not reach its caller.");
            Assert.IsFalse(previous || restore, "A recovery was offered after start-up.");
            Assert.AreEqual(string.Empty, why, "Nothing is offered by today's rule, so no reason is given.");
            Assert.AreEqual(StartupFailureViewModel.CloseText, closeText);
            Assert.IsTrue(panelGone, "Close did not take the panel away.");
            Assert.IsTrue(windowOpen, "Close closed the window after a later read's failure.");
            CollectionAssert.AreEqual(new[] { "Rail", "PageHost", "NoticeStrip" }, back, "The window's parts did not all come back.");
            Assert.IsTrue(focused, "The keyboard was left on nothing.");
            Assert.AreEqual(0, made, "A recovery was made although none is offered.");
        }
        finally
        {
            opened.Dispose();
        }
    }

    // An author file another program holds as a manuscript's page opens: the
    // panel says so with nothing offered, the page says why it cannot be
    // edited, the move itself does not fail, and the file is not touched.
    [TestMethod]
    public void AnAuthorFileInUseShowsThePanelAndThePageSaysWhy()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        new AuthorLibraryRepository(folder.DataFolder).Save(new AuthorLibraryData());
        byte[] whole = File.ReadAllBytes(folder.AuthorsFile);

        // Opened here, off the interface thread: the storage step's wait would hold the thread its end comes back on.
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            Assert.IsTrue(opened.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
            (StartupFailureKind kind, bool offers, Exception? fault, string problem) = Headless.Run(() =>
            {
                (MainWindow window, ShellViewModel shell) = Show(opened);
                Task move;
                using (new FileStream(folder.AuthorsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    move = shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, opened.Manuscripts[0].Id));
                    Assert.IsTrue(BoardWindow.WaitFor(() => move.IsCompleted && window.RecoveryPanel is not null, Limit), "The file in use showed no panel.");
                }

                StartupFailureViewModel model = shell.RecoveryPanel!;
                var shown = (model.Failure.Kind, model.OffersPreviousSave || model.OffersRestore);
                Click(Part<Button>(window, "CloseButton"));
                string said = (shell.CurrentPage as ManuscriptEditorViewModel)?.LoadProblem ?? "(no manuscript page)";
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return (shown.Kind, shown.Item2, (Exception?)move.Exception, said);
            });

            Assert.IsNull(fault, "The move to the page failed: " + fault);
            Assert.AreEqual(StartupFailureKind.LibraryInUse, kind);
            Assert.IsFalse(offers, "A recovery was offered for a file that is only in use.");
            StringAssert.StartsWith(problem, ManuscriptEditorViewModel.UnreadableAuthorLibrary, "The page does not say why it cannot be edited.");
        }
        finally
        {
            opened.Dispose();
        }

        CollectionAssert.AreEqual(whole, File.ReadAllBytes(folder.AuthorsFile), "The file in use changed.");
    }

    // The window's keys and the Mac's menu bar share one hold
    // (MainWindow.Held): while the panel shows, and while library work runs,
    // none of the window's keys, none of the bar's items that run a command
    // of the shell and none of the application menu's (AppMenu.ShellOf) can
    // run, and the bar's are greyed. All come back when the panel is closed,
    // without the bar being opened first. The Mac's bar is asked for,
    // whatever system the test runs on.
    [TestMethod]
    [DataRow(true, DisplayName = "the recovery panel")]
    [DataRow(false, DisplayName = "library work")]
    public void TheKeysAndTheMacMenuBarAreHeld(bool byThePanel)
    {
        Headless.Run(() =>
        {
            MemorySession session = Writable();
            (MainWindow window, ShellViewModel shell) = Show(session);
            window.GiveMenuBar(onMac: true);
            MacMenuBar bar = window.MenuBar ?? throw new AssertFailedException("The window has no bar.");
            string[] keys = KeysOn(window);
            string[] items = ItemsOn(bar);
            string[] plain = ItemsPlain(bar);
            Assert.IsNotEmpty(keys, "No key acts before.");
            Assert.IsNotEmpty(items, "No item of the bar acts before.");
            CollectionAssert.AreEqual(items, plain, "The bar's items do not show what they can do.");
            Assert.AreSame(shell, AppMenu.ShellOf(window));

            object? page = shell.CurrentPage;
            bool collapsed = shell.IsRailCollapsed;
            if (byThePanel)
            {
                shell.ShowFailure(UnreadLibrary(), endsTheWindow: false);
            }
            else
            {
                session.SetWorking(true);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.IsEmpty(KeysOn(window), "Keys act: " + string.Join(", ", KeysOn(window)));
            Assert.IsEmpty(ItemsOn(bar), "Items of the menu bar act: " + string.Join(", ", ItemsOn(bar)));
            Assert.IsEmpty(ItemsPlain(bar), "Items of the menu bar are not greyed: " + string.Join(", ", ItemsPlain(bar)));
            Assert.IsNull(AppMenu.ShellOf(window), "Settings and About of the application menu act.");
            foreach (MacMenuEntry entry in bar.Entries.Where(entry => entry.Own is not null))
            {
                entry.Item.Command!.Execute(null);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.AreSame(page, shell.CurrentPage, "An item of the bar changed the page.");
            Assert.AreEqual(collapsed, shell.IsRailCollapsed, "An item of the bar changed the rail.");

            if (byThePanel)
            {
                Click(Part<Button>(window, "CloseButton"));
                Assert.IsNull(window.RecoveryPanel, "Close did not take the panel away.");
            }
            else
            {
                session.SetWorking(false);
                Dispatcher.UIThread.RunJobs();
            }

            CollectionAssert.AreEqual(keys, KeysOn(window), "The keys did not all come back.");
            CollectionAssert.AreEqual(items, ItemsOn(bar), "The bar's items did not all come back.");
            CollectionAssert.AreEqual(plain, ItemsPlain(bar), "Items of the bar stayed greyed.");
            Assert.AreSame(shell, AppMenu.ShellOf(window));
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return true;
        });
    }

    // The window's keys that can run now.
    private static string[] KeysOn(MainWindow window) =>
        [.. window.KeyBindings.Where(binding => binding.Command?.CanExecute(binding.CommandParameter) == true).Select(binding => binding.Gesture?.ToString() ?? "(no key)")];

    // The bar's items for a command of the shell: those that can run now, and
    // those the menu shows as able to.
    private static string[] ItemsOn(MacMenuBar bar) =>
        [.. bar.Entries.Where(entry => entry.Own is not null && entry.Item.Command!.CanExecute(null)).Select(entry => entry.Menu + ": " + entry.Item.Header)];

    private static string[] ItemsPlain(MacMenuBar bar) =>
        [.. bar.Entries.Where(entry => entry.Own is not null && entry.Item.IsEnabled).Select(entry => entry.Menu + ": " + entry.Item.Header)];

    // The panel in Light and in Dark, with both offers, as it shows.
    [TestMethod]
    public void ThePanelIsPicturedInLightAndDark()
    {
        foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark })
        {
            using var recovery = new FakeStartupRecovery();
            string path = Headless.Run(() =>
            {
                theme.Apply(Application.Current!);
                (MainWindow window, ShellViewModel shell) = Show(Writable(), given => Give(given, recovery));
                window.RequestedThemeVariant = theme.Variant;
                shell.ShowFailure(UnreadLibrary(), endsTheWindow: true);
                Dispatcher.UIThread.RunJobs();
                Easing.WaitUntilSteady(window);
                string picture = Pictures.Save(window, "recovery-panel-" + theme.Name.ToLowerInvariant(), TestContext);
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return picture;
            });

            Assert.IsTrue(File.Exists(path), $"No picture at {path}.");
        }
    }

    // A library in memory that may be written to, so the offers show.
    private static MemorySession Writable() => new MemorySession([], LargeLibraryFixture.Today).Writable();

    private static void Give(ShellViewModel shell, FakeStartupRecovery recovery)
    {
        shell.LoadRecovery = () => recovery;
        shell.RecoveryQuestions = new RecordingStartupQuestions();
    }
}
