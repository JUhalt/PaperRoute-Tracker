using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The Overview's Target journal row (build 9's design O1 and J1; target map
// 5c: Journal, Preprint & Links, row 62, merges into the Overview): the free
// text, typed straight into the working copy (TypedText, as the title is);
// the Journal Library link under it, which today's Journal, Preprint & Links
// window holds (ManuscriptLinksForm.vb:204-302, 569-774); and the shared
// chooser (JournalChooserViewModel) under the field.
//
// The link line says what Save will keep (ManuscriptRules.TargetJournalIdFor,
// today's rule at ManuscriptLinksForm.vb:1063-1083): typing other text drops
// the link from the line, typing the journal's name back brings it back
// (C-6), as the id stays in the working copy until Save. Clear link takes
// the id out and keeps the text. Open Homepage and Open Portal open the
// linked journal's addresses; one with no address, or with one PaperRoute
// will not open, is off and says why in today's words.
//
// This part also implements the section's partial methods for the four
// cards of the item (#424, OVERVIEW): this row, the revision deadline line
// (TargetJournalDeadline.cs), the File Drawer card (FileDrawerCard.cs) and
// the target journal notes card (JournalNotesCard.cs). Every field writes the
// working copy as it is typed; the one pending input is text typed in the
// chooser's open "Add a journal" form, which today's modal Edit journal
// window made a person finish first: Save stops on it and says so, the leave
// question covers it, and Discard and a No on leaving close the form.
public sealed partial class OverviewSection
{
    // The link line (ManuscriptLinksForm.vb:569-603).
    public const string NotLinked = "Not linked to the reusable journal library.";

    public const string LinkGone = "The linked journal record is no longer available.";

    public const string ClearLinkText = "Clear link";

    public const string OpenHomepageText = "Open Homepage";

    public const string OpenPortalText = "Open Portal";

    // Today's messages of Open Homepage and Open Portal (:738-772), here an
    // off button's reason.
    public const string NoHomepage = "This journal has no homepage URL saved.";

    public const string NoPortal = "This journal has no submission portal URL saved.";

    public const string UnsafeLink = "Only valid http:// and https:// links can be opened.";

    // The system would not open the address.
    public const string CouldNotOpenLink = "PaperRoute could not open the link.";

    // Save stopped on the chooser's form, in the words of the Authors
    // section's New person (NewPersonForm.Unfinished), under the form's name.
    public const string JournalFormField = "TargetJournal.NewJournal";

    public const string JournalFormUnfinished = "Choose Add to keep this journal, or Cancel.";

    private TypedText? _targetJournalText;
    private JournalChooserViewModel? _chooser;
    private string _linkMessage = string.Empty;

    // The Target journal box's text.
    public TypedText TargetJournalText => _targetJournalText ??= new TypedText(_frame.Copy, TypedField.TargetJournal);

    // The Journal Library chooser under the field: choosing writes the
    // journal's name, its id and the stamp (WorkingCopy.ChooseTargetJournal).
    public JournalChooserViewModel Chooser => _chooser ??= MakeChooser();

    // The link Save keeps, linked journal or not.
    public bool IsLinked => KeptLink() is not null;

    // The link Save keeps names a journal the library holds.
    public bool HasLinkedJournal => LinkedJournal() is not null;

    // "Linked to <journal> in the Journal Library", today's two other states.
    public string LinkLine =>
        KeptLink() is null ? NotLinked
        : LinkedJournal() is { } journal ? "Linked to " + (journal.Name ?? string.Empty).Trim() + " in the Journal Library"
        : LinkGone;

    // Why a control that writes is off now: the library cannot be saved (the
    // frame's line, ReadOnlyLine on a snapshot), or a save or
    // library work runs; else empty.
    public string WhyNoWrite =>
        IsReadOnly || !_frame.IsLoaded ? (_frame.WhyReadOnly is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine)
        : _frame.IsSaving || _frame.IsLibraryBusy ? LibrarySaveReport.SavingText
        : string.Empty;

    public string ClearLinkHint => WhyNoWrite;

    public string HomepageHint => AddressHint(LinkedJournal()?.HomepageUrl, NoHomepage);

    public string PortalHint => AddressHint(LinkedJournal()?.SubmissionPortalUrl, NoPortal);

    // Under the buttons: an address the system would not open.
    public string LinkMessage
    {
        get => _linkMessage;
        private set
        {
            if (SetProperty(ref _linkMessage, value))
            {
                OnPropertyChanged(nameof(HasLinkMessage));
            }
        }
    }

    public bool HasLinkMessage => LinkMessage.Length > 0;

    // Clear link: the id leaves the working copy; the text stays.
    [RelayCommand(CanExecute = nameof(CanClearLink))]
    private void ClearLink()
    {
        if (CanClearLink())
        {
            _frame.Copy.Edit(working => working.TargetJournalId = null);
        }
    }

    private bool CanClearLink() => IsLinked && WhyNoWrite.Length == 0;

