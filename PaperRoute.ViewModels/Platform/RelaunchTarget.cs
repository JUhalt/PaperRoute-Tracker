namespace PaperRoute.ViewModels.Platform;

// What a new copy of PaperRoute starts from (start-up design 2.3, "Relaunch";
// build 6, L1): one table for every system, which the restart, the example
// library and the platform check's restart step all read. It grew out of the
// trial's RestartTarget (the AppImage, else the program file, else why
// neither).
//
//   where it runs                               what starts
//   Windows                                     the program file (Environment.ProcessPath)
//   Linux inside an AppImage                    $APPIMAGE itself: a new mount, so the end of
//                                               the old mount does not matter
//   Linux elsewhere                             the program file
//   macOS, program in <name>.app/Contents/MacOS "/usr/bin/open -n <bundle> --args ..."
//   macOS elsewhere (no bundle until #439)      the program file
//   any, as "dotnet PaperRoute.Desktop.dll"     nothing: NotPossible says why
//
// APPIMAGE is passed down to every program an AppImage starts (a terminal
// opened from an AppImage editor, say), so it is taken only when it is a full
// path to a file that exists and this process's program lies inside APPDIR,
// where the AppImage runtime mounted the image; otherwise it is ignored, with
// a note. Inside a bundle the arguments follow "--args", and state goes only
// in arguments, never in the environment, which "open" does not pass on.
public sealed record RelaunchTarget(string? FileName, string Source, string? NotPossible)
{
    public const string FromAppImage = "APPIMAGE";
    public const string FromProcessPath = "process path";
    public const string FromAppBundle = "app bundle";

    // The program a bundle is opened with, and its arguments before the
    // bundle's own: a new copy (-n) even when one is running.
    public const string OpenProgram = "/usr/bin/open";
    public const string OpenNewCopy = "-n";
    public const string OpenArguments = "--args";

    public const string AppImageIgnoredNote =
        "APPIMAGE is set, but this process is not running from it (it is not a full path to an existing file, or the program does not lie inside APPDIR), so it was ignored.";

    // Set when APPIMAGE was set and ignored.
    public string? Note { get; init; }

    // The .app folder, for the bundle form; null for every other form.
    public string? Bundle { get; init; }

    // The program file itself: the bundle's own program for the bundle form
    // (FileName is "open" there), else FileName. The platform check starts it
    // directly, because it reads the second copy's exit code, which "open"
    // does not give.
    public string? ProgramFile { get; init; }

    // The target of this process, from its environment and its program file.
    public static RelaunchTarget ForThisProcess() => For(
        Environment.GetEnvironmentVariable("APPIMAGE"),
        Environment.GetEnvironmentVariable("APPDIR"),
        Environment.ProcessPath,
        File.Exists,
        OperatingSystem.IsMacOS());

    // appImage and appDir are APPIMAGE's and APPDIR's values; fileExists
    // asks whether a file exists (the app gives File.Exists); isMacOS names
    // the system, so every row can be tested on any one.
    public static RelaunchTarget For(string? appImage, string? appDir, string? processPath, Func<string, bool> fileExists, bool isMacOS = false)
    {
        ArgumentNullException.ThrowIfNull(fileExists);
        string? note = null;
        if (!string.IsNullOrWhiteSpace(appImage))
        {
            if (RunsFromAppImage(appImage, appDir, processPath, fileExists))
            {
                return new RelaunchTarget(appImage, FromAppImage, null) { ProgramFile = appImage };
            }

            note = AppImageIgnoredNote;
        }

        if (string.IsNullOrWhiteSpace(processPath))
        {
            return new RelaunchTarget(null, FromProcessPath,
                "The program's own file is not known (Environment.ProcessPath is empty), so a restart could not be tried.") { Note = note };
        }

        if (IsDotnetHost(processPath))
        {
            return new RelaunchTarget(null, FromProcessPath,
                "The trial was started through the dotnet host (\"dotnet PaperRoute.Desktop.dll\"), so it has no program file of its own to start again. " +
                "A restart was not tried. Run the published program file to try one.") { Note = note };
        }

        if (isMacOS && BundleOf(processPath) is { } bundle)
        {
            return new RelaunchTarget(OpenProgram, FromAppBundle, null) { Note = note, Bundle = bundle, ProgramFile = processPath };
        }

        return new RelaunchTarget(processPath, FromProcessPath, null) { Note = note, ProgramFile = processPath };
    }

    // What FileName is started with to pass the arguments to the new copy:
    // "-n <bundle> --args" and then the arguments for the bundle form, the
    // arguments as they are for every other.
    public IReadOnlyList<string> ArgumentsFor(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return Bundle is null ? [.. arguments] : [OpenNewCopy, Bundle, OpenArguments, .. arguments];
    }

    // The .app folder whose Contents/MacOS folder holds the program file
    // itself, or null: "/Applications/PaperRoute Tracker.app/Contents/MacOS/
    // PaperRouteTracker" gives "/Applications/PaperRoute Tracker.app". The
    // innermost bundle counts; a program further down is not the bundle's.
    public static string? BundleOf(string processPath)
    {
        ArgumentNullException.ThrowIfNull(processPath);
        string normal = processPath.Replace('\\', '/');
        int file = normal.LastIndexOf('/');
        if (file < 0 || !normal.StartsWith('/'))
        {
            return null;
        }

        const string inside = "/Contents/MacOS";
        string folder = normal[..file];
        if (!folder.EndsWith(inside, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string bundle = folder[..^inside.Length];
        string name = bundle[(bundle.LastIndexOf('/') + 1)..];
        return name.Length > ".app".Length && name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? bundle : null;
    }

    // True when appImage is a full path to an existing file and processPath
    // lies inside appDir (both full paths).
    public static bool RunsFromAppImage(string appImage, string? appDir, string? processPath, Func<string, bool> fileExists)
    {
        ArgumentNullException.ThrowIfNull(appImage);
        ArgumentNullException.ThrowIfNull(fileExists);
        if (!IsFullPath(appImage) || string.IsNullOrWhiteSpace(appDir) || !IsFullPath(appDir)
            || string.IsNullOrWhiteSpace(processPath) || !IsFullPath(processPath))
        {
            return false;
        }

        string folder = appDir.Replace('\\', '/').TrimEnd('/') + "/";
        string program = processPath.Replace('\\', '/');
        if (folder.Length < 2 || !program.StartsWith(folder, StringComparison.Ordinal))
        {
            return false;
        }

        try
        {
            return fileExists(appImage);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    // A full path on any system: "/..." as Linux and macOS write one, or a
    // fully qualified path of the system this runs on.
    public static bool IsFullPath(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.StartsWith('/') || Path.IsPathFullyQualified(path);
    }

    // "dotnet" or "dotnet.exe", in any folder and on any system.
    public static bool IsDotnetHost(string processPath)
    {
        ArgumentNullException.ThrowIfNull(processPath);
        string name = FileNameOf(processPath);
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return string.Equals(name, "dotnet", StringComparison.OrdinalIgnoreCase);
    }

    // The file name of a path written for any system: the part after the last
    // slash or backslash.
    public static string FileNameOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string normal = path.Replace('\\', '/');
        return normal[(normal.LastIndexOf('/') + 1)..];
    }
}
