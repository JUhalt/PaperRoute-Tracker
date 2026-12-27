using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Stage;

// The view of any Stage panel (StagePanel.axaml). What it shows is bound to
// its StageViewModel; the code here is the keyboard (build 7's design, 6.7
// and 6.8).
//
// Enter presses the step's main button and Esc stops a run, goes back from
// Before Sending, and otherwise closes. Both are read as they bubble up
// unhandled, so a focused button presses itself, an open list of choices
// closes on its own Esc and a box of several lines takes its own Enter.
//
// As the step changes the keyboard goes to the place the new step names, but
// only when the panel had it: a run that ends while the person is on the rail
// leaves them there.
public partial class StagePanel : UserControl
{
    private StageViewModel? _panel;
    private StageStep _step;

    // The panel had the keyboard when it was last anywhere, so it takes it
    // back when the control that had it went with its step.
    private bool _hasKeyboard;

    public StagePanel()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(StageHeading, MacScreenReader.Applies);
        MacScreenReader.MarkHeading(ConsentHeading, MacScreenReader.Applies);
        DataContextChanged += (_, _) => Follow(DataContext as StageViewModel);
        AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Bubble);

        // While an apply runs, input waits (rule 9): nothing greys and the
        // keyboard stays where it is.
        AddHandler(KeyDownEvent, HoldWhileApplying, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, HoldWhileApplying, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, HoldWhileApplying, RoutingStrategies.Tunnel);
    }

    // Where the keyboard belongs in the step shown; null when the panel
    // shows none. The list's row is selected and made by asking.
    public Control? KeyboardPlace => _panel?.Step switch
    {
        StageStep.Input => FirstInput() ?? Usable(RunButton) ?? CloseInputButton,
        StageStep.Consent => CancelSendButton,
        StageStep.Running => Usable(StopButton),
        StageStep.Review => ReviewPlace(),
        _ => null,
    };

    // The panel opened: the keyboard goes to its first input.
    public void TakeTheKeyboard() => KeyboardPlace?.Focus(NavigationMethod.Tab);

    // As wide as its page lets it be, whatever its step holds, so that the
    // panel does not change its width from step to step.
    protected override Size MeasureOverride(Size availableSize)
    {
        Size desired = base.MeasureOverride(availableSize);
        return double.IsInfinity(availableSize.Width) ? desired : desired.WithWidth(availableSize.Width);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _hasKeyboard = true;
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);

        // Lost to a control elsewhere; lost to nothing, it was hidden.
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Visual elsewhere && !this.IsVisualAncestorOf(elsewhere))
        {
            _hasKeyboard = false;
        }
    }

    private void Follow(StageViewModel? panel)
    {
        if (ReferenceEquals(panel, _panel))
        {
            return;
        }

        if (_panel is not null)
        {
            _panel.PropertyChanged -= OnPanelChanged;
        }

        _panel = panel;
        _hasKeyboard = false;
        if (panel is not null)
        {
            _step = panel.Step;
            panel.PropertyChanged += OnPanelChanged;
        }
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StageViewModel.Step) || _panel is not { } panel)
        {
            return;
        }

        StageStep before = _step;
        _step = panel.Step;
        if (panel.Step != StageStep.Applying && panel.IsOpen)
        {
            Dispatcher.UIThread.Post(() => Land(panel, before));
        }
    }

    // After the step's part has shown: posted, so its bindings have run.
    private void Land(StageViewModel panel, StageStep before)
    {
        if (!ReferenceEquals(panel, _panel) || !IsEffectivelyVisible || !HasTheKeyboard())
        {
            return;
        }

        UpdateLayout();
        Control? place = (before, panel.Step) switch
        {
            // Back at the input after Stop, a failure, Before Sending or Back:
            // Run, to press again; else the first input. A run that asked for
            // something first: its input.
            (not StageStep.Input, StageStep.Input) when panel.AsksForInput => KeyboardPlace,
            (not StageStep.Input, StageStep.Input) => Usable(RunButton) ?? FirstInput() ?? CloseInputButton,

            // After an apply that did not hold: Apply again; after a row's
            // action, its row.
            (StageStep.Applying, StageStep.Review) => panel.ReturnRow is null ? Usable(ApplyButton) ?? ReviewPlace() : ReviewPlace(),
            _ => KeyboardPlace,
        };
        place?.Focus(NavigationMethod.Tab);

        // Not after a row's action, whose row the person is on.
        if (panel.ReturnRow is null)
        {
            Dispatcher.UIThread.Post(() => ShowTheLine(panel), DispatcherPriority.Background);
        }
    }

    // The line of the step it landed in is brought into view, with who is sent
    // to in Before Sending: the keyboard brings only its own control, and in a
    // low window a tall step would hide why a run failed (ASSISTCOVER).
    private void ShowTheLine(StageViewModel panel)
    {
        if (ReferenceEquals(panel, _panel) && panel.IsOpen && IsEffectivelyVisible && HasTheKeyboard())
        {
            UpdateLayout();
            (ConsentHeading.IsEffectivelyVisible ? ConsentHeading : StageStatus).BringIntoView();
        }
    }

    private bool HasTheKeyboard()
    {
        IInputElement? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        return focused is null ? _hasKeyboard : focused is Visual visual && this.IsVisualAncestorOf(visual);
    }

    private Control? FirstInput()
    {
        UpdateLayout();

        // The input an adapter's part names as where a person begins, when it
        // is not the first one (ASSISTBASE: the box to paste in).
        if (NamedFirst(InputHost) is { } first)
        {
            return first;
        }

        if (InputHost.GetVisualDescendants().OfType<StageUseList>().FirstOrDefault(list => list.IsEffectivelyVisible) is { } list
            && RowOf(list, null) is { } row)
        {
            return row;
        }

        return FocusManager.FindFirstFocusableElement(InputHost) as Control;
    }

    // The input a part of the adapter's names as where a person begins.
    private static Control? NamedFirst(ContentControl host) =>
        host.GetVisualDescendants().OfType<Control>().FirstOrDefault(input => input.Classes.Contains("stage-first") && input is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true });

    // The row a row action came from, else the first row that can be used,
    // else the first; with no row, the input the extra part names (ASSISTCOVER:
    // the letter to edit), and Close when a run found none.
    private Control? ReviewPlace()
    {
        UpdateLayout();
        return RowOf(ReviewList, _panel?.ReturnRow) ?? NamedFirst(ExtraHost) ?? Usable(ApplyButton) ?? CloseReviewButton;
    }

    private static Control? RowOf(StageUseList list, UseRow? wanted)
    {
        UseRow? row = wanted ?? list.SelectedItem as UseRow
            ?? list.Items.OfType<UseRow>().FirstOrDefault(item => item.CanUse) ?? list.Items.OfType<UseRow>().FirstOrDefault();
        return row is null || !list.IsEffectivelyVisible ? null : list.RowControl(row);
    }

    private static Button? Usable(Button button) => button.IsEffectivelyEnabled && button.IsEffectivelyVisible ? button : null;

    private void HoldWhileApplying(object? sender, RoutedEventArgs e)
    {
        if (_panel is { IsInputBlocked: true } && e is not KeyEventArgs { Key: Key.Tab })
        {
            e.Handled = true;
        }
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _panel is not { } panel || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        System.Windows.Input.ICommand? command = (e.Key, panel.Step) switch
        {
            (Key.Escape, StageStep.Running) => panel.StopCommand,
            (Key.Escape, StageStep.Consent) => panel.CancelBeforeSendingCommand,
            (Key.Escape, _) when panel.IsSideRunning => panel.StopCommand,
            (Key.Escape, StageStep.Input or StageStep.Review) => panel.CloseCommand,
            (Key.Enter, _) when !panel.Adapter.HasDefaultButton => null,
            (Key.Enter, StageStep.Input) => panel.Adapter.InputHasDefaultButton ? panel.RunCommand : null,
            (Key.Enter, StageStep.Consent) => panel.SendCommand,
            (Key.Enter, StageStep.Review) => panel.IsApplyShown ? panel.ApplyCommand : panel.CloseCommand,
            _ => null,
        };
        if (command is null)
        {
            return;
        }

        e.Handled = true;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private void OnRowActionClick(object? sender, RoutedEventArgs e)
    {
        if (_panel is { } panel && ReviewList.SelectedItem is UseRow row && sender is Control { DataContext: RowAction action })
        {
            _ = panel.PressRowActionAsync(row, action);
        }
    }

    private void OnReviewActionClick(object? sender, RoutedEventArgs e)
    {
        if (_panel is { } panel && sender is Control { DataContext: ReviewAction action })
        {
            _ = panel.PressReviewActionAsync(action);
        }
    }
}