    [RelayCommand(CanExecute = nameof(CanOpenHomepage))]
    private Task OpenHomepage() => OpenAddressAsync(LinkedJournal()?.HomepageUrl);

    private bool CanOpenHomepage() => HomepageHint.Length == 0 && HasLinkedJournal;

    [RelayCommand(CanExecute = nameof(CanOpenPortal))]
    private Task OpenPortal() => OpenAddressAsync(LinkedJournal()?.SubmissionPortalUrl);

    private bool CanOpenPortal() => PortalHint.Length == 0 && HasLinkedJournal;

    // The trimmed address through the page's window (IPageInteractions);
    // the line under the buttons says when it did not open.
    private async Task OpenAddressAsync(string? address)
    {
        LinkMessage = string.Empty;
        if (address is null || !UrlSafetyService.IsSafeHttpUrl(address))
        {
            LinkMessage = UnsafeLink;
            return;
        }

        if (!await _frame.PageInteractions.OpenLinkAsync(new Uri(address.Trim(), UriKind.Absolute)))
        {
            LinkMessage = CouldNotOpenLink;
        }
    }

    // A linked journal's address: none saved, or not one PaperRoute opens.
    private string AddressHint(string? address, string none) =>
        LinkedJournal() is null ? string.Empty
        : string.IsNullOrWhiteSpace(address) ? none
        : !UrlSafetyService.IsSafeHttpUrl(address) ? UnsafeLink
        : string.Empty;

    private Guid? KeptLink()
    {
        Manuscript working = _frame.Copy.Working;
        return ManuscriptRules.TargetJournalIdFor(working.TargetJournalId, _frame.Copy.Stamps.TargetJournal, (working.TargetJournal ?? string.Empty).Trim(), _frame.Copy.Library.Journals);
    }

    private JournalRecord? LinkedJournal() => JournalById(KeptLink());

    private JournalRecord? JournalById(Guid? id) =>
        id is Guid wanted ? (_frame.Copy.Library.Journals ?? []).FirstOrDefault(journal => journal is not null && journal.Id == wanted) : null;

    // == The section's partial methods, for the item's four cards ==

    partial void RefreshOverviewCards()
    {
        OnPropertyChanged(nameof(IsLinked));
        OnPropertyChanged(nameof(HasLinkedJournal));
        OnPropertyChanged(nameof(LinkLine));
        OnPropertyChanged(nameof(HomepageHint));
        OnPropertyChanged(nameof(PortalHint));
        RefreshCommands();
        RefreshDeadline();
        RefreshFileDrawer();
        RefreshJournalNotes();
    }

    // A save, library work or a load changes what may be written now.
    partial void FrameChangedForOverviewCards(string? property)
    {
        switch (property)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
            case nameof(ManuscriptEditorViewModel.IsSaving):
            case nameof(ManuscriptEditorViewModel.IsLibraryBusy):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
                RefreshCommands();
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                if (_frame.Problems.Any(problem => problem.Field == JournalFormField))
                {
                    _chooser?.ShowUnfinished(JournalFormUnfinished, focus: _frame.Problems[0].Field == JournalFormField);
                }

                break;
        }
    }

    // Typed text in the chooser's open form is pending input.
    partial void HasPendingInOverviewCards(ref bool pending) => pending |= _chooser?.HasFormInput == true;

    // Save stops while the form holds typed text: it is added or cancelled first.
    partial void ProblemsOfOverviewCards(List<FieldProblem> found)
    {
        if (_chooser?.HasFormInput == true)
        {
            found.Add(new FieldProblem(JournalFormField, JournalFormUnfinished));
        }
    }

    // Discard, a load and a No on leaving: the chooser closes and the line
    // under the buttons goes.
    partial void ClearPendingOfOverviewCards()
    {
        _chooser?.CloseCommand.Execute(null);
        LinkMessage = string.Empty;
    }

    // The chooser, its form's typed text followed as the section's pending input.
    private JournalChooserViewModel MakeChooser()
    {
        JournalChooserViewModel chooser = JournalChooserViewModel.Over(_frame.Copy, () => WhyNoWrite, _frame.Copy.ChooseTargetJournal, () => _frame.Editors.WhyWaits);
        chooser.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(JournalChooserViewModel.HasFormInput))
            {
                RaisePendingChanged();
            }
        };
        _frame.Editors.Join(chooser, nameof(JournalChooserViewModel.IsOpen), () => chooser.IsOpen, PageEditors.FinishOrCancel(Title));
        _frame.Editors.Changed += (_, _) => chooser.Refresh();
        return chooser;
    }

    private void RefreshCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        OnPropertyChanged(nameof(ClearLinkHint));
        ClearLinkCommand.NotifyCanExecuteChanged();
        OpenHomepageCommand.NotifyCanExecuteChanged();
        OpenPortalCommand.NotifyCanExecuteChanged();
        _chooser?.Refresh();
    }
}
