using ManuscriptPipeline;
using PaperRoute.ViewModels.Board.Filing;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Board;

// Move to File Drawer and Restore to Pipeline from a card (#423, build 8;
// board design BD5 and BD6). Today's Form1.vb MoveToFileDrawer (:3788-3864)
// and RestoreToPipeline (:3867-3917): the step changes the card's live
// record in memory (FilingSteps), the library is saved at once, the status
// line says what was done with the save's warning, and the Board renders,
// so the card leaves its shelf. Move asks first, now in the card's filing
// panel (FilingPanelViewModel) in place of MoveToFileDrawerForm; Restore
// asks nothing, as today.
//
// Every write goes through LibrarySaveReport.ChangeAndSaveAsync, so it
// follows the read-only rule (LibraryWrites) and shows the save's line: a
// save the session refuses takes the step back (FilingSteps.Undo), so the
// record stays as the disk holds it, and the status line says why; a failed
// save keeps the change in memory, as today's does, with the failure line.
// No Undo is offered after a write (board design BD7, parked).
public sealed partial class BoardViewModel
{
    // Today's lines after a save that went through (Form1.vb:3854-3858,
    // 3907-3911), before the save's warning.
    public const string MovedStart = "Moved \"";
    public const string MovedEnd = "\" to the File Drawer.";
    public const string RestoredStart = "Restored \"";
    public const string RestoredEnd = "\" to the Pipeline.";

    // A Move or a Restore runs, from its step to the end of its save: Move,
    // Restore and Delete are off on every card until it has ended, so two
    // quick presses write once.
    private bool _filingRuns;

    private FilingPanelViewModel? _filing;

    // The filing panel open on the Board, or null: one at a time.
    public FilingPanelViewModel? Filing
    {
        get => _filing;
        private set => SetProperty(ref _filing, value);
    }

    // Move to File Drawer... on a Pipeline card: opens the card's filing
    // panel, closing any other first (as its Cancel would, but the keyboard
    // goes to the new panel). Nothing when the item is off; a card whose
    // record the library no longer holds says so. True when the panel is open.
    public bool OpenFilingPanel(CardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (card.Location != ManuscriptLocation.Pipeline || !CanAct(card, CardAction.MoveToFileDrawer))
        {
            return false;
        }

        if (ReferenceEquals(Filing?.Card, card))
        {
            return true;
        }

        if (LiveRecord(card) is not { } record)
        {
            Interactions?.Notice(NoLongerInLibrary);
            return false;
        }

        if (Filing is { } open)
        {
            CloseFilingPanel(open);
        }

        var panel = new FilingPanelViewModel(this, card, record.Title ?? string.Empty);
        Filing = panel;
        card.Filing = panel;
        return true;
    }

    // Closes the panel if it is the open one (its Cancel, a write, a render
    // that no longer shows its card, or another card's panel). A card view
    // that had the keyboard in the panel gives it back to the control that
    // opened the panel (CardView).
    public void CloseFilingPanel(FilingPanelViewModel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        if (!ReferenceEquals(Filing, panel))
        {
            return;
        }

        Filing = null;
        if (ReferenceEquals(panel.Card.Filing, panel))
        {
            panel.Card.Filing = null;
        }
    }

    // The panel's Move to File Drawer (Form1.vb:3813-3864): the card's live
    // record filed with the reason (trimmed by the step), then saved. True
    // when the record changed (a save that went through or failed); false
    // when nothing changed.
    public Task<bool> FileCardAsync(CardViewModel card, string? reason)
    {
        ArgumentNullException.ThrowIfNull(card);
        return WriteAsync(card, CardAction.MoveToFileDrawer, ManuscriptLocation.Pipeline, record => FilingSteps.File(record, reason, CoreClock.Now), MovedStart, MovedEnd);
    }

    // Restore to Pipeline (Form1.vb:3867-3917): no question; the card's live
    // record back on the Pipeline, then saved.
    public Task<bool> RestoreCardAsync(CardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return WriteAsync(card, CardAction.RestoreToPipeline, ManuscriptLocation.FileDrawer, record => FilingSteps.Restore(record, CoreClock.Now), RestoredStart, RestoredEnd);
    }

    // The menu's item: Move opens the panel, Restore writes at once.
    private Task OpenFilingPanelAsync(CardViewModel card)
    {
        OpenFilingPanel(card);
        return Task.CompletedTask;
    }

