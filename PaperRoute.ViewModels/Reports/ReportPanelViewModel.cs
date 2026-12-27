using System.ComponentModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Reports;

// Today's report window (ManuscriptPipeline\Forms\ReportForm.vb) as a panel
// in its page (target map row 47; #433, build 18, REPORT): the Pipeline
// Report on the Insights page and the Route Report in the manuscript page's
// Route section. It previews a report as it will be saved and saves it as a
// web page; building one never changes a record, so it works the same on a
// library that saves nothing.
//
// What it keeps: for the Pipeline Report the list of every manuscript with
// the Pipeline's checked, "Include the next deadline" checked, and the note
// on what a report never holds; the preview, which follows each change after
// today's short wait; Save
// Report..., off while no manuscript is checked, which asks the system's
// save picker under the window's title with today's file type and name
// (IWindowDialogs), writes exactly the core's page as UTF-8 without a byte
// order mark, opens it in the person's browser when the box is checked (to
// print it or save it as PDF there), says "Saved the ... report to <name>."
// and closes; a file that could not be written said in the panel, in
// today's words, with the panel left open; and Cancel.
//
// What changes: the preview is drawn by the app's own controls from the page
// the core wrote (ReportDocument), in the app's theme, where today's window
// showed it in a browser control. Today's window had no Copy and no Print
// button, and neither has the panel: printing is the browser's.
//
// While library work runs no record is read: the preview stays as it was,
// Save Report... is off and the panel says why with the busy line; once the
// work has ended the preview is built again.
public sealed partial class ReportPanelViewModel : ObservableObject
{
    // From the last check changed to the new preview (previewTimer,
    // ReportForm.vb:26), so a run of clicks in a large library builds one
    // preview, not one for each.
    public static readonly TimeSpan PreviewDelay = TimeSpan.FromMilliseconds(250);

    private readonly Func<IReadOnlyList<Manuscript>, bool, string?> _build;
    private readonly Func<string> _fileName;
    private readonly string _savedStart;
    private readonly IInteractions _interactions;
    private readonly LibraryBusy? _busy;
    private readonly IDebouncer? _previewWait;
    private readonly Action<ReportPanelViewModel> _close;

    private bool _closed;
    private bool _refreshWhenFree;

    [ObservableProperty]
    private IReadOnlyList<ReportChoice> _choices = [];

    [ObservableProperty]
    private ReportChoice? _selectedChoice;

    [ObservableProperty]
    private bool _includeDeadlines = true;

    [ObservableProperty]
    private bool _openAfterSaving = true;

    // What the preview shows: the page read back (ReportDocument).
    [ObservableProperty]
    private ReportDocument _document = ReportDocument.Empty;

    // Under the preview: the file could not be written, or the picker failed.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = string.Empty;

    // A save runs: the picker is open or the file is being written.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private bool _isSaving;

    // choices is null for a report of one manuscript (the Route Report), as
    // today's window was given Nothing. build is given the manuscripts
    // checked and whether deadlines are included, and answers the core's
    // page, or null when what it reports on is gone. fileName is asked when
    // the picker opens. previewWait is the wait before a changed choice shows
    // in the preview; null for a report with nothing to choose.
    internal ReportPanelViewModel(
        string title,
        Func<string> fileName,
        string savedStart,
        IEnumerable<Manuscript>? choices,
        Func<IReadOnlyList<Manuscript>, bool, string?> build,
        IInteractions interactions,
        LibraryBusy? busy,
        IDebouncer? previewWait,
        Action<ReportPanelViewModel> close)
    {
        Title = title;
        _fileName = fileName;
        _savedStart = savedStart;
        _build = build;
        _interactions = interactions;
        _busy = busy;
        _previewWait = previewWait;
        _close = close;
        HasChoices = choices is not null;
        if (choices is not null)
        {
            _choices = [.. choices.Select(manuscript => new ReportChoice(manuscript, manuscript.Location == ManuscriptLocation.Pipeline, OnChoiceChanged))];
            _selectedChoice = _choices.Count > 0 ? _choices[0] : null;
        }

        if (_busy is not null)
        {
            _busy.PropertyChanged += OnBusyChanged;
        }

        Refresh();
    }

