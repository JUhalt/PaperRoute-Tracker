using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Settings.OnlineAndAssistant;

// One online service on the Online services tab (#435, build 20,
// SETTINGSONLINE): today's row (SettingsForm.vb:821-869), from the core's one
// description of the service (OnlineServiceCatalog), so the page, the gate
// and the User Guide's table never disagree. A service with a switch is on
// until the person turns it off. The AI assistant's two services have no
// switch here: they are off until turned on under AI assistant, and the row
// says which it is. What a service contacts, what it sends and when opens
// under its name, so the tab fits the window with every row closed (#375).
public sealed partial class OnlineServiceRow : ObservableObject
{
    // The words of the button that opens and closes a row's three lines.
    public const string OpenText = "What it sends";
    public const string CloseText = "Hide";

    // Today's two lines under an assistant service (:1279), without today's
    // "below": the AI assistant is a tab of its own here, not a card further
    // down the window.
    public const string AssistantOn = "On. Set up under AI assistant.";
    public const string AssistantOff = "Off until turned on under AI assistant.";

    // The switch is ticked: the service may be used (unless Work offline is on).
    [ObservableProperty]
    private bool _isOn = true;

    // The switch can be changed: not while Work offline is ticked (:1263-1268).
    [ObservableProperty]
    private bool _canSwitch = true;

    // The three lines under the name are shown.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    [NotifyPropertyChangedFor(nameof(ToggleName))]
    private bool _isOpen;

    // For an assistant service: whether it is the one turned on and chosen.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateLine))]
    private bool _isChosen;

    public OnlineServiceRow(OnlineService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        Id = service.Id;
        Name = service.Name;
        IsAssistant = service.OffUntilTurnedOn;
        SendsText = "Sends " + SettingsWords.Here(service.Sends);
        Details =
            "Contacts: " + SettingsWords.Here(service.Contacts) + Environment.NewLine +
            "Sends: " + SettingsWords.Here(service.Sends) + Environment.NewLine +
            "When: " + SettingsWords.Here(service.WhenUsed);
    }

    public string Id { get; }

    public string Name { get; }

    // One of the AI assistant's services: named, never switched here.
    public bool IsAssistant { get; }

    public bool HasSwitch => !IsAssistant;

    // What a screen reader adds to the switch's name (today's
    // AccessibleDescription, :855).
    public string SendsText { get; }

    // Today's three lines: what it contacts, what it sends, and when.
    public string Details { get; }

    public string StateLine => IsChosen ? AssistantOn : AssistantOff;

    public string ToggleText => IsOpen ? CloseText : OpenText;

    // The button's words with the service they are about, for a screen reader.
    public string ToggleName => ToggleText + ": " + Name;

    public string AutomationId => "Settings.Service." + Id;

    public string ToggleId => AutomationId + ".Details";

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;
}
