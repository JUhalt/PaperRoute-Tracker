using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Deadlines;

namespace PaperRoute.Desktop.Deadlines;

// The date choices of Postpone, inline in the row: Esc is Cancel, as the
// window's CancelButton was, and Enter the apply button, as its AcceptButton
// was (DeadlineDateForm.vb:120-142), on a date or in the date field; a
// button keeps its own Enter, and an open calendar its own keys.
public partial class DeadlinePostponeView : UserControl
{
    // What was typed in the date field on Enter was no date.
    private bool _typedNoDate;

    public DeadlinePostponeView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnChoicesKeyDown, RoutingStrategies.Bubble);
        AddHandler(KeyDownEvent, OnDateKeyDown, RoutingStrategies.Tunnel);
        PickedDate.DateValidationError += (_, _) => _typedNoDate = true;
    }

    // The control the keyboard goes to as the choices open: the chosen date.
    public Control FirstFocus =>
        this.GetVisualDescendants().OfType<RadioButton>().FirstOrDefault(radio => radio.IsChecked == true) ?? PickChoice;

    // Enter on a date applies it: taken before the radio button, which would
    // only check itself. Enter in the date field first lets the field read
    // what was typed, as it does on Enter, then applies that date; text that
    // is no date applies nothing (today's field held only dates).
    private void OnDateKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || DataContext is not DeadlinePostponeViewModel choices)
        {
            return;
        }

        if (e.Source is RadioButton)
        {
            e.Handled = true;
            if (choices.ApplyCommand.CanExecute(null))
            {
                choices.ApplyCommand.Execute(null);
            }
        }
        else if (InDateField(e.Source) && !PickedDate.IsDropDownOpen)
        {
            _typedNoDate = false;
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (!_typedNoDate && ReferenceEquals(DataContext, choices) && choices.ApplyCommand.CanExecute(null))
                    {
                        choices.ApplyCommand.Execute(null);
                    }
                },
                DispatcherPriority.Input);
        }
    }

    private void OnChoicesKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || DataContext is not DeadlinePostponeViewModel choices || PickedDate.IsDropDownOpen)
        {
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            choices.CancelCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is not Button && !InDateField(e.Source))
        {
            e.Handled = true;
            if (choices.ApplyCommand.CanExecute(null))
            {
                choices.ApplyCommand.Execute(null);
            }
        }
    }

    private bool InDateField(object? source) =>
        source is Visual visual && (ReferenceEquals(visual, PickedDate) || PickedDate.IsVisualAncestorOf(visual));
}
