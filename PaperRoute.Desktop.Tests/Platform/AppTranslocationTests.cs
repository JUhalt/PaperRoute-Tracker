using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Platform;

namespace PaperRoute.Desktop.Tests.Platform;

// App Translocation (macOS, build 24): a start from the hidden read-only
// copy macOS runs a downloaded app from, which cannot update itself, says
// once to quit and move PaperRoute Tracker to Applications. Read from the
// system's name and the program's path alone, both given here; nothing is
// read from the disk.
[TestClass]
public sealed class AppTranslocationTests
{
    // The program inside a translocated bundle, as macOS starts it.
    public const string TranslocatedProgram =
        "/private/var/folders/x1/abc123/T/AppTranslocation/0A1B2C3D-4E5F-6A7B-8C9D-0E1F2A3B4C5D/d/PaperRoute Tracker.app/Contents/MacOS/PaperRouteTracker";

    // The same program moved to Applications.
    public const string ApplicationsProgram = "/Applications/PaperRoute Tracker.app/Contents/MacOS/PaperRouteTracker";

    // Only a Mac whose program lies in a bundle under the translocation
    // folder: not Applications, not Windows or Linux with any path, not a
    // program outside a bundle, and not a start with no path.
    [TestMethod]
    [DataRow(true, TranslocatedProgram, true)]
    [DataRow(true, ApplicationsProgram, false)]
    [DataRow(false, TranslocatedProgram, false)]
    [DataRow(false, ApplicationsProgram, false)]
    [DataRow(true, "/private/var/folders/x1/abc123/T/AppTranslocation/0A1B/d/PaperRouteTracker", false)]
    [DataRow(true, "/Applications/AppTranslocation/Tools/paperroute", false)]
    [DataRow(true, null, false)]
    [DataRow(true, "", false)]
    public void OnlyAMacProgramInATranslocatedBundleIsTranslocated(bool isMacOS, string? programPath, bool expected)
    {
        Assert.AreEqual(expected, AppTranslocation.IsTranslocated(isMacOS, programPath));
    }

    // The notice: a warning in the notice strip under its own key, with
    // what to do, and a Dismiss that takes it back. Nothing is shown
    // elsewhere.
    [TestMethod]
    public void ATranslocatedStartShowsOneNoticeThatSaysWhatToDo()
    {
        var log = new NoticeLog();

        Assert.IsTrue(AppTranslocation.ShowIfTranslocated(log, isMacOS: true, TranslocatedProgram));
        Assert.IsFalse(AppTranslocation.ShowIfTranslocated(log, isMacOS: true, ApplicationsProgram));
        Assert.IsFalse(AppTranslocation.ShowIfTranslocated(log, isMacOS: false, TranslocatedProgram));

        StandingNotice notice = log.Shown.Single();
        Assert.AreEqual(AppTranslocation.NoticeKey, notice.Key);
        Assert.AreEqual(NoticeKind.Warning, notice.Kind);
        Assert.AreEqual(
            "macOS is running PaperRoute Tracker from a hidden read-only copy, so it cannot update itself. " +
            "Quit PaperRoute Tracker, move it to the Applications folder, and open it again.",
            notice.Text);
        Assert.IsEmpty(log.Notices, "The status line was used as well.");

        NoticeAction dismiss = notice.Actions.Single();
        Assert.AreEqual("Dismiss", dismiss.Label);
        dismiss.Command.Execute(null);
        CollectionAssert.AreEqual(new[] { AppTranslocation.NoticeKey }, log.Withdrawn);
    }
}
