using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using PaperRoute.Desktop.Platform;
using PaperRoute.ViewModels.Journals;

namespace PaperRoute.Desktop.Journals;

// The Journals page's view (#431). Everything it shows is bound to the
// JournalsViewModel; the code here is the view's own: the window's launcher
// for the links (AvaloniaPlatformActions), the keyboard put in the box Save
// stopped on and in the first box when Add Journal opens the panel, and
// today's keys: Delete on the list deletes the journal selected
// (JournalLibraryForm.vb's list), Enter in a one-line box saves (the Edit
// journal window's AcceptButton) and Esc in the panel cancels (its
// CancelButton).
public partial class JournalsView : UserControl
{
    private JournalsViewModel? _page;

    public JournalsView()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(PageTitle, MacScreenReader.Applies);
        DataContextChanged += (_, _) => Follow(DataContext as JournalsViewModel);
        JournalList.AddHandler(KeyDownEvent, OnListKeyDown, RoutingStrategies.Tunnel);
        DetailPanel.AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Tunnel);
    }

    // The boxes, by the field names of JournalRules.
    private Control? BoxFor(string field) => field switch
    {
        JournalRules.NameField => NameBox,
        JournalRules.IssnsField => IssnsBox,
        JournalRules.HomepageField => HomepageBox,
        JournalRules.AimsScopeField => AimsScopeBox,
        JournalRules.InstructionsField => InstructionsBox,
        JournalRules.BoardField => BoardBox,
        JournalRules.PortalField => PortalBox,
        _ => null,
    };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        GiveLauncher();
    }

    private void Follow(JournalsViewModel? page)
    {
        if (ReferenceEquals(page, _page))
        {
            return;
        }

        if (_page is not null)
        {
            _page.ProblemShown -= OnProblemShown;
            _page.AddStarted -= OnAddStarted;
        }

        _page = page;
        if (page is not null)
        {
            page.ProblemShown += OnProblemShown;
            page.AddStarted += OnAddStarted;
            GiveLauncher();
        }
    }

    // The links open through the launcher of the window the page is in.
    private void GiveLauncher()
    {
        if (_page is { } page && TopLevel.GetTopLevel(this) is { } topLevel)
        {
            page.Platform = new AvaloniaPlatformActions(topLevel);
        }
    }

    private void OnProblemShown(object? sender, string field)
    {
        if (BoxFor(field) is { } box)
        {
            box.BringIntoView();
            box.Focus(NavigationMethod.Tab);
        }
    }

    private void OnAddStarted(object? sender, EventArgs e) =>
        Avalonia.Threading.Dispatcher.UIThread.Post(() => NameBox.Focus(NavigationMethod.Tab));

    private void OnListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _page is null || e.Key != Key.Delete || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (_page.DeleteCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = _page.DeleteCommand.ExecuteAsync(null);
        }
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || _page is null || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Escape && (_page.Editor.IsEdited || _page.IsAdding))
        {
            e.Handled = true;
            _page.CancelCommand.Execute(null);
        }
        else if (e.Key == Key.Enter && e.Source is TextBox { AcceptsReturn: false } && _page.SaveJournalCommand.CanExecute(null))
        {
            e.Handled = true;
            _ = _page.SaveJournalCommand.ExecuteAsync(null);
        }
    }
}
