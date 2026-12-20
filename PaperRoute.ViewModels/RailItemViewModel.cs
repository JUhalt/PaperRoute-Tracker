using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels;

// One item of the rail (d1 3.3; shell design B6b): a page (Board, Library,
// ...) or a command (Online, Settings, Help). Today each is a RailButton or
// RailCommandButton (Controls\RailItems.vb:233-344). Every item is live: a
// page opens through the navigator, and so does Settings, at the rail's foot.
public sealed partial class RailItemViewModel : ObservableObject
{
    // The tooltip of what the trial leaves out (d1 1.2), which the Board's and
    // the welcome's Add and the card menu's items still give; no rail item
    // gives it any more.
    public const string NotInTrial = "Not in the trial (read-only)";

    // A count beside the label, such as Deadlines' items due now; 0 shows none
    // (RailButton.Badge, RailItems.vb:256-269).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount), nameof(CountText), nameof(HelpText))]
    private int _count;

    [ObservableProperty]
    private bool _isSelected;

    // A command item whose page shows, which only Settings has (shell design
    // 6): no radio button says so, so its description does, and the window
    // draws it as a checked page is drawn (class "current").
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HelpText))]
    private bool _isCurrent;

    // The rail's pages are one Tab stop (shell design 6): only the checked
    // page is one, or the Board while none of them is checked.
    [ObservableProperty]
    private bool _isTabStop = true;

    public RailItemViewModel(string label, string glyph, string? shortcut, ICommand command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(glyph);
        ArgumentNullException.ThrowIfNull(command);
        Label = label;
        Glyph = glyph;
        Shortcut = shortcut;
        Command = command;
    }

    public string Label { get; }

    // The name of the line icon (RailGlyph in RailItems.vb:9-27); the view draws it.
    public string Glyph { get; }

    // "Ctrl+1" and so on, as today's tooltips give them (Form1.Shell.vb:249, 293).
    public string? Shortcut { get; }

    public ICommand Command { get; }

    // The page the item opens and is checked for; none for Online and Help.
    public PageKey? Page { get; init; }

    public string AccessibleName => Label;

    public string AutomationId => "Rail." + Glyph;

    public bool HasCount => Count > 0;

    public string CountText => Count.ToString(CultureInfo.CurrentCulture);

    // The tooltip's words where today's differ from the label: Help's "User
    // Guide" (Form1.Shell.vb:293, shell design 6); else the label.
    public string? ToolTipLabel { get; init; }

    // "Board (Ctrl+1)" as today.
    public string ToolTip => (ToolTipLabel ?? Label) + (Shortcut is null ? string.Empty : " (" + Shortcut + ")");

    // "Current page" while the item's page shows, for an item that is not a
    // page of the rail (shell design 6, the Settings row).
    public const string CurrentPageHelp = "Current page";

    // "Current page" for a current command item; else, with a count, the
    // tooltip that names the item's key and today's description of the count
    // ("Deadlines (Ctrl+4), 3 due"; RailItems.vb:265); empty without one, so
    // the tooltip is what is read, as for every other item.
    public string HelpText => IsCurrent ? CurrentPageHelp : HasCount ? ToolTip + ", " + CountText + " due" : string.Empty;

    // Says IsSelected again, unchanged: after a refused leave, a clicked radio
    // button has checked itself, and the rail must show the page still shown
    // (shell design 3.1 row 18).
    public void RepeatIsSelected() => OnPropertyChanged(nameof(IsSelected));

    public override string ToString() => Label;
}
