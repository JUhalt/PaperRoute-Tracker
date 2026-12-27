namespace PaperRoute.ViewModels.Board;

// A card's side of its menu (#423, build 8; board design BD1): each item asks
// the Board that made the card whether it can act now and why not, and acts
// through it (BoardViewModel.CardActions), so the per-shelf item lists stay
// shared and no card pays for a menu it never opens.
public sealed partial class CardViewModel
{
    // What the items can do may have changed; an open menu reads them again.
    public event EventHandler? ActionsChanged
    {
        add => _board.CardActionsChanged += value;
        remove => _board.CardActionsChanged -= value;
    }

    public bool CanAct(CardAction action) => _board.CanAct(this, action);

    // The off item's help text and tooltip; empty when it can act.
    public string OffReason(CardAction action) => _board.WhyNot(this, action);

    public Task ActAsync(CardAction action) => _board.ActAsync(this, action);
}
