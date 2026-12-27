using PaperRoute.ViewModels.Board.Filing;

namespace PaperRoute.ViewModels.Board;

// A card's filing panel (#423, build 8; board design BD6, 3.3): the open
// panel, or null. The Board sets it (BoardViewModel.Filing); the card's view
// shows the panel in place of the card's own parts while it is set.
public sealed partial class CardViewModel
{
    private FilingPanelViewModel? _filing;

    public FilingPanelViewModel? Filing
    {
        get => _filing;
        internal set
        {
            if (SetProperty(ref _filing, value))
            {
                OnPropertyChanged(nameof(HasFiling));
            }
        }
    }

    public bool HasFiling => _filing is not null;
}
