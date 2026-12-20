using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.Deadlines.Reminders;

namespace PaperRoute.ViewModels.Deadlines;

// What opens inside a row besides Postpone's date choices (#432, build 17,
// DEADLINEREMIND): a reminder's editor (Edit Reminder...) and a possible
// publication's Mark Published, its result expanded. One at a time.
public sealed partial class DeadlineRowViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private ReminderEditorViewModel? _editor;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarking))]
    private MarkPublishedViewModel? _marking;

    public bool IsEditing => Editor is not null;

    public bool IsMarking => Marking is not null;
}
