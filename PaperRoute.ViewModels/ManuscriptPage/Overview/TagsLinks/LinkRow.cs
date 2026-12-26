using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

// One related link as its row shows it (ManuscriptLinksForm.vb:376-453): the
// text of 1.0.x's list ("Label — URL", ManuscriptExternalLink.ToString), and
// its Open, Edit and Delete, each named for the link. A row stands for the
// link's id, never the link object, because Working is a new object graph
// after each load, discard and save.
public sealed partial class LinkRow : ObservableObject
{
    private readonly ManuscriptLinks _card;
    private string _url = string.Empty;
    private string _subject = string.Empty;

    [ObservableProperty]
    private string _text = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private LinkEditor? _editor;

    internal LinkRow(ManuscriptLinks card, Guid id)
    {
        _card = card;
        Id = id;
    }

    public Guid Id { get; }

    public bool IsEditing => Editor is not null;

    public string OpenName => TagsLinksTexts.OpenName(_subject);

    public string EditName => TagsLinksTexts.EditName(_subject);

    public string DeleteName => TagsLinksTexts.DeleteName(_subject);

    // Edit and Delete are on while the card may change the links.
    public bool CanAct => _card.CanAct;

    // Why they are off now: the library cannot be written, or an editor of
    // the page is open.
    public string WhyOff => _card.WhyWaits;

    // Why Open is off: the address is not one PaperRoute opens.
    public string OpenHint => UrlSafetyService.IsSafeHttpUrl(_url) ? string.Empty : OverviewSection.UnsafeLink;

    // The row as the working copy holds the link.
    internal void Show(ManuscriptExternalLink link)
    {
        _url = link.Url ?? string.Empty;
        _subject = string.IsNullOrWhiteSpace(link.Label) ? _url.Trim() : link.Label.Trim();
        Text = link.ToString() ?? string.Empty;
        OnPropertyChanged(nameof(OpenName));
        OnPropertyChanged(nameof(EditName));
        OnPropertyChanged(nameof(DeleteName));
        OnPropertyChanged(nameof(OpenHint));
        NotifyCommands();
    }

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanAct));
        OnPropertyChanged(nameof(WhyOff));
        OpenCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
    }

    // Open (OpenLink, :1022-1055): the address in the system's browser.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task Open() => _card.OpenAsync(_url);

    private bool CanOpen() => OpenHint.Length == 0;

    // Edit (and a double-click on the row): the editor opens under the row.
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Edit() => _card.OpenEditor(this);

    // Delete (DeleteLink, :995-1019): at once, as in 1.0.x, which asks nothing.
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Delete() => _card.Delete(this);
}
