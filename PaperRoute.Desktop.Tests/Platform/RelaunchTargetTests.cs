using PaperRoute.ViewModels.Platform;

namespace PaperRoute.Desktop.Tests.Platform;

// RelaunchTarget, every row of the start-up design's table (2.3, "Relaunch";
// build 6, L1), on any system: the system is a parameter, so the AppImage
// and bundle rows are pure here. A1 shows them on the packed AppImage and on
// PK2's packed bundle; #439 on the real bundle.
[TestClass]
public sealed class RelaunchTargetTests
{
    private const string AppImage = "/home/person/Applications/PaperRoute-x86_64.AppImage";
    private const string Mount = "/tmp/.mount_PaperRAbC123";
    private const string MountedProgram = Mount + "/usr/bin/PaperRouteTracker";
    private const string BundleWithSpaces = "/Applications/PaperRoute Tracker.app";

    [TestMethod]
    [DataRow(null, null, @"C:\Program Files\PaperRoute\PaperRouteTracker.exe", false,
        @"C:\Program Files\PaperRoute\PaperRouteTracker.exe", RelaunchTarget.FromProcessPath, null, false, DisplayName = "Windows: the program file")]
    [DataRow(AppImage, Mount, MountedProgram, false,
        AppImage, RelaunchTarget.FromAppImage, null, false, DisplayName = "Linux inside an AppImage: the AppImage file, a new mount")]
    [DataRow("/home/person/Applications/Editor-x86_64.AppImage", "/tmp/.mount_EditorXyZ", "/opt/paperroute/PaperRouteTracker", false,
        "/opt/paperroute/PaperRouteTracker", RelaunchTarget.FromProcessPath, null, true, DisplayName = "an APPIMAGE a child inherited, outside its APPDIR: ignored, with a note")]
    [DataRow(null, null, "/opt/paperroute/PaperRouteTracker", false,
        "/opt/paperroute/PaperRouteTracker", RelaunchTarget.FromProcessPath, null, false, DisplayName = "Linux elsewhere: the program file")]
    [DataRow(null, null, BundleWithSpaces + "/Contents/MacOS/PaperRouteTracker", true,
        RelaunchTarget.OpenProgram, RelaunchTarget.FromAppBundle, BundleWithSpaces, false, DisplayName = "macOS inside an app whose name has a space: open -n on the bundle")]
    [DataRow(null, null, "/Users/person/trial/PaperRoute.Desktop", true,
        "/Users/person/trial/PaperRoute.Desktop", RelaunchTarget.FromProcessPath, null, false, DisplayName = "macOS elsewhere: the program file")]
    [DataRow(null, null, "/Applications/PaperRoute.app/Contents/MacOS/helpers/PaperRouteTracker", true,
        "/Applications/PaperRoute.app/Contents/MacOS/helpers/PaperRouteTracker", RelaunchTarget.FromProcessPath, null, false, DisplayName = "macOS, a program below the bundle's own folder: not the bundle's")]
    [DataRow(null, null, BundleWithSpaces + "/Contents/MacOS/PaperRouteTracker", false,
        BundleWithSpaces + "/Contents/MacOS/PaperRouteTracker", RelaunchTarget.FromProcessPath, null, false, DisplayName = "a bundle's path off macOS: the program file, no open")]
    public void EachPlaceStartsWhatTheTableSays(string? appImage, string? appDir, string processPath, bool isMacOS,
        string expectedFile, string expectedSource, string? expectedBundle, bool ignoredAppImage)
    {
        RelaunchTarget target = RelaunchTarget.For(appImage, appDir, processPath, path => path == appImage, isMacOS);

        Assert.AreEqual(expectedFile, target.FileName, "The file started.");
        Assert.AreEqual(expectedSource, target.Source, "The form named.");
        Assert.AreEqual(expectedBundle, target.Bundle, "The bundle.");
        Assert.IsNull(target.NotPossible, "A row that can start said it could not.");
        Assert.AreEqual(ignoredAppImage ? RelaunchTarget.AppImageIgnoredNote : null, target.Note, "The note on an ignored APPIMAGE.");
        Assert.AreEqual(expectedBundle is null ? expectedFile : processPath, target.ProgramFile,
            "The program file itself: the bundle's own program for the bundle, else the file started.");
    }

    // The bundle's arguments follow "-n <bundle> --args", the bundle one
    // argument even with a space in its name; every other form passes them
    // as they are.
    [TestMethod]
    public void TheBundleGetsItsArgumentsAfterArgsAndEveryOtherFormAsTheyAre()
    {
        string[] arguments = ["--example", "--work-offline", "--services-off=openalex"];
        RelaunchTarget bundle = RelaunchTarget.For(null, null, BundleWithSpaces + "/Contents/MacOS/PaperRouteTracker", _ => true, isMacOS: true);
        CollectionAssert.AreEqual(
            new[] { "-n", BundleWithSpaces, "--args", "--example", "--work-offline", "--services-off=openalex" },
            bundle.ArgumentsFor(arguments).ToArray());

        RelaunchTarget appImage = RelaunchTarget.For(AppImage, Mount, MountedProgram, _ => true);
        CollectionAssert.AreEqual(arguments, appImage.ArgumentsFor(arguments).ToArray());
        RelaunchTarget program = RelaunchTarget.For(null, null, "/opt/paperroute/PaperRouteTracker", _ => true);
        CollectionAssert.AreEqual(arguments, program.ArgumentsFor(arguments).ToArray());
    }

