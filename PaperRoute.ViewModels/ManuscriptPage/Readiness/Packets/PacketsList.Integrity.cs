using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// The integrity bar of the packet's files (#428, build 13, PACKETCHECK;
// the integrity half of target map row 81), as 1.0.x's Submission Packet
// Vault has it (SubmissionPacketVaultForm.vb): Check Files compares every
// file of the selected packet with its saved fingerprint; Record
// Fingerprint, or Replace Fingerprint... after a question, reads the
// selected file and keeps the fingerprint of what it holds now; and a
// summary counts what was last seen. Each file's row and details say the
// answer in words. The core reads (SubmissionPacketIntegrityService); a
// file is only ever read.
//
// A check changes nothing in the record: what it saw is kept here, for this
// visit of the page. A recording changes the file's four fingerprint fields
// and the packet's changed date in the working copy, only after the whole
// file was read; the page's Save writes them and Discard drops them.
//
// The reading is a PacketWork, one at a time, over copies of the records.
// 1.0.x's window was modal and turned its lists off meanwhile: here the
// packets' lists and commands wait (IsEditing), the other sections' editors
// too, Save stops with a line, and Stop is on. A stopped run keeps nothing
// and says so. Leaving the page stops it first (ManuscriptEditorViewModel.CanLeaveAsync).
public sealed partial class PacketsList
{
    // Save stopped on a check, a recording or an export still running.
    public const string WorkField = "Readiness.Packets.Work";

    private readonly Dictionary<(Guid Packet, Guid File), Seen> _seen = [];
    private PacketWork? _work;
    private string _workText = string.Empty;

    // Run on the worker before each reading, for the tests, which hold it there.
    internal Action<CancellationToken>? BeforeReading { get; set; }

    // A check, a recording or an export reads files now.
    public bool IsWorking => _work is not null;

    // A check or a recording, which the bar shows with Stop; an export is its panel's.
    public bool IsChecking => IsWorking && !IsExporting;

    // Record Fingerprint, or Replace Fingerprint... for a file that has one.
    public string RecordText => SelectedFileRecord() is { } file && !string.IsNullOrWhiteSpace(file.Sha256)
        ? PacketTexts.ReplaceFingerprint
        : PacketTexts.RecordFingerprint;

    // What the bar says: what runs, or what was last seen of the files.
    public string SummaryText => IsChecking ? _workText
        : !IsShown ? string.Empty
        : Selected() is not { } packet || !FilesOf(packet).Any() ? PacketTexts.NothingToCheck
        : PacketTexts.Observation(FilesOf(packet).Select(file => StateOf(packet.Id, file).Status));

    // Why a step that only reads is off: library work runs. A library that
    // cannot be saved is still checked and exported, as nothing is written.
    public string WhyNoRead => _section.IsLibraryInUse ? LibrarySaveReport.SavingText : string.Empty;

    // Why Check Files and Export Packet... are off: the same, or an editor of
    // the page is open.
    public string WhyReadWaits => WhyNoRead is { Length: > 0 } line ? line : _frame.Editors.WhyWaits;

    // Check Files (CheckFilesClicked).
    [RelayCommand(CanExecute = nameof(CanCheckFiles))]
    private Task CheckFiles() => CanCheckFiles() && Selected() is { } packet
        ? ReadFilesAsync(packet.Id, [.. FilesOf(packet)], records: false, replaces: false)
        : Task.CompletedTask;

    // Record Fingerprint (RecordFingerprintClicked): a saved one is replaced
    // only after 1.0.x's question, No the default.
    [RelayCommand(CanExecute = nameof(CanRecordFingerprint))]
    private async Task RecordFingerprint()
    {
        if (!CanRecordFingerprint() || Selected() is not { } packet || SelectedFileRecord() is not { } file)
        {
            return;
        }

        bool replaces = !string.IsNullOrWhiteSpace(file.Sha256);
        Guid packetId = packet.Id;
        Guid fileId = file.Id;
        int token = _frame.Copy.Token;
        if (replaces)
        {
            Say();
            var question = new WindowQuestion(PacketTexts.ReplaceCaption, PacketTexts.ReplaceQuestion(file), PacketTexts.YesNo, 1, 1);
            if (await _frame.Dialogs.AskAsync(question) != 0)
            {
                RequestFocus(PacketsFocus.Record);
                return;
            }
        }

        if (CanRecordFingerprint() && _frame.Copy.Token == token && _packetId == packetId && SelectedFileRecord() is { } chosen && chosen.Id == fileId)
        {
            await ReadFilesAsync(packetId, [chosen], records: true, replaces);
        }
    }

    // Stop, beside the bar's line.
    [RelayCommand(CanExecute = nameof(CanStopWork))]
    private void StopChecking() => StopWork();

    // The work running is stopped; it says so when it has ended.
    internal void StopWork()
    {
        if (_work is { IsStopped: false } work)
        {
            ShowWork(PacketTexts.Stopping);
            work.Stop();
            StopCheckingCommand.NotifyCanExecuteChanged();
        }
    }

    // The same, done once it has ended: for leaving the page.
    internal async Task StopWorkAsync()
    {
        while (_work is { } work)
        {
            StopWork();
            await work.Ended;
        }
    }

    // One reading at a time: null while another runs.
    internal PacketWork? BeginWork()
    {
        if (_work is not null)
        {
            return null;
        }

        _work = new PacketWork(BeforeReading);
        RaiseEditors();
        return _work;
    }

    // The reading is over: the commands come back. Its beginner then deals
    // with how it ended, and ends it.
    internal void LeaveWork(PacketWork work)
    {
        if (ReferenceEquals(_work, work))
        {
            _work = null;
            _workText = string.Empty;
            RaiseEditors();
        }
    }

