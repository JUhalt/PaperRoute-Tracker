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
// for a screen reader ("2 of 4"), and the section a link names it by.
public sealed class SettingsTab
{
    public SettingsTab(SettingsTabKey key, string name, char accessKey, string section)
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

    public string AutomationId => "SettingsTab." + Key;
}
