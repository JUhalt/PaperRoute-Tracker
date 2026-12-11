using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Settings;

// One number of the Settings page, as today's Preferences draws one
// (SettingsForm.vb AddSettingRow, :1756-1793): the words before the box, the
// box with its range (ConfigureNumber, :1743-1753), and the unit after it.
// The value is the box's: a whole number in range, or empty while a person
// has cleared the box, which is the one value a save refuses. Its problem
// sits beside the box (Problem); it is empty while the value is good.
public sealed partial class NumberSetting : ObservableObject
{
    // The value the box holds; null while it is empty.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem))]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private decimal? _value;

    public NumberSetting(string automationId, string label, string suffix, int minimum, int maximum, SettingsTabKey tab)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(automationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(minimum, maximum);
        AutomationId = automationId;
        Label = label;
        Suffix = suffix ?? string.Empty;
        Minimum = minimum;
        Maximum = maximum;
        Tab = tab;
    }

    // The box's AutomationId, which the view also finds the box by.
    public string AutomationId { get; }

    // Today's words before the box ("Flag a long review after").
    public string Label { get; }

    // Today's unit after it ("days").
    public string Suffix { get; }

    public int Minimum { get; }

    public int Maximum { get; }

    // The range as the box takes it.
    public decimal Lowest => Minimum;

    public decimal Highest => Maximum;

    // The tab the box is on, which a refused save selects.
    public SettingsTabKey Tab { get; }

    // The box's accessible name: its words and its unit, as read aloud.
    public string AccessibleName => Suffix.Length == 0 ? Label : Label + " (" + Suffix + ")";

    // Why the value cannot be saved, beside the box; empty when it can.
    public string Problem =>
        Value is { } number && number == decimal.Truncate(number) && number >= Minimum && number <= Maximum
            ? string.Empty
            : "Enter a whole number from " + Minimum.ToString(CultureInfo.CurrentCulture) + " to " + Maximum.ToString(CultureInfo.CurrentCulture) + ".";

    public bool HasProblem => Problem.Length > 0;

    // The value as the settings hold it; only while there is no problem.
    public int Number => HasProblem
        ? throw new InvalidOperationException(Label + " has no number to save.")
        : decimal.ToInt32(Value!.Value);

    // Shows a value the settings hold. A value outside the box's range is
    // brought into it, as today's NumericUpDown refuses one (the core's
    // Normalize keeps a saved file inside the same ranges).
    public void Show(int number) => Value = Math.Clamp(number, Minimum, Maximum);
}
