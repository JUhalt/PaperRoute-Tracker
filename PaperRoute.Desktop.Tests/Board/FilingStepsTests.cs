using System.Globalization;
using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.ViewModels.Board;

namespace PaperRoute.Desktop.Tests.Board;

// The Board's filing steps (build 8, BD2 of the Board design, 5.1), with no
// window and no disk. Each test names the test of today's app that asserts
// the same thing on the same input: PaperRoute.Tests\FileDrawerTests.vb,
// whose records RejectedThreeTimes (:669) and FiledByImport (:641) are built
// again here, with fixed dates where that file reads DateTime.Today. Today's
// texts are asserted word for word. The restore note's date is formatted in
// the current culture (ManuscriptLifecycleService.WithFiledClause), so the
// tests that read it run in en-US, the culture today's tests are read in, on
// every runner. A save leaving History and the filing fields alone, so a
// token still finds its event, is shown with a real save in BD5 and BD7.
[TestClass]
public sealed class FilingStepsTests : StorageCheckedTests
{
    // The clock's instant: what the stamps read (CoreClock.UtcNow).
    private static readonly DateTimeOffset Instant = new(2026, 9, 3, 14, 30, 0, TimeSpan.Zero);

    // FileDrawerTests.vb :27 and :29.
    private static readonly DateTime FiledOn = new(2026, 8, 17);
    private const string Reason = "Three rejections; revisit with a larger sample.";

    // FileDrawerTests.MoveToFileDrawerFilesWithTheReasonGivenOrWithoutOne
    // (FileDrawerTests.vb :86): OK with no reason files the record with an
    // empty reason and the note "Moved to File Drawer."; with "  Not worth
    // another round.  " typed, the reason trimmed in the field and the note.
    // The steps add what that test leaves unread in Form1.vb :3813-3850: the
    // date is the one given, the event is dated as the filing, at the current
    // stage, stamped, and it is the only event added. A reason of blanks only
    // (and none at all) is no reason (:3826, IsNullOrWhiteSpace).
    [TestMethod]
    [DataRow("", "", "Moved to File Drawer.", DisplayName = "no reason")]
    [DataRow("  Not worth another round.  ", "Not worth another round.", "Moved to File Drawer. Reason: Not worth another round.", DisplayName = "a reason, trimmed")]
    [DataRow("   ", "", "Moved to File Drawer.", DisplayName = "blanks only")]
    [DataRow(null, "", "Moved to File Drawer.", DisplayName = "none at all")]
    public void FilingSetsTodaysFieldsAndOneStampedEvent(string? typed, string expectedReason, string expectedNote)
    {
        using var clock = new FixedClock(Instant);
        Manuscript manuscript = RejectedThreeTimes(clock.Local.Date);
        HistoryEvent[] earlier = [.. manuscript.History];

        UndoToken token = FilingSteps.File(manuscript, typed, clock.Local);

        Assert.AreEqual(ManuscriptLocation.FileDrawer, manuscript.Location);
        Assert.AreEqual(clock.Local, manuscript.FileDrawerDate, "Filed at the date given.");
        Assert.AreEqual(expectedReason, manuscript.FileDrawerReason);

        Assert.HasCount(earlier.Length + 1, manuscript.History, "One event is added.");
        CollectionAssert.AreEqual(earlier, manuscript.History.Take(earlier.Length).ToArray(), "The earlier events stay, in order.");
        HistoryEvent added = manuscript.History[^1];
        Assert.AreSame(added, token.Added, "The token names the event it added.");
        Assert.AreEqual(expectedNote, added.Note);
        Assert.AreEqual(manuscript.FileDrawerDate!.Value, added.EventDate, "The event is dated as the filing.");
        Assert.AreEqual(PaperStage.Draft, added.Stage, "The event is at the current stage.");
        Assert.AreEqual(Instant.UtcDateTime, added.RecordedAtUtc, "The event is stamped as created, by the core's clock.");
        Assert.IsNull(added.LastModifiedAtUtc);
    }

