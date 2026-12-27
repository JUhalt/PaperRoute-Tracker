using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Tests.Startup;
using PaperRoute.ViewModels.Errors;

namespace PaperRoute.Desktop.Tests.Errors;

// "PaperRoute ran into a problem" in its catalog states (build 6 E1): over
// unsaved changes, and with nothing unsaved, each with Keep Working; folders
// open through a recording stand-in.
internal static class ErrorSurfaces
{
    // The window is 640 wide and as tall as its content
    // (UnexpectedErrorWindow.axaml); this height holds it.
    public const double Width = 640;
    public const double Height = 260;

    public static UnexpectedErrorView Unsaved() => View(unsaved: true);

    public static UnexpectedErrorView NothingUnsaved() => View(unsaved: false);

    private static UnexpectedErrorView View(bool unsaved) => new()
    {
        DataContext = new UnexpectedErrorViewModel(
            new InvalidOperationException("Object reference not set to an instance of an object."),
            unsaved,
            Path.Combine("PaperRoute", "logs"),
            canKeepWorking: true,
            "1.1.0",
            new DateTime(2026, 12, 11, 9, 30, 0)),
        OpenActions = new RecordingOpenActions(),
    };
}