    // The keyboard goes into the panel when it opens; the view takes it.
    public event EventHandler? FocusRequested;

    // "Pipeline Report" or "Route Report": the panel's heading and the picker's title.
    public string Title { get; }

    // The Pipeline Report's side shows: the list, the deadline box and the note.
    public bool HasChoices { get; }

    public string IncludeText => ReportWords.Include;

    public string ChoicesName => ReportWords.ChoicesName;

    public string IncludeDeadlinesText => ReportWords.IncludeDeadlines;

    public string PrivacyNote => ReportWords.PrivacyNote;

    public string PreviewName => ReportWords.PreviewName;

    public string SaveText => ReportWords.Save;

    public string CancelText => ReportWords.Cancel;

    public string OpenAfterSavingText => ReportWords.OpenAfterSaving;

    // The page as the core wrote it, as the preview shows it. Save Report...
    // writes the page of the choices as they are then, byte for byte: this
    // one, unless a choice was changed within the wait before it.
    public string Html { get; private set; } = string.Empty;

    public bool HasMessage => Message.Length > 0;

    // Library work runs: no record is read until it has ended.
    public bool IsBusy => _busy?.IsLibraryBusy ?? false;

    // Why Save Report... is off while library work runs; empty otherwise.
    public string WhyNotNow => IsBusy ? LibrarySaveReport.SavingText : string.Empty;

    // Save Report... (RefreshPreview, ReportForm.vb:176): a report of chosen
    // manuscripts needs one checked.
    public bool CanSave => !_closed && !IsSaving && !IsBusy && Html.Length > 0 && (!HasChoices || Choices.Any(choice => choice.IsChosen));

    // The path written last, for the tests; null before a save.
    public string? SavedPath { get; private set; }

    // The manuscripts checked, in the list's order; none for a report of one manuscript.
    public IReadOnlyList<Manuscript> Chosen => [.. Choices.Where(choice => choice.IsChosen).Select(choice => choice.Manuscript)];

    internal void RequestFocus() => FocusRequested?.Invoke(this, EventArgs.Empty);

    // The list anew from the library as it is now, each manuscript still
    // there keeping its check and a new one checked when it is in the
    // Pipeline; then the preview.
    internal void SetChoices(IEnumerable<Manuscript> manuscripts)
    {
        if (!HasChoices || _closed)
        {
            return;
        }

        // The same manuscripts in the same order: the list stays as it is,
        // with the row the keyboard is on.
        List<Manuscript> now = [.. manuscripts];
        if (now.Count == Choices.Count && now.Zip(Choices).All(pair => ReferenceEquals(pair.First, pair.Second.Manuscript)))
        {
            Refresh();
            return;
        }

        var kept = new Dictionary<Manuscript, bool>(ReferenceEqualityComparer.Instance);
        foreach (ReportChoice choice in Choices)
        {
            kept[choice.Manuscript] = choice.IsChosen;
        }

        Manuscript? selected = SelectedChoice?.Manuscript;
        Choices = [.. now.Select(manuscript => new ReportChoice(
            manuscript,
            kept.TryGetValue(manuscript, out bool chosen) ? chosen : manuscript.Location == ManuscriptLocation.Pipeline,
            OnChoiceChanged))];
        SelectedChoice = Choices.FirstOrDefault(choice => ReferenceEquals(choice.Manuscript, selected)) ?? (Choices.Count > 0 ? Choices[0] : null);
        Refresh();
    }

    // The preview built again from the records as they are
    // (RefreshPreview, ReportForm.vb:174-178). While library work runs
    // nothing is read; the preview is built once the work has ended.
    internal void Refresh()
    {
        if (_closed)
        {
            return;
        }

        _previewWait?.Stop();
        if (IsBusy)
        {
            _refreshWhenFree = true;
            SaidChanged();
            return;
        }

        _refreshWhenFree = false;
        if (_build(Chosen, IncludeDeadlines) is not { } html)
        {
            // What the report is about is gone.
            Close();
            return;
        }

        Html = html;
        Document = ReportDocument.Read(html);
        SaidChanged();
    }

    // The panel goes without a save: its owner closed it (a visit ended, the
    // record it reports on went).
    internal void Dismiss()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _previewWait?.Stop();
        if (_busy is not null)
        {
            _busy.PropertyChanged -= OnBusyChanged;
        }

