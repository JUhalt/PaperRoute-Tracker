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
    // A count beside the label, such as Deadlines' items due now; 0 shows none
    // (RailButton.Badge, RailItems.vb:256-269).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCount), nameof(CountText), nameof(HelpText), nameof(ShowsCountPill), nameof(ShowsCountDot))]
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

    // == The rail's collapse and Online button (#420, build 5, RAILLOOK): Label, Glyph, Tone, Description, ToolTipText and Menu change ==
    // The Online button shows a state (Form1.Online.vb:45-75): its label,
    // icon, tone, description and tooltip change with Work offline and the
    // services turned off, so they are observable; every other item sets
    // them once. The automation id is the first icon's, so "Rail.Online"
    // stays while the icon is struck through.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName), nameof(ToolTip), nameof(HelpText))]
    private string _label;

    // The name of the line icon (RailGlyph in RailItems.vb:9-27); the view draws it.
    [ObservableProperty]
    private string _glyph;

    // Whether the rail shows its icons only (ShellViewModel.IsRailCollapsed):
    // a count is then a dot on the item's icon, not its pill
    // (RailItems.vb:80-91, 98-128); the number stays in HelpText.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsCountPill), nameof(ShowsCountDot))]
    private bool _isCompact;

    // A command that reports a state (RailTone, RailItems.vb:29-35): green for
    // Online, blue on its tint for Working offline.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSuccessTone), nameof(IsInfoTone))]
    private RailTone _tone;

    // What a screen reader reads after the name, where today's item has an
    // AccessibleDescription of its own (the Online button's); null for none.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HelpText))]
    private string? _description;

    // The whole tooltip, where today's is not the label and key (the Online
    // button's); null for "Board (Ctrl+1)".
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToolTip), nameof(HelpText))]
    private string? _toolTipText;

    public RailItemViewModel(string label, string glyph, string? shortcut, ICommand command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(glyph);
        ArgumentNullException.ThrowIfNull(command);
        _label = label;
        _glyph = glyph;
        AutomationId = "Rail." + glyph;
        Shortcut = shortcut;
        Command = command;
    }

    // "Ctrl+1" and so on, as today's tooltips give them (Form1.Shell.vb:249, 293).
    public string? Shortcut { get; }

    public ICommand Command { get; }

    // The page the item opens and is checked for; none for Online and Help.
    public PageKey? Page { get; init; }

    // The item's own menu (the Online button's); empty for none. A press
    // opens it, and so do a right-click and the context-menu key.
    public IReadOnlyList<RailMenuItemViewModel> Menu { get; init; } = [];

    public bool HasMenu => Menu.Count > 0;

    public bool IsSuccessTone => Tone == RailTone.Success;

    public bool IsInfoTone => Tone == RailTone.Info;

    public string AccessibleName => Label;

    public string AutomationId { get; }

    public bool HasCount => Count > 0;

    public string CountText => Count.ToString(CultureInfo.CurrentCulture);

    // The count's pill beside the label, and its dot on the icon of a collapsed rail.
    public bool ShowsCountPill => HasCount && !IsCompact;

    public bool ShowsCountDot => HasCount && IsCompact;

    // The tooltip's words where today's differ from the label: Help's "User
    // Guide" (Form1.Shell.vb:293, shell design 6); else the label.
    public string? ToolTipLabel { get; init; }

    // "Board (Ctrl+1)" as today, or the item's own tooltip.
    public string ToolTip => ToolTipText ?? (ToolTipLabel ?? Label) + (Shortcut is null ? string.Empty : " (" + Shortcut + ")");

    // "Current page" while the item's page shows, for an item that is not a
    // page of the rail (shell design 6, the Settings row).
    public const string CurrentPageHelp = "Current page";

    // "Current page" for a current command item; else the item's own
    // description; else its key, and with a count today's description of the
    // count ("Ctrl+4, 3 due"; RailItems.vb:265), without the label, which a
    // screen reader has just said as the name (#629). Empty where the tooltip
    // says something else than the label, or there is no key: then the tooltip
    // is what is read.
    public string HelpText =>
        IsCurrent ? CurrentPageHelp
        : HasCount ? (Shortcut ?? ToolTip) + ", " + CountText + " due"
        : Description ?? (ToolTipText is null && ToolTipLabel is null ? Shortcut ?? string.Empty : string.Empty);

    // Says IsSelected again, unchanged: after a refused leave, a clicked radio
    // button has checked itself, and the rail must show the page still shown
    // (shell design 3.1 row 18).
    public void RepeatIsSelected() => OnPropertyChanged(nameof(IsSelected));

    public override string ToString() => Label;
}
