using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// Where the export panel's view puts the keyboard when the panel asks.
public enum PacketExportFocus
{
    PackageName,
    Stop,
    Export,
}

// What the panel's line is about, which its colour repeats.
public enum PacketExportTone
{
    Plain,
    Working,
    Done,
    Problem,
}

// Export Submission Packet (#428, build 13, PACKETCHECK; target map row
// 84), 1.0.x's window (PacketExportForm.vb) as a panel in place of the
// selected packet's files: the package's name, each file with what it holds
// and whether it goes in, the notes and the package's details, authors and
// abstract, the acknowledgment of hidden information, and Export..., which
// asks where and writes one .zip.
//
// It works on a plan the core made from copies of the records when it was
// opened (PacketExportService.Prepare), unsaved changes of the page
// included, so what the page changes later is not in it, and nothing here
// changes the record: it is no unsaved work, Discard and a save close it.
// The files are read when it opens (CheckFiles) and again when one changed
// or went missing before the export; both that and the writing are a
// PacketWork. Stop ends the check and closes the panel, which has nothing to
// show without it; Stop during the export keeps the panel and its choices.
// The core writes beside the target and moves the finished .zip over it, so
// a failed or stopped one leaves nothing and touches no file that was there.
public sealed partial class PacketExportPanel : ObservableObject
{
    private const string ZipExtension = ".zip";

