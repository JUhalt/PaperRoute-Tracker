using System.Globalization;

namespace PaperRoute.ViewModels.Settings;

// The Settings page's four tabs, in their order (#375; the maintainer's
// answer of November 19, 2026: "four tabs in the new interface").
public enum SettingsTabKey
{
    General,
    AttentionReminders,
    OnlineServices,
    AiAssistant,
}

// One tab of the strip: its name, its access key, its place in the strip
// for a screen reader ("2 of 4"), the section a link names it by, and for a
// tab whose settings come with a later build, the sentence saying what it
// will hold.
public sealed class SettingsTab
{
    public SettingsTab(SettingsTabKey key, string name, char accessKey, string section, string comingText = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(section);
        int at = name.IndexOf(accessKey, StringComparison.Ordinal);
        if (at < 0)
        {
            throw new ArgumentException($"\"{name}\" has no letter {accessKey}.", nameof(accessKey));
        }

        Key = key;
        Name = name;
        AccessKey = char.ToUpperInvariant(accessKey);
        Header = name.Insert(at, "_");
        Section = section;
        ComingText = comingText ?? string.Empty;
    }

    public SettingsTabKey Key { get; }

    // The tab's name, as a screen reader says it ("Attention & reminders").
    public string Name { get; }

    // The letter that, held with the access-key modifier, selects the tab.
    public char AccessKey { get; }

    // The name with its access key marked for the strip ("_General").
    public string Header { get; }

    // The PageRequest section that opens the page on this tab.
    public string Section { get; }

    // Its place in the strip, from 1.
    public int Position => (int)Key + 1;

    public static int Count => Enum.GetValues<SettingsTabKey>().Length;

    public string PlaceText => Position.ToString(CultureInfo.CurrentCulture) + " of " + Count.ToString(CultureInfo.CurrentCulture);

    // For a tab whose settings are not here yet: what it will hold.
    public string ComingText { get; }

    public bool IsComing => ComingText.Length > 0;

    public string AutomationId => "SettingsTab." + Key;
}