        SaidChanged();
    }

    // Space or a click on a manuscript of the list (CheckOnClick, ReportForm.vb:70).
    [RelayCommand]
    private void Toggle(ReportChoice? choice)
    {
        if (choice is not null && !_closed)
        {
            choice.IsChosen = !choice.IsChosen;
        }
    }

    // Save Report... (SaveReport, ReportForm.vb:181-222).
    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (!CanSave)
        {
            return;
        }

        Message = string.Empty;
        IsSaving = true;
        try
        {
            // The page is built anew, as today's CurrentHtml() at the save.
            if (_build(Chosen, IncludeDeadlines) is not { } html)
            {
                Close();
                return;
            }

            IWindowDialogs dialogs = _interactions.Dialogs;
            string? path;
            try
            {
                path = await dialogs.ChooseReportPageAsync(Title, _fileName());
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Message = ReportWords.CouldNotSave + Environment.NewLine + Environment.NewLine + ex.Message;
                return;
            }

            if (string.IsNullOrWhiteSpace(path) || _closed)
            {
                return;
            }

            try
            {
                await File.WriteAllTextAsync(path, html, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                Message = ReportWords.CouldNotSave + Environment.NewLine + Environment.NewLine + DiagnosticsSectionViewModel.WriteFailureText(path, ex);
                return;
            }

            SavedPath = path;
            if (OpenAfterSaving)
            {
                try
                {
                    // Saved under a program's name, it asks first, as any
                    // file opened does (FileOpenService, #117).
                    if (!ProgramFileRule.AsksBeforeOpening(path) ||
                        await dialogs.AskAsync(new WindowQuestion(VersionTexts.OpenProgramCaption, VersionTexts.OpenProgramQuestion(path), ["_Yes", "_No"], 1, 1)) == 0)
                    {
                        await dialogs.OpenReportPageAsync(path);
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // Saving succeeded; opening is a convenience (ReportForm.vb:211-217).
                }
            }

            _interactions.Notice(ReportWords.Saved(_savedStart, path));
            Close();
        }
        finally
        {
            IsSaving = false;
        }
    }

    // Cancel, and Esc: the panel closes and nothing is saved.
    [RelayCommand]
    private void Cancel() => Close();

    partial void OnIncludeDeadlinesChanged(bool value) => SchedulePreview();

    partial void OnChoicesChanged(IReadOnlyList<ReportChoice> value) => SaidChanged();

    private void Close()
    {
        if (_closed)
        {
            return;
        }

        Dismiss();
        _close(this);
    }

    private void OnChoiceChanged(ReportChoice choice) => SchedulePreview();

    // A choice changed (SchedulePreview, ReportForm.vb:166-169): Save
    // Report... goes on or off at once, and the preview follows after the
    // wait, or once the library work that runs has ended.
    private void SchedulePreview()
    {
        if (_closed)
        {
            return;
        }

        if (_previewWait is null || IsBusy)
        {
            Refresh();
            return;
        }

        SaidChanged();
        _previewWait.Restart(PreviewDelay, Refresh);
    }

    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryBusy.IsLibraryBusy))
        {
            return;
        }

        if (!IsBusy && _refreshWhenFree)
        {
            Refresh();
        }
        else
        {
            SaidChanged();
        }
    }

    private void SaidChanged()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(WhyNotNow));
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }
}

// One manuscript of the Pipeline Report's list: its title as a result line
// names it (ReminderService.SafeManuscriptTitle, ReportForm.vb:75), and
// whether the report includes it.
public sealed partial class ReportChoice : ObservableObject
{
    private readonly Action<ReportChoice> _changed;

    [ObservableProperty]
    private bool _isChosen;

    internal ReportChoice(Manuscript manuscript, bool chosen, Action<ReportChoice> changed)
    {
        Manuscript = manuscript;
        Title = ReminderService.SafeManuscriptTitle(manuscript);
        _isChosen = chosen;
        _changed = changed;
    }

    public string Title { get; }

    internal Manuscript Manuscript { get; }

    partial void OnIsChosenChanged(bool value) => _changed(this);
}
