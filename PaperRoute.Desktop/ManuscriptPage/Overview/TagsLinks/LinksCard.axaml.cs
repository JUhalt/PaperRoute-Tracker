using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.TagsLinks;

// The Overview's Links card (LinksCard.axaml), its data context the card's
// ManuscriptLinks. Besides its bindings, a double-click on a related link's
// row opens its editor, as Edit does (ManuscriptLinksForm.vb:407). And it
// puts the keyboard where the card asks, once the rows are laid out: in one
// of the card's three boxes, on a row's Edit, on Add Link, or in the open
// editor's label or address box or on its Done.
public partial class LinksCard : UserControl
{
    private ManuscriptLinks? _links;
    private bool _attached;

    public LinksCard()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Follow(DataContext as ManuscriptLinks);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Follow(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_attached)
        {
            Follow(DataContext as ManuscriptLinks);
        }
    }

    private void Follow(ManuscriptLinks? links)
    {
        if (_links is not null)
        {
            _links.FocusRequested -= OnFocusRequested;
        }

        _links = links;
        if (_links is not null)
        {
            _links.FocusRequested += OnFocusRequested;
        }
    }

    // A double-click on a row's line opens its editor, as Edit does; one on
    // the row's buttons is theirs.
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 != 0
            || e.Source is not Visual source
            || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || Within(source, "links-row-header") is not { DataContext: LinkRow row } header)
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

    // The card asked for the keyboard: after the rows are laid out, the
    // control asked for takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, LinksFocusRequest request) =>
        Dispatcher.UIThread.Post(() => TakeFocus(request), DispatcherPriority.Background);

    private void TakeFocus(LinksFocusRequest request)
    {
        if (_links is null || !IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        LinkRow? row = request.RowId is Guid id ? _links.Rows.FirstOrDefault(item => item.Id == id) : null;
        LinkEditor? editor = _links.Editor;
        Control? target = request.Part switch
        {
            LinksFocus.ManuscriptUrl => ManuscriptUrlBox,
            LinksFocus.PreprintDoi => PreprintDoiBox,
            LinksFocus.PreprintUrl => PreprintUrlBox,
            LinksFocus.Edit => Find("EditLinkButton", row) ?? Find("OpenLinkButton", row) ?? AddLinkButton,
            LinksFocus.Add => AddLinkButton,
            LinksFocus.EditorLabel => Find("LinkLabelBox", editor),
            LinksFocus.EditorUrl => Find("LinkUrlBox", editor),
            LinksFocus.EditorDone => Find("LinkDone", editor) ?? Find("LinkCancel", editor),
            _ => null,
        };
        StoppedSave.Show(this, target, request.Part switch
        {
            LinksFocus.ManuscriptUrl => ["ManuscriptUrlProblem"],
            LinksFocus.PreprintDoi => ["PreprintDoiProblem"],
            LinksFocus.PreprintUrl => ["PreprintUrlProblem"],
            LinksFocus.EditorLabel => ["LinkLabelProblem"],
            LinksFocus.EditorUrl => ["LinkUrlProblem"],
            LinksFocus.EditorDone => ["LinkUnfinished"],
            _ => [],
        });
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
