namespace PaperRoute.ViewModels.Board;

// What an item of a card's menu runs (Form1.vb BuildCardMenu, :3488-3549;
// board design BD1): Open and View Route as the title and the route link do,
// Move to File Drawer... and Restore to Pipeline (built with BD5 and BD6,
// off until then), and Delete..., the typed-word window (BD9a, BD9b).
public enum CardAction
{
    Open,
    ViewRoute,
    MoveToFileDrawer,
    RestoreToPipeline,
    Delete,
}
