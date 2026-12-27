using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Deadlines.Reminders;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Deadlines;

// The Deadlines page's reminders, calendar export and publication matches
// (#432, build 17, DEADLINEREMIND; target map rows 7, 46 and 50):
//   + Add Reminder   opens the add row at the top of the list (ReminderEditWords,
//                    ReminderEditorViewModel), on the manuscript of the row the
//                    keyboard is on, as today's (Form1.Deadlines.vb:505-532)
//   Edit Reminder... opens the same fields inside the reminder's row (:535-558)
//   Delete Reminder... asks, then removes the reminder
//   Export Calendar... writes the dated items as an .ics file the person picks (:561-593)
//   Review Match     opens the match's DOI or web page (Form1.Publications.vb:72-76)
//   Mark Published... expands the row's result to what will change (:79-104)
//   Ignore Match     hides the match from later checks (:107-118)
// Each change is made to the record that owns it and the library saved at
// once through LibrarySaveReport.ChangeAndSaveAsync, as Postpone and Done
// are: refused at once, changing nothing, where the read-only rule says no
// now, and a refused save takes the change back. One editor is open at a time
// in the rows, with Postpone's date choices; the add row is apart from them.
public sealed partial class DeadlinesViewModel
{
    // The editor or Mark Published open in a row, kept across fills by their row's key.
    private ReminderEditorViewModel? _rowEditor;
    private MarkPublishedViewModel? _marking;

    // The unsaved-reminder notice is in the strip.
    private bool _unsavedShown;
    private bool _unsavedDateShown;

    // The add row, while it is open.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdding))]
    private ReminderEditorViewModel? _adding;

    // Why + Add Reminder is off now; empty while it can act.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddReminderTip))]
    [NotifyCanExecuteChangedFor(nameof(AddReminderCommand))]
    private string _addReminderWhyOff = string.Empty;

    // Why Export Calendar... is off now (library work runs); empty while it can act.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExportCalendarTip), nameof(ExportCalendarHelpText))]
    [NotifyCanExecuteChangedFor(nameof(ExportCalendarCommand))]
    private string _exportCalendarWhyOff = string.Empty;

    // Raised as the add row opens or closes: the view moves the keyboard into
    // it, or back to + Add Reminder.
    public event EventHandler? AddOpened;

    public event EventHandler? AddClosed;

    // Raised as a row's editor or Mark Published opens or closes: the view
    // moves the keyboard into it, or back to its row.
    public event EventHandler<DeadlineRowViewModel>? RowPanelOpened;

    public event EventHandler<DeadlineRowViewModel>? RowPanelClosed;

    public bool IsAdding => Adding is not null;

    public string? AddReminderTip => AddReminderWhyOff.Length > 0 ? AddReminderWhyOff : null;

    public string? ExportCalendarTip => ExportCalendarWhyOff.Length > 0 ? ExportCalendarWhyOff : null;

    // What a screen reader hears after Export Calendar...'s name: today's
    // description, or why it is off.
    public string ExportCalendarHelpText => ExportCalendarWhyOff.Length > 0 ? ExportCalendarWhyOff : ExportCalendarHelp;

    // The system's browser for Review Match, from the window the page is in
    // (the view gives it); a test gives a stand-in. None: nothing opens.
    public IPlatformActions? Platform { get; set; }

    // The leave guard: an add row or a reminder's editor with changes keeps
    // the page, and the notice offers Save and Discard, as the Journals page
    // does; today's window was modal, so nothing else could be done while it
    // held a reminder not yet saved.
    public ValueTask<bool> CanLeaveAsync() => ValueTask.FromResult(!HoldsUnsaved(rowsOnly: false));

