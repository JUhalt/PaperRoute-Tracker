using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.ManuscriptPage.Overview.Lookups;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.Shortlist;

// The Overview's Journal shortlist card (JournalShortlistCard.axaml), its
// data context the card's JournalShortlist. Besides its bindings it has the
// row keys of today's list (JournalShortlistList.vb): the context-menu key
// (and Shift with F10) on a row opens its more menu, and a double-click on a
// row opens its editor, as Edit... does. And it puts the keyboard where the
// card asks, once the rows are laid out: on a row's Edit... or more button,
// on Add Journal..., or on the open editor's journal box or its Add or OK.
// Find Journals...'s panel takes the keyboard as it opens and gives it back
// to its button as it closes (#422, build 7, FINDDOI).
public partial class JournalShortlistCard : UserControl
{
    private JournalShortlist? _shortlist;
    private readonly LookupKeyboard _findJournalsKeyboard;

    public JournalShortlistCard()
    {
        InitializeComponent();
        _findJournalsKeyboard = new LookupKeyboard(this, FindJournalsPanel, FindJournalsButton, OverviewLookups.FindJournalsOpener, lookups => lookups.FindJournalsPanel);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_shortlist is not null)
        {
            _shortlist.FocusRequested -= OnFocusRequested;
        }

        _shortlist = DataContext as JournalShortlist;
        if (_shortlist is not null)
        {
            _shortlist.FocusRequested += OnFocusRequested;
        }

        _findJournalsKeyboard.Follow(_shortlist?.Lookups);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Source is not Visual source)
        {
            return;
        }

        if ((e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None) || (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift))
        {
            if (Within(source, "shortlist-row-header") is { } header && OpenMenu(header))
            {
                e.Handled = true;
            }
        }
    }

    // A double-click on a row's line opens its editor, as Edit... does (the
    // build item asks for it; 1.0.x's list has no double-click); one on the
    // row's buttons is theirs.
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 != 0
            || e.Source is not Visual source
            || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || Within(source, "shortlist-row-header") is not { DataContext: ShortlistRow row } header)
        {
            return;
        }

        for (Visual? at = source; at is not null && !ReferenceEquals(at, header); at = at.GetVisualParent())
        {
            if (at is Button)
            {
                return;
            }
        }

        if (row.EditCommand.CanExecute(null))
        {
            row.EditCommand.Execute(null);
        }

        e.Handled = true;
    }

    // The row's more menu, opened at its button while the button is on.
    private static bool OpenMenu(Control header)
    {
        Button? more = header.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == "MoreButton");
        if (more is not { IsEffectivelyEnabled: true, IsEffectivelyVisible: true, Flyout: { } menu })
        {
            return false;
        }

        menu.ShowAt(more);
        return true;
    }

    // The card asked for the keyboard: after the rows are laid out, the
    // control asked for takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, ShortlistFocusRequest request) =>
        Dispatcher.UIThread.Post(() => TakeFocus(request), DispatcherPriority.Background);

    private void TakeFocus(ShortlistFocusRequest request)
    {
        if (_shortlist is null || !IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        ShortlistRow? row = request.RowId is Guid id ? _shortlist.Rows.FirstOrDefault(item => item.Id == id) : null;
        CandidateEditor? editor = _shortlist.Editor;
        Control? target = request.Part switch
        {
            ShortlistFocus.Edit => Find("EditButton", row) ?? Find("MoreButton", row) ?? AddJournalButton,
            ShortlistFocus.More => Find("MoreButton", row) ?? Find("EditButton", row),
            ShortlistFocus.Add => AddJournalButton,
            ShortlistFocus.EditorJournal => Find("CandidateJournalBox", editor),
            ShortlistFocus.EditorOk => Find("CandidateOk", editor) ?? Find("CandidateCancel", editor),
            _ => null,
        };
        StoppedSave.Show(this, target, request.Part == ShortlistFocus.EditorOk ? ["CandidateUnfinished"] : []);
    }

    // The visible, enabled control of that name whose data context is the one given.
    private Control? Find(string name, object? context) =>
        context is null ? null
        : this.GetVisualDescendants().OfType<Control>().FirstOrDefault(control =>
            control.Name == name && ReferenceEquals(control.DataContext, context) && control.IsEffectivelyVisible && control.IsEffectivelyEnabled);

    // The nearest control at or above the source with that class, inside this view.
    private Control? Within(Visual source, string className)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Control control && control.Classes.Contains(className))
            {
                return control;
            }
        }

        return null;
    }
}
