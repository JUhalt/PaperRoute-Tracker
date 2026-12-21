namespace PaperRoute.ViewModels.Startup.OwnLibrary;

// Start-up's steps 8 to 13 (start-up design 2.4; build 6 W1a), which the app
// runs on the interface thread once Avalonia is up (step 7), for a person's
// start: the own library, or the example. The order of today's Program.Run
// and Form1_Load (Program.vb:106-138; Form1.vb:161-243):
//   8  ui-errors         errors on the interface thread (E1 fills it)
//   9  storage           the storage step in today's loop, with "PaperRoute
//                        could not start" before any window (Program.vb:110-115)
//   10 example-seed      the example's seed, run by its session's first load,
//                        so after the storage step (Program.vb:117)
//   11 come-forward      a second copy's request brings the window forward
//                        (Program.vb:121-132)
//   12 main-window       the library is read, and the window shows it; a
//                        library that cannot be read shows "PaperRoute could
//                        not start" in place of an empty Board (Form1.vb:187-215)
//   13 after the first render, in this order: recovery-offer, settings-warning,
//                        and, except in the example, reminder and update-check
//                        (Form1.vb:225-241)
// Start-up that ends at step 9 or 12 (a failure closed without recovering)
// ends the app with exit code 0, as today (end-startup).
public static class WindowStartup
{
    // Today's exit when the failure window is closed without a recovery.
    public const int EndedExitCode = 0;

    // Runs steps 8 to 13 and answers whether the main window is shown.
    public static async Task<bool> RunAsync(IWindowStartupSteps steps, bool isExample)
    {
        ArgumentNullException.ThrowIfNull(steps);
        steps.HookInterfaceErrors();

        if (await steps.PrepareStorageAsync() is not { } ready)
        {
            steps.EndStartup(EndedExitCode);
            return false;
        }

        steps.ListenForComeForward();

        if (!await steps.ShowMainWindowAsync(ready))
        {
            steps.EndStartup(EndedExitCode);
            return false;
        }

        steps.OfferRecoveryDrafts();
        steps.WarnOfUnreadSettings();

        // The example window neither notifies nor checks for updates
        // (Form1.vb:232-241).
        if (!isExample)
        {
            steps.ShowReminder();
            steps.CheckForUpdates();
        }

        return true;
    }
}

// The steps of WindowStartup, one member each; the name in each comment is the
// step's record name, which the tests' recording steps write.
public interface IWindowStartupSteps
{
    // 8 "ui-errors": errors on the interface thread are reported and shown
    // (E1). Nothing yet.
    void HookInterfaceErrors();

    // 9 "storage": the storage step until it passes, each failure shown in
    // "PaperRoute could not start"; null when one was closed without a
    // recovery.
    Task<StorageReady?> PrepareStorageAsync();

    // 11 "come-forward": a second copy's request to come forward brings the
    // main window forward from now on.
    void ListenForComeForward();

    // 12 "main-window": reads the library (for the example its seed first,
    // "example-seed") and shows the main window over it. A library that cannot
    // be read is shown in "PaperRoute could not start", read again after a
    // recovery, and false comes back when the window was closed without one.
    Task<bool> ShowMainWindowAsync(StorageReady ready);

    // 13 "recovery-offer": a recovery draft is offered (D2). Nothing yet.
    void OfferRecoveryDrafts();

    // 13 "settings-warning": settings that could not be read are said (W2). Nothing yet.
    void WarnOfUnreadSettings();

    // 13 "reminder": the start-up reminder (#432): when Settings' reminders
    // at start are on and something is due, once a day, a notice, and on
    // Windows the system notification (StartReminder).
    void ShowReminder();

    // 13 "update-check": the automatic update check (#435). Nothing yet.
    void CheckForUpdates();

    // "end-startup": ends the app with the exit code.
    void EndStartup(int exitCode);
}
