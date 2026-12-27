using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Shell;

// How a rail command draws a state (RailTone, Controls\RailItems.vb:29-35):
// Normal; Success, green ink (Online); Info, blue ink on a blue tint (Working
// offline), a mode the person chose.
public enum RailTone
{
    Normal,
    Success,
    Info,
}

// One item of a rail item's own menu (#420, build 5, RAILLOOK): today's
// "Work Offline" of the rail's Settings menu (Form1.Online.vb:94-106), a
// check mark showing whether it is on, and "Online Services...", which opens
// that tab of Settings and has no check mark.
public sealed partial class RailMenuItemViewModel : ObservableObject
{
    [ObservableProperty]
    private bool _isChecked;

    public RailMenuItemViewModel(string header, string toolTip, string automationId, ICommand command)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(header);
        ArgumentException.ThrowIfNullOrWhiteSpace(automationId);
        ArgumentNullException.ThrowIfNull(command);
        Header = header;
        ToolTip = toolTip ?? string.Empty;
        AutomationId = automationId;
        Command = command;
    }

    public string Header { get; }

    public string ToolTip { get; }

    public string AutomationId { get; }

    public ICommand Command { get; }

    // Whether the item is a choice, on or off, and not only a command.
    public bool IsChoice { get; init; }

    public override string ToString() => Header;
}
