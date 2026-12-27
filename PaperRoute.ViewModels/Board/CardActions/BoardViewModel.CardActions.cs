using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Board;

// The card menus' actions (#423, build 8; board design BD1, BD9a, BD9b): what
// each item of a card's menu can do now, why it cannot, and the action
// itself. Open and View Route run the card's own commands, as the title and
// the route link do. Delete... asks the typed-word window
// (IWindowDialogs.ConfirmDeleteManuscriptAsync) and removes the card's own
// record through the session (DeleteManuscriptRecordAsync), which writes the
// library first and drops the record from memory only after the write.
// Move to File Drawer... opens the card's filing panel and Restore to
// Pipeline writes at once (BD5 and BD6, Filing/BoardViewModel.Filing.cs).
//
// Every write follows the read-only rule (LibraryWrites): off, and saying
// why, on a library that cannot be saved and while library work runs, a
// page save among it; checked again when the action runs, since a menu is a
// popup the window's input gate does not hold.
public sealed partial class BoardViewModel
{
    // Today's line after a delete that saved (Form1.vb:3770-3775), before the
    // save's warning: Deleted "<title>".
    public const string DeletedStart = "Deleted \"";

    // A card whose record, and any record with its Id, the library no longer
    // holds (board design 3.1 row 3).
    public const string NoLongerInLibrary = "This manuscript is no longer in the library.";

    // A write the session refused although the rule allowed it (a load ran):
    // nothing changed (board design 2.4, OWN; today a save is never refused).
    public const string BusyTryAgain = "PaperRoute is busy with your library. Nothing was changed; try again in a moment.";

    // A delete runs: Delete... is off on every card until it has ended.
    private bool _deleting;

    // What the card menus' items can do may have changed: library work began
    // or ended, or a delete began or ended. An open menu reads its items again.
    public event EventHandler? CardActionsChanged;

    // An item of this card's menu can act now.
    public bool CanAct(CardViewModel card, CardAction action) => WhyNot(card, action).Length == 0;

    // Why an item of this card's menu cannot act now; empty when it can. Open
    // and View Route write nothing, so a read-only library leaves them on;
    // while library work runs the navigator refuses every move, so they are
    // off then with the busy line. A writing item is off with the read-only
    // rule's line (WhyNotNow), and with the busy line while a delete, a move
    // or a restore of the Board's runs.
    public string WhyNot(CardViewModel card, CardAction action)
    {
        ArgumentNullException.ThrowIfNull(card);
        string rule = _deleting || _filingRuns ? LibrarySaveReport.SavingText : LibraryWrites.WhyNotNow(_session);
        return action switch
        {
            CardAction.Open or CardAction.ViewRoute => _session.IsWorking ? LibrarySaveReport.SavingText : string.Empty,
            _ => rule,
        };
    }

    // Runs an item of a card's menu: nothing when it cannot act now.
    public Task ActAsync(CardViewModel card, CardAction action)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (!CanAct(card, action))
        {
            return Task.CompletedTask;
        }

        return action switch
        {
            CardAction.Open => OpenCardCommand.ExecuteAsync(card),
            CardAction.ViewRoute => ViewRouteCommand.ExecuteAsync(card),
            CardAction.Delete => DeleteCardAsync(card),
            CardAction.MoveToFileDrawer => OpenFilingPanelAsync(card),
            CardAction.RestoreToPipeline => RestoreCardAsync(card),
            _ => Task.CompletedTask,
        };
    }

    // Delete... (Form1.vb DeleteManuscript, :3748-3781): the typed-word
    // window for the card's record; on its yes, that record alone is removed
    // and the library saved, and the status line says 'Deleted "<title>".'
    // with the save's warning. A failed write keeps the record and the card,
    // and says why; Cancel, Esc and no window change nothing. True when the
    // record was deleted.
    public async Task<bool> DeleteCardAsync(CardViewModel card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (!CanAct(card, CardAction.Delete))
        {
            return false;
        }

        Manuscript? record = LiveRecord(card);
        if (record is null)
        {
            Interactions?.Notice(NoLongerInLibrary);
            return false;
        }

        IWindowDialogs dialogs = Interactions?.Dialogs ?? NoWindowDialogs.Instance;
        if (!await dialogs.ConfirmDeleteManuscriptAsync(record.Title ?? string.Empty))
        {
            return false;
        }

        // Again after the window: the library may have become busy meanwhile.
        if (!CanAct(card, CardAction.Delete))
        {
            Interactions?.Notice(WhyNot(card, CardAction.Delete));
            return false;
        }

        string title = FilingSteps.ResultTitle(record);
        ManuscriptSaveResult result;
        SetDeleting(true);
        try
        {
            result = await _session.DeleteManuscriptRecordAsync(record, CancellationToken.None);
        }
        finally
        {
            SetDeleting(false);
        }

        switch (result.Outcome)
        {
            case ManuscriptSaveOutcome.Saved:
                Interactions?.Notice(LibrarySaveReport.WithWarning(DeletedStart + title + "\".", result.Warning));
                return true;
            case ManuscriptSaveOutcome.Failed:
                Interactions?.Notice(LibrarySaveReport.CouldNotSave(result.Message));
                return false;
            default:
                Interactions?.Notice(_session.IsWorking || _session.Manuscripts.Any(item => ReferenceEquals(item, record)) ? BusyTryAgain : NoLongerInLibrary);
                return false;
        }
    }

    // Library work began or ended (the session's StateChanged).
    partial void CardActionsWriteStateChanged() => CardActionsChanged?.Invoke(this, EventArgs.Empty);

    // Form1.vb WithLiveManuscript (:3011-3029): the card's own record while
    // the library holds it, so the second of two records that share an Id
    // acts on its own copy; else the record now holding its Id; else none.
    // Read only while no library work runs (CanAct has said so).
    private Manuscript? LiveRecord(CardViewModel card)
    {
        Manuscript own = card.Manuscript;
        IReadOnlyList<Manuscript> library = _session.Manuscripts;
        return library.Any(item => ReferenceEquals(item, own))
            ? own
            : library.FirstOrDefault(item => item is not null && item.Id == own.Id);
    }

    private void SetDeleting(bool deleting)
    {
        _deleting = deleting;
        CardActionsChanged?.Invoke(this, EventArgs.Empty);
    }
}
