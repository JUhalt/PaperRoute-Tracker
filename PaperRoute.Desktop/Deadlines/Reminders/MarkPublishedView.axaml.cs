using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Deadlines.Reminders;

namespace PaperRoute.Desktop.Deadlines.Reminders;

// Mark Published expanded in a row. Esc is Cancel and Enter Mark Published,
// as the window's CancelButton and AcceptButton were (MarkPublishedForm.vb:
// 115-116); a button keeps its own Enter. The keyboard lands on Mark
// Published as it opens, the window's first stop.
public partial class MarkPublishedView : UserControl
{
    public MarkPublishedView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnMarkKeyDown, RoutingStrategies.Bubble);
    }

    public Control FirstFocus => MarkPublish;

    private void OnMarkKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not MarkPublishedViewModel marking)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            marking.CancelCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && !(e.Source is Visual visual && visual.FindAncestorOfType<Button>(includeSelf: true) is not null))
        {
            e.Handled = true;
            if (marking.MarkCommand.CanExecute(null))
            {
                marking.MarkCommand.Execute(null);
            }
        }
    }
}
