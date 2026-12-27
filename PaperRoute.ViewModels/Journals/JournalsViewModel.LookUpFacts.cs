using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Journals;

// Look Up Facts... (#431, build 16, JOURNALFACTS; target map row 77): today's
// button of the facts card (JournalFactsCard.vb:113-134) and what the
// Journals window did with it (JournalLibraryForm.vb:656-730), as the page's
// one Stage panel, shown in the journal's panel in place of its fields.
//
// As today: the button says Refresh Facts... for a journal that has looked-up
// facts; it is off, with the gate's sentence under it, while Work offline is
// on or the service is turned off; a fictional journal of the example library
// says that it is in no index; and what the person keeps is saved at once.
// While the panel is open the list, the search, Add Journal and Delete wait,
// as today's dialog held the window. New: the button is also off, saying why,
// in a library that cannot be saved, while library work runs, and while the
// journal's panel holds changes that are not saved, because the look-up saves
// the journal as the library holds it.
public sealed partial class JournalsViewModel
{
    public const string LookUpFactsText = "Look Up Facts...";
    public const string RefreshFactsText = "Refresh Facts...";
    public const string LookUpFactsToolTip = "Look up this journal in DOAJ and OpenAlex, two open indexes. You see what was found before anything is saved.";
    public const string NothingLookedUp = "Nothing looked up yet. PaperRoute can look up this journal in DOAJ and OpenAlex, two open indexes, by its ISSN or name. You see what was found before anything is saved, and it only fills empty fields.";
    public const string FictionalJournal = "Fictional journals aren't in any index. Add a real journal to try this.";
    public const string SaveChangesFirst = "Save or cancel your changes to this journal first. Looking facts up saves the journal as the library holds it.";

    // The button's name for the view, which gives the keyboard back to it.
    public const string LookUpFactsId = "LookUpFacts";

    // The page's one Stage panel.
    public StageSlot Stage { get; private set; } = null!;

    // Where a look-up asks, the app's own unless a test gives another.
    public Func<IJournalFactsSource>? FactsSource { get; set; }

    public bool IsStageOpen => Stage.IsOpen;

    // The journal's fields show: not while the Stage panel has their place.
    public bool AreFieldsShown => IsDetailOpen && !Stage.IsOpen;

    // The button shows for a journal of the library, not for a new one.
    public bool IsLookUpFactsShown => !IsAdding && Selected() is not null;

    public string LookUpFactsLabel =>
        !IsAdding && Selected() is { } journal && HasLookedUpFacts(journal) && !HasExampleFacts(journal) ? RefreshFactsText : LookUpFactsText;

    // Why the button is off; empty when it may be pressed.
    public string WhyNoLookUpFacts =>
        WhyNotLine is { Length: > 0 } line ? line
        : Editor.IsEdited ? SaveChangesFirst
        : _services.Online.BlockedMessage(OnlineServiceCatalog.JournalFacts) ?? string.Empty;

    // The button's tooltip and help: why it is off, else what it does.
    public string LookUpFactsHelp => WhyNoLookUpFacts is { Length: > 0 } why ? why : LookUpFactsToolTip;

    // Under the button, as the card's blocked line: why it is off, unless the
    // page's own line already says it.
    public string LookUpFactsLine => WhyNotLine.Length > 0 ? string.Empty : WhyNoLookUpFacts;

    public bool HasLookUpFactsLine => LookUpFactsLine.Length > 0;

    private void CreateLookUpFacts()
    {
        Stage = new StageSlot(_services, PageTitle);
        Stage.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageSlot.IsOpen))
            {
                Refresh();
            }
        };

        // What was saved shows in the list and the panel.
        Stage.Closed += (_, _) =>
        {
            KeepSelectedListed();
            Fill();
        };
    }

    // A look-up can change the publisher or the ISSNs the search found the
    // journal by: the search is cleared then, as after the page's own Save, so
    // that the journal stays selected and its panel open.
    private void KeepSelectedListed()
    {
        if (Selected() is { } journal && !JournalRules.Finds(journal, SearchText))
        {
            SearchText = string.Empty;
        }
    }

    [RelayCommand(CanExecute = nameof(CanLookUpFacts))]
    private void LookUpFacts()
    {
        if (!CanLookUpFacts() || Selected() is not { } journal)
        {
            return;
        }

        if (_services.Session.Kind == LibraryKind.Example && HasExampleFacts(journal))
        {
            _services.Interactions.Notice(FictionalJournal);
            return;
        }

        var adapter = new LookUpFactsStage(_services.Session, journal.Id, new JournalSaveDoor(_services.Session, _services.Interactions), FactsSource);
        if (Stage.Open(adapter, LookUpFactsId) && Stage.Panel is { } panel)
        {
            adapter.Attach(panel);
        }
    }

    private bool CanLookUpFacts() => IsLookUpFactsShown && !IsSaving && !Stage.IsOpen && WhyNoLookUpFacts.Length == 0;

    private void ReadLookUpFacts()
    {
        // The journal left the library (a restore): its panel goes, unsaid. A
        // new journal, not in it yet, may be reading its author instructions.
        if (Stage.IsOpen && !IsDetailOpen)
        {
            Stage.Abandon();
        }

        foreach (string name in (string[])[nameof(IsStageOpen), nameof(AreFieldsShown), nameof(IsLookUpFactsShown), nameof(LookUpFactsLabel), nameof(WhyNoLookUpFacts), nameof(LookUpFactsHelp), nameof(LookUpFactsLine), nameof(HasLookUpFactsLine)])
        {
            OnPropertyChanged(name);
        }

        LookUpFactsCommand.NotifyCanExecuteChanged();
        ReadReadInstructions();
    }

    private void OnOnlineChanged(object? sender, EventArgs e) => ReadLookUpFacts();

    private static bool HasLookedUpFacts(JournalRecord journal) => (journal.Facts ?? []).Any(fact => fact is not null && !fact.EnteredByYou);

    private static bool HasExampleFacts(JournalRecord journal) =>
        (journal.Facts ?? []).Any(fact => fact is not null && string.Equals(fact.Source, JournalFactCatalog.ExampleSource, StringComparison.Ordinal));
}