    // A record filed by the step, then restored: the note keeps when and why
    // it was filed, as FileDrawerTests.RestoreKeepsWhenAndWhyAManuscriptFiled
    // ByImportWasFiled (FileDrawerTests.vb :180) asserts it for the same date
    // and reason; the move's own note stays in the history.
    [TestMethod]
    public void RestoringKeepsWhenAndWhyItWasFiledInTheNote()
    {
        using var culture = new TodaysCulture();
        using var clock = new FixedClock(Instant);
        Manuscript manuscript = RejectedThreeTimes(clock.Local.Date);
        FilingSteps.File(manuscript, "  " + Reason + "  ", FiledOn.AddHours(9.5));

        UndoToken token = FilingSteps.Restore(manuscript, clock.Local);

        Assert.AreEqual(ManuscriptLocation.Pipeline, manuscript.Location);
        Assert.IsNull(manuscript.FileDrawerDate, "Back on the Pipeline, the filed date is cleared.");
        Assert.AreEqual(string.Empty, manuscript.FileDrawerReason, "Back on the Pipeline, the reason is cleared.");

        HistoryEvent restored = manuscript.History[^1];
        Assert.AreSame(restored, token.Added);
        Assert.AreEqual("Restored from File Drawer to active Pipeline (filed Aug 17, 2026: Three rejections; revisit with a larger sample.)", restored.Note);
        Assert.AreEqual("Moved to File Drawer. Reason: " + Reason, manuscript.History[^2].Note, "The move's note stays.");
        Assert.AreEqual(clock.Local, restored.EventDate, "The restore is dated now.");
        Assert.AreEqual(PaperStage.Draft, restored.Stage);
        Assert.AreEqual(Instant.UtcDateTime, restored.RecordedAtUtc);
    }

    // FileDrawerTests.RestoreKeepsWhenAndWhyAManuscriptFiledByImportWasFiled
    // (FileDrawerTests.vb :180), on its record: filed by an import, so no
    // "Moved to File Drawer" note keeps the date and reason; the restore note
    // does. Nothing else in the record changes.
    [TestMethod]
    public void RestoringAManuscriptFiledByImportKeepsItsDate()
    {
        using var culture = new TodaysCulture();
        using var clock = new FixedClock(Instant);
        Manuscript filed = FiledByImport(Reason);
        string before = Snapshot(filed);

        FilingSteps.Restore(filed, clock.Local);

        Assert.AreEqual(ManuscriptLocation.Pipeline, filed.Location);
        Assert.IsNull(filed.FileDrawerDate, "Back on the Pipeline, the filed date is cleared.");
        Assert.AreEqual(string.Empty, filed.FileDrawerReason, "Back on the Pipeline, the reason is cleared.");

        HistoryEvent restored = filed.History[^1];
        Assert.AreEqual("Restored from File Drawer to active Pipeline (filed Aug 17, 2026: Three rejections; revisit with a larger sample.)", restored.Note);
        Assert.AreEqual(PaperStage.Draft, restored.Stage);
        Assert.IsNotNull(restored.RecordedAtUtc, "Stamped as created.");

        // The restore undone by hand, as the VB test does, the record reads as it did.
        filed.History.Remove(restored);
        filed.Location = ManuscriptLocation.FileDrawer;
        filed.FileDrawerDate = FiledOn;
        filed.FileDrawerReason = Reason;
        Assert.AreEqual(before, Snapshot(filed), "Nothing else in the manuscript changes.");
    }

    // FileDrawerTests.RestoreKeepsTheDateOfAManuscriptFiledWithoutAReason
    // (FileDrawerTests.vb :218), on its record.
    [TestMethod]
    public void RestoringAManuscriptFiledWithoutAReasonKeepsItsDate()
    {
        using var culture = new TodaysCulture();
        using var clock = new FixedClock(Instant);
        Manuscript filed = FiledByImport(string.Empty);

        FilingSteps.Restore(filed, clock.Local);

        Assert.AreEqual(ManuscriptLocation.Pipeline, filed.Location);
        Assert.AreEqual("Restored from File Drawer to active Pipeline (filed Aug 17, 2026).", filed.History[^1].Note);
    }