    // Opens Edit Reminder inside a reminder's row.
    public void OpenEditReminder(DeadlineRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (_rowEditor is { } open && open.RowKey == row.Key && row.IsEditing)
        {
            RowPanelOpened?.Invoke(this, row);
            return;
        }

        if (HoldsUnsaved(rowsOnly: true) || FindReminder(row.Item) is not ({ } manuscript, { } reminder))
        {
            return;
        }

        ClosePostpone(notify: true);
        CloseRowPanels(notify: true);
        var editor = new ReminderEditorViewModel(this, ManuscriptOptions(), Option(manuscript.Id), reminder, _session.Today, row.Key)
        {
            WhyOff = LibraryWrites.WhyNotNow(_services),
        };
        _rowEditor = editor;
        row.Editor = editor;
        MakeCurrent(row);
        RowPanelOpened?.Invoke(this, row);
    }

    // Expands a possible publication's row to what Mark Published will change.
    public void OpenMarkPublished(DeadlineRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (HoldsUnsaved(rowsOnly: true) || FindMatch(row.Item) is not ({ } manuscript, { } match))
        {
            return;
        }

        ClosePostpone(notify: true);
        CloseRowPanels(notify: true);
        var marking = new MarkPublishedViewModel(this, row.Key, manuscript, match, _session.Today)
        {
            WhyOff = LibraryWrites.WhyNotNow(_services),
        };
        _marking = marking;
        row.Marking = marking;
        MakeCurrent(row);
        RowPanelOpened?.Invoke(this, row);
    }

    // Cancel and Esc close an editor, the add row's or a row's, and change nothing.
    internal void CloseReminderEditor(ReminderEditorViewModel editor)
    {
        if (ReferenceEquals(Adding, editor))
        {
            CloseAdding(notify: true);
        }
        else if (ReferenceEquals(_rowEditor, editor))
        {
            CloseRowPanels(notify: true);
        }
    }

    internal void CloseMarkPublished(MarkPublishedViewModel marking)
    {
        if (ReferenceEquals(_marking, marking))
        {
            CloseRowPanels(notify: true);
        }
    }

    // SaveReminder (ReminderEditForm.vb:376-444) and its caller's save:
    // nothing while the library may not be written to now; a problem stays
    // beside its field; else the reminder is added or put in the old one's
    // place on its manuscript and the library saved. A refused save takes it
    // back and leaves the editor open with what was typed.
    internal async Task SaveReminderAsync(ReminderEditorViewModel editor)
    {
        editor.WhyOff = LibraryWrites.WhyNotNow(_services);
        if (!editor.CanSave || !editor.Check())
        {
            return;
        }

        if (editor.SelectedManuscript is not { } option || Find(option.Id) is not { } manuscript)
        {
            Refuse();
            return;
        }

        ManuscriptReminder written = editor.Build();
        SaveOutcome outcome;
        if (editor.Existing is not { } existing)
        {
            outcome = await LibrarySaveReport.ChangeAndSaveAsync(
                _session,
                _services.Interactions,
                () =>
                {
                    manuscript.Reminders ??= [];
                    List<ManuscriptReminder> reminders = manuscript.Reminders;
                    reminders.Add(written);
                    return () => reminders.Remove(written);
                },
                CancellationToken.None);
        }
        else
        {
            outcome = await LibrarySaveReport.ChangeAndSaveAsync(
                _session,
                _services.Interactions,
                () =>
                {
                    List<ManuscriptReminder>? reminders = manuscript.Reminders;
                    int at = reminders?.FindIndex(reminder => reminder is not null && reminder.Id == existing.Id) ?? -1;
                    if (reminders is null || at < 0)
                    {
                        return null;
                    }

                    // Its done state as the record holds it now: Done may
                    // have been pressed on its row while the editor was open.
                    ManuscriptReminder before = reminders[at];
                    written.IsCompleted = before.IsCompleted;
                    written.CompletedDate = before.CompletedDate;
                    reminders[at] = written;
                    return () =>
                    {
                        int now = reminders.IndexOf(written);
                        if (now >= 0)
                        {
                            reminders[now] = before;
                        }
                    };
                },
                CancellationToken.None);
        }

        if (outcome.Kind == SaveOutcomeKind.Refused)
        {
            editor.WhyOff = LibraryWrites.WhyNotNow(_services);
            Refuse();
            return;
        }

        CloseReminderEditor(editor);
        Fill();
    }

