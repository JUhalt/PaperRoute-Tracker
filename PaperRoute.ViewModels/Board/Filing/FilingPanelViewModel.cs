using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Board.Filing;

// The filing panel on a Pipeline card (#423, build 8; board design BD6, 3.3):
// today's Move to File Drawer window (MoveToFileDrawerForm.vb) as a small
// panel inside the card. Today's question as its heading, the optional
// reason, Move to File Drawer and Cancel. The reason follows the rules of the
// Overview's File Drawer card (OverviewSection.FileDrawerReasonText): free
// text, no limit, trimmed when it is written (FilingSteps.File, as
// MoveToFileDrawerForm.Reason and Form1.vb:3819-3831 trim it).
//
// The panel belongs to a card's slot (the record's Id and its occurrence),
// not to one card view model: a render that still shows the slot on the
// Pipeline hands it to that slot's card, and one that does not closes it
// (BoardViewModel.Filing). Move writes through the Board, which saves
// through the session; Cancel changes nothing (#205).
public sealed partial class FilingPanelViewModel : ObservableObject
{
    // MoveToFileDrawerForm.vb:35, the window's title; now the Move button's
    // text as well (:90).
    public const string MoveText = "Move to File Drawer";

    public const string CancelText = "Cancel";

    // MoveToFileDrawerForm.vb:64: visible text in today's window; in the
    // panel the reason box's help text and Move's tooltip (board design 3.2
    // row 12: the panel has the card's height).
    public const string PreservedText = "Its history, submissions, decisions, and correspondence will be preserved.";

    // MoveToFileDrawerForm.vb:71, the label over the box; the box's
    // placeholder in the panel.
    public const string ReasonPrompt = "Why are you filing it? (optional)";

    // MoveToFileDrawerForm.vb:77.
    public const string ReasonName = "File Drawer reason";

    // The box's help text: that the reason is optional, and what is kept.
    public const string ReasonHelp = "Optional. " + PreservedText;

    private readonly BoardViewModel _board;

    [ObservableProperty]
    private string _reason = string.Empty;

    internal FilingPanelViewModel(BoardViewModel board, CardViewModel card, string title)
    {
        _board = board;
        Card = card;
        Id = card.Id;
        Occurrence = card.Occurrence;

        // MoveToFileDrawerForm.vb:55: the title as the record holds it, in
        // single quotes, with no stand-in for an empty one.
        Heading = "Move '" + title + "' to the File Drawer?";
    }

    // The slot the panel belongs to (CardViewModel.Id and Occurrence).
    public Guid Id { get; }

    public int Occurrence { get; }

    // The card that shows the panel now.
    public CardViewModel Card { get; internal set; }

    // Today's question; also the panel's accessible name.
    public string Heading { get; }

    // Why Move is off now (the read-only rule's line, or the busy line);
    // empty while it may act.
    public string MoveOffReason => _board.WhyNot(Card, CardAction.MoveToFileDrawer);

    public bool CanMove => MoveOffReason.Length == 0;

    // Move's tooltip: why it is off, else what is kept.
    public string MoveToolTip => CanMove ? PreservedText : MoveOffReason;

    // The library's state changed: Move's state and reason again.
    internal void Refresh()
    {
        OnPropertyChanged(nameof(MoveOffReason));
        OnPropertyChanged(nameof(CanMove));
        OnPropertyChanged(nameof(MoveToolTip));
        MoveCommand.NotifyCanExecuteChanged();
    }

    // Move to File Drawer (today's OK, Form1.vb:3801-3862).
    [RelayCommand(CanExecute = nameof(CanMove))]
    private Task MoveAsync() => _board.FileCardAsync(Card, Reason);

    // Cancel (today's Cancel and Esc): nothing changes.
    [RelayCommand]
    private void Cancel() => _board.CloseFilingPanel(this);
}