    // The added event is at the record's current stage (Form1.vb :3839 and
    // :3892 read manuscript.CurrentStage; the Board design, 3.1 rows 6 and 8,
    // "stage = current"). Today's records above are all in Draft, so a move
    // and a restore are taken here at stages that are neither Draft nor the
    // enum's first value.
    [TestMethod]
    [DataRow("move", PaperStage.Submitted)]
    [DataRow("restore", PaperStage.UnderReview)]
    public void TheEventIsAtTheRecordsCurrentStage(string action, PaperStage stage)
    {
        using var clock = new FixedClock(Instant);
        Manuscript manuscript = action == "move" ? RejectedThreeTimes(clock.Local.Date) : FiledByImport(Reason);
        manuscript.CurrentStage = stage;

        UndoToken token = action == "move"
            ? FilingSteps.File(manuscript, Reason, clock.Local)
            : FilingSteps.Restore(manuscript, clock.Local);

        Assert.AreEqual(stage, manuscript.CurrentStage, $"The {action} changed the stage.");
        Assert.AreEqual(stage, token.Added.Stage, $"The {action}'s event is not at the current stage.");
    }

    // Undo puts back the location, the date and the reason and removes the
    // one event the action added: every field, the history list included,
    // equals what it was before (a JSON copy of every public property, default
    // options, read-only ones included; FileDrawerTests.vb's Snapshot, :710,
    // makes the same kind of copy), and the history holds the very
    // events it held. For a move (the record of FileDrawerTests.vb :86) and a
    // restore (the record of :180, which undoes its restore by hand the same
    // way). A token is spent once used.
    [TestMethod]
    public void UndoPutsTheRecordBackExactly()
    {
        using var clock = new FixedClock(Instant);

        Manuscript moved = RejectedThreeTimes(clock.Local.Date);
        AssertUndoPutsBack(moved, () => FilingSteps.File(moved, "  " + Reason + "  ", clock.Local), "move");

        Manuscript restored = FiledByImport(Reason);
        AssertUndoPutsBack(restored, () => FilingSteps.Restore(restored, clock.Local), "restore");
    }

    // Undo removes the event the action added, by reference, not the last
    // event (the Board design, 3.4): an event added after the action leaves
    // the filing fields as they were, so the action can still be undone, and
    // that later event stays.
    [TestMethod]
    [DataRow("move")]
    [DataRow("restore")]
    public void UndoRemovesTheAddedEventNotTheLast(string action)
    {
        using var clock = new FixedClock(Instant);
        Manuscript manuscript = action == "move" ? RejectedThreeTimes(clock.Local.Date) : FiledByImport(Reason);
        HistoryEvent[] earlier = [.. manuscript.History];
        UndoToken token = action == "move"
            ? FilingSteps.File(manuscript, Reason, clock.Local)
            : FilingSteps.Restore(manuscript, clock.Local);
        var later = new HistoryEvent { Stage = manuscript.CurrentStage, EventDate = clock.Local.AddHours(1), Note = "A later note." };
        manuscript.History.Add(later);

        Assert.IsTrue(FilingSteps.CanUndo(manuscript, token), $"A later event stopped the {action}'s Undo.");
        Assert.IsTrue(FilingSteps.Undo(manuscript, token), $"The {action}'s Undo was refused.");

        CollectionAssert.AreEqual(earlier.Append(later).ToArray(), manuscript.History, $"After the {action}'s Undo: the earlier events and the later one, the very events.");
        CollectionAssert.DoesNotContain(manuscript.History, token.Added, $"After the {action}'s Undo: the added event is still there.");
    }

