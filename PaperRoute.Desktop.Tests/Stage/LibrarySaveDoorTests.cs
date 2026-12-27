using System.Text.Json;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// The door of a stage that changes the library and saves it at once (build
// 7's design, ST6): one save, every record back in the same objects when it
// fails, refused where the library may not be saved.
[TestClass]
public sealed class LibrarySaveDoorTests
{
    private const string Nothing = "Nothing to change.";

    private static LibrarySaveDoor Door(MemorySession session, out DialogLog log)
    {
        log = new DialogLog(new ScriptedDialogs());
        return new LibrarySaveDoor(session, log);
    }

    private static MemorySession Two(SaveOutcome answer)
    {
        Manuscript first = Papers.Paper("First");
        first.PublicationMatches.Add(new PublicationMatch { Doi = "10.1000/match", Title = "A match" });
        return new MemorySession([first, Papers.Paper("Second")], Papers.Today) { SaveAnswer = answer }.Writable();
    }

    private static bool Retitle(Manuscript record)
    {
        record.Title += " (changed)";
        record.Metadata.Volume = "12";
        foreach (PublicationMatch match in record.PublicationMatches)
        {
            match.Status = PublicationMatchStatus.Ignored;
            match.ReviewedAtUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        record.PublicationMatches.Add(new PublicationMatch { Doi = "10.1000/later" });
        return true;
    }

    [TestMethod]
    public async Task ManyRecordsAreOneSave()
    {
        MemorySession session = Two(SaveOutcome.Saved(null));
        StageOutcome outcome = await Door(session, out _).ApplyAsync(session.Library.Select(record => record.Id), Retitle, () => "Changed two.", Nothing);
        Assert.IsTrue(outcome.Succeeded);
        Assert.AreEqual("Changed two.", outcome.Message);
        Assert.AreEqual(1, session.SavesAsked);
        Assert.IsTrue(session.Library.All(record => record.Title.EndsWith(" (changed)", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task AFailedLibrarySavePutsTheRecordsBackInTheSameObjects()
    {
        foreach (SaveOutcome answer in new[] { SaveOutcome.Failed("The disk is full."), SaveOutcome.Refused })
        {
            MemorySession session = Two(answer);
            Manuscript[] same = [.. session.Library];
            string before = JsonSerializer.Serialize(session.Library);
            StageOutcome outcome = await Door(session, out _).ApplyAsync(session.Library.Select(record => record.Id), Retitle, () => "Changed two.", Nothing);

            Assert.IsFalse(outcome.Succeeded, $"{answer.Kind} was told as done.");
            Assert.Contains(LibrarySaveDoor.NothingWasChanged, outcome.Message);
            Assert.AreEqual(before, JsonSerializer.Serialize(session.Library), $"{answer.Kind}: a record is not as it was.");
            Assert.IsTrue(session.Library.Zip(same).All(pair => ReferenceEquals(pair.First, pair.Second)), "The library holds other objects.");
        }
    }

    // A page's save leaves some properties to the library
    // (ManuscriptCommit.LeftOut); the door's roll-back leaves none.
    [TestMethod]
    public void TheDoorPutsBackEveryPropertyCopyIntoLeavesOut()
    {
        CollectionAssert.AreEqual(new[] { nameof(Manuscript.PublicationMatches) }, PaperRoute.ViewModels.ManuscriptPage.ManuscriptCommit.LeftOut.Keys.ToArray(),
            "A page's save leaves out another property: LibrarySaveDoor.Restore must put it back, too.");
    }

    [TestMethod]
    public async Task ALibraryApplyIsRefusedWhileLibraryWorkRuns()
    {
        MemorySession session = Two(SaveOutcome.Saved(null));
        LibrarySaveDoor door = Door(session, out _);
        int changes = 0;
        bool Change(Manuscript record)
        {
            changes++;
            return true;
        }

        session.SetWorking(true);
        StageOutcome busy = await door.ApplyAsync([session.Library[0].Id], Change, () => "Done.", Nothing);
        session.SetWorking(false);
        session.IsReadOnly = true;
        StageOutcome readOnly = await door.ApplyAsync([session.Library[0].Id], Change, () => "Done.", Nothing);

        foreach (StageOutcome outcome in new[] { busy, readOnly })
        {
            Assert.IsFalse(outcome.Succeeded);
            Assert.IsFalse(string.IsNullOrWhiteSpace(outcome.Message), "A refusal gives no reason.");
        }

        Assert.AreEqual(0, changes, "A record was changed that could not be saved.");
        Assert.AreEqual(0, session.SavesAsked);
    }

    [TestMethod]
    public async Task ARecordTheLibraryNoLongerHoldsIsSkipped()
    {
        MemorySession session = Two(SaveOutcome.Saved(null));
        Guid gone = session.Library[1].Id;
        session.Library.RemoveAt(1);
        LibrarySaveDoor door = Door(session, out _);
        Assert.IsTrue((await door.ApplyAsync([gone, session.Library[0].Id], Retitle, () => "Done.", Nothing)).Succeeded);
        Assert.AreEqual(1, session.SavesAsked);

        StageOutcome none = await door.ApplyAsync([gone], Retitle, () => "Done.", Nothing);
        Assert.IsFalse(none.Succeeded);
        Assert.AreEqual(Nothing, none.Message);
        Assert.AreEqual(1, session.SavesAsked, "Nothing changed, and the library was saved.");
    }
}