    private readonly PacketsList _host;
    private readonly PacketExportPlan _plan;
    private HashSet<PacketExportRow> _withFindings = [];
    private PacketExportFocus? _focusWanted;
    private bool _isExporting;
    private bool _checkFailed;
    private bool _isAcknowledged;
    private bool _isWritten;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStrongWarning))]
    private string _strongWarning = string.Empty;

    [ObservableProperty]
    private bool _needsAcknowledgment;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _status = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStatusWorking))]
    [NotifyPropertyChangedFor(nameof(IsStatusDone))]
    [NotifyPropertyChangedFor(nameof(IsStatusProblem))]
    private PacketExportTone _tone;

    // Save stopped on the export while it runs.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    // Cancel was chosen while files were read: it closes once they are let go.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    private bool _isClosing;

    internal PacketExportPanel(PacketsList host, Manuscript manuscript, SubmissionPacket packet, AuthorLibraryData library)
    {
        _host = host;
        PacketId = packet.Id;
        _plan = PacketExportService.Prepare(manuscript, packet, library);
        Details = PacketExportTexts.Details(_plan, packet.ManuscriptVersionId != Guid.Empty);
        Files = [.. _plan.Rows.Select(row => new PacketExportItem(this, row))];
        RefreshState();
    }

    // Asked by the panel for the keyboard; the view takes it once shown.
    public event EventHandler? FocusRequested;

    public Guid PacketId { get; }

    public IReadOnlyList<PacketExportItem> Files { get; }

    public string Details { get; }

    public bool IsBlinded => _plan.IsBlinded;

    // The summary page's heading and the .zip's suggested name; changed at
    // any time but while the .zip is written.
    public string PackageName
    {
        get => _plan.PackageName;
        set
        {
            if (!_isExporting && !string.Equals(_plan.PackageName, value, StringComparison.Ordinal))
            {
                _plan.PackageName = value ?? string.Empty;
                if (IsIdle)
                {
                    RefreshState();
                }
            }

            OnPropertyChanged();
        }
    }

    public bool IncludesAuthors
    {
        get => _plan.IncludeAuthors;
        set
        {
            if (CanIncludeAuthors)
            {
                _plan.IncludeAuthors = value;
            }

            OnPropertyChanged();
        }
    }

    public bool IncludesAbstract
    {
        get => _plan.IncludeAbstract;
        set
        {
            if (IsIdle)
            {
                _plan.IncludeAbstract = value;
            }

            OnPropertyChanged();
        }
    }

    // "I've checked the hidden information listed above."
    public bool IsAcknowledged
    {
        get => _isAcknowledged;
        set
        {
            if (IsIdle && _isAcknowledged != value)
            {
                _isAcknowledged = value;
                RefreshState();
            }

            OnPropertyChanged();
        }
    }

    // No file is read or written for the panel now.
    public bool IsIdle => !_host.IsWorking;

    public bool IsBusy => !IsIdle;

    public bool IsNameReadOnly => _isExporting;

    // An anonymized package names no authors.
    public bool CanIncludeAuthors => IsIdle && !IsBlinded;

    public bool HasStrongWarning => StrongWarning.Length > 0;

    public bool HasStatus => Status.Length > 0;

    public bool IsStatusWorking => Tone == PacketExportTone.Working;

    public bool IsStatusDone => Tone == PacketExportTone.Done;

    public bool IsStatusProblem => Tone == PacketExportTone.Problem;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Why Export... is off while library work runs.
    public string WhyNoExport => _host.WhyNoRead;

    // The keyboard asked for, if the view has not taken it yet.
    public PacketExportFocus? TakeFocusWanted()
    {
        PacketExportFocus? wanted = _focusWanted;
        _focusWanted = null;
        return wanted;
    }

    // The .zip could be written now: a check went through, a file goes in,
    // and hidden information found was acknowledged.
    private bool CanExport() =>
        IsIdle && WhyNoExport.Length == 0 && _plan.FilesChecked && !_checkFailed && _plan.IncludedRows().Count > 0 && (_withFindings.Count == 0 || IsAcknowledged);

    // Export... (ExportAsync): where to, then the .zip on a worker. The
    // panel stays open and says how it went; when a file changed or went
    // missing, the files are read again, and it says that too.
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task Export()
    {
        EndEdits();
        if (!CanExport())
        {
            return;
        }

        string? path = await _host.ChooseExportFileAsync(_plan.DefaultFileName());
        if (string.IsNullOrWhiteSpace(path) || !_host.Shows(this) || !CanExport())
        {
            RequestFocus(PacketExportFocus.Export);
            return;
        }

        if (!path.EndsWith(ZipExtension, StringComparison.OrdinalIgnoreCase))
        {
            // A picker that adds no extension asked about another name: what
            // is there under the .zip's is not replaced without a question.
            path += ZipExtension;
            if (Path.Exists(path))
            {
                ShowStatus(PacketExportTexts.AlreadyThere(Path.GetFileName(path)), PacketExportTone.Problem);
                RequestFocus(PacketExportFocus.Export);
                return;
            }
        }

        if (_host.BeginWork() is not { } work)
        {
            return;
        }

        _isExporting = true;
        ShowStatus(PacketExportTexts.Exporting, PacketExportTone.Working);
        RefreshState();
        RequestFocus(PacketExportFocus.Stop);
        string message;
        var tone = PacketExportTone.Problem;
        bool checkAgain = false;
        try
        {
            PacketExportResult result = await work.Run(stop => PacketExportService.WriteZip(_plan, path, cancellationToken: stop));
            message = PacketExportTexts.Exported(result, path);
            tone = PacketExportTone.Done;
        }
        catch (PacketExportException refused)
        {
            message = refused.Message;
            checkAgain = refused.Kind is PacketExportFailure.ChangedSincePreview or PacketExportFailure.SourceMissing
                or PacketExportFailure.SourceUnreadable or PacketExportFailure.SourceChangedWhileReading;
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            message = PacketExportTexts.ExportFailed;
        }

        _isExporting = false;
        UnfinishedProblem = string.Empty;
        _host.LeaveWork(work);
        try
        {
            if (!_host.Shows(this) || IsClosing)
            {
                // Closed meanwhile: a .zip finished before the stop reached
                // it is there, and the person hears of it.
                if (tone == PacketExportTone.Done)
                {
                    _isWritten = true;
                    _host.NoteExported(message);
                }

                return;
            }

            ShowStatus(message, tone);
            RefreshState();
            RequestFocus(PacketExportFocus.Export);
        }
        finally
        {
            work.End();
        }

        if (checkAgain && !work.IsStopped)
        {
            await CheckAsync(message);
        }
    }

    // Stop: the export ends, its unfinished file goes and the panel stays;
    // a check ends and the panel closes, as closing 1.0.x's window ended it.
    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task Stop()
    {
        if (_isExporting)
        {
            ShowStatus(PacketTexts.Stopping, PacketExportTone.Working);
            _host.StopWork();
            StopCommand.NotifyCanExecuteChanged();
            return;
        }

        await CloseAsync();
    }

    // Cancel, and Esc: the panel closes; an export or a check that runs is
    // stopped first and its end waited for (OnFormClosing).
    [RelayCommand(CanExecute = nameof(CanCancel))]
    private Task Cancel() => CloseAsync();

    private bool CanStop() => IsBusy && !IsClosing;

    private bool CanCancel() => !IsClosing;

    // The files read again, or for the first time (CheckFilesAsync): then
    // what was found and the line given. A new look needs a new acknowledgment.
    internal async Task CheckAsync(string statusAfter = "")
    {
        if (_host.BeginWork() is not { } work)
        {
            return;
        }

        ShowStatus(PacketExportTexts.Checking, PacketExportTone.Working);
        RefreshState();
        bool failed = false;
        try
        {
            await work.Run(stop =>
            {
                PacketExportService.CheckFiles(_plan, stop);
                return true;
            });
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Stopped, or the file system failed: nothing is exported until
            // a check goes through.
            failed = true;
        }

        _checkFailed = failed;
        _withFindings = [];
        _isAcknowledged = false;
        UnfinishedProblem = string.Empty;
        _host.LeaveWork(work);
        try
        {
            if (!_host.Shows(this) || IsClosing)
            {
                return;
            }

            if (work.IsStopped)
            {
                // Stopped by leaving the page, and the person stayed: as
                // with Stop, the panel closes, having nothing to show.
                _host.CloseExport(this, PacketExportTexts.CheckStopped);
                return;
            }

            OnPropertyChanged(nameof(IsAcknowledged));
            ShowStatus(failed ? PacketExportTexts.CheckFailed : statusAfter, failed || statusAfter.Length > 0 ? PacketExportTone.Problem : PacketExportTone.Plain);
            RefreshState();
        }
        finally
        {
            work.End();
        }
    }

    // A file goes in or not, or has another name or label: names are
    // cleaned, and numbered among the files included (GridCellChanged).
    internal void FileChanged(PacketExportItem? typing = null)
    {
        _plan.RefreshNames();
        foreach (PacketExportItem file in Files)
        {
            if (!ReferenceEquals(file, typing))
            {
                file.Show();
            }
        }

        RefreshState();
    }

    // Work of the page began or ended.
    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsNameReadOnly));
        OnPropertyChanged(nameof(CanIncludeAuthors));
        OnPropertyChanged(nameof(WhyNoExport));
        ExportCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    internal void ShowUnfinished() => UnfinishedProblem = IsBusy ? PacketExportTexts.Unfinished : string.Empty;

    internal void RequestFocus(PacketExportFocus part)
    {
        _focusWanted = part;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    // What was stopped is said beside the files, unless the .zip was
    // finished before the stop reached it.
    private async Task CloseAsync()
    {
        string stopped = _isExporting ? PacketExportTexts.ExportStopped : IsBusy ? PacketExportTexts.CheckStopped : string.Empty;
        IsClosing = true;
        if (IsBusy)
        {
            ShowStatus(PacketTexts.Stopping, PacketExportTone.Working);
        }

        StopCommand.NotifyCanExecuteChanged();
        await _host.StopWorkAsync();
        _host.CloseExport(this, _isWritten ? string.Empty : stopped);
    }

    private void EndEdits()
    {
        foreach (PacketExportItem file in Files)
        {
            file.EndEdit();
        }
    }

    // What follows from the files and choices (RefreshState): while files
    // are read, only what may be changed.
    private void RefreshState()
    {
        if (IsIdle)
        {
            HashSet<PacketExportRow> found = [.. _plan.IncludedRows().Where(row => row.Hidden is { HasFindings: true })];
            if (_isAcknowledged && !found.IsSubsetOf(_withFindings))
            {
                // Ticked for other files: one with hidden information that
                // joins them needs a fresh look.
                _isAcknowledged = false;
                OnPropertyChanged(nameof(IsAcknowledged));
            }

            _withFindings = found;
            NeedsAcknowledgment = found.Count > 0;
            StrongWarning = _plan.BlindedManuscriptNamesPerson() ? PacketExportTexts.StrongWarning(_plan) : string.Empty;
            Notes = PacketExportTexts.Notes(_plan);
        }

        foreach (PacketExportItem file in Files)
        {
            if (!file.IsTyped)
            {
                file.Show();
            }
        }

        NotifyCommands();
    }

    private void ShowStatus(string text, PacketExportTone tone)
    {
        Status = text;
        Tone = tone;
    }
}