    private async Task<bool> WriteAsync(CardViewModel card, CardAction action, ManuscriptLocation from, Func<Manuscript, UndoToken> step, string start, string end)
    {
        // Checked again as it runs: a panel or a menu is not held by the
        // window's input gate.
        if (!CanAct(card, action))
        {
            Interactions?.Notice(WhyNot(card, action));
            return false;
        }

        if (LiveRecord(card) is not { } record)
        {
            CloseFilingPanelOf(card);
            Interactions?.Notice(NoLongerInLibrary);
            return false;
        }

        int renders = RenderCount;

        // A card shown on a shelf its record has already left (a render cut
        // off, see below) writes nothing: the Board renders, so the card goes,
        // and a record is never filed or restored twice.
        if (record.Location != from)
        {
            RenderOnceAfter(renders);
            CloseFilingPanelOf(card);
            return false;
        }

        string title = FilingSteps.ResultTitle(record);
        Action? Change()
        {
            UndoToken token = step(record);
            return () => FilingSteps.Undo(record, token);
        }

        SaveOutcome outcome;
        bool faulted = false;
        SetFilingRuns(true);
        try
        {
            outcome = await LibrarySaveReport.ChangeAndSaveAsync(_session, Interactions ?? SilentInteractions.Instance, Change, CancellationToken.None);
        }
        catch (Exception fault) when (fault is not OperationCanceledException)
        {
            faulted = true;
            throw;
        }
        finally
        {
            SetFilingRuns(false);

            // A listener of the session's events threw after the save had
            // ended (ILibrarySession.SaveAsync; board design N1): the step is
            // kept, as the save wrote it, and the report has shown the line
            // read from the session. The listener may have cut off the
            // Board's own render, so the panel closes and the Board renders
            // before the fault goes on to the app's error report: the card
            // leaves its shelf, as after any write.
            if (faulted)
            {
                CloseFilingPanelOf(card);
                RenderOnceAfter(renders);
            }
        }

        if (outcome.Kind == SaveOutcomeKind.Refused)
        {
            // Taken back: the record is as the disk holds it, the panel
            // stays open with its reason, and the line says why.
            Interactions?.Notice(LibraryWrites.WhyReadOnly(_session) is { Length: > 0 } line ? line : BusyTryAgain);
            return false;
        }

        RenderOnceAfter(renders);
        CloseFilingPanelOf(card);
        if (outcome.Kind == SaveOutcomeKind.Saved)
        {
            Interactions?.Notice(LibrarySaveReport.WithWarning(start + title + end, outcome.Warning));
        }

        return true;
    }

    // Today renders after every write (Form1.vb:3862, 3915); a session that
    // raised LibraryChanged has had the Board render already.
    private void RenderOnceAfter(int renders)
    {
        if (RenderCount == renders)
        {
            Render();
        }
    }

    private void CloseFilingPanelOf(CardViewModel card)
    {
        if (Filing is { } panel && panel.Id == card.Id && panel.Occurrence == card.Occurrence)
        {
            CloseFilingPanel(panel);
        }
    }

    private void SetFilingRuns(bool runs)
    {
        _filingRuns = runs;
        CardActionsChanged?.Invoke(this, EventArgs.Empty);
        Filing?.Refresh();
    }

    // Library work began or ended: the open panel's Move again.
    partial void FilingWriteStateChanged() => Filing?.Refresh();

    // After each render (board design 3.3): the open panel stays with its
    // slot while the Pipeline still shows it, handed to that slot's card if
    // the render made a new one, and closes when the Pipeline no longer
    // shows it (filed, restored elsewhere, deleted, or hidden by a filter).
    partial void FilingRendered()
    {
        if (Filing is not { } panel)
        {
            return;
        }

        CardViewModel? shown = Shelves[0].Cards.FirstOrDefault(card => card.Id == panel.Id && card.Occurrence == panel.Occurrence);
        if (shown is null)
        {
            CloseFilingPanel(panel);
            return;
        }

        if (!ReferenceEquals(shown, panel.Card))
        {
            if (ReferenceEquals(panel.Card.Filing, panel))
            {
                panel.Card.Filing = null;
            }

            panel.Card = shown;
            shown.Filing = panel;
            panel.Refresh();
        }
    }

    // Where the save's line goes when the Board has no shell yet: nowhere.
    private sealed class SilentInteractions : IInteractions
    {
        public static readonly SilentInteractions Instance = new();

        public void Notice(string text)
        {
        }

        public void Show(StandingNotice notice)
        {
        }

        public void Withdraw(string key)
        {
        }
    }
}
