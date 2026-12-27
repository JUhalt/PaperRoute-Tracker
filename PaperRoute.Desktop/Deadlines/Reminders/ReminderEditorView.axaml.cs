using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Deadlines.Reminders;

namespace PaperRoute.Desktop.Deadlines.Reminders;

// Add Reminder and Edit Reminder's fields. Esc is Cancel and Enter the save
// button, as the window's CancelButton and AcceptButton were
// (ReminderEditForm.vb:268-273): in every field, the notes too (today's
// notes box took no Enter of its own), and on the manuscript list while it
// is closed; a button keeps its own Enter, and an open list or calendar its
// own keys. Save reads what is typed in the date field; text that is no
// date saves nothing. A problem Save found puts the keyboard in its field,
// as today's window put it in the reminder's box.
public partial class ReminderEditorView : UserControl
{
    private ReminderEditorViewModel? _editor;

    public ReminderEditorView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel);
        DataContextChanged += (_, _) => Attach(DataContext as ReminderEditorViewModel);
    }

    // Where the keyboard goes as the editor opens: the manuscript when it
    // can be chosen, else the due date (today's first field that takes it).
    public Control FirstFocus => ReminderManuscript.IsEffectivelyEnabled ? ReminderManuscript : ReminderDueDate;

    private void Attach(ReminderEditorViewModel? editor)
    {
        if (_editor is not null)
        {
            _editor.ProblemShown -= OnProblemShown;
        }

        _editor = editor;
        if (_editor is not null)
        {
            _editor.ProblemShown += OnProblemShown;
        }
    }

    private void OnProblemShown(object? sender, string field)
    {
        Control box = field == ReminderEditWords.ManuscriptLabel ? ReminderManuscript : ReminderTitle;
        box.BringIntoView();
        box.Focus(NavigationMethod.Tab);
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not ReminderEditorViewModel editor
            || ReminderManuscript.IsDropDownOpen || ReminderDueDate.IsDropDownOpen)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            editor.CancelCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && !IsButton(e.Source))
        {
            e.Handled = true;
            if (editor.SaveCommand.CanExecute(null))
            {
                editor.SaveCommand.Execute(null);
            }
        }
    }

    private static bool IsButton(object? source) =>
        source is Visual visual && visual.FindAncestorOfType<Button>(includeSelf: true) is not null;
}
