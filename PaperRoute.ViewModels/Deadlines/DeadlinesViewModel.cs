using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Deadlines;

// The Deadlines page (#432, build 17; target map rows 7 and 49): what needs
// action, and when (Form1.Deadlines.vb:13-477). Built from the library by
// DeadlineService on each visit and each change; it stores nothing itself.
// Four counts across the top that ignore the filters; the kind chips; the
// list in groups, Overdue, Today, Next 7 days, Later, No date, and Done
// collapsed behind Show; each row with its actions.
//
// Each visit begins as today's kept page did (OpenDeadlinesPage, :44-64): no
// filter text, the list at its top; the kind chosen with a chip and whether
// Done is shown carry over. The filter applies at once, as today's
// TextChanged does. Nothing reads the library while library work runs: a
// fill asked for then waits for the LibraryChanged after the work.
//
// Every action that changes a record changes the record that owns the row,
// in place, and saves the library through LibrarySaveReport.ChangeAndSaveAsync
// (Postpone and Set Deadline through the date choices inline in the row,
// Clear Follow-up after its question, Done; the reminders, the calendar export
// and the publication matches are DeadlinesViewModel.Reminders.cs's); a refused save takes the change
// back, so the row stays as it was. On a library that cannot be saved, and
// while library work runs, those actions are off and say why with the
// read-only rule's line (LibraryWrites.WhyNotNow). Open goes through the
// navigator: a submission's row lands on the manuscript's Submissions
// section when the page has it (ShowSection answers false while it does not).
// The dates are those of the session's day (ILibrarySession.Today), fixed
// when the session starts, as the Board's are.
public sealed partial class DeadlinesViewModel : ObservableObject, IPage
{
    private static readonly DeadlineGroup[] s_openGroups =
        [DeadlineGroup.Overdue, DeadlineGroup.Today, DeadlineGroup.Next7Days, DeadlineGroup.Later, DeadlineGroup.NoDate];

    private readonly ShellServices _services;
    private readonly ILibrarySession _session;

    private bool _listening;
    private bool _resetting;
    private DeadlineKind? _kind;
    private bool _showDone;

    // The row whose date choices are open, and the choices, kept across fills.
    private string? _postponingKey;
    private DeadlinePostponeViewModel? _postponing;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<DeadlineEntryViewModel> _entries = [];

    // A fill was asked for while library work ran.
    [ObservableProperty]
    private bool _isFillWaiting;

    // Fills so far; tests read it.
    [ObservableProperty]
    private int _fillCount;

    public DeadlinesViewModel(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        _session = services.Session;
        var toggle = new RelayCommand<DeadlineChipViewModel>(ToggleChip);
        Chips =
        [
            new("All", null, toggle),
            new("Revisions", DeadlineKind.Revision, toggle),
            new("Follow-ups", DeadlineKind.FollowUp, toggle),
            new("Reminders", DeadlineKind.Reminder, toggle),
            new("Preparation", DeadlineKind.Preparation, toggle),
            new("Publications", DeadlineKind.Publication, toggle),
        ];
        Glance = [.. Enumerable.Range(0, 4).Select(index => new DeadlineGlanceTileViewModel(index))];
        ToggleDoneCommand = new RelayCommand(ToggleDone);
        Description = DeadlineWords.Description(_session.Today);
    }

    // Raised as each visit begins: the view scrolls the list to its top.
    public event EventHandler? VisitStarted;

    // Raised just before the list's lines are replaced, so the view can tell
    // whether the keyboard was in the list and put it back on the current stop.
    public event EventHandler? Refilling;

    // Raised once the date choices of a row have opened or closed: the view
    // moves the keyboard into them, or back to their row.
    public event EventHandler<DeadlineRowViewModel>? PostponeOpened;

    public event EventHandler<DeadlineRowViewModel>? PostponeClosed;

    public string Title => DeadlineWords.PageTitle;

    public string FilterPlaceholder => DeadlineWords.FilterPlaceholder;

    public string FilterName => DeadlineWords.FilterName;

    public string ListName => DeadlineWords.ListName;

    public string GlanceName => DeadlineWords.GlanceName;

    public string ChipsName => DeadlineWords.ChipsName;

    public string ExportCalendarText => DeadlineWords.ExportCalendarText;

    public string ExportCalendarHelp => DeadlineWords.ExportCalendarHelp;

    public string AddReminderText => DeadlineWords.AddReminderText;

    public string AddReminderName => DeadlineWords.AddReminderName;

    // All, Revisions, Follow-ups, Reminders, Preparation, Publications.
    public IReadOnlyList<DeadlineChipViewModel> Chips { get; }

