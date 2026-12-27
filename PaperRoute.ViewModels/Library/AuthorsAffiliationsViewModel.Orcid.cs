using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Library;

// ORCID... (#430, build 15, LIBORCID; target map row 68): today's button
// between Edit and Delete (AuthorLibraryForm.vb:276-280, 622-665) opens the
// ORCID public-profile import for the author selected, as the view's one
// Stage panel, in the Authors panel's place instead of a window over it
// (OrcidImportStage says what the panel keeps).
//
// While the panel is open the list, the other tab, Add Author, Edit and
// Delete wait, as today's window held the form. The panel is the view's: a
// lookup goes on, and a review waits, while another page or the Manuscripts
// view shows, and the view comes back as it was left. What Apply Selected
// keeps is saved at once, like every other change of this view, so the
// panel never holds unsaved edits: closing it, Esc and leaving the page ask
// nothing.
//
// The button is off, as Edit is, with no author selected (today's "Select
// an author first." box) and while the Authors panel holds unsaved edits;
// and, saying why on the page, where the import could not finish: in a
// library that cannot be saved, while library work runs (WhyNotLine), and
// while the ORCID import may not go online (Work offline, or turned off in
// Settings; OrcidWhyOff).
public sealed partial class AuthorsAffiliationsViewModel
{
    // Today's button (AuthorLibraryForm.vb:277).
    public const string OrcidText = "ORCID...";

    // The name the view finds the button by, to give the keyboard back.
    public const string OrcidOpener = "Library.Authors.Orcid";

    // The view's one Stage panel.
    public StageSlot Stage { get; private set; } = null!;

    // Where a lookup asks, the app's own unless a test gives another
    // (today's OrcidLookupForm._client).
    public Func<string, CancellationToken, Task<OrcidProfileSuggestion>>? OrcidLookup { get; set; }

    // Why ORCID... may not go online now; empty while it may.
    public string OrcidWhyOff => _services.Online.BlockedMessage(OnlineServiceCatalog.OrcidImport) ?? string.Empty;

    public bool HasOrcidWhyOff => OrcidWhyOff.Length > 0;

    private void CreateOrcid()
    {
        Stage = new StageSlot(_services, LibraryViewModel.PageTitle);
        Stage.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageSlot.IsOpen))
            {
                Refresh();
            }
        };
    }

    // OpenSelectedAuthorOrcid (:622-665): the panel for the author selected.
    // An Authors panel open with nothing edited closes for it.
    [RelayCommand(CanExecute = nameof(CanOpenOrcid))]
    private void OpenOrcid()
    {
        if (!CanOpenOrcid() || SelectedAuthorRecord() is not { } author)
        {
            return;
        }

        var adapter = new OrcidImportStage(
            _services.Session,
            new AuthorImportDoor(_services.Session, _services.Interactions),
            author,
            OpenProfileAsync,
            OrcidLookup);
        adapter.ApplyEnded += (_, _) => Fill();
        CloseAuthor();
        Stage.Open(adapter, OrcidOpener);
    }

    // Open Profile's link; a browser that did not open is said in the
    // window's line too, beside the button under a long review.
    private async Task<bool> OpenProfileAsync(Uri address)
    {
        bool opened = await _services.Interactions.Dialogs.OpenLinkAsync(address);
        if (!opened)
        {
            _services.Interactions.Notice(OrcidImportStage.CouldNotOpenProfile);
        }

        return opened;
    }

    private bool CanOpenOrcid() =>
        MayChange && IsAuthorListEnabled && !IsAddingAuthor && SelectedAuthor is not null && !HasOrcidWhyOff;

    // The gate changed in Settings while the view is shown (Shown, Hidden).
    private void OnOnlineChanged(object? sender, EventArgs e) => RefreshOrcid();

    private void RefreshOrcid()
    {
        OnPropertyChanged(nameof(OrcidWhyOff));
        OnPropertyChanged(nameof(HasOrcidWhyOff));
        OpenOrcidCommand.NotifyCanExecuteChanged();
    }
}
