using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Insights;

// Your Citations, the Insights page's fourth view (#91; build issue #433,
// build 18, CITATIONS; target map rows 14 and 48): today's tab
// (ManuscriptPipeline\Form1.Citations.vb), how the person's own published
// work has been cited, from OpenAlex, only when they update it. Showing the
// view sends nothing: the figures are the ones saved by the last update,
// read from the library's data folder through the session, and worked out
// on this computer with the core's own service (CitationMetricsService).
//
// What it keeps: the card's lines in today's words and order for each state
// (nothing saved and no ORCID iD marked as the person's, nothing saved,
// figures saved, a file that cannot be read, the example library, Work
// offline or the service turned off), the five figures with their
// definitions, where the figures are from and when, the citations by year,
// the table of the person's manuscripts with its columns, order and sort,
// Enter and a double-click opening the manuscript, the count of other
// works, the notes under the view, and the page's scope line and footnote
// hidden here. Update from OpenAlex... is off where today's is: in the
// example, without an iD, and while a setting keeps PaperRoute offline.
//
// What changes: Update from OpenAlex... opens today's window as a Stage
// panel in place of the card (UpdateCitationsStage, target map row 48), and
// the panel stays, with its run or its review, while another view or page
// shows; the button is also off, saying why, in a library that cannot be
// saved and while library work runs; and a visit begins on Your Citations
// while such a panel is open, so its review is found.
public sealed partial class InsightsViewModel
{
    // The name the button gives the Stage slot, for the keyboard's way back.
    public const string UpdateOpener = "Insights.Citations.Update";

