namespace PaperRoute.ViewModels.ManuscriptPage;

// One place where the manuscript page is left or its record put aside, so
// the save question must come first (build 9's design, 3.3, critique S10):
// the site, the kind of leave (its hint), the issue that owns the site, the
// commands that reach it, and the test that proves it asks. A site that is
// gone has no kind, no command and no test.
public sealed record PageGuardSite(string Site, LeaveKind? Kind, string Issue, IReadOnlyList<string> Commands, string? Test)
{
    public bool IsGone => Kind is null;
}

// Today's sites of the question (Form1.Shell.vb:498, Form1.ManuscriptPage.vb:1458,
// Form1.vb:4136, 4256, 4981 and 5054), as data the call-site check reads.
// A command is named as "Type.Member": a view model of PaperRoute.ViewModels
// by its type's name (the shell's, a page's), or the navigator
// (INavigator); the issue that builds a site writes its command's real name
// here when it builds it. Once the shell has a manuscript page, the
// check fails when a site's command exists and its test does not.
public static class PageGuardSites
{
    public static IReadOnlyList<PageGuardSite> Rows { get; } =
    [
        new("Navigation: the rail, the section shortcuts, Back and Forward", LeaveKind.Leave, "#420",
            ["INavigator.GoAsync", "INavigator.GoBackAsync", "INavigator.GoForwardAsync"], "LeavingByTheRailAsks"),
        new("Another manuscript", LeaveKind.Leave, "#424", ["INavigator.GoAsync"], "OpeningAnotherManuscriptAsks"),
        new("Closing the window", LeaveKind.Leave, "#420", ["ShellViewModel.CloseAsync"], "ClosingAsksAndCancelKeepsItOpen"),

        // == Backup and Restore (#434, build 19, IEBACKUP): name the commands where they live, as "<view model type>.<member>" ==
        new("Backup", LeaveKind.Backup, "build 19", ["ImportExportViewModel.BackupCommand"], "BackupAsksAboutUnsavedChanges"),
        new("Restore", LeaveKind.Leave, "build 19", ["ImportExportViewModel.RestoreCommand"], "RestoreAsksAboutUnsavedChanges"),

        // == The update offer (#435, build 20, UPDATENOTICE) ==
        new("The update offer", LeaveKind.Leave, "build 20", ["ShellViewModel.UpdateCommand"], "TheUpdateOfferAsksAboutUnsavedChanges"),

        // Gone: a theme changes with no restart (D15).
        new("The appearance restart", Kind: null, "#419", [], Test: null),
    ];

    // The sites that a command among those given reaches and whose test
    // does not exist.
    public static IReadOnlyList<PageGuardSite> Untested(IEnumerable<string> commands, Func<string, bool> testExists)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(testExists);
        var present = new HashSet<string>(commands, StringComparer.Ordinal);
        return [.. Rows.Where(row => !row.IsGone && row.Commands.Any(present.Contains) && (row.Test is null || !testExists(row.Test)))];
    }
}
