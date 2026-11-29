using System.ComponentModel;
using System.Diagnostics;
using PaperRoute.ViewModels.Platform;

namespace PaperRoute.Desktop.Platform;

// The relauncher (start-up design 2.3, "Relaunch"; build 6, L1): starts what
// RelaunchTarget names, the AppImage file, "open -n" on the app, or the
// program file, with ArgumentList, so no argument is split or quoted by
// hand. The new copy shares this one's standard output and error, as today's
// ExampleLibraryService.Launch leaves them, and outlives this copy: nothing
// here waits for it or stops it. Velopack's own restart is not used, since it
// works only inside a Velopack package (design section 1).
public sealed class ProcessRelauncher : IRelauncher
{
    private readonly int _processId;
    private readonly Func<string, IReadOnlyList<string>, IStartedProgram> _start;

    // For tests: the target, the id that "--restarted-by" names, and what
    // starts a program (the real one is Start).
    public ProcessRelauncher(RelaunchTarget target, int processId, Func<string, IReadOnlyList<string>, IStartedProgram> start)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(start);
        Target = target;
        _processId = processId;
        _start = start;
    }

    public RelaunchTarget Target { get; }

    // The relauncher of this process: its own target and id.
    public static ProcessRelauncher ForThisProcess() => new(RelaunchTarget.ForThisProcess(), Environment.ProcessId, Start);

    public StartResult StartAnotherCopy(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return StartWith(arguments);
    }

    public StartResult StartReplacement(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return StartWith(HandOver.ReplacementArguments(arguments, _processId));
    }

    // Starts the file with the arguments, its standard streams shared with
    // this process. Throws when it cannot start.
    public static IStartedProgram Start(string fileName, IReadOnlyList<string> arguments)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        var start = new ProcessStartInfo(fileName) { UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        Process process = Process.Start(start) ?? throw new InvalidOperationException("The system started no process.");
        return new StartedCopy(process);
    }

    private StartResult StartWith(IReadOnlyList<string> arguments)
    {
        if (Target.FileName is not { } file)
        {
            return new StartResult(false, Target.NotPossible ?? "PaperRoute does not know what to start.");
        }

        try
        {
            return new StartResult(true, null) { Program = _start(file, Target.ArgumentsFor(arguments)) };
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            return new StartResult(false, $"{RelaunchTarget.FileNameOf(file)} could not be started: {ex.Message}");
        }
    }

    // A started copy: its exit can be waited for, and it can be stopped;
    // disposing ends only the handle.
    private sealed class StartedCopy(Process process) : IStartedProgram
    {
        public int ExitCode => process.ExitCode;

        public async Task<bool> WaitForExitAsync(TimeSpan limit)
        {
            using var cancel = new CancellationTokenSource(limit);
            try
            {
                await process.WaitForExitAsync(cancel.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                return process.HasExited;
            }
        }

        public void Stop()
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }

        public void Dispose() => process.Dispose();
    }
}
