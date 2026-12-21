using System.Runtime.InteropServices;

namespace PaperRoute.ViewModels.Updates;

// One row a release builds: its runtime identifier, the system and process
// architecture it runs on, and the Velopack channel of each track.
public sealed record ReleaseChannelRow(
    string Rid,
    OSPlatform System,
    Architecture ProcessArchitecture,
    string Stable,
    string Preview)
{
    // Preview gives the Preview channel; any other track gives Stable, as
    // today's WinForms app does (UpdateService.ChannelName).
    public string ChannelFor(AppUpdateChannel track) =>
        track == AppUpdateChannel.Preview ? Preview : Stable;
}

// The channel each copy of the new app asks its updates for (release
// design 2.3, build 22 / MT1). Windows keeps today's "stable", so the final
// 1.1.0 updates an installed 1.0.x in place. The Windows Preview of 1.1 has
// a channel of its own, "win-x64-preview", not 1.0.x's "preview": it is
// packed under an identity of its own (the matrix's previewIdentity) and
// installs beside 1.0.x, so no 1.0.x Preview copy is ever offered it. (This
// replaces the answer R3, which put it on today's Preview channel; the
// maintainer has been asked and not yet confirmed. Setting "preview" back
// here and in the matrix, and removing its previewIdentity, undoes it.)
// Linux and both Macs get channels of their own, so no Windows package is
// ever offered to them. The names are written here by hand, because the
// view models read no repository file at run time;
// ReleaseChannelsMatchTheReleaseMatrix ties every name to
// packaging/release-matrix.json, which the release workflow reads.
//
// The channel follows the process, not the machine: an Intel build run by
// Rosetta on Apple silicon keeps asking for the Intel files it already has.
// A system with no row (Linux on arm64, Windows on Arm) gets null: no
// update is offered there.
public static class ReleaseChannels
{
    public static IReadOnlyList<ReleaseChannelRow> Rows { get; } =
    [
        new("win-x64", OSPlatform.Windows, Architecture.X64, "stable", "win-x64-preview"),
        new("linux-x64", OSPlatform.Linux, Architecture.X64, "linux-x64-stable", "linux-x64-preview"),
        new("osx-arm64", OSPlatform.OSX, Architecture.Arm64, "osx-arm64-stable", "osx-arm64-preview"),
        new("osx-x64", OSPlatform.OSX, Architecture.X64, "osx-x64-stable", "osx-x64-preview"),
    ];

    public static string? For(OSPlatform os, Architecture processArchitecture, AppUpdateChannel track) =>
        Rows.FirstOrDefault(row => row.System == os && row.ProcessArchitecture == processArchitecture)?.ChannelFor(track);

    public static string? ForThisProcess(AppUpdateChannel track) =>
        RunningSystem() is OSPlatform os ? For(os, RuntimeInformation.ProcessArchitecture, track) : null;

    // The track of a copy whose person has never chosen one (release plan
    // decision 3): a Preview or release-candidate build (a version with a
    // prerelease label, 1.1.0-preview.2 or 1.1.0-rc.1) asks for Preview, so
    // it is offered the next Preview; a release asks for Stable, as before.
    // A version that cannot be read gives Stable. A track once saved is the
    // person's, and this is never asked then (DiskLibrarySession's load).
    public static AppUpdateChannel DefaultTrackFor(string version) =>
        ReleaseVersions.IsPrerelease(version) ? AppUpdateChannel.Preview : AppUpdateChannel.Stable;

    // The system this process runs on, among the three a release builds
    // for; null on any other.
    internal static OSPlatform? RunningSystem()
    {
        foreach (OSPlatform os in new[] { OSPlatform.Windows, OSPlatform.Linux, OSPlatform.OSX })
        {
            if (RuntimeInformation.IsOSPlatform(os))
            {
                return os;
            }
        }

        return null;
    }
}
