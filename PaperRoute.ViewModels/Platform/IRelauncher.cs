namespace PaperRoute.ViewModels.Platform;

// Starting PaperRoute again, one way on every system (start-up design 2.3,
// "Relaunch"; build 6, L1): the example library as a second copy, and the
// replacement of a restart. What starts is RelaunchTarget's: the AppImage
// file inside an AppImage, "open -n" on the app inside a macOS app, and
// elsewhere the program file. The real form is PaperRoute.Desktop's
// ProcessRelauncher; tests give a fake.
public interface IRelauncher
{
    // What a new copy starts from, or why nothing can be started.
    RelaunchTarget Target { get; }

    // Starts another copy with the arguments: the example library
    // (ExampleLaunch), which runs beside this one.
    StartResult StartAnotherCopy(IReadOnlyList<string> arguments);

    // Starts the copy that replaces this one in a restart, with the
    // arguments and "--restarted-by <this process's id>" after them
    // (HandOver.ReplacementArguments), so it waits for this copy's hold.
    StartResult StartReplacement(IReadOnlyList<string> arguments);
}

// Whether the copy was started, and why not when it was not. Program is the
// started process, for a check that waits for it; whoever gets it disposes
// it, which ends nothing but the handle.
public sealed record StartResult(bool Started, string? WhyNot)
{
    public IStartedProgram? Program { get; init; }
}
