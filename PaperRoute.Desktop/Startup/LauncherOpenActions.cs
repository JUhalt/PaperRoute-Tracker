using Avalonia.Controls;
using Avalonia.Platform.Storage;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup;

// What the failure window opens, through the window's own launcher
// (TopLevel.Launcher) on Windows, Linux and macOS alike (start-up design
// 2.3, "Opening folders and links"; build 6 F2), as the platform check's
// link already does (AvaloniaPlatformActions.LaunchAsync). Never through the
// core's ILauncher: off Windows it only throws "PaperRoute can't open links
// or files here." (PlatformServices.vb, ILauncher.vb).
//
// Avalonia 12.1.6 opens a folder with LaunchDirectoryInfoAsync, which answers
// false for a folder that does not exist and otherwise hands the folder to
// the launcher's LaunchFileAsync (src/Avalonia.Base/Platform/Storage/ILauncher.cs:59-68
// at tag 12.1.6). The desktop launcher starts the system's own opener for it:
// the shell on Windows, xdg-open on Linux, open on macOS
// (src/Avalonia.Base/Platform/Storage/FileIO/BclLauncher.cs:40-86). A window
// with no launcher of its own (the headless platform's) answers false for
// both, and opens nothing (src/Avalonia.Controls/TopLevel.cs:535).
public sealed class LauncherOpenActions : IOpenActions
{
    private readonly TopLevel _topLevel;

    public LauncherOpenActions(TopLevel topLevel)
    {
        ArgumentNullException.ThrowIfNull(topLevel);
        _topLevel = topLevel;
    }

    // The folder is made first if it is missing, as today's Open Data Folder
    // does (DiagnosticsForm.OpenFolder), so a folder start-up never reached
    // still opens. An empty path opens nothing.
    public Task<bool> OpenFolderAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return Task.FromResult(false);
        }

        DirectoryInfo folder = Directory.CreateDirectory(path);
        return _topLevel.Launcher.LaunchDirectoryInfoAsync(folder);
    }

    public Task<bool> OpenLinkAsync(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return _topLevel.Launcher.LaunchUriAsync(address);
    }
}
