using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The read-only rule in one place (LibraryWrites, seam S8): whether a
// library may be written to, now, and the line a control that writes shows
// when it may not. A person's own library saves since 1.1.0-preview.1, so
// no line and no standing notice stands over it; a library that cannot be
// saved, a snapshot, says the read-only line.
[TestClass]
public sealed class LibraryWritesTests
{
    [TestMethod]
    public void APersonsOwnLibraryThatSavesIsWrittenToWithNoLine()
    {
        var session = new MemorySession([], Papers.Today) { Kind = LibraryKind.Own, IsReadOnly = false };

        Assert.IsTrue(LibraryWrites.MayWrite(session));
        Assert.IsTrue(LibraryWrites.MayWriteNow(session));
        Assert.AreEqual(string.Empty, LibraryWrites.WhyReadOnly(session));
        Assert.AreEqual(string.Empty, LibraryWrites.WhyNotNow(session));
    }

    [TestMethod]
    public void AReadOnlyLibrarySaysTheReadOnlyLine()
    {
        foreach (LibraryKind kind in new[] { LibraryKind.Snapshot, LibraryKind.Own })
        {
            var session = new MemorySession([], Papers.Today) { Kind = kind };

            Assert.IsFalse(LibraryWrites.MayWrite(session), kind.ToString());
            Assert.IsFalse(LibraryWrites.MayWriteNow(session), kind.ToString());
            Assert.AreEqual(LibraryWrites.ReadOnlyLine, LibraryWrites.WhyReadOnly(session), kind.ToString());
            Assert.AreEqual(LibraryWrites.ReadOnlyLine, LibraryWrites.WhyNotNow(session), "Read-only is said before busy.");
        }
    }

    [TestMethod]
    public void AWritableLibraryMayBeWrittenUnlessLibraryWorkRuns()
    {
        var session = new MemorySession([], Papers.Today) { IsReadOnly = false };
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());

        Assert.IsTrue(LibraryWrites.MayWriteNow(session));
        Assert.IsTrue(LibraryWrites.MayWriteNow(navigator.Services));
        Assert.AreEqual(string.Empty, LibraryWrites.WhyNotNow(navigator.Services));

        session.IsWorking = true;
        Assert.IsTrue(LibraryWrites.MayWrite(session), "Busy is not read-only.");
        Assert.IsFalse(LibraryWrites.MayWriteNow(session));
        Assert.IsFalse(LibraryWrites.MayWriteNow(navigator.Services));
        Assert.AreEqual(LibrarySaveReport.SavingText, LibraryWrites.WhyNotNow(session));
        Assert.AreEqual(LibrarySaveReport.SavingText, LibraryWrites.WhyNotNow(navigator.Services));
    }

    // The shell once showed a look-only line over a person's own library;
    // since the Preview the shell shows none there, as over the example.
    [TestMethod]
    public void TheShellShowsNoStandingLineOverAPersonsOwnLibrary()
    {
        var own = new MemorySession([], Papers.Today) { Kind = LibraryKind.Own, IsReadOnly = false };
        var example = new MemorySession([], Papers.Today);

        (string[] overOwn, string[] overExample) = Headless.Run(() =>
            (Texts(App.CreateShell(own)), Texts(App.CreateShell(example))));

        Assert.IsEmpty(overOwn, "The shell shows a standing line over a person's own library.");
        Assert.IsEmpty(overExample, "The example shows a standing line.");
    }

    private static string[] Texts(ShellViewModel shell) =>
        [.. shell.NoticeStrip.StandingNotices.Select(notice => notice.Text)];
}
