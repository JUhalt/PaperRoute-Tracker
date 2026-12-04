namespace PaperRoute.ViewModels.Platform;

// The example library as a second copy of PaperRoute (start-up design 2.3,
// "Relaunch"; build 6, L1), as today's ExampleLibraryService.Launch opens it
// (#83, #86): "--example" and the Online services choices of the copy that
// opens it, so the example works offline when the person does. It starts
// through the relauncher, never through the core's own Launch, which starts
// Environment.ProcessPath: inside an AppImage that is the mounted program,
// whose mount ends with the copy that opened it. The example's copy reads
// the choices back (SessionStart) and seeds them (TrialStartup.StartExample).
public static class ExampleLaunch
{
    // Today's words after the example opens (Form1.Example.vb:25), and before
    // the reason when it cannot (:27).
    public const string OpensText = "The example library opens in a separate window. Your own library stays here, unchanged.";
    public const string CouldNotOpenText = "PaperRoute could not open the example library.";

    // "--example", then the choices as the core writes them: "--work-offline"
    // and "--services-off=<id>,<id>" (ExampleLibraryService.OnlineArguments).
    public static IReadOnlyList<string> Arguments(OnlineServicesSettings? online)
    {
        List<string> arguments = [ExampleLibraryService.Argument];
        arguments.AddRange(ExampleLibraryService.OnlineArguments(online));
        return arguments;
    }

    // Opens the example beside this copy: the notice to show, today's
    // words when it started, and the reason when it did not.
    public static string Open(IRelauncher relauncher, OnlineServicesSettings? online)
    {
        ArgumentNullException.ThrowIfNull(relauncher);
        StartResult started = relauncher.StartAnotherCopy(Arguments(online));
        started.Program?.Dispose();
        return started.Started
            ? OpensText
            : CouldNotOpenText + (string.IsNullOrWhiteSpace(started.WhyNot) ? string.Empty : " " + started.WhyNot);
    }
}