    // A record changed since the action is refused: CanUndo is false, Undo
    // answers false and changes nothing. Each row changes one thing the check
    // reads (the Board design, 3.4, "Checked when pressed").
    [TestMethod]
    [DataRow("restored by another way")]
    [DataRow("filed on another date")]
    [DataRow("its reason edited")]
    [DataRow("the filing event removed")]
    [DataRow("the filing event replaced by an equal copy")]
    [DataRow("another record with the same Id")]
    [DataRow("restored, then filed again")]
    public void UndoOfAChangedRecordIsRefused(string change)
    {
        using var clock = new FixedClock(Instant);
        Manuscript manuscript = change == "restored, then filed again" ? FiledByImport(Reason) : RejectedThreeTimes(clock.Local.Date);
        UndoToken token = change == "restored, then filed again"
            ? FilingSteps.Restore(manuscript, clock.Local)
            : FilingSteps.File(manuscript, Reason, clock.Local);
        Manuscript asked = manuscript;

        switch (change)
        {
            case "restored by another way":
                manuscript.Location = ManuscriptLocation.Pipeline;
                break;
            case "filed on another date":
                manuscript.FileDrawerDate = clock.Local.AddDays(1);
                break;
            case "its reason edited":
                manuscript.FileDrawerReason = "Another reason.";
                break;
            case "the filing event removed":
                manuscript.History.Remove(token.Added);
                break;
            case "the filing event replaced by an equal copy":
                manuscript.History[^1] = new HistoryEvent
                {
                    Id = token.Added.Id,
                    RecordedAtUtc = token.Added.RecordedAtUtc,
                    EventDate = token.Added.EventDate,
                    Stage = token.Added.Stage,
                    Note = token.Added.Note,
                };
                break;
            case "another record with the same Id":
                // A copy that matches the token in all but identity: the
                // clone copies each event, so its last one is put back as the
                // very event the action added, and only the record check can
                // refuse it.
                asked = ManuscriptCloneService.CloneManuscript(manuscript);
                asked.History[^1] = token.Added;
                Assert.AreEqual(token.After, FilingFields.Of(asked), "The copy's filing fields are the ones the action left.");
                Assert.AreSame(token.Added, asked.History[^1], "The copy holds the event the action added.");
                break;
            case "restored, then filed again":
                FilingSteps.File(manuscript, string.Empty, clock.Local.AddMinutes(1));
                break;
            default:
                Assert.Fail("No such change: " + change);
                break;
        }

        string record = Snapshot(manuscript);
        string askedBefore = Snapshot(asked);

        Assert.IsFalse(FilingSteps.CanUndo(asked, token), "Can still undo after: " + change);
        Assert.IsFalse(FilingSteps.Undo(asked, token), "Undo was not refused after: " + change);
        Assert.AreEqual(record, Snapshot(manuscript), "A refused Undo changed the record after: " + change);
        Assert.AreEqual(askedBefore, Snapshot(asked), "A refused Undo changed the record it was given after: " + change);
    }

    // The title a result names: ReminderService.SafeManuscriptTitle
    // (ReminderService.vb :465), as Form1.vb's lines 'Moved "X" to the File
    // Drawer.' (:3856) and 'Restored "X" to the Pipeline.' (:3909) name it;
    // no test of today's app reads an untitled record's line.
    [TestMethod]
    [DataRow("Rejected three times", "Rejected three times")]
    [DataRow("  Spaced title  ", "Spaced title")]
    [DataRow("", "(Untitled manuscript)")]
    [DataRow("   ", "(Untitled manuscript)")]
    [DataRow(null, "(Untitled manuscript)")]
    public void TheResultTitleIsTodays(string? title, string expected)
    {
        var manuscript = new Manuscript { Title = title! };

        Assert.AreEqual(expected, FilingSteps.ResultTitle(manuscript));
    }