    // Started as "dotnet PaperRoute.Desktop.dll" there is no program of its
    // own to start, on any system, inside a bundle's folder or not; and with
    // no program file known, nothing either. Each says why.
    [TestMethod]
    [DataRow("/usr/local/share/dotnet/dotnet", true, "dotnet host", DisplayName = "the dotnet host on macOS")]
    [DataRow("/usr/share/dotnet/dotnet", false, "dotnet host", DisplayName = "the dotnet host on Linux")]
    [DataRow(@"C:\Program Files\dotnet\dotnet.exe", false, "dotnet host", DisplayName = "the dotnet host on Windows")]
    [DataRow("", false, "Environment.ProcessPath is empty", DisplayName = "no program file known")]
    public void NothingStartsWhenThereIsNoProgramOfItsOwn(string processPath, bool isMacOS, string reason)
    {
        RelaunchTarget target = RelaunchTarget.For(null, null, processPath, _ => true, isMacOS);

        Assert.IsNull(target.FileName, "Something would be started.");
        Assert.IsNull(target.ProgramFile);
        StringAssert.Contains(target.NotPossible, reason);
    }

    // The platform check's restart step reads the same table: its record
    // names the form, and inside an app it starts the app's own program file
    // (not "open", which gives no exit code of the second copy) and says so.
    [TestMethod]
    public void ThePlatformCheckNamesTheFormItWouldUse()
    {
        string program = BundleWithSpaces + "/Contents/MacOS/PaperRouteTracker";
        RelaunchTarget bundle = RelaunchTarget.For(null, null, program, _ => true, isMacOS: true);
        var actions = new StartOnly();
        var check = new PlatformCheck(actions, bundle, new PrivacyScrubber(null, null, null, null, null), _ => { }, TimeSpan.FromSeconds(5));

        PlatformCheckOutcomes outcomes = check.RunAsync().GetAwaiter().GetResult();

        Assert.AreEqual(RelaunchTarget.FromAppBundle, outcomes.Restart.StartedFrom);
        Assert.AreEqual("PaperRouteTracker", outcomes.Restart.Program);
        Assert.AreEqual(0, outcomes.Restart.ExitCode);
        StringAssert.EndsWith(outcomes.Restart.Detail, " " + PlatformCheck.AppBundleNote);
        Assert.AreEqual(program, actions.Started, "The check did not start the app's own program file.");
    }

    // The extension is found in any case. The upper-case row names a bundle
    // of its own (Trial.APP), not PaperRoute.APP: a result is named after its
    // arguments, and two names that differ only in case are one name to a
    // list that ignores case.
    [TestMethod]
    [DataRow("/Applications/PaperRoute.app/Contents/MacOS/PaperRouteTracker", "/Applications/PaperRoute.app")]
    [DataRow("/Volumes/Trial Disk/My Apps/PaperRoute Tracker.app/Contents/MacOS/PaperRouteTracker", "/Volumes/Trial Disk/My Apps/PaperRoute Tracker.app")]
    [DataRow("/Applications/Trial.APP/Contents/MacOS/PaperRouteTracker", "/Applications/Trial.APP")]
    [DataRow("/Applications/.app/Contents/MacOS/PaperRouteTracker", null)]
    [DataRow("/Applications/PaperRoute/Contents/MacOS/PaperRouteTracker", null)]
    [DataRow("/Applications/PaperRoute.app/Contents/Resources/PaperRouteTracker", null)]
    [DataRow("relative/PaperRoute.app/Contents/MacOS/PaperRouteTracker", null)]
    public void TheBundleIsTheAppRightAboveContentsMacOS(string processPath, string? bundle) =>
        Assert.AreEqual(bundle, RelaunchTarget.BundleOf(processPath), processPath);

    // No dialog, a launcher that answers yes, and a start that records the
    // file and gives a program that has exited 0.
    private sealed class StartOnly : IPlatformActions
    {
        public string? Started { get; private set; }

        public bool CanOpenFileDialog => false;

        public Task<IReadOnlyList<string>> OpenFileDialogAsync() => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<bool> LaunchAsync(Uri address) => Task.FromResult(true);

        public IStartedProgram StartProgram(string fileName, IReadOnlyList<string> arguments)
        {
            Started = fileName;
            return new Exited();
        }

        private sealed class Exited : IStartedProgram
        {
            public int ExitCode => 0;

            public Task<bool> WaitForExitAsync(TimeSpan limit) => Task.FromResult(true);

            public void Stop()
            {
            }

            public void Dispose()
            {
            }
        }
    }
}
