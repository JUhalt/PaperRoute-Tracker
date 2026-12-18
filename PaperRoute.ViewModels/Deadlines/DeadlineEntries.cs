using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Deadlines;

// One line of the Deadlines list (Controls\DeadlineList.vb:18-62): a group's
// heading, a row, the sentence an empty list shows, or the line that shows or
// hides what was done lately. The rows and the Done line are the list's
// stops: the keyboard's one tab stop roves among them (IsCurrent), as
// DeadlineList.vb kept one stop the keyboard was on.
public abstract partial class DeadlineEntryViewModel : ObservableObject
{
    // The stop the keyboard is on, or comes back to on Tab: the one tab stop
    // of the list. One stop of a list at most.
    [ObservableProperty]
    private bool _isCurrent;

    // Whether the keyboard can stop here: a row or the Done line.
    public virtual bool IsStop => false;
}

// A group's heading, "OVERDUE  2": danger when overdue, warning for today,
// muted for the rest (DeadlineList.vb:560-565).
public sealed class DeadlineHeadingViewModel : DeadlineEntryViewModel
{
    public DeadlineHeadingViewModel(DeadlineGroup group, int count)
    {
        Group = group;
        Text = DeadlineWords.GroupHeading(group) + "  " + count.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    public DeadlineGroup Group { get; }

    public string Text { get; }

    public bool IsOverdue => Group == DeadlineGroup.Overdue;

    public bool IsToday => Group == DeadlineGroup.Today;

    public bool IsQuiet => !IsOverdue && !IsToday;
}

// The sentence an empty list shows.
public sealed class DeadlineMessageViewModel(string text) : DeadlineEntryViewModel
{
    public string Text { get; } = text;
}

// "Done in the last 30 days: n  ·  Show" (Form1.Deadlines.vb:267-281): the
// words, then Show or Hide as a link, which is the stop.
public sealed class DeadlineDoneLineViewModel : DeadlineEntryViewModel
{
    public DeadlineDoneLineViewModel(int count, bool shown, IRelayCommand toggle)
    {
        Text = DeadlineWords.DoneLineText(count);
        LinkText = DeadlineWords.DoneLink(shown);
        LinkName = DeadlineWords.DoneLinkName(shown);
        ToggleCommand = toggle;
    }

    public override bool IsStop => true;

    public string Text { get; }

    public string LinkText { get; }

    public string LinkName { get; }

    public IRelayCommand ToggleCommand { get; }
}

// One count across the top (DeadlineGlance.vb): "3 overdue", its count in
// danger, warning, primary or secondary ink by its place.
public sealed partial class DeadlineGlanceTileViewModel(int index) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText), nameof(Text))]
    private int _count;

    public int Index { get; } = index;

    public string Caption { get; } = DeadlineWords.GlanceCaptions[index];

    public string CountText => Count.ToString(System.Globalization.CultureInfo.CurrentCulture);

    // What the tile says, as a screen reader reads it (DeadlineGlance.vb:48-51).
    public string Text => CountText + " " + Caption;

    public bool IsOverdue => Index == 0;

    public bool IsToday => Index == 1;

    public bool IsNextWeek => Index == 2;

    public bool IsUndated => Index == 3;

    public string AutomationId => "Deadlines.Glance." + Index.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

// One chip of the kind filter (Form1.Deadlines.vb:155-194, 220-240): its
// name and the open items of its kind, active while it filters; the
// Publications chip shows only while there is a possible publication or it
// is the chip chosen.
public sealed partial class DeadlineChipViewModel : ObservableObject
{
    public DeadlineChipViewModel(string label, DeadlineKind? kind, IRelayCommand<DeadlineChipViewModel> toggle)
    {
        Label = label;
        Kind = kind;
        ToggleCommand = toggle;
        Text = label;
    }

    public string Label { get; }

    // The kind it shows; null for All.
    public DeadlineKind? Kind { get; }

    public IRelayCommand<DeadlineChipViewModel> ToggleCommand { get; }

    [ObservableProperty]
    private string _text = string.Empty;

    [ObservableProperty]
    private bool _isActive;

    [ObservableProperty]
    private bool _isShown = true;

    public string AutomationId => "Deadlines.Chip." + Label;
}