    private static void AssertUndoPutsBack(Manuscript manuscript, Func<UndoToken> step, string action)
    {
        string before = Snapshot(manuscript);
        HistoryEvent[] history = [.. manuscript.History];
        ManuscriptLocation location = manuscript.Location;
        DateTime? date = manuscript.FileDrawerDate;
        string reason = manuscript.FileDrawerReason;

        UndoToken token = step();
        Assert.AreNotEqual(before, Snapshot(manuscript), $"The {action} changed nothing.");

        Assert.IsTrue(FilingSteps.CanUndo(manuscript, token), $"The {action} cannot be undone at once.");
        Assert.IsTrue(FilingSteps.Undo(manuscript, token), $"The {action}'s Undo was refused.");

        Assert.AreEqual(location, manuscript.Location, $"After the {action}'s Undo: the location.");
        Assert.AreEqual(date, manuscript.FileDrawerDate, $"After the {action}'s Undo: the filed date.");
        Assert.AreEqual(date?.Kind, manuscript.FileDrawerDate?.Kind, $"After the {action}'s Undo: the filed date's kind.");
        Assert.AreEqual(reason, manuscript.FileDrawerReason, $"After the {action}'s Undo: the reason.");
        CollectionAssert.AreEqual(history, manuscript.History, $"After the {action}'s Undo: the history holds the very events it held.");
        Assert.AreEqual(before, Snapshot(manuscript), $"After the {action}'s Undo: every field.");

        Assert.IsFalse(FilingSteps.CanUndo(manuscript, token), $"The {action}'s token can be used twice.");
        Assert.IsFalse(FilingSteps.Undo(manuscript, token), $"The {action}'s token was used twice.");
        Assert.AreEqual(before, Snapshot(manuscript), $"A second Undo of the {action} changed the record.");
    }

    private static string Snapshot(Manuscript manuscript) => JsonSerializer.Serialize(manuscript);

    // FileDrawerTests.vb RejectedThreeTimes (:669), with today fixed.
    private static Manuscript RejectedThreeTimes(DateTime today)
    {
        var manuscript = new Manuscript
        {
            Title = "Rejected three times",
            Location = ManuscriptLocation.Pipeline,
            CurrentStage = PaperStage.Draft,
            StageEnteredDate = today.AddDays(-150),
            TargetJournal = "A fictional journal",
        };
        for (int round = 3; round >= 1; round--)
        {
            DateTime submitted = today.AddDays(-150 * round - 60);
            var submission = new JournalSubmission { JournalName = "Journal " + round.ToString(CultureInfo.InvariantCulture), SubmittedDate = submitted };
            submission.Decisions.Add(new EditorialDecisionEvent { Decision = EditorialDecision.Rejected, DecisionDate = submitted.AddDays(60) });
            manuscript.Submissions.Add(submission);
        }

        manuscript.History.Add(new HistoryEvent { Stage = PaperStage.Draft, EventDate = manuscript.StageEnteredDate, Note = "Back to Draft after the third rejection." });
        return manuscript;
    }

    // FileDrawerTests.vb FiledByImport (:641).
    private static Manuscript FiledByImport(string reason)
    {
        var manuscript = new Manuscript
        {
            Title = "Filed by import",
            Location = ManuscriptLocation.FileDrawer,
            CurrentStage = PaperStage.Draft,
            StageEnteredDate = new DateTime(2026, 3, 2),
            TargetJournal = "A fictional journal",
            FileDrawerDate = FiledOn,
            FileDrawerReason = reason,
        };
        manuscript.History.Add(new HistoryEvent { Stage = PaperStage.Draft, EventDate = manuscript.StageEnteredDate, Note = "Imported from a spreadsheet." });
        return manuscript;
    }

    // The culture today's tests are read in, until disposed. The assembly's
    // tests run one at a time (AssemblySetup), so no other test sees it.
    private sealed class TodaysCulture : IDisposable
    {
        private readonly CultureInfo _before = CultureInfo.CurrentCulture;

        public TodaysCulture() => CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");

        public void Dispose() => CultureInfo.CurrentCulture = _before;
    }
}