    // Mark Published (Form1.Publications.vb:79-104): the manuscript marked
    // published from the match on the session's day, and saved; its line
    // once saved. A refused save puts the manuscript back as it was.
    internal async Task MarkPublishedAsync(MarkPublishedViewModel marking)
    {
        marking.WhyOff = LibraryWrites.WhyNotNow(_services);
        if (!marking.CanMark)
        {
            return;
        }

        if (Find(marking.Manuscript.Id) is not { } manuscript
            || manuscript.PublicationMatches?.FirstOrDefault(match => match is not null && match.Id == marking.Match.Id) is not { } match)
        {
            CloseMarkPublished(marking);
            Refuse();
            return;
        }

        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(
            _session,
            _services.Interactions,
            () =>
            {
                Action undo = TakeBackMarkPublished(manuscript);
                PublicationMatchService.MarkPublished(manuscript, match, _session.Today);
                return undo;
            },
            CancellationToken.None);

        if (outcome.Kind != SaveOutcomeKind.Refused)
        {
            CloseMarkPublished(marking);
        }

        Report(outcome, PublicationWords.Marked(PublicationWords.TitleOf(manuscript)));
    }

    // The actions of a row this step builds.
    private async Task RunMoreAsync(DeadlineActionViewModel action)
    {
        switch (action.Kind)
        {
            case DeadlineActionKind.EditReminder:
                OpenEditReminder(action.Row);
                break;
            case DeadlineActionKind.DeleteReminder:
                await DeleteReminderAsync(action.Row.Item);
                break;
            case DeadlineActionKind.ReviewMatch:
                await ReviewMatchAsync(action.Row.Item);
                break;
            case DeadlineActionKind.MarkPublished:
                OpenMarkPublished(action.Row);
                break;
            case DeadlineActionKind.IgnoreMatch:
                await IgnoreMatchAsync(action.Row.Item);
                break;
            default:
                break;
        }
    }

    // + Add Reminder (Form1.Deadlines.vb:505-532): the add row, on the
    // manuscript of the row the keyboard is on, else the list's first.
    [RelayCommand(CanExecute = nameof(CanAddReminder))]
    private void AddReminder()
    {
        UpdateReminderStates();
        if (!CanAddReminder())
        {
            return;
        }

        // An add row with changes stays as it is; the keyboard goes back to it.
        if (Adding is { IsEdited: true })
        {
            AddOpened?.Invoke(this, EventArgs.Empty);
            return;
        }

        if (HoldsUnsaved(rowsOnly: true))
        {
            return;
        }

        ClosePostpone(notify: true);
        CloseRowPanels(notify: true);
        CloseAdding(notify: false);
        ReminderManuscriptOption? chosen = Current is DeadlineRowViewModel row ? Option(row.Item.ManuscriptId) : null;
        Adding = new ReminderEditorViewModel(this, ManuscriptOptions(), chosen, existing: null, _session.Today)
        {
            WhyOff = LibraryWrites.WhyNotNow(_services),
        };
        AddOpened?.Invoke(this, EventArgs.Empty);
    }

    private bool CanAddReminder() => AddReminderWhyOff.Length == 0;

