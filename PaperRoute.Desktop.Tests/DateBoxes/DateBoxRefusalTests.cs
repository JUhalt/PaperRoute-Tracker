using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.DateBoxes;

// Text in a date box that is no date is never dropped without a word (#427,
// build 12, DATEBOXES): it counts as an unsaved change, and a save or a keep
// stops with the box's message beside it, the keyboard in the box and the
// text as typed; Esc cancels; a box nobody typed in changes nothing; the
// switches, the empty box and the calendar work as before; and a system that
// writes the day before the month reads it so.
[TestClass]
public sealed class DateBoxRefusalTests : StorageCheckedTests
{
    private const string NoDate = "next Tuesday";

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-DateBoxRefusal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // Save stops, says what the box needs, and leaves the text to be put
    // right; the Deadlines page has nothing Ctrl+S saves, and keeps the text.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void CtrlSStopsOnTextThatIsNoDate(DateBoxPlace place) => Refuses(place, stage =>
    {
        stage.Window.Press(Key.S, RawInputModifiers.Control);
        stage.Settle();
        if (stage.IsOnDeadlines)
        {
            Assert.AreEqual(NoDate, stage.Field.Text, $"{place}: the text is gone.");
            Assert.IsTrue(stage.HasKeyboard, $"{place}: the keyboard left the box.");
        }
        else
        {
            AssertStopped(stage);
        }
    });

    // Enter, the editor's own key. The new manuscript's fields have none.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void EnterStopsOnTextThatIsNoDate(DateBoxPlace place) => Refuses(place, stage =>
    {
        stage.Window.Press(Key.Enter);
        stage.Settle();
        AssertStopped(stage);
    });

    // The editor's button, the keyboard leaving the box to press it.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void TheButtonStopsOnTextThatIsNoDate(DateBoxPlace place) => Refuses(place, stage =>
    {
        stage.ClickKeep();
        AssertStopped(stage);
    });

    // Leaving the page asks, and Yes stops on the box; the Deadlines page stays.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void LeavingAsksAboutTextThatIsNoDate(DateBoxPlace place) => Refuses(place, stage =>
    {
        PageKey page = stage.Shell.Navigator.Current!.Page;
        stage.Window.Press(Key.D1, RawInputModifiers.Control);
        AnswerYes(stage);
        Assert.AreEqual(page, stage.Shell.Navigator.Current!.Page, $"{place}: the page was left.");
        AssertHeld(stage);
    });

    // Closing the window the same.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void ClosingAsksAboutTextThatIsNoDate(DateBoxPlace place) => Refuses(place, stage =>
    {
        stage.Window.Window.Close();
        Dispatcher.UIThread.RunJobs();
        AnswerYes(stage);
        Assert.IsTrue(stage.Window.Window.IsVisible, $"{place}: the window closed.");
        AssertHeld(stage);
    });

    // Put right, the message goes and the date is kept.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void ARefusedDatePutRightIsKept(DateBoxPlace place)
    {
        Over(place, stage =>
        {
            stage.Type(NoDate);
            stage.ClickKeep();
            AssertStopped(stage);
            stage.Type(DateBoxStage.Written(DateBoxStage.Wanted));
            Assert.AreEqual(string.Empty, stage.Message, $"{place}: the message stays over a date.");
            stage.ClickKeep();
            stage.Finish();
        });
        AssertOnDisk(place, DateBoxStage.Wanted);
    }

    // Esc cancels the editor, whatever is typed, and nothing is left to save.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void EscCancelsATypedDate(DateBoxPlace place)
    {
        Over(place, stage =>
        {
            foreach (string text in new[] { DateBoxStage.Written(DateBoxStage.Wanted), NoDate })
            {
                stage.Type(text);
                stage.Window.Press(Key.Escape);
                stage.Settle();
                Assert.IsFalse(stage.IsEditorOpen, $"{place}: Esc left the editor open.");
                Assert.IsFalse(stage.HoldsAChange(), $"{place}: a cancelled date is an unsaved change.");
                stage.OpenAgain();
                Assert.AreEqual(DateBoxStage.Opened, stage.Held, $"{place}: the editor opened again with the cancelled date.");
                Assert.AreNotEqual(text, stage.Field.Text, $"{place}: the cancelled text came back.");
            }
        });
        AssertOnDisk(place, DateBoxStage.Opened);
    }

    // The keyboard through the box, and the same date typed again, change
    // nothing, and Save closes an untouched editor.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void AnUntouchedBoxChangesNothing(DateBoxPlace place)
    {
        Over(place, stage =>
        {
            bool before = stage.HoldsAChange();
            Assert.AreEqual(place == DateBoxPlace.NewDeadline, before, $"{place}: opening the box is a change.");
            string shown = stage.Field.Text!;
            stage.Field.Focus(NavigationMethod.Tab);
            stage.Run();
            stage.Window.Press(Key.Tab);
            Assert.AreEqual(before, stage.HoldsAChange(), $"{place}: the keyboard passing through is a change.");
            Assert.AreEqual(shown, stage.Field.Text, $"{place}: the box's text changed.");
            stage.Type(shown);
            Assert.AreEqual(before, stage.HoldsAChange(), $"{place}: the same date typed again is a change.");
            Assert.AreEqual(string.Empty, stage.Message);
            if (!stage.IsOnDeadlines && place != DateBoxPlace.NewDeadline)
            {
                stage.Window.Press(Key.S, RawInputModifiers.Control);
                stage.Settle();
                Assert.IsFalse(stage.IsEditorOpen, $"{place}: Save left an untouched editor open.");
            }
        });
    }

    // A box that must have a date is not emptied: Save stops on it.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.NewDeadline)]
    public void AnEmptiedBoxThatNeedsADateStops(DateBoxPlace place) => Refuses(
        place,
        stage =>
        {
            stage.Window.Press(Key.S, RawInputModifiers.Control);
            stage.Settle();
            AssertStopped(stage, string.Empty);
            stage.ClickKeep();
            AssertStopped(stage, string.Empty);
        },
        string.Empty);

    // The boxes that may be empty: an emptied Deadlines field has no date to
    // save, its button off as before; a version keeps the date it had.
    [TestMethod]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    [DataRow(DateBoxPlace.VersionDate)]
    public void ABoxThatMayBeEmptyIsEmptied(DateBoxPlace place)
    {
        Over(place, stage =>
        {
            stage.Type(string.Empty);
            stage.Window.Press(Key.Tab);
            Assert.IsNull(stage.Held, $"{place}: the box still holds a date.");
            Assert.AreEqual(string.Empty, stage.Field.Text ?? string.Empty, $"{place}: the box's text came back.");
            if (place == DateBoxPlace.VersionDate)
            {
                stage.ClickKeep();
                stage.Finish();
            }
            else
            {
                Assert.IsFalse(stage.Shown<Button>(place == DateBoxPlace.Reminder ? "ReminderSave" : "PostponeApply").IsEffectivelyEnabled, $"{place}: there is no date to save.");
            }
        });
        AssertOnDisk(place, DateBoxStage.Opened);
    }

    // No to the question drops the text, and the page opens with its date.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    public void NoDropsWhatWasTyped(DateBoxPlace place)
    {
        Over(place, stage =>
        {
            stage.Type(NoDate);
            stage.Window.Press(Key.D1, RawInputModifiers.Control);
            Assert.IsTrue(BoardWindow.WaitFor(() => stage.Window.Question is not null, PageWindow.Limit), $"{place}: the page did not ask.");
            stage.Window.Answer(Key.N);
            stage.Settle();
            Assert.AreNotEqual(PageKey.Manuscript, stage.Shell.Navigator.Current!.Page, $"{place}: No did not leave the page.");
        });
        if (place != DateBoxPlace.NewDeadline)
        {
            AssertOnDisk(place, DateBoxStage.Opened);
        }
    }

    // A switch turned off takes its box, and what was typed in it, out of
    // the record: Save does not stop on a box nobody sees.
    [TestMethod]
    [DataRow(DateBoxPlace.FollowUp, "FollowUpBox")]
    [DataRow(DateBoxPlace.DecisionDeadline, "DecisionDeadlineSetBox")]
    [DataRow(DateBoxPlace.SubmissionDeadline, "DeadlineSetBox")]
    public void ASwitchTurnedOffLeavesItsTextOut(DateBoxPlace place, string name)
    {
        Over(place, stage =>
        {
            stage.Type(NoDate);
            CheckBox set = stage.Shown<CheckBox>(name);
            stage.Window.Click(set);
            stage.Run();
            Assert.IsFalse(set.IsChecked, $"{place}: the switch is still on.");
            stage.ClickKeep();
            stage.Finish();
        });
        AssertOnDisk(place, null);
    }

    // A day chosen in the calendar takes the place of text that is no date,
    // the day the box already holds too.
    [TestMethod]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.Postpone)]
    public void ADayOfTheCalendarReplacesTheText(DateBoxPlace place)
    {
        Over(place, stage =>
        {
            stage.Type(NoDate);
            stage.Window.Press(Key.Down, RawInputModifiers.Control);
            Assert.IsTrue(stage.Box.IsDropDownOpen, $"{place}: the calendar did not open.");
            stage.Window.Press(Key.Enter);
            stage.Run();
            Assert.IsFalse(stage.Box.IsDropDownOpen, $"{place}: Enter on a day left the calendar open.");
            Assert.AreEqual(DateBoxStage.Opened, stage.Held);
            Assert.AreNotEqual(NoDate, stage.Field.Text, $"{place}: the text stays over the day chosen.");
            Assert.IsFalse(stage.HoldsAChange(), $"{place}: the day it had is a change.");
        });
    }

    // A recovery draft made while a person types: a date typed goes into it,
    // and text that is no date keeps nothing else out of it.
    [TestMethod]
    public void ADraftTakesWhatIsTypedSoFar()
    {
        Over(DateBoxPlace.VersionDate, stage =>
        {
            VersionsSection versions = stage.Window.Page.Sections.OfType<VersionsSection>().Single();
            versions.Editor!.Label = "Typed before the date";
            stage.Type(NoDate);
            Manuscript draft = stage.Window.Page.Copy.Working;
            versions.ApplyPending(draft, PendingUse.Draft);
            Assert.AreEqual("Typed before the date", draft.Versions.Single().Label);
            Assert.AreEqual(DateBoxStage.Opened, draft.Versions.Single().CreatedDate);
            Assert.AreEqual(NoDate, stage.Field.Text, "The draft changed what is typed.");
        });
        Over(DateBoxPlace.NewDeadline, stage =>
        {
            stage.Type(DateBoxStage.Written(DateBoxStage.Wanted));
            Manuscript draft = stage.Window.Page.Copy.Working;
            stage.Window.Page.Sections.OfType<OverviewSection>().Single().ApplyPending(draft, PendingUse.Draft);
            Assert.AreEqual(DateBoxStage.Wanted, draft.Reminders.Single().DueDate);
            Assert.IsTrue(stage.HasKeyboard, "The draft took the keyboard.");
        });
    }

    // Where the system writes the day first, so does the box: 05/03/2027 is
    // the fifth of March in British English, 05.03.2027 in German.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence, "en-GB", "05/03/2027")]
    [DataRow(DateBoxPlace.VersionDate, "de-DE", "05.03.2027")]
    [DataRow(DateBoxPlace.NewDeadline, "en-GB", "05/03/2027")]
    [DataRow(DateBoxPlace.Reminder, "de-DE", "05.03.2027")]
    [DataRow(DateBoxPlace.Postpone, "en-GB", "05/03/2027")]
    public void TheDayComesFirstWhereTheSystemWritesItSo(DateBoxPlace place, string culture, string typed)
    {
        Over(
            place,
            stage =>
            {
                stage.Type(typed);
                stage.Window.Press(Key.S, RawInputModifiers.Control);
                stage.Settle();
                stage.Finish();
            },
            culture);
        AssertOnDisk(place, DateBoxStage.Wanted);
    }

    // Another section and back: the text is still in the box, a date or not,
    // and Save from the other section comes back to a box that needs one.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    public void AnotherSectionKeepsWhatIsTyped(DateBoxPlace place) => Refuses(place, stage =>
    {
        foreach (string text in new[] { DateBoxStage.Written(DateBoxStage.Wanted), NoDate })
        {
            foreach (bool byClick in new[] { true, false })
            {
                stage.Type(text);
                stage.ShowAnotherSection(byClick);
                Assert.IsTrue(stage.HoldsAChange(), $"{place}: '{text}' is no unsaved change once another section shows (by a click: {byClick}).");
                stage.ShowBoxSection();
                Assert.IsTrue(stage.IsEditorOpen, $"{place}: the editor closed.");
                Assert.AreEqual(text, stage.Field.Text, $"{place}: the text is gone after another section (by a click: {byClick}).");
            }
        }

        stage.ShowAnotherSection(byClick: false);
        stage.Window.Press(Key.S, RawInputModifiers.Control);
        stage.Settle();
        AssertStopped(stage);
    });

    // Cancel to the question stays, with everything as it was typed.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    public void CancelKeepsWhatIsTyped(DateBoxPlace place) => Refuses(place, stage =>
    {
        foreach (string text in new[] { DateBoxStage.Written(DateBoxStage.Wanted), NoDate })
        {
            stage.Type(text);
            stage.Window.Press(Key.D1, RawInputModifiers.Control);
            Assert.IsTrue(BoardWindow.WaitFor(() => stage.Window.Question is not null, PageWindow.Limit), $"{place}: the page did not ask.");
            stage.Window.Answer(Key.Escape);
            stage.Settle();
            Assert.AreEqual(PageKey.Manuscript, stage.Shell.Navigator.Current!.Page, $"{place}: Cancel left the page.");
            Assert.IsTrue(stage.IsEditorOpen, $"{place}: Cancel closed the editor.");
            Assert.AreEqual(text, stage.Field.Text, $"{place}: Cancel dropped the text.");
            Assert.IsTrue(stage.HoldsAChange(), $"{place}: the text is no unsaved change after Cancel.");
        }
    });

    // The wheel over a date box moves the page, and no date: not one nobody
    // touched, and nothing typed.
    [TestMethod]
    [DataRow(DateBoxPlace.Correspondence)]
    [DataRow(DateBoxPlace.DecisionDate)]
    [DataRow(DateBoxPlace.DecisionDeadline)]
    [DataRow(DateBoxPlace.OverviewDecisionDeadline)]
    [DataRow(DateBoxPlace.SubmissionDeadline)]
    [DataRow(DateBoxPlace.Submitted)]
    [DataRow(DateBoxPlace.FollowUp)]
    [DataRow(DateBoxPlace.VersionDate)]
    [DataRow(DateBoxPlace.NewDeadline)]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void TheWheelChangesNoDate(DateBoxPlace place)
    {
        Over(place, stage =>
        {
            bool before = stage.HoldsAChange();
            DateTime? held = stage.Held;
            stage.TurnTheWheel();
            Assert.AreEqual(held, stage.Held, $"{place}: the wheel changed the date.");
            Assert.AreEqual(before, stage.HoldsAChange(), $"{place}: the wheel is a change.");
            foreach (string text in new[] { DateBoxStage.Written(DateBoxStage.Wanted), NoDate })
            {
                stage.Type(text);
                stage.TurnTheWheel();
                Assert.AreEqual(text, stage.Field.Text, $"{place}: the wheel wrote over the text.");
            }
        });
        AssertOnDisk(place, place == DateBoxPlace.NewDeadline ? null : DateBoxStage.Opened);
    }

    // The filter hides the row a date is typed in: the editor is kept unseen
    // with its text, the page is still held, and the row shows it again.
    [TestMethod]
    [DataRow(DateBoxPlace.Reminder)]
    [DataRow(DateBoxPlace.Postpone)]
    public void AHiddenRowKeepsWhatIsTyped(DateBoxPlace place) => Refuses(place, stage =>
    {
        foreach (string text in new[] { DateBoxStage.Written(DateBoxStage.Wanted), NoDate })
        {
            stage.Type(text);
            stage.Deadlines.FilterText = "zzqx";
            stage.Run();
            Assert.IsFalse(stage.IsEditorOpen, $"{place}: the filter did not hide the row.");
            Assert.IsTrue(stage.HoldsAChange(), $"{place}: '{text}' was dropped with its row, with no question.");
            stage.Deadlines.FilterText = string.Empty;
            stage.Run();
            Assert.IsTrue(stage.IsEditorOpen, $"{place}: the editor did not come back with its row.");
            Assert.AreEqual(text, stage.Field.Text, $"{place}: the text is gone.");
        }
    });

    // The notice's Save, the row still hidden, saves the date typed there.
    [TestMethod]
    public void AHiddenPostponeIsSavedFromTheNotice()
    {
        Over(DateBoxPlace.Postpone, stage =>
        {
            DeadlinePostponeViewModel choices = stage.Deadlines.Rows.Single(row => row.IsPostponing).Postpone!;
            stage.Type(DateBoxStage.Written(DateBoxStage.Wanted));
            stage.Deadlines.FilterText = "zzqx";
            stage.Run();
            Assert.IsTrue(stage.HoldsAChange());
            choices.ApplyCommand.Execute(null);
            stage.Settle();
            Assert.IsFalse(stage.HoldsAChange(), "The saved date still holds the page.");
        });
        AssertOnDisk(DateBoxPlace.Postpone, DateBoxStage.Wanted);
    }

    // The reminder marked done while a date is typed for it: there is nothing
    // left to postpone, so nothing holds the page.
    [TestMethod]
    public void APostponeOfWhatIsDoneHoldsNothing()
    {
        Over(DateBoxPlace.Postpone, stage =>
        {
            stage.Type(DateBoxStage.Written(DateBoxStage.Wanted));
            Assert.IsTrue(stage.HoldsAChange());
            DeadlineRowViewModel row = stage.Deadlines.Rows.Single(candidate => candidate.IsPostponing);
            row.Action(DeadlineActionKind.Done).RunCommand.Execute(null);
            stage.Settle();
            Assert.IsFalse(stage.IsEditorOpen, "The choices stay open on a row that is gone.");
            Assert.IsFalse(stage.HoldsAChange(), "A date for a reminder already done holds the page.");
        });
        AssertOnDisk(DateBoxPlace.Postpone, DateBoxStage.Opened);
    }

    // The page stopped on the box: its message, the keyboard and the text.
    private static void AssertStopped(DateBoxStage stage, string text = NoDate)
    {
        AssertHeld(stage, text);
        if (stage.IsOnDeadlines)
        {
            StringAssert.StartsWith(stage.Message, "Enter a date, such as ", $"{stage.Place}: no message.");
        }
    }

    private static void AssertHeld(DateBoxStage stage, string text = NoDate)
    {
        Assert.IsTrue(stage.IsEditorOpen, $"{stage.Place}: the editor closed.");
        Assert.AreEqual(text, stage.Field.Text ?? string.Empty, $"{stage.Place}: the text is gone.");
        Assert.IsTrue(stage.HoldsAChange(), $"{stage.Place}: the text is no unsaved change.");
        stage.Run();
        if (!stage.IsOnDeadlines)
        {
            StringAssert.StartsWith(stage.Message, "Please enter a date, such as ", $"{stage.Place}: no message.");
            Assert.IsTrue(stage.HasKeyboard, $"{stage.Place}: the keyboard is not in the box, but in {stage.Window.FocusedId}.");
        }
    }

    private static void AnswerYes(DateBoxStage stage)
    {
        if (stage.IsOnDeadlines)
        {
            return;
        }

        Assert.IsTrue(BoardWindow.WaitFor(() => stage.Window.Question is not null, PageWindow.Limit), $"{stage.Place}: the page did not ask.");
        stage.Window.Answer(Key.Y);
        stage.Settle();
    }

    // Types text that is no date and does the thing: the library keeps its date.
    private void Refuses(DateBoxPlace place, Action<DateBoxStage> gesture, string text = NoDate)
    {
        Over(place, stage =>
        {
            stage.Type(text);
            gesture(stage);
        });
        AssertOnDisk(place, place == DateBoxPlace.NewDeadline ? null : DateBoxStage.Opened);
    }

    private void Over(DateBoxPlace place, Action<DateBoxStage> body, string? culture = null)
    {
        using DiskLibrarySession session = Open(write: true);
        DateBoxStage.Prepare(session);
        Assert.AreEqual(SaveOutcomeKind.Saved, session.SaveAsync(CancellationToken.None).GetAwaiter().GetResult().Kind, "The prepared library was not saved.");
        Headless.Run(() =>
        {
            CultureInfo before = CultureInfo.CurrentCulture;
            try
            {
                if (culture is not null)
                {
                    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                }

                using DateBoxStage stage = DateBoxStage.Open(session, place);
                body(stage);
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        });
    }

    private void AssertOnDisk(DateBoxPlace place, DateTime? date)
    {
        using DiskLibrarySession again = Open(write: false);
        Assert.AreEqual(date?.ToString("d", CultureInfo.InvariantCulture), DateBoxStage.Read(again.Manuscripts, place)?.ToString("d", CultureInfo.InvariantCulture), $"{place}: the date on the disk.");
    }

    private DiskLibrarySession Open(bool write)
    {
        if (write)
        {
            LargeLibraryFixture.WriteExample(_root);
        }

        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }
}