    // Overdue, due today, in the next 7 days, without a date.
    public IReadOnlyList<DeadlineGlanceTileViewModel> Glance { get; }

    public IRelayCommand ToggleDoneCommand { get; }

    public IEnumerable<DeadlineRowViewModel> Rows => Entries.OfType<DeadlineRowViewModel>();

    // The keyboard's stops in order: the rows, then the Done line.
    public IReadOnlyList<DeadlineEntryViewModel> Stops => [.. Entries.Where(entry => entry.IsStop)];

    public DeadlineEntryViewModel? Current => Entries.FirstOrDefault(entry => entry.IsCurrent);

    // The kind a chip filters by; null for every kind.
    public DeadlineKind? KindShown => _kind;

    public bool ShowsDone => _showDone;

    public void Shown(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!_listening)
        {
            _session.LibraryChanged += OnLibraryChanged;
            _services.Busy.PropertyChanged += OnBusyChanged;
            _listening = true;
        }

        _resetting = true;
        try
        {
            FilterText = string.Empty;
        }
        finally
        {
            _resetting = false;
        }

        ClosePostpone(notify: false);
        CloseReminderPanels();
        Fill(resetPosition: true);
        VisitStarted?.Invoke(this, EventArgs.Empty);
    }

    public void Hidden()
    {
        _session.LibraryChanged -= OnLibraryChanged;
        _services.Busy.PropertyChanged -= OnBusyChanged;
        _listening = false;
        ClosePostpone(notify: false);
        CloseReminderPanels();
    }

    // The keyboard's stop moved (an arrow key, Home, End, a click): it is the current one.
    public void MakeCurrent(DeadlineEntryViewModel? stop)
    {
        if (stop is null || !stop.IsStop || !Entries.Contains(stop))
        {
            return;
        }

        foreach (DeadlineEntryViewModel entry in Entries)
        {
            entry.IsCurrent = ReferenceEquals(entry, stop);
        }
    }

    // Up and Down go from row to row, skipping the Done line, and stop at
    // either end (DeadlineList.vb:772-781). Null when there is nowhere to go.
    public DeadlineEntryViewModel? NextRow(DeadlineEntryViewModel from, bool forward)
    {
        List<DeadlineRowViewModel> rows = [.. Rows];
        int at = from is DeadlineRowViewModel row ? rows.IndexOf(row) : -1;
        if (at < 0)
        {
            return forward ? null : rows.LastOrDefault();
        }

        int next = at + (forward ? 1 : -1);
        return next >= 0 && next < rows.Count ? rows[next] : null;
    }

    // Left and Right go through every stop, the Done line too, wrapping
    // (DeadlineList.vb:783-793).
    public DeadlineEntryViewModel? NextStop(DeadlineEntryViewModel from, bool forward)
    {
        IReadOnlyList<DeadlineEntryViewModel> stops = Stops;
        int at = IndexOf(stops, from);
        if (stops.Count < 2 || at < 0)
        {
            return null;
        }

        return stops[(at + (forward ? 1 : stops.Count - 1)) % stops.Count];
    }

    // Home and End: the first and the last stop.
    public DeadlineEntryViewModel? FirstStop => Stops.FirstOrDefault();

    public DeadlineEntryViewModel? LastStop => Stops.LastOrDefault();

    // Opens the date choices of Postpone or Set Deadline in the row; another row's close.
    public void OpenPostpone(DeadlineRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (HoldsUnsaved(rowsOnly: true))
        {
            return;
        }

        ClosePostpone(notify: true);
        CloseRowPanels(notify: true);
        var choices = new DeadlinePostponeViewModel(this, row.Item, _session.Today);
        choices.WhyOff = LibraryWrites.WhyNotNow(_services);
        _postponing = choices;
        _postponingKey = row.Key;
        row.Postpone = choices;
        MakeCurrent(row);
        PostponeOpened?.Invoke(this, row);
    }

    // Cancel, Esc, a visit's start and leaving the page close the date choices.
    public void ClosePostpone() => ClosePostpone(notify: true);

    // Runs a row's action: nothing while it cannot act.
    internal async Task RunAsync(DeadlineActionViewModel action)
    {
        UpdateAction(action);
        if (!action.IsEnabled)
        {
            return;
        }

        DeadlineItem item = action.Row.Item;
        switch (action.Kind)
        {
            case DeadlineActionKind.Open or DeadlineActionKind.OpenManuscript or DeadlineActionKind.OpenReadiness:
                await OpenAsync(item);
                break;
            case DeadlineActionKind.Postpone or DeadlineActionKind.SetDeadline:
                OpenPostpone(action.Row);
                break;
            case DeadlineActionKind.ClearFollowUp:
                await ClearFollowUpAsync(item);
                break;
            case DeadlineActionKind.Done:
                await CompleteAsync(item);
                break;
            default:
                await RunMoreAsync(action);
                break;
        }
    }

    // The date chosen, written to the record that owns the row and saved
    // (PostponeDeadline, :381-391). The choices close whatever the save ends in.
    internal async Task ApplyPostponeAsync(DeadlinePostponeViewModel choices)
    {
        choices.WhyOff = LibraryWrites.WhyNotNow(_services);
        if (!choices.CanApply || !choices.TakePicked())
        {
            return;
        }

        DeadlineItem item = choices.Item;
        DateTime chosen = choices.SelectedDate;
        string line = item.DueDate.HasValue ? DeadlineWords.Moved(item.Title, chosen) : DeadlineWords.SetRevisionDeadline(chosen);
        if (ReferenceEquals(_postponing, choices))
        {
            ClosePostpone(notify: true);
        }

        await ChangeDateAsync(item, chosen, line);
    }

    // Each change of the filter fills the list again at once (:85-88).
    partial void OnFilterTextChanged(string value)
    {
        if (!_resetting)
        {
            Fill();
        }
    }

    private void ClosePostpone(bool notify)
    {
        DeadlineRowViewModel? row = Rows.FirstOrDefault(candidate => candidate.Postpone is not null);
        WithdrawUnsavedDate();
        _postponing = null;
        _postponingKey = null;
        if (row is null)
        {
            return;
        }

        row.Postpone = null;
        if (notify)
        {
            PostponeClosed?.Invoke(this, row);
        }
    }

    // A chip toggles its kind: a second press shows every kind again (:183-187).
    private void ToggleChip(DeadlineChipViewModel? chip)
    {
        if (chip is null)
        {
            return;
        }

        _kind = Nullable.Equals(_kind, chip.Kind) ? null : chip.Kind;
        Fill();
    }

    private void ToggleDone()
    {
        _showDone = !_showDone;
        Fill();
    }

    private void OnLibraryChanged(object? sender, EventArgs e) => Fill();

    // Library work began or ended: the actions that write say so at once.
    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryBusy.IsLibraryBusy))
        {
            return;
        }

        // A fill asked for during the work runs once it has ended.
        if (IsFillWaiting && !_services.Busy.IsLibraryBusy)
        {
            Fill();
        }
        else
        {
            UpdateActions();
        }
    }

    private void UpdateActions()
    {
        foreach (DeadlineRowViewModel row in Rows)
        {
            foreach (DeadlineActionViewModel action in row.Actions)
            {
                UpdateAction(action);
            }
        }

        // The open date choices, their row shown or hidden.
        if (_postponing is { } choices)
        {
            choices.WhyOff = LibraryWrites.WhyNotNow(_services);
        }

        UpdateReminderStates();
    }

    private void UpdateAction(DeadlineActionViewModel action) => action.SetWhyOff(WhyOff(action));

    // Why an action is off now: a later step builds it; Review Match on a
    // match with no address; it writes, and the read-only rule says no now;
    // it opens a page or a browser, and library work runs (the navigator
    // refuses every move then). Empty when it can act.
    private string WhyOff(DeadlineActionViewModel action) =>
        !action.IsBuilt ? DeadlineWords.BeingBuilt
        : ReviewMatchWhyOff(action) is { Length: > 0 } noAddress ? noAddress
        : action.Writes ? LibraryWrites.WhyNotNow(_services)
        : _services.Busy.IsLibraryBusy ? LibrarySaveReport.SavingText
        : string.Empty;

    // FillDeadlines (:197-285).
    private void Fill(bool resetPosition = false)
    {
        if (_services.Busy.IsLibraryBusy)
        {
            IsFillWaiting = true;
            UpdateActions();
            return;
        }

        IsFillWaiting = false;
        DateTime today = _session.Today.Date;
        Description = DeadlineWords.Description(today);

        List<DeadlineItem> all = DeadlineService.Build(_session.Manuscripts, today);
        List<DeadlineItem> open = [.. all.Where(item => item.Group != DeadlineGroup.Done)];

        // The four counts ignore the filters.
        Glance[0].Count = open.Count(item => item.Group == DeadlineGroup.Overdue);
        Glance[1].Count = open.Count(item => item.Group == DeadlineGroup.Today);
        Glance[2].Count = open.Count(item => item.Group == DeadlineGroup.Next7Days);
        Glance[3].Count = open.Count(item => item.Group == DeadlineGroup.NoDate);

        foreach (DeadlineChipViewModel chip in Chips)
        {
            int count = open.Count(item => !chip.Kind.HasValue || item.Kind == chip.Kind.Value);
            chip.Text = DeadlineWords.ChipText(chip.Label, count);
            chip.IsActive = Nullable.Equals(_kind, chip.Kind);

            // Possible publications exist only after a publication check.
            if (chip.Kind == DeadlineKind.Publication)
            {
                chip.IsShown = count > 0 || chip.IsActive;
            }
        }

        string filter = FilterText.Trim();
        List<DeadlineItem> shown = [.. all.Where(item =>
            (!_kind.HasValue || item.Kind == _kind.Value)
            && (filter.Length == 0 || new[] { item.ManuscriptTitle, item.JournalName, item.Title }.Any(value =>
                (value ?? string.Empty).Contains(filter, StringComparison.CurrentCultureIgnoreCase))))];

        // Where the keyboard was: the same row by its place, or the Done line (DeadlineList.vb:232-318).
        int rowAt = -1;
        bool onDoneLine = false;
        if (!resetPosition && Current is { } current)
        {
            onDoneLine = current is DeadlineDoneLineViewModel;
            rowAt = current is DeadlineRowViewModel row ? Rows.ToList().IndexOf(row) : -1;
        }

        var entries = new List<DeadlineEntryViewModel>();
        int position = 0;
        foreach (DeadlineGroup group in s_openGroups)
        {
            List<DeadlineItem> items = [.. shown.Where(item => item.Group == group)];
            if (items.Count == 0)
            {
                continue;
            }

            entries.Add(new DeadlineHeadingViewModel(group, items.Count));
            entries.AddRange(items.Select(item => MakeRow(item, today, position++)));
        }

        if (!shown.Any(item => item.Group != DeadlineGroup.Done))
        {
            entries.Add(new DeadlineMessageViewModel(open.Count == 0 ? DeadlineWords.NothingNeedsAction : DeadlineWords.NothingMatches));
        }

        // Done stays collapsed behind Show.
        List<DeadlineItem> done = [.. shown.Where(item => item.Group == DeadlineGroup.Done)];
        DeadlineDoneLineViewModel? doneLine = null;
        if (done.Count > 0)
        {
            doneLine = new DeadlineDoneLineViewModel(done.Count, _showDone, ToggleDoneCommand);
            entries.Add(doneLine);
            if (_showDone)
            {
                entries.AddRange(done.Select(item => MakeRow(item, today, position++)));
            }
        }

        // The keyboard's stop in the new list.
        List<DeadlineRowViewModel> rows = [.. entries.OfType<DeadlineRowViewModel>()];
        DeadlineEntryViewModel? stop =
            onDoneLine && doneLine is not null ? doneLine
            : (rowAt >= 0 || onDoneLine) && rows.Count > 0 ? rows[rowAt >= 0 ? Math.Min(rowAt, rows.Count - 1) : rows.Count - 1]
            : entries.FirstOrDefault(entry => entry.IsStop);
        if (stop is not null)
        {
            stop.IsCurrent = true;
        }

        // The date choices stay open on their row's record; they close when it
        // is gone. Another date picked or typed is kept, unseen, while a chip
        // or the filter hides its row, as a reminder's editor with changes is
        // (KeepRowPanels).
        if (_postponingKey is not null && rows.FirstOrDefault(row => row.Key == _postponingKey) is { } postponed && _postponing is not null)
        {
            postponed.Postpone = _postponing;
        }
        else if (_postponing is not { IsEdited: true } || !open.Any(item => DeadlineRowViewModel.KeyOf(item) == _postponingKey))
        {
            WithdrawUnsavedDate();
            _postponing = null;
            _postponingKey = null;
        }

        KeepRowPanels(rows);
        Refilling?.Invoke(this, EventArgs.Empty);
        Entries = entries;
        UpdateActions();
        FillCount++;
    }

    private DeadlineRowViewModel MakeRow(DeadlineItem item, DateTime today, int position) => new(this, item, today, position);

    private static int IndexOf(IReadOnlyList<DeadlineEntryViewModel> stops, DeadlineEntryViewModel stop)
    {
        for (int index = 0; index < stops.Count; index++)
        {
            if (ReferenceEquals(stops[index], stop))
            {
                return index;
            }
        }

        return -1;
    }

    // The library's record with the item's Id (Form1's FindManuscript), while no library work runs.
    private Manuscript? Find(Guid id) =>
        _services.Busy.IsLibraryBusy ? null : _session.Manuscripts.FirstOrDefault(manuscript => manuscript is not null && manuscript.Id == id);

    // OpenDeadline (:356-378): the manuscript, at its Submissions section for
    // a revision or a follow-up with a submission, when the page has that
    // section, and at its Readiness & Packets section for a preparation row
    // (:374-375, ShowReadinessAndPackets; READINESS).
    private async Task OpenAsync(DeadlineItem item)
    {
        if (Find(item.ManuscriptId) is not { } manuscript)
        {
            return;
        }

        if (!await _services.Navigator.GoAsync(PageRequest.ManuscriptAt(manuscript.Id)))
        {
            return;
        }

        if (item.Kind is DeadlineKind.Revision or DeadlineKind.FollowUp
            && item.SubmissionId.HasValue
            && _services.Navigator.CurrentPage is ManuscriptEditorViewModel page)
        {
            // A revision with reviewer comments lands on its Reviewer
            // Responses (Form1.Deadlines.vb:372, showResponses; REVIEWS).
            if (item.Kind == DeadlineKind.Revision && item.ProgressTotal > 0)
            {
                page.ShowReviewerResponses(item.SubmissionId.Value);
            }
            else
            {
                page.ShowSubmission(item.SubmissionId.Value);
            }
        }
        else if (item.Kind == DeadlineKind.Preparation && _services.Navigator.CurrentPage is ManuscriptEditorViewModel readiness)
        {
            readiness.ShowReadinessAndPackets();
        }
    }

    // ClearDeadlineFollowUp (:459-475): the question, No first.
    private async Task ClearFollowUpAsync(DeadlineItem item)
    {
        var question = new WindowQuestion(DeadlineWords.ClearCaption, DeadlineWords.ClearQuestion(item.JournalName), ["_Yes", "_No"], 1, 1);
        if (await _services.Interactions.Dialogs.AskAsync(question) != 0)
        {
            return;
        }

        await ChangeDateAsync(item, null, DeadlineWords.ClearedFollowUp(item.JournalName));
    }

    // ChangeDeadlineDate (:431-456): the owning record's date changed and saved.
    private async Task ChangeDateAsync(DeadlineItem item, DateTime? newDate, string line)
    {
        if (Find(item.ManuscriptId) is not { } manuscript)
        {
            Refuse();
            return;
        }

        // The record no longer has the item (map row 10: an in-window notice).
        // Only the change's own refusal is caught: a fault of the save, or of
        // a listener after it, goes on to the error path.
        string? refused = null;
        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(
            _session,
            _services.Interactions,
            () =>
            {
                DateTime? previous;
                try
                {
                    previous = DeadlineService.SetDate(manuscript, item, newDate);
                }
                catch (InvalidOperationException refusal)
                {
                    refused = refusal.Message;
                    return null;
                }

                return () => DeadlineService.SetDate(manuscript, item, previous);
            },
            CancellationToken.None);

        if (refused is not null)
        {
            _services.Interactions.Notice(refused);
            Fill();
            return;
        }

        Report(outcome, line);
    }

    // CompleteDeadlineReminder (:478-502): the reminder marked done on the session's day.
    private async Task CompleteAsync(DeadlineItem item)
    {
        if (Find(item.ManuscriptId) is not { } manuscript)
        {
            Refuse();
            return;
        }

        // Map row 12: the change's own refusal is an in-window notice.
        string? refused = null;
        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(
            _session,
            _services.Interactions,
            () =>
            {
                ManuscriptReminder reminder;
                try
                {
                    reminder = DeadlineService.Complete(manuscript, item, _session.Today);
                }
                catch (InvalidOperationException refusal)
                {
                    refused = refusal.Message;
                    return null;
                }

                return () =>
                {
                    reminder.IsCompleted = false;
                    reminder.CompletedDate = null;
                };
            },
            CancellationToken.None);

        if (refused is not null)
        {
            _services.Interactions.Notice(refused);
            Fill();
            return;
        }

        Report(outcome, DeadlineWords.MarkedDone(item.Title));
    }

    // Saved: the action's own line, with the save's warning; Failed: the
    // save's failure line, already shown; Refused: why nothing changed.
    // The list is filled again either way.
    private void Report(SaveOutcome outcome, string line)
    {
        switch (outcome.Kind)
        {
            case SaveOutcomeKind.Saved:
                _services.Interactions.Notice(LibrarySaveReport.WithWarning(line, outcome.Warning));
                break;
            case SaveOutcomeKind.Refused:
                Refuse();
                return;
            default:
                break;
        }

        Fill();
    }

    private void Refuse()
    {
        _services.Interactions.Notice(LibraryWrites.WhyNotNow(_services) is { Length: > 0 } why ? why : BoardViewModel.BusyTryAgain);
        Fill();
    }
}
