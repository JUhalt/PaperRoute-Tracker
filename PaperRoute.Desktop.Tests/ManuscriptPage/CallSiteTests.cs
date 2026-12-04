using System.Reflection;
using System.Windows.Input;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Build 9's F1b (the design's test F-30, critique S10): every place the
// save question must be asked is a row of PageGuardSites, and a site the
// shell has must have the test that proves it asks. The shell does not list
// its commands yet, so the check reads the commands its view model and its
// navigator declare. A site needs its test once the shell has a manuscript
// page, whatever its shape (the frame itself or a page that holds it):
// before that (until V1a) no command of the shell can leave unsaved work on
// the page, because the page is not there.
[TestClass]
public sealed class CallSiteTests : StorageCheckedTests
{
    private static readonly string[] ReadTypes = [nameof(ShellViewModel), nameof(INavigator)];

    // F-30
    [TestMethod]
    public void EveryGuardedSiteTheShellHasHasItsTest()
    {
        foreach (PageGuardSite row in PageGuardSites.Rows)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(row.Site), "A call site has no name.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(row.Issue), $"{row.Site} names no owning issue.");
            if (row.IsGone)
            {
                Assert.IsEmpty(row.Commands, $"{row.Site} is gone but names a command.");
                Assert.IsNull(row.Test, $"{row.Site} is gone but names a test.");
                continue;
            }

            Assert.IsNotEmpty(row.Commands, $"{row.Site} names no command, so the check could never find it.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(row.Test), $"{row.Site} names no test.");
            foreach (string command in row.Commands)
            {
                Assert.Contains(command.Split('.')[0], ReadTypes,
                    $"{row.Site} names {command}, which is not on a type the check reads ({string.Join(", ", ReadTypes)}).");
            }
        }

        if (!TheShellHasAManuscriptPage())
        {
            return;
        }

        HashSet<string> tests = TestMethodNames();
        IReadOnlyList<PageGuardSite> untested = PageGuardSites.Untested(ShellCommands(), tests.Contains);
        Assert.IsEmpty(untested, "The shell reaches these sites of the save question, and the test that proves each asks does not exist:" +
            Environment.NewLine + string.Join(Environment.NewLine, untested.Select(row => $"{row.Site} ({row.Issue}): {row.Test}")));
    }

    // The check's tooth: a site's command that appears without its test is
    // found, and a site whose command is absent (Backup before build 19) or
    // that is gone is not.
    [TestMethod]
    public void TheCheckFindsACommandWithoutItsTest()
    {
        IReadOnlyList<PageGuardSite> found = PageGuardSites.Untested(["INavigator.GoBackAsync", "ShellViewModel.BackupCommand"], _ => false);
        CollectionAssert.AreEqual(
            new[] { "Navigation: the rail, the section shortcuts, Back and Forward", "Backup" },
            found.Select(row => row.Site).ToArray());

        Assert.IsEmpty(PageGuardSites.Untested(["INavigator.GoBackAsync", "ShellViewModel.BackupCommand"], _ => true), "A site with its test was found.");
        Assert.IsEmpty(PageGuardSites.Untested([], _ => false), "A site the shell does not have yet was found.");
        Assert.IsTrue(PageGuardSites.Rows.Single(row => row.Site == "The appearance restart").IsGone);

        HashSet<string> tests = TestMethodNames();
        Assert.Contains("OpeningAnotherManuscriptAsks", tests, "The reader of test names is broken.");
        Assert.Contains("INavigator.GoAsync", ShellCommands(), "The reader of the shell's commands is broken.");
    }

    // The gate's tooth: it stays shut on today's stand-ins (the page being
    // built, and since B10 the manuscript page's own) and opens on any
    // other manuscript page, the frame itself or a page that holds it and is
    // not the guard (as LeaveQuestionTests' stand-in does), so a V1a page of
    // either shape makes the check read real commands.
    [TestMethod]
    public void TheGateOpensOnAnyRealManuscriptPage()
    {
        Assert.IsFalse(IsAManuscriptPage(new PageBeingBuiltViewModel("Manuscript", "#424")), "The gate opened on the page being built.");
        Assert.IsFalse(IsAManuscriptPage(new ManuscriptStandInViewModel(new MemorySession([], Papers.Today), "#424")), "The gate opened on the manuscript page's stand-in.");
        Assert.IsTrue(IsAManuscriptPage(new FakePage(PageKey.Manuscript)), "The gate stays shut on a manuscript page that is not itself the guard.");
    }

    // The catalog's manuscript page, as the shell would make it, is a page
    // and no longer the stand-in for a page being built.
    private static bool TheShellHasAManuscriptPage()
    {
        var navigator = new Navigator(PageCatalog.Standard, new MemorySession([], Papers.Today), new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        return IsAManuscriptPage(PageCatalog.Standard.Find(PageKey.Manuscript).Make(navigator.Services));
    }

    private static bool IsAManuscriptPage(IPage page) => page is not (PageBeingBuiltViewModel or ManuscriptStandInViewModel);

    // The commands the shell declares: its view model's commands and public
    // methods, and its navigator's methods, as "Type.Member".
    private static string[] ShellCommands()
    {
        IEnumerable<string> viewModel = typeof(ShellViewModel)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(member => member switch
            {
                PropertyInfo property => typeof(ICommand).IsAssignableFrom(property.PropertyType),
                MethodInfo method => !method.IsSpecialName,
                _ => false,
            })
            .Select(member => $"{nameof(ShellViewModel)}.{member.Name}");
        IEnumerable<string> navigator = typeof(INavigator).GetMethods()
            .Where(method => !method.IsSpecialName)
            .Select(method => $"{nameof(INavigator)}.{method.Name}");
        return [.. viewModel.Concat(navigator)];
    }

    private static HashSet<string> TestMethodNames() =>
        [.. typeof(CallSiteTests).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(method => method.IsDefined(typeof(TestMethodAttribute), inherit: true))
            .Select(method => method.Name)];
}
