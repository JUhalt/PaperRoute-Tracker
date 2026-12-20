using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Platform;

// App Translocation (macOS, build 24): a downloaded app opened where the
// download left it, in Downloads or inside its zip, is run by macOS from a
// hidden read-only copy under a folder named AppTranslocation, which no
// update can replace (the install guide's macOS step 2). A person's start
// then says so once, in the notice strip, with what to do: quit, move
// PaperRoute Tracker to Applications, and open it again. The check reads
// only the program's path: the app bundle that holds the program lies under
// "/AppTranslocation/". Nothing is said on Windows or Linux, nor for a
// program outside an app bundle (a development run through dotnet).
public static class AppTranslocation
{
    // The notice's key: shown again, it replaces itself, so it shows once.
    public const string NoticeKey = "Platform.AppTranslocation";

    // The folder macOS runs a translocated app from:
    // /private/var/folders/.../AppTranslocation/<id>/d/PaperRoute Tracker.app.
    public const string PathPart = "/AppTranslocation/";

    public const string NoticeText =
        "macOS is running PaperRoute Tracker from a hidden read-only copy, so it cannot update itself. " +
        "Quit PaperRoute Tracker, move it to the Applications folder, and open it again.";

    // The notice's one button, as the update notice's failure has it.
    public const string DismissLabel = "Dismiss";

    // Whether this start runs from a translocated copy: on a Mac, a program
    // inside an app bundle that lies under the translocation folder.
    public static bool IsTranslocated(bool isMacOS, string? programPath) =>
        isMacOS
        && !string.IsNullOrWhiteSpace(programPath)
        && RelaunchTarget.BundleOf(programPath) is { } bundle
        && bundle.Contains(PathPart, StringComparison.Ordinal);

    // Shows the notice when this start runs from a translocated copy, and
    // answers whether it did.
    public static bool ShowIfTranslocated(IInteractions interactions, bool isMacOS, string? programPath)
    {
        ArgumentNullException.ThrowIfNull(interactions);
        if (!IsTranslocated(isMacOS, programPath))
        {
            return false;
        }

        interactions.Show(new StandingNotice(NoticeKey, NoticeText, NoticeKind.Warning,
            [new NoticeAction(DismissLabel, new RelayCommand(() => interactions.Withdraw(NoticeKey)))]));
        return true;
    }
}
