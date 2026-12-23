using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions;

// The Submissions section's view (SubmissionsView.axaml), its data context
// the section (ManuscriptSectionViews). Besides its bindings it has today's
// dialog keys in the editors: Enter in a one-line box keeps the editor (Add
// Submission, Save Changes, Record and Save), Esc cancels it; the notes box
// keeps Enter for its own lines, and an open Journal Library chooser keeps
// both for itself. And it puts the keyboard where the section asks, once
// laid out.
public partial class SubmissionsView : UserControl
{
    private SubmissionsSection? _section;

    public SubmissionsView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_section is not null)
        {
            _section.FocusRequested -= OnFocusRequested;
        }

        _section = DataContext as SubmissionsSection;
        if (_section is not null)
        {
            _section.FocusRequested += OnFocusRequested;
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_section is null || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Enter or Key.Escape) || e.Source is not Visual source)
        {
            return;
        }

        if (Within(source, "ChooserHost"))
        {
            return;
        }

        if (_section.Deadline is { } deadline && Within(source, "DeadlineEditorHost"))
        {
            Run(e.Key == Key.Enter ? deadline.SaveCommand : deadline.CancelCommand);
            e.Handled = true;
            return;
        }

        if (_section.Editor is { } editor && Within(source, "EditorHost"))
        {
            if (e.Key == Key.Enter && (Within(source, "NotesBox") || source is Button))
            {
                return;
            }

            Run(e.Key == Key.Enter ? editor.SaveCommand : editor.CancelCommand);
            e.Handled = true;
        }
    }

    // The section asked for the keyboard: after layout, the control asked
    // for takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, SubmissionFocus part) =>
        Dispatcher.UIThread.Post(() => Focus(part), DispatcherPriority.Background);

    private void Focus(SubmissionFocus part)
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        Control? target = part switch
        {
            SubmissionFocus.Record => Named("RecordButton"),
            SubmissionFocus.List => ListTarget(),
            SubmissionFocus.Journal => Named("JournalBox"),
            SubmissionFocus.Portal => Named("PortalBox"),
            SubmissionFocus.EditorSave => Named("EditorSave"),
            SubmissionFocus.DeadlineButton => Named("DeadlineButton"),
            SubmissionFocus.Deadline => Named("DeadlineSetBox"),
            _ => null,
        };
        StoppedSave.Show(this, target ?? Named("RecordButton"), part switch
        {
            SubmissionFocus.Journal => ["JournalProblem"],
            SubmissionFocus.Portal => ["PortalProblem"],
            SubmissionFocus.EditorSave => ["EditorUnfinished"],
            SubmissionFocus.Deadline => ["DeadlineUnfinished"],
            _ => [],
        });
    }

    // The selected row of the list, else the list itself.
    private Control? ListTarget()
    {
        if (Named("SubmissionList") is not ListBox list)
        {
            return null;
        }

        return list.SelectedItem is { } item && list.ContainerFromItem(item) is Control container && container.IsEffectivelyVisible
            ? container
            : list;
    }

    // The visible, enabled control of that name in this view.
    private Control? Named(string name) =>
        this.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible && control.IsEffectivelyEnabled);

    // The source is at or under a control of that name, inside this view.
    private bool Within(Visual source, string name)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Control { Name: { } found } && found == name)
            {
                return true;
            }
        }

        return false;
    }

    // A command run by a key: only while it can, as its button runs it.
    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
