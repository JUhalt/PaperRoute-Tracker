using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;

namespace PaperRoute.Desktop.Settings.OnlineAndAssistant;

// One key's row (#435, build 20, SETTINGSONLINE). Its data context is a
// KeyRowViewModel. The view does two things the model cannot:
//
// - The keyboard follows the panel: opened, its box takes the keyboard, as
//   today's Add Key window opened with the caret in its box; closed with Add
//   Key, Cancel or Escape, the keyboard goes back to the row's Add button.
// - Enter and Escape stay in the panel. The page's Save is the default
//   button and its Cancel the cancel button (SettingsPageView.axaml), so
//   without this Enter in the box would save the page and Escape would leave
//   it. Here Enter in the box adds the key when it is one (today's window's
//   Add Key was its accept button, off until the text was a key), and Escape
//   closes the panel, as it closed today's window.
public partial class KeyRowView : UserControl
{
    private KeyRowViewModel? _row;

    public KeyRowView()
    {
        InitializeComponent();
        KeyPanel.AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Bubble);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_row is not null)
        {
            _row.EntryOpened -= OnEntryOpened;
            _row.EntryClosed -= OnEntryClosed;
        }

        _row = DataContext as KeyRowViewModel;
        if (_row is not null)
        {
            _row.EntryOpened += OnEntryOpened;
            _row.EntryClosed += OnEntryClosed;
        }
    }

    // The panel is laid out on the next pass; the box is focused then, and
    // the whole panel scrolled into view, its Add Key and Cancel included.
    private void OnEntryOpened(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (KeyBox.IsEffectivelyVisible)
                {
                    KeyBox.Focus(NavigationMethod.Tab);
                    KeyPanel.BringIntoView();
                }
            },
            DispatcherPriority.Loaded);

    private void OnEntryClosed(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (AddKeyButton.IsEffectivelyVisible && AddKeyButton.IsEffectivelyEnabled)
                {
                    AddKeyButton.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Loaded);

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || DataContext is not KeyRowViewModel { IsEntering: true } row)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            row.CancelEntryCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.Source is TextBox)
        {
            if (row.AddEntryCommand.CanExecute(null))
            {
                row.AddEntryCommand.Execute(null);
            }

            e.Handled = true;
        }
    }
}