    // ExportDeadlineCalendar (Form1.Deadlines.vb:561-593): the dated items
    // as of the session's day, the system's save picker, the file written
    // whole; what happened on the status line. It writes no library, so it
    // acts on a read-only one too, but not while library work runs.
    [RelayCommand(CanExecute = nameof(CanExportCalendar))]
    private async Task ExportCalendarAsync()
    {
        UpdateReminderStates();
        if (!CanExportCalendar())
        {
            return;
        }

        List<ReminderOccurrence> dated = ReminderService.BuildOccurrences(_session.Manuscripts, _session.Today);
        if (dated.Count == 0)
        {
            _services.Interactions.Notice(ReminderEditWords.NothingToExport);
            return;
        }

        string? path;
        try
        {
            path = await _services.Interactions.Dialogs.ChooseCalendarFileAsync(ReminderEditWords.SuggestedFileName);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ReminderEditWords.CouldNotExport(ex.Message));
            return;
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            await File.WriteAllTextAsync(path, IcsCalendarService.Export(dated));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ReminderEditWords.CouldNotExport(DiagnosticsSectionViewModel.WriteFailureText(path, ex)));
            return;
        }

        _services.Interactions.Notice(ReminderEditWords.Exported(dated.Count, Path.GetFileName(path)));
    }

    private bool CanExportCalendar() => ExportCalendarWhyOff.Length == 0;

    // Delete Reminder...: the question, No first; then the reminder leaves
    // its manuscript and the library is saved.
    private async Task DeleteReminderAsync(DeadlineItem item)
    {
        var question = new WindowQuestion(ReminderEditWords.DeleteCaption, ReminderEditWords.DeleteQuestion(item.Title), ["_Yes", "_No"], 1, 1);
        if (await _services.Interactions.Dialogs.AskAsync(question) != 0)
        {
            return;
        }

        if (FindReminder(item) is not ({ } manuscript, { } reminder))
        {
            Refuse();
            return;
        }

        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(
            _session,
            _services.Interactions,
            () =>
            {
                List<ManuscriptReminder> reminders = manuscript.Reminders;
                int at = reminders.IndexOf(reminder);
                if (at < 0)
                {
                    return null;
                }

                reminders.RemoveAt(at);
                return () => reminders.Insert(Math.Min(at, reminders.Count), reminder);
            },
            CancellationToken.None);

        if (outcome.Kind == SaveOutcomeKind.Refused)
        {
            Refuse();
            return;
        }

        // Its editor, if open, has nothing left to save.
        if (_rowEditor?.Existing is { } editing && editing.Id == reminder.Id)
        {
            CloseRowPanels(notify: false);
        }

        Fill();
    }

    // Review Match (PublicationActions.OpenMatch, MarkPublishedForm.vb:163-176):
    // the DOI's landing page or the work's web address in the system's
    // browser; what went wrong on the status line.
    private async Task ReviewMatchAsync(DeadlineItem item)
    {
        if (FindMatch(item) is not (_, { } match))
        {
            return;
        }

        if (PublicationWords.MatchUri(match) is not { } target)
        {
            _services.Interactions.Notice(PublicationWords.NoAddress);
            return;
        }

        string line = PublicationWords.CouldNotOpen;
        bool opened = false;
        if (Platform is { } platform)
        {
            try
            {
                opened = await platform.LaunchAsync(target);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                line = PublicationWords.CouldNotOpen + " " + ex.Message;
            }
        }

        if (!opened)
        {
            _services.Interactions.Notice(line);
        }
    }

    // Ignore Match (Form1.Publications.vb:107-118): the match marked ignored
    // and saved; later checks do not show it again.
    private async Task IgnoreMatchAsync(DeadlineItem item)
    {
        if (FindMatch(item) is not (_, { } match))
        {
            Refuse();
            return;
        }

        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(
            _session,
            _services.Interactions,
            () =>
            {
                PublicationMatchStatus status = match.Status;
                DateTime? reviewed = match.ReviewedAtUtc;
                PublicationMatchService.Ignore(match);
                return () =>
                {
                    match.Status = status;
                    match.ReviewedAtUtc = reviewed;
                };
            },
            CancellationToken.None);

        Report(outcome, PublicationWords.Ignored);
    }

    // Why Review Match is off for good: the match has no address to open.
    private string ReviewMatchWhyOff(DeadlineActionViewModel action) =>
        action.Kind == DeadlineActionKind.ReviewMatch && FindMatch(action.Row.Item) is (_, { } match) && PublicationWords.MatchUri(match) is null
            ? PublicationWords.NoAddress
            : string.Empty;

    // The header's commands and the open editors follow the read-only rule and library work.
    private void UpdateReminderStates()
    {
        string why = LibraryWrites.WhyNotNow(_services);
        AddReminderWhyOff = why.Length > 0 ? why
            : !_session.Manuscripts.Any(manuscript => manuscript is not null) ? ReminderEditWords.AddAManuscriptFirst
            : string.Empty;
        ExportCalendarWhyOff = _services.Busy.IsLibraryBusy ? LibrarySaveReport.SavingText : string.Empty;
        if (Adding is { } adding)
        {
            adding.WhyOff = why;
        }

        if (_rowEditor is { } editor)
        {
            editor.WhyOff = why;
        }

        if (_marking is { } marking)
        {
            marking.WhyOff = why;
        }
    }

    // A fill keeps a row's editor or Mark Published on its row's record; they
    // close when it is gone, but an editor with changes is kept, unseen, until
    // its row shows again (a chip or the filter hid it) or it is saved or
    // discarded from the unsaved notice.
    private void KeepRowPanels(List<DeadlineRowViewModel> rows)
    {
        if (_rowEditor is { RowKey: { } editorKey } editor && rows.FirstOrDefault(row => row.Key == editorKey) is { } edited)
        {
            edited.Editor = editor;
        }
        else if (_rowEditor is not { IsEdited: true })
        {
            _rowEditor = null;
        }

        if (_marking is { } marking && rows.FirstOrDefault(row => row.Key == marking.RowKey) is { } marked)
        {
            marked.Marking = marking;
        }
        else
        {
            _marking = null;
        }
    }

    // A visit's start and leaving the page close the add row and the rows' editors.
    private void CloseReminderPanels()
    {
        CloseAdding(notify: false);
        CloseRowPanels(notify: false);
    }

    private void CloseAdding(bool notify)
    {
        if (Adding is null)
        {
            return;
        }

        Adding = null;
        WithdrawUnsaved();
        if (notify)
        {
            AddClosed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void CloseRowPanels(bool notify)
    {
        if (_rowEditor is not null)
        {
            WithdrawUnsaved();
        }

        _rowEditor = null;
        _marking = null;
        foreach (DeadlineRowViewModel row in Rows.Where(row => row.IsEditing || row.IsMarking).ToList())
        {
            row.Editor = null;
            row.Marking = null;
            if (notify)
            {
                RowPanelClosed?.Invoke(this, row);
            }
        }
    }

    // An editor with changes that the step asked for would close: the add
    // row's (only when leaving the page) or a row's. Then the notice offers
    // its Save and Discard, the keyboard goes back to it, and the step waits.
    private bool HoldsUnsaved(bool rowsOnly)
    {
        ReminderEditorViewModel? editor =
            !rowsOnly && Adding is { IsEdited: true } adding ? adding
            : _rowEditor is { IsEdited: true } edited ? edited
            : null;
        if (editor is null)
        {
            return HoldsUnsavedDate();
        }

        _services.Interactions.Show(new StandingNotice(
            ReminderEditWords.UnsavedNoticeKey,
            ReminderEditWords.UnsavedNotice,
            NoticeKind.Warning,
            [new NoticeAction(ReminderEditWords.SaveAction, editor.SaveCommand), new NoticeAction(ReminderEditWords.DiscardAction, editor.CancelCommand)]));
        _unsavedShown = true;
        if (ReferenceEquals(editor, Adding))
        {
            AddOpened?.Invoke(this, EventArgs.Empty);
        }
        else if (Rows.FirstOrDefault(row => ReferenceEquals(row.Editor, editor)) is { } row)
        {
            RowPanelOpened?.Invoke(this, row);
        }

        return true;
    }

    // Postpone's choices with another date picked or typed hold the page the
    // same way: today's window was modal (DeadlineDateForm.vb).
    private bool HoldsUnsavedDate()
    {
        if (_postponing is not { IsEdited: true } choices)
        {
            return false;
        }

        _services.Interactions.Show(new StandingNotice(
            ReminderEditWords.UnsavedDateKey,
            ReminderEditWords.UnsavedDateNotice,
            NoticeKind.Warning,
            [new NoticeAction(ReminderEditWords.SaveAction, choices.ApplyCommand), new NoticeAction(ReminderEditWords.DiscardAction, choices.CancelCommand)]));
        _unsavedDateShown = true;
        if (Rows.Any(row => ReferenceEquals(row.Postpone, choices)))
        {
            choices.PickedTyped.RequestFocus();
        }

        return true;
    }

    private void WithdrawUnsavedDate()
    {
        if (_unsavedDateShown)
        {
            _unsavedDateShown = false;
            _services.Interactions.Withdraw(ReminderEditWords.UnsavedDateKey);
        }
    }

    private void WithdrawUnsaved()
    {
        if (_unsavedShown)
        {
            _unsavedShown = false;
            _services.Interactions.Withdraw(ReminderEditWords.UnsavedNoticeKey);
        }
    }

    // Every manuscript of the library by title, as today's list (ReminderEditForm.vb:51-66).
    private List<ReminderManuscriptOption> ManuscriptOptions() =>
    [
        .. _session.Manuscripts
            .Where(manuscript => manuscript is not null)
            .OrderBy(manuscript => manuscript.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(manuscript => new ReminderManuscriptOption(manuscript.Id, ReminderEditWords.ManuscriptName(manuscript.Title))),
    ];

    private ReminderManuscriptOption? Option(Guid manuscriptId) =>
        ManuscriptOptions().FirstOrDefault(option => option.Id == manuscriptId);

    // The reminder a row stands for, on the library's record (EditDeadlineReminder, :535-545).
    private (Manuscript? Manuscript, ManuscriptReminder? Reminder) FindReminder(DeadlineItem item)
    {
        if (Find(item.ManuscriptId) is not { } manuscript || manuscript.Reminders is null || !item.ReminderId.HasValue)
        {
            return (null, null);
        }

        Guid id = item.ReminderId.Value;
        return (manuscript, manuscript.Reminders.FirstOrDefault(reminder => reminder is not null && reminder.Id == id));
    }

    // The match a row stands for (FindPublicationMatch, Form1.Publications.vb:63-68).
    private (Manuscript? Manuscript, PublicationMatch? Match) FindMatch(DeadlineItem item)
    {
        if (Find(item.ManuscriptId) is not { } manuscript || !item.PublicationMatchId.HasValue || manuscript.PublicationMatches is null)
        {
            return (null, null);
        }

        Guid id = item.PublicationMatchId.Value;
        return (manuscript, manuscript.PublicationMatches.FirstOrDefault(match => match is not null && match.Id == id));
    }

    // How to put back what Mark Published changes (PublicationMatchService.MarkPublished):
    // the metadata it fills, the journal, stage, shelf and filing fields, the
    // history event it adds and every match's review. Today's took a copy of
    // the whole record (PublicationActions.Commit, MarkPublishedForm.vb:184-198).
    private static Action TakeBackMarkPublished(Manuscript manuscript)
    {
        ManuscriptMetadata? metadata = manuscript.Metadata is null ? null : ManuscriptCloneService.CloneMetadata(manuscript.Metadata);
        string targetJournal = manuscript.TargetJournal;
        Guid? targetJournalId = manuscript.TargetJournalId;
        PaperStage stage = manuscript.CurrentStage;
        ManuscriptLocation location = manuscript.Location;
        DateTime entered = manuscript.StageEnteredDate;
        DateTime? filed = manuscript.FileDrawerDate;
        string reason = manuscript.FileDrawerReason;
        List<HistoryEvent>? history = manuscript.History;
        int events = history?.Count ?? 0;
        List<(PublicationMatch Match, PublicationMatchStatus Status, DateTime? Reviewed)> reviews =
            [.. (manuscript.PublicationMatches ?? []).Where(match => match is not null).Select(match => (match, match.Status, match.ReviewedAtUtc))];
        return () =>
        {
            manuscript.Metadata = metadata!;
            manuscript.TargetJournal = targetJournal;
            manuscript.TargetJournalId = targetJournalId;
            manuscript.CurrentStage = stage;
            manuscript.Location = location;
            manuscript.StageEnteredDate = entered;
            manuscript.FileDrawerDate = filed;
            manuscript.FileDrawerReason = reason;
            manuscript.History = history!;
            if (history is not null && history.Count > events)
            {
                history.RemoveRange(events, history.Count - events);
            }

            foreach ((PublicationMatch match, PublicationMatchStatus status, DateTime? reviewed) in reviews)
            {
                match.Status = status;
                match.ReviewedAtUtc = reviewed;
            }
        };
    }
}
