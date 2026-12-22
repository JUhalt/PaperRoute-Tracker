using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness;

// One journal profile of the "Journal profile:" list (FormatProfileName): the
// journal's name, marked when it is the manuscript's target. It holds the
// profile's id, never the profile (the page design's rule 1).
public sealed class ReadinessProfileRow : ObservableObject
{
    private string _text = string.Empty;

    internal ReadinessProfileRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    internal void Show(string text) => Text = text;

    public override string ToString() => Text;
}

// One requirement of the list (FormatReadinessItem): its status mark,
// Required or Optional, its category and its title, as today's line; the
// same for a screen reader with the status in a word; and the status itself.
// It holds the requirement's id, never the requirement.
public sealed class ReadinessRow : ObservableObject
{
    private string _text = string.Empty;
    private string _automationName = string.Empty;
    private ReadinessItemStatus _status;

    internal ReadinessRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    public string AutomationName
    {
        get => _automationName;
        private set => SetProperty(ref _automationName, value);
    }

    public ReadinessItemStatus Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    internal void Show(ReadinessItemState item)
    {
        Text = ReadinessTexts.ItemLine(item);
        AutomationName = ReadinessTexts.ItemName(item);
        Status = item.Status;
    }

    public override string ToString() => Text;
}
