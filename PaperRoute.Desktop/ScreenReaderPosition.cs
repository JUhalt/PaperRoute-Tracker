namespace PaperRoute.Desktop;

// "2 of 3" for a tab or a card, as part of its description. Avalonia 12.1.6
// answers no PositionInSet or SizeOfSet to UI Automation (its Windows bridge,
// AutomationNode.GetPropertyValue, has neither), so NVDA and Narrator can say
// a position only if a text gives it. Orca and VoiceOver count an element's
// siblings themselves, and would say it twice; but VoiceOver was heard to say
// no position for a tab, which is a radio button there (ShelfTabs.cs, #629).
public static class ScreenReaderPosition
{
    // Whether this process says positions in a text.
    public static bool Applies { get; } = OperatingSystem.IsWindows();

    // The description with the position after it, where a text must say it.
    public static string AddTo(string help, IPositionInSet place, bool applies)
    {
        ArgumentNullException.ThrowIfNull(help);
        ArgumentNullException.ThrowIfNull(place);
        if (!applies || place.PositionInSet <= 0 || place.SizeOfSet <= 0)
        {
            return help;
        }

        string position = FormattableString.CurrentCulture($"{place.PositionInSet} of {place.SizeOfSet}");
        return string.IsNullOrWhiteSpace(help) ? position : help + ", " + position;
    }
}

// An automation peer that knows its place among its fellows, from 1.
public interface IPositionInSet
{
    int PositionInSet { get; }

    int SizeOfSet { get; }

    // What it says of itself, without the position.
    string Description { get; }
}
