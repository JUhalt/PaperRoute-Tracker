namespace PaperRoute.ViewModels.Board;

// One item of a card's menu, or the line between two groups (Form1.vb
// BuildCardMenu, :3488-3549): Open and View Route; then Move to File
// Drawer... on the Pipeline or Restore to Pipeline in the File Drawer; then
// Delete..., drawn in the danger colour. The Published shelf's menu has no
// middle group.
//
// Each item names the card action it runs (CardAction, board design BD1);
// whether it can act now, and why not, is the card's (CardViewModel.CanAct,
// OffReason), read each time the menu opens, so these lists stay shared.
public sealed class CardMenuItemViewModel
{
    // Header of the line between groups (an Avalonia MenuItem draws "-" as a separator).
    public const string SeparatorHeader = "-";

    private static readonly IReadOnlyList<CardMenuItemViewModel> s_pipeline = Build(new("Move to File Drawer...", CardAction.MoveToFileDrawer));
    private static readonly IReadOnlyList<CardMenuItemViewModel> s_published = Build(middle: null);
    private static readonly IReadOnlyList<CardMenuItemViewModel> s_fileDrawer = Build(new("Restore to Pipeline", CardAction.RestoreToPipeline));

    private CardMenuItemViewModel(string header, CardAction? action, bool isDanger = false)
    {
        Header = header;
        Action = action;
        IsDanger = isDanger;
    }

    public string Header { get; }

    public bool IsSeparator => Header == SeparatorHeader;

    // The action the item runs; null for the line between groups.
    public CardAction? Action { get; }

    // Delete... (Form1.vb:3545, DangerColor).
    public bool IsDanger { get; }

    public override string ToString() => Header;

    // The items for a card on this shelf. A record on no shelf the Board
    // knows gets the Published form, as BuildCardMenu adds no middle group
    // for it.
    public static IReadOnlyList<CardMenuItemViewModel> For(ManuscriptLocation location) => location switch
    {
        ManuscriptLocation.Pipeline => s_pipeline,
        ManuscriptLocation.FileDrawer => s_fileDrawer,
        _ => s_published,
    };

    private static List<CardMenuItemViewModel> Build(CardMenuItemViewModel? middle)
    {
        var items = new List<CardMenuItemViewModel> { new("Open", CardAction.Open), new("View Route", CardAction.ViewRoute) };
        if (middle is not null)
        {
            items.Add(new(SeparatorHeader, action: null));
            items.Add(middle);
        }

        items.Add(new(SeparatorHeader, action: null));
        items.Add(new("Delete...", CardAction.Delete, isDanger: true));
        return items;
    }
}
