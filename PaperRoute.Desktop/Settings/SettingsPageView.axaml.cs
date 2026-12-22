using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Styles;
using PaperRoute.ViewModels.Settings;

namespace PaperRoute.Desktop.Settings;

// The Settings page (#435). Its data context is the page's
// SettingsPageViewModel. The view does three things the model cannot:
//
// - The keys between tabs (#375): Ctrl+Tab and Ctrl+Shift+Tab move to the
//   next and the previous tab, round the strip, from anywhere on the page,
//   and Alt with a tab's underlined letter selects that tab; the tab
//   selected then takes the keyboard, so a screen reader names it with its
//   place ("2 of 4"). The arrow keys in the strip are the TabControl's own.
//   They are read before the control with the keyboard (a tunnel handler),
//   as a text box would take Tab, and from anywhere in the window while the
//   page shows, the rail included, so they work just after the rail's
//   Settings is clicked. None of them is a window shortcut, and no text
//   names them.
// - A saved appearance goes to the application's theme (AppTheme), which
//   repaints every window at once.
// - A refused save gives the keyboard to the box it names.
// - The key rows of Online services and AI assistant open their links with
//   the window's launcher (#435, build 20, SETTINGSONLINE).
public partial class SettingsPageView : UserControl
{
    private SettingsPageViewModel? _model;

    // The window whose keys the page reads while it shows.
    private TopLevel? _window;

    public SettingsPageView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _window = TopLevel.GetTopLevel(this);
        _window?.AddHandler(KeyDownEvent, OnKeyDownFirst, RoutingStrategies.Tunnel);
        Watch(DataContext as SettingsPageViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Watch(null);
        _window?.RemoveHandler(KeyDownEvent, OnKeyDownFirst);
        _window = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (TopLevel.GetTopLevel(this) is not null)
        {
            Watch(DataContext as SettingsPageViewModel);
        }
    }

    private void Watch(SettingsPageViewModel? model)
    {
        if (ReferenceEquals(model, _model))
        {
            return;
        }

        if (_model is not null)
        {
            _model.AppearanceSaved -= OnAppearanceSaved;
            _model.ProblemShown -= OnProblemShown;
            _model.FieldProblemShown -= OnFieldProblemShown;
        }

        _model = model;
        if (_model is not null)
        {
            _model.AppearanceSaved += OnAppearanceSaved;
            _model.ProblemShown += OnProblemShown;
            _model.FieldProblemShown += OnFieldProblemShown;
            if (_window is not null)
            {
                _model.Online.GiveLinks(new LauncherOpenActions(_window));
            }
        }
    }

    private static void OnAppearanceSaved(object? sender, AppAppearance appearance)
    {
        if (Application.Current is { } application)
        {
            AppTheme.Of(application).TakeStored(appearance);
        }
    }

    // The tab Save selected is laid out on the next pass; the box is focused then.
    private void OnProblemShown(object? sender, NumberSetting number) =>
        Dispatcher.UIThread.Post(() => FocusBox(number.AutomationId), DispatcherPriority.Loaded);

    // == A refused assistant field (#435, build 20, SETTINGSONLINE) ==
    // The AI assistant tab Save selected is laid out on the next pass; the
    // text box the refusal names is focused then.
    private void OnFieldProblemShown(object? sender, string automationId) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                TextBox? box = this.GetVisualDescendants().OfType<TextBox>()
                    .FirstOrDefault(candidate => candidate.IsEffectivelyVisible && candidate.IsEffectivelyEnabled
                        && AutomationProperties.GetAutomationId(candidate) == automationId);
                if (box is not null)
                {
                    box.Focus(NavigationMethod.Tab);
                    box.SelectAll();
                }
            },
            DispatcherPriority.Loaded);

    private void FocusBox(string automationId)
    {
        NumericUpDown? box = this.GetVisualDescendants().OfType<NumericUpDown>()
            .FirstOrDefault(candidate => candidate.IsEffectivelyVisible && AutomationProperties.GetAutomationId(candidate) == automationId);
        if (box is null)
        {
            return;
        }

        TextBox? text = box.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
        if (text is not null)
        {
            text.Focus(NavigationMethod.Tab);
            text.SelectAll();
        }
        else
        {
            box.Focus(NavigationMethod.Tab);
        }
    }

    private void OnKeyDownFirst(object? sender, KeyEventArgs e)
    {
        if (_model is null || e.Handled || !_model.IsLoaded || !IsEffectivelyVisible)
        {
            return;
        }

        if (e.Key == Key.Tab && (e.KeyModifiers == KeyModifiers.Control || e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift)))
        {
            _model.SelectNextTab(backwards: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            FocusSelectedTab();
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Alt && e.Key >= Key.A && e.Key <= Key.Z
            && _model.SelectTabByAccessKey((char)('A' + (e.Key - Key.A))))
        {
            FocusSelectedTab();
            e.Handled = true;
        }
    }

    private void FocusSelectedTab()
    {
        if (SettingsTabs.ContainerFromIndex(SettingsTabs.SelectedIndex) is TabItem tab)
        {
            tab.Focus(NavigationMethod.Directional);
        }
    }
}