    // The files read one after another on the worker (RunIntegrityOperationAsync),
    // each over a copy of its record, and what was seen adopted at the end:
    // all of it, or, once stopped, nothing.
    private async Task ReadFilesAsync(Guid packetId, List<SubmissionPacketFile> files, bool records, bool replaces)
    {
        if (BeginWork() is not { } work)
        {
            return;
        }

        List<SubmissionPacketFile> copies = [.. files.Select(CopyOf)];
        var results = new List<PacketFileIntegrityResult>(copies.Count);
        string failure = string.Empty;
        int token = _frame.Copy.Token;
        Say();
        RequestFocus(PacketsFocus.Stop);
        try
        {
            for (int index = 0; index < copies.Count && !work.IsStopped; index++)
            {
                SubmissionPacketFile copy = copies[index];
                ShowWork(records ? PacketTexts.Recording : PacketTexts.Checking(index + 1, copies.Count));
                results.Add(await work.Run(stop => records
                    ? SubmissionPacketIntegrityService.CaptureBaseline(copy, replaces, cancellationToken: stop)
                    : SubmissionPacketIntegrityService.Verify(copy, stop)));
            }
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            // Stopped, or, which the core never means, not finished.
            failure = PacketTexts.CheckNotFinished(failed);
        }

        LeaveWork(work);
        try
        {
            if (_frame.Copy.Token != token)
            {
                // Discarded meanwhile, or another record is shown.
                return;
            }

            Say();
            if (work.IsStopped)
            {
                Say(fileMessage: records ? PacketTexts.RecordingStopped : PacketTexts.CheckStopped);
            }
            else if (failure.Length > 0)
            {
                Say(fileMessage: failure);
            }
            else if (records)
            {
                KeepFingerprint(packetId, copies[0], results[0], token);
            }
            else
            {
                for (int index = 0; index < copies.Count; index++)
                {
                    _seen[(packetId, copies[index].Id)] = new Seen(copies[index], results[index]);
                }

                RefreshFiles();
            }

            if (IsShown)
            {
                RequestFocus(records ? PacketsFocus.Record : PacketsFocus.Check);
            }
        }
        finally
        {
            work.End();
        }
    }

    // A recording's end: what was seen, and, only when the whole file was
    // read, its fingerprint in the working copy, as 1.0.x writes it.
    private void KeepFingerprint(Guid packetId, SubmissionPacketFile read, PacketFileIntegrityResult result, int token)
    {
        _seen[(packetId, read.Id)] = new Seen(read, result);
        if (result.Status != PacketFileIntegrityStatus.Unchanged)
        {
            RefreshFiles();
            return;
        }

        bool kept = false;
        if (CanChange)
        {
            _frame.Copy.Edit(token, working =>
            {
                if (Find(working, packetId) is { } packet && FilesOf(packet).FirstOrDefault(item => item.Id == read.Id) is { } file && IsSameFile(file, read))
                {
                    file.Sha256 = read.Sha256;
                    file.FileSizeBytes = read.FileSizeBytes;
                    file.LastWriteTimeUtc = read.LastWriteTimeUtc;
                    file.HashComputedAtUtc = read.HashComputedAtUtc;
                    packet.LastModifiedAtUtc = read.HashComputedAtUtc ?? packet.LastModifiedAtUtc;
                    kept = true;
                }
            });
        }

        if (!kept)
        {
            // Library work that began meanwhile holds the record.
            _seen.Remove((packetId, read.Id));
            Say(fileMessage: PacketTexts.NotRecorded);
        }

        RefreshFiles();
    }

    private void ShowWork(string text)
    {
        _workText = text;
        OnPropertyChanged(nameof(SummaryText));
    }

    // The fields the core reads, so the worker never touches the record.
    private static SubmissionPacketFile CopyOf(SubmissionPacketFile file) => new()
    {
        Id = file.Id,
        StorageMode = file.StorageMode,
        LocalFilePath = file.LocalFilePath,
        Sha256 = file.Sha256,
        FileSizeBytes = file.FileSizeBytes,
        LastWriteTimeUtc = file.LastWriteTimeUtc,
        HashComputedAtUtc = file.HashComputedAtUtc,
    };

    private static bool IsSameFile(SubmissionPacketFile first, SubmissionPacketFile second) =>
        first.StorageMode == second.StorageMode && string.Equals(first.LocalFilePath, second.LocalFilePath, StringComparison.Ordinal);

    // A step that only reads may begin: nothing else is open on the page.
    private bool CanRead() => _frame.IsLoaded && WhyReadWaits.Length == 0 && Selected() is not null;

    private bool CanCheckFiles() => CanRead() && Selected() is { } packet && FilesOf(packet).Any();

    // As 1.0.x: only a file that is linked or copied and has a path.
    private bool CanRecordFingerprint() =>
        CanUsePacket() && SelectedFileRecord() is { } file && file.StorageMode != SubmissionPacketFileStorageMode.MetadataOnly && !string.IsNullOrWhiteSpace(file.LocalFilePath);

    private bool CanStopWork() => _work is { IsStopped: false };

    // What a check or a recording saw of a file, and of which: once the file
    // has another path, storage or fingerprint, it says nothing of it.
    private sealed class Seen(SubmissionPacketFile read, PacketFileIntegrityResult result)
    {
        public PacketFileIntegrityResult Result => result;

        public bool IsOf(SubmissionPacketFile file) =>
            IsSameFile(file, read) && string.Equals(file.Sha256 ?? string.Empty, read.Sha256 ?? string.Empty, StringComparison.Ordinal);
    }
}
