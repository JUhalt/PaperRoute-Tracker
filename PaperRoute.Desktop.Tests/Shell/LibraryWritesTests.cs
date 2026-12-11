using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The read-only rule in one place (LibraryWrites, seam S8): whether a
// library may be written to, now, and the line a control that writes shows
// when it may not; the shell's standing line reads the same rule.
[TestClass]
public sealed class LibraryWritesTests
{
    [TestMethod]
    public void APersonsOwnLibraryThatCannotBeSavedSaysTheStandingLine()
    {
        var session = new MemorySession([], Papers.Today) { Kind = LibraryKind.Own };

        Assert.IsFalse(LibraryWrites.MayWrite(session));
        Assert.IsFalse(LibraryWrites.MayWriteNow(session));
        Assert.AreEqual(LibraryWrites.LookOnlyLine, LibraryWrites.WhyReadOnly(session));
        Assert.AreEqual(LibraryWrites.LookOnlyLine, LibraryWrites.WhyNotNow(session), "Read-only is said before busy.");
        Assert.IsTrue(LibraryWrites.ShowsStandingLine(session));
    }

    [TestMethod]
    public void AnotherReadOnlyLibrarySaysTheReadOnlyLineAndNoStandingLine()
    {
        var session = new MemorySession([], Papers.Today) { Kind = LibraryKind.Snapshot };

        Assert.AreEqual(LibraryWrites.ReadOnlyLine, LibraryWrites.WhyReadOnly(session));
        Assert.IsFalse(LibraryWrites.ShowsStandingLine(session), "A snapshot has its banner.");
    }

    [TestMethod]
    public void AWritableLibraryMayBeWrittenUnlessLibraryWorkRuns()
    {
        var session = new MemorySession([], Papers.Today) { IsReadOnly = false };
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());

        Assert.IsTrue(LibraryWrites.MayWriteNow(session));
        Assert.IsTrue(LibraryWrites.MayWriteNow(navigator.Services));
        Assert.AreEqual(string.Empty, LibraryWrites.WhyNotNow(navigator.Services));
        Assert.IsFalse(LibraryWrites.ShowsStandingLine(session));

        session.IsWorking = true;
        Assert.IsTrue(LibraryWrites.MayWrite(session), "Busy is not read-only.");
        Assert.IsFalse(LibraryWrites.MayWriteNow(session));
        Assert.IsFalse(LibraryWrites.MayWriteNow(navigator.Services));
        Assert.AreEqual(LibrarySaveReport.SavingText, LibraryWrites.WhyNotNow(session));
        Assert.AreEqual(LibrarySaveReport.SavingText, LibraryWrites.WhyNotNow(navigator.Services));
    }

    [TestMethod]
    public void TheShellsStandingLineIsTheRulesLine()
    {
        var own = new MemorySession([], Papers.Today) { Kind = LibraryKind.Own };
        var example = new MemorySession([], Papers.Today);

        (string[] overOwn, string[] overExample) = Headless.Run(() =>
            (Texts(App.CreateShell(own)), Texts(App.CreateShell(example))));

        CollectionAssert.AreEqual(new[] { LibraryWrites.LookOnlyLine }, overOwn, "The shell shows the rule's line over an own library that cannot be saved.");
        Assert.IsEmpty(overExample, "The example shows no standing line.");
    }

    private static string[] Texts(ShellViewModel shell) =>
        [.. shell.NoticeStrip.StandingNotices.Where(notice => notice.Key == ShellViewModel.LookOnlyNoticeKey).Select(notice => notice.Text)];
}
