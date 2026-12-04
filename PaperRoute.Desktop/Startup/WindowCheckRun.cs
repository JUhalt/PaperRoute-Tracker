using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup;

// "--window-check <file>.json" in the real window (start-up design 2.4b, M5;
// build 6, L1). The app opens its window on the example as a plain start
// does; this waits, in the running dispatcher loop, for the library to load,
// then for two animation frames (the first is the one the load asked for,
// drawn once the second begins), writes the record (WindowCheck), keeps the
// window open for 3 s and closes it through the normal close path, which
// ends the app with 0. A window that has not drawn the library within the
// limit writes the record with the error and ends the app with 1.
internal static class WindowCheckRun
{
    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(50);

    // Called from the app builder's AfterSetup: the work is posted, so it runs
    // once the dispatcher loop has started and the main window is shown.
    public static void Arm(ILibrarySession session, string recordPath)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        Dispatcher.UIThread.Post(() => Begin(session, recordPath), DispatcherPriority.Background);
    }

    private static void Begin(ILibrarySession session, string recordPath)
    {
        var lifetime = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
        Window? window = lifetime?.MainWindow;
        string startedFrom = RelaunchTarget.ForThisProcess().Source;
        string sessionFolder = Path.GetFileName(TrialStartup.SessionRoot ?? string.Empty);
        if (lifetime is null || window is null)
        {
            WindowCheck.TryWrite(recordPath, new WindowCheckRecord(string.Empty, startedFrom, false, 0, sessionFolder, "The app has no main window."));
            lifetime?.Shutdown(1);
            return;
        }

        bool done = false;
        DispatcherTimer? poll = null;
        IDisposable limit = DispatcherTimer.RunOnce(() =>
        {
            if (done)
            {
                return;
            }

            done = true;
            poll?.Stop();
            WindowCheck.TryWrite(recordPath, new WindowCheckRecord(window.Title ?? string.Empty, startedFrom, false, session.Manuscripts.Count, sessionFolder,
                $"The window did not draw the loaded library within {WindowCheck.RenderLimit.TotalSeconds:0} s."));
            lifetime.Shutdown(1);
        }, WindowCheck.RenderLimit);

        poll = new DispatcherTimer(s_poll, DispatcherPriority.Background, Dispatcher.UIThread, (_, _) =>
        {
            if (done || session.IsWorking || session.Manuscripts.Count == 0)
            {
                return;
            }

            poll!.Stop();
            window.RequestAnimationFrame(_ => window.RequestAnimationFrame(_ =>
            {
                if (done)
                {
                    return;
                }

                done = true;
                limit.Dispose();
                bool written = WindowCheck.TryWrite(recordPath,
                    new WindowCheckRecord(window.Title ?? string.Empty, startedFrom, true, session.Manuscripts.Count, sessionFolder, null));
                Console.Out.WriteLine("window-check: first render");
                Console.Out.Flush();
                if (!written)
                {
                    lifetime.Shutdown(1);
                    return;
                }

                DispatcherTimer.RunOnce(window.Close, WindowCheck.OpenFor);
            }));
        });
        poll.Start();
    }
}
