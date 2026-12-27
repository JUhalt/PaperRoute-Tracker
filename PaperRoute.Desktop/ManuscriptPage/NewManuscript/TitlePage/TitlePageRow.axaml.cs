using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;

namespace PaperRoute.Desktop.ManuscriptPage.NewManuscript.TitlePage;

// The new manuscript's From a draft field and its Paste a Title Page panel
// (TitlePageRow.axaml), its data context the panel (TitlePagePanel). Besides
// its bindings it has today's dialog's keys: Enter is Use These Details (the
// dialog's AcceptButton) and Esc Cancel (its CancelButton), except that Enter
// in the boxes that take several lines makes a new line there, as it did in
// the dialog, and Enter in the authors' grid does not use the details, as
// the dialog's grid kept Enter for itself. And it moves the keyboard: into the text box when the panel
// opens, as the dialog opened with it; back to Paste a Title Page... when the
// panel closes with the keyboard in it; and to Use These Details (or Cancel,
// while Use is off) when the page's Save stopped on the panel's text, also
// when the panel asked before this view was shown.
public partial class TitlePageRow : UserControl
{
    private TitlePagePanel? _panel;

    public TitlePageRow()
    {
        InitializeComponent();
        TitlePagePanelBox.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_panel is not null)
        {
            _panel.OpenChanged -= OnOpenChanged;
            _panel.UseFocusRequested -= OnUseFocusRequested;
        }

        _panel = DataContext as TitlePagePanel;
        if (_panel is not null)
        {
            _panel.OpenChanged += OnOpenChanged;
            _panel.UseFocusRequested += OnUseFocusRequested;
        }
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_panel is not null)
        {
            OnUseFocusRequested(_panel, EventArgs.Empty);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_panel is null || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            Run(_panel.CancelCommand);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && e.Source is not TextBox { AcceptsReturn: true } && !InTheGrid(e.Source))
        {
            Run(_panel.UseCommand);
            e.Handled = true;
        }
    }

    // The keyboard follows the panel, once it is laid out.
    private void OnOpenChanged(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(FollowThePanel, DispatcherPriority.Background);

    private void FollowThePanel()
    {
        if (_panel is null || !IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        if (_panel.IsOpen)
        {
            SourceBox.Focus(NavigationMethod.Tab);
            return;
        }

        IInputElement? focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is null || (focused is Avalonia.Visual visual && TitlePagePanelBox.IsVisualAncestorOf(visual)) || ReferenceEquals(focused, TitlePagePanelBox))
        {
            PasteTitlePage.Focus(NavigationMethod.Tab);
        }
    }

    // Save stopped on the panel's text: after layout, Use These Details takes
    // the keyboard, shown as the keyboard's; Cancel while Use is off.
    private void OnUseFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(TakeUseFocus, DispatcherPriority.Background);

    private void TakeUseFocus()
    {
        if (_panel is null || !IsEffectivelyVisible || !_panel.TakeUseFocusWanted() || !_panel.IsOpen)
        {
            return;
        }

        UpdateLayout();
        StoppedSave.Show(this, UseTitlePage.IsEffectivelyEnabled ? UseTitlePage : CancelTitlePage, "TitlePageUnfinished");
    }

    // A key pressed in a cell of the authors' grid: today's grid took Enter
    // for itself (it ends the cell's edit), so Enter there never used the
    // details, and a name being corrected is not used half-typed.
    private bool InTheGrid(object? source) =>
        source is Avalonia.Visual visual && AuthorGrid.IsVisualAncestorOf(visual);

    // A command run by a key: only while it can, as its button runs it.
    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