    // The adapter of the open panel, which reads the library with the page.
    private UpdateCitationsStage? _update;
    private bool _hearsOnline;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCitationTiles))]
    private IReadOnlyList<CitationTile> _citationTiles = [];

    [ObservableProperty]
    private IReadOnlyList<CitationsLine> _citationLines = [];

    // Nothing is saved and no iD is marked: Open Authors & Affiliations
    // stands where Update from OpenAlex... would.
    [ObservableProperty]
    private bool _offersAuthors;

    [ObservableProperty]
    private bool _offersUpdate;

    // Why Update is off for the library itself: read-only, or at work.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCitationsWhyOff))]
    private string _citationsWhyOff = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOtherWorks))]
    private string _otherWorksLine = string.Empty;

    [ObservableProperty]
    private bool _hasCitedRows;

    // Raised once the update's panel has closed, with the name its opener
    // gave, so the view gives the keyboard back to the button.
    public event EventHandler<StageSlotClosedEventArgs>? UpdateClosed;

    public bool IsCitationsView => SelectedViewIndex == CitationsIndex;

    // The page's footnote is the other views' (:358).
    public bool HasFootnote => !IsCitationsView;

    // The card and its table, or the update's panel in their place.
    public bool IsCitationsCardShown => IsCitationsView && !Stage.IsOpen;

    public bool IsCitationsStageShown => IsCitationsView && Stage.IsOpen;

    public bool HasCitationTiles => CitationTiles.Count > 0;

    public bool HasCitationsWhyOff => CitationsWhyOff.Length > 0;

    public bool HasOtherWorks => OtherWorksLine.Length > 0;

    public string CitationsCardName => InsightsWords.CitationsCardName;

    public string UpdateCitationsText => InsightsWords.UpdateButton;

    public string OpenAuthorsText => InsightsWords.OpenAuthors;

    public string CitedHeading => InsightsWords.CitedHeading;

    public string CitationsNotes => InsightsWords.CitationsNotes;

    // The person's manuscripts whose DOI is a confirmed work's.
    public InsightsTable Cited { get; } = InsightsTables.Citations();

    // The page's one Stage panel: Update from OpenAlex.
    public StageSlot Stage { get; private set; } = null!;

    // Where an update asks, the app's own unless a test gives another
    // (today's CitationsUpdateForm takes its source the same way).
    public Func<ICitationSource>? CitationSource { get; set; }

    private void CreateCitations()
    {
        Stage = new StageSlot(_services, InsightsWords.PageTitle);
        Stage.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageSlot.IsOpen))
            {
                OnPropertyChanged(nameof(IsCitationsCardShown));
                OnPropertyChanged(nameof(IsCitationsStageShown));
            }
        };
        Stage.Closed += (_, e) =>
        {
            _update = null;
            ReadUpdate();
            UpdateClosed?.Invoke(this, e);
        };
    }

    // UpdateCitations (:331-378): today's window, as the page's Stage panel.
    [RelayCommand(CanExecute = nameof(CanUpdateCitations))]
    private void UpdateCitations()
    {
        if (!CanUpdateCitations())
        {
            return;
        }

        var adapter = new UpdateCitationsStage(_services.Session, new CitationsDoor(_services.Session), OwnOrcid(), CitationSource);
        if (Stage.Open(adapter, UpdateOpener))
        {
            _update = adapter;
        }
    }

    // Today's test (:104), and the library's own: it can be saved, and no
    // library work runs.
    private bool CanUpdateCitations() =>
        _services.Session.Kind != LibraryKind.Example
        && OwnOrcid().Length > 0
        && _services.Online.BlockReason(OnlineServiceCatalog.Citations) is null
        && LibraryWrites.MayWriteNow(_services);

    // ShowOwnAuthorRecord (:321-327): Authors & Affiliations, and what to
    // do there in the window's line.
    [RelayCommand]
    private async Task OpenAuthorsAsync()
    {
        if (await _services.Navigator.GoAsync(new PageRequest(PageKey.Library, Section: "Authors")))
        {
            _services.Interactions.Notice(InsightsWords.MarkYourself);
        }
    }

    // Enter or a double-click on the table opens the manuscript (:289-297).
    [RelayCommand]
    private async Task OpenCitedManuscriptAsync(InsightsRow? row)
    {
        if (row is InsightsCitationRow cited)
        {
            await _services.Navigator.GoAsync(PageRequest.ManuscriptAt(cited.ManuscriptId));
        }
    }

    [RelayCommand]
    private Task OpenSelectedCitedManuscriptAsync() => OpenCitedManuscriptAsync(Cited.SelectedRow);

    // A visit begins on Your Journals, unless an update's panel is open.
    private int CitationsVisitIndex() => Stage.IsOpen ? CitationsIndex : JournalsIndex;

    private void CitationsShown()
    {
        if (!_hearsOnline)
        {
            _services.Online.Changed += OnOnlineChanged;
            _hearsOnline = true;
        }

        CitationsFollowLibrary();
        CitationsViewChanged();
    }

    private void CitationsHidden()
    {
        if (_hearsOnline)
        {
            _services.Online.Changed -= OnOnlineChanged;
            _hearsOnline = false;
        }

        // The panel stays as it is: its run goes on (StageSlot).
        Stage.Hidden();
    }

    // The panel is in sight only on its own view: a run that ends while
    // another view shows is said in the window's line, as one that ends
    // while another page shows.
    private void CitationsViewChanged()
    {
        if (IsCitationsView)
        {
            Stage.Shown();
        }
        else
        {
            Stage.Hidden();
        }
    }

    // The open panel reads the library again. It was opened for the iD then
    // marked as the person's; today's window held the app, so that iD could
    // not change under it. Here it can (Authors & Affiliations is a page
    // away), and a panel for another iD would ask about, and save, the works
    // of an iD the person no longer calls theirs: it closes, and says so.
    private void CitationsFollowLibrary()
    {
        if (_update is not { } update || _services.Busy.IsLibraryBusy)
        {
            return;
        }

        if (update.Orcid != OwnOrcid())
        {
            Stage.Abandon();
            _services.Interactions.Notice(InsightsWords.UpdateClosedForAnotherOrcid);
            return;
        }

        update.ReadLibrary();
    }

    private void CitationsFollowBusy() => ReadUpdate();

    // Work offline or the service's switch changed (the rail's Online
    // button, or Settings): the card's lines say so at once.
    private void OnOnlineChanged(object? sender, EventArgs e)
    {
        if (IsCitationsView && HasFigures && !_services.Busy.IsLibraryBusy)
        {
            FillCitations(_services.Session.Manuscripts);
        }
        else
        {
            ReadUpdate();
        }
    }

    // Whether Update may be pressed now, and the library's reason if not.
    private void ReadUpdate()
    {
        bool othersAllow = _services.Session.Kind != LibraryKind.Example
            && OwnOrcid().Length > 0
            && _services.Online.BlockReason(OnlineServiceCatalog.Citations) is null;
        CitationsWhyOff = othersAllow && OffersUpdate ? LibraryWrites.WhyNotNow(_services) : string.Empty;
        UpdateCitationsCommand.NotifyCanExecuteChanged();
    }

    // CreateCitationsView (:44-246), from the figures saved last.
    private void FillCitations(IReadOnlyList<Manuscript> manuscripts)
    {
        SavedCitations saved = _services.Session.ReadCitations();
        CitationSnapshot? snapshot = saved.Snapshot;
        bool isExample = _services.Session.Kind == LibraryKind.Example;
        string orcid = OwnOrcid();
        OnlineBlockReason? blocked = _services.Online.BlockReason(OnlineServiceCatalog.Citations);
        var lines = new List<CitationsLine>();
        IReadOnlyList<CitationTile> tiles = [];
        var rows = new List<InsightsCitationRow>();
        string others = string.Empty;

        // Why Update is off, when a setting turned it off (:92-98).
        void AddBlocked()
        {
            if (blocked is { } reason && !isExample)
            {
                lines.Add(new CitationsLine(
                    reason == OnlineBlockReason.WorkOffline ? InsightsWords.CitationsOffline : InsightsWords.CitationsTurnedOff,
                    CitationsTone.Notice));
            }
        }

        if (saved.Unreadable)
        {
            lines.Add(new CitationsLine(InsightsWords.CitationsUnreadable, CitationsTone.Notice));
        }

        bool needsOrcidFirst = snapshot is null && !isExample && orcid.Length == 0;
        if (needsOrcidFirst)
        {
            lines.Add(new CitationsLine(InsightsWords.CitationsNeedOrcid));
        }
        else if (snapshot is null)
        {
            lines.Add(new CitationsLine(InsightsWords.CitationsIntroduction(orcid)));
            if (isExample)
            {
                lines.Add(new CitationsLine(InsightsWords.ExampleHasNoCitations, CitationsTone.Note));
            }

            AddBlocked();
        }
        else
        {
            int retrievalYear = (snapshot.RetrievedUtc ?? _services.Session.Today).Year;
            CitationSummary summary = CitationMetricsService.Summarize(snapshot.Works, retrievalYear);
            CultureInfo culture = CultureInfo.CurrentCulture;
            tiles =
            [
                new CitationTile(summary.Citations.ToString("N0", culture), "Citations", InsightsWords.CitationsTileNote, "Citations"),
                new CitationTile(summary.HIndex.ToString(culture), "h-index", CitationMetricsService.HDefinition, "H"),
                new CitationTile(summary.I10Index.ToString(culture), "i10-index", CitationMetricsService.I10Definition, "I10"),
                new CitationTile(summary.GIndex.ToString(culture), "g-index", CitationMetricsService.GDefinition, "G"),
                new CitationTile(summary.MQuotient.HasValue ? summary.MQuotient.Value.ToString("N2", culture) : "\u2013", "m-quotient", CitationMetricsService.MDefinition, "M"),
            ];

            lines.Add(new CitationsLine(InsightsWords.CitationsSource(snapshot, summary.Works), CitationsTone.Note));
            if (!isExample && snapshot.Orcid.Length > 0 && orcid.Length > 0 && snapshot.Orcid != orcid)
            {
                lines.Add(new CitationsLine(InsightsWords.AnotherOrcid(orcid), CitationsTone.Notice));
            }

            lines.Add(new CitationsLine(InsightsWords.CitationsByYear(CitationMetricsService.PerYear(snapshot.Works, retrievalYear), retrievalYear)));
            AddBlocked();
            if (isExample)
            {
                lines.Add(new CitationsLine(InsightsWords.ExampleDoesNotUpdate, CitationsTone.Note));
            }
            else if (orcid.Length == 0)
            {
                lines.Add(new CitationsLine(InsightsWords.NeedOrcidToUpdate, CitationsTone.Note));
            }

            // The person's manuscripts, joined by DOI: any version's DOI
            // finds the work, since the preprint may stand for the article.
            var byDoi = new Dictionary<string, CitedWork>(StringComparer.Ordinal);
            foreach (CitedWork work in snapshot.Works)
            {
                foreach (string doi in work.VersionDois.Prepend(work.Doi).Where(item => item.Length > 0))
                {
                    byDoi.TryAdd(doi, work);
                }
            }

            var trackedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Manuscript manuscript in manuscripts
                .Where(item => item is not null)
                .OrderByDescending(RouteAnalyticsService.PublishedDateOf))
            {
                if (byDoi.TryGetValue(CitationKeys.Doi(manuscript.Metadata?.Doi ?? string.Empty), out CitedWork? work))
                {
                    rows.Add(new InsightsCitationRow(manuscript, work, retrievalYear, _services.Session.Today));
                    trackedKeys.Add(CitationKeys.ForWork(work));
                }
            }

            int untracked = snapshot.Works.Count(item => !trackedKeys.Contains(CitationKeys.ForWork(item)));
            if (untracked > 0)
            {
                others = InsightsWords.OtherWorks(untracked);
            }
        }

        CitationTiles = tiles;
        CitationLines = lines;
        OffersAuthors = needsOrcidFirst;
        OffersUpdate = !needsOrcidFirst;
        Cited.Fill(rows);
        HasCitedRows = rows.Count > 0;
        OtherWorksLine = others;
        ReadUpdate();
    }

    // The ORCID iD of the author marked "This is me", normalized, or ""
    // (OwnOrcid, Form1.Publications.vb:25-29; OwnOrcidNormalized, :33-40).
    private string OwnOrcid()
    {
        string value = (_services.Session.AuthorLibrary?.Authors ?? [])
            .FirstOrDefault(author => author is not null && author.IsMe && !string.IsNullOrWhiteSpace(author.Orcid))?.Orcid ?? string.Empty;
        try
        {
            return value.Length == 0 ? string.Empty : OrcidIdentifierService.NormalizeAndValidate(value);
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
    }
}
