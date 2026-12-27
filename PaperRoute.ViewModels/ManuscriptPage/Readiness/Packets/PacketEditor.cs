using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// Where the packet editor's view puts the keyboard when the editor asks.
public enum PacketEditorFocus
{
    Name,
    Version,
    Save,
}

// 1.0.x's New and Edit Submission Packet window (SubmissionPacketEditForm.vb)
// in place of the packet lists (target map row 82): the same fields in the
// same order (Packet name, Exact manuscript version, Readiness profile, Real
// journal submission, Revision round, Notes) with the same defaults: the
// name "Submission packet", the current version, no profile, no submission,
// no round; a new packet opened from a version, a profile or a submission
// starts with it (ApplyWorkflowDefaults). The round is on only with a
// submission, and 0 again without one. Nothing reaches the working copy
// until Create Packet or Save Changes, whose refusals, the core's own words,
// show over the buttons; Cancel drops what was typed. Typed values that
// differ from what it opened with are the section's pending input.
public sealed partial class PacketEditor : ObservableObject
{
    private readonly PacketsList _host;
    private readonly Opened _opened;
    private PacketEditorFocus? _focusWanted;
    private PacketLinkChoice? _selectedVersion;
    private PacketLinkChoice _selectedProfile;
    private PacketLinkChoice _selectedSubmission;
    private decimal? _round;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _notes;

    // Why the button kept nothing: no version chosen, or the core's refusal.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string _problem = string.Empty;

    // Save stopped on this editor's typed values.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    private PacketEditor(
        PacketsList host,
        Guid? packetId,
        IReadOnlyList<PacketLinkChoice> versions,
        IReadOnlyList<PacketLinkChoice> profiles,
        IReadOnlyList<PacketLinkChoice> submissions,
        Opened opened)
    {
        _host = host;
        PacketId = packetId;
        Versions = versions;
        Profiles = profiles;
        Submissions = submissions;
        _opened = opened;
        _name = opened.Name;
        _notes = opened.Notes;
        _selectedVersion = opened.Version;
        _selectedProfile = opened.Profile;
        _selectedSubmission = opened.Submission;
        _round = opened.Round;
    }

    // Asked by the editor for the keyboard; the view takes it once shown.
    public event EventHandler? FocusRequested;

    // The packet an edit changes; null for a new one.
    public Guid? PacketId { get; }

    public bool IsEdit => PacketId is not null;

    public string Heading => IsEdit ? PacketTexts.EditHeading : PacketTexts.NewHeading;

    // The button that keeps it: Create Packet, or Save Changes.
    public string SaveText => IsEdit ? PacketTexts.SaveChanges : PacketTexts.CreatePacket;

    public string Unfinished => IsEdit ? PacketTexts.EditUnfinished : PacketTexts.NewUnfinished;

    // The versions, oldest first (GetChronologicalVersions); the profiles by
    // journal, after none; the submissions, the latest first, after none.
    public IReadOnlyList<PacketLinkChoice> Versions { get; }

    public IReadOnlyList<PacketLinkChoice> Profiles { get; }

    public IReadOnlyList<PacketLinkChoice> Submissions { get; }

    // A list that lets go of its choice keeps the last one.
    public PacketLinkChoice? SelectedVersion
    {
        get => _selectedVersion;
        set
        {
            if (value is not null && !ReferenceEquals(_selectedVersion, value))
            {
                _selectedVersion = value;
                Problem = string.Empty;
                OnPropertyChanged(nameof(HasInput));
            }

            OnPropertyChanged();
        }
    }

    public PacketLinkChoice SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (value is not null && !ReferenceEquals(_selectedProfile, value))
            {
                _selectedProfile = value;
                Problem = string.Empty;
                OnPropertyChanged(nameof(HasInput));
            }

            OnPropertyChanged();
        }
    }

    // The submission; none takes the round with it (SubmissionSelectionChanged).
    public PacketLinkChoice SelectedSubmission
    {
        get => _selectedSubmission;
        set
        {
            if (value is not null && !ReferenceEquals(_selectedSubmission, value))
            {
                _selectedSubmission = value;
                Problem = string.Empty;
                OnPropertyChanged(nameof(HasSubmission));
                if (!HasSubmission)
                {
                    Round = 0;
                }

                OnPropertyChanged(nameof(HasInput));
            }

            OnPropertyChanged();
        }
    }

    // A round belongs to a submission only.
    public bool HasSubmission => _selectedSubmission.Id is not null;

    // The revision round, 0 for none; an emptied box stays empty while a
    // person types and counts as 0.
    public decimal? Round
    {
        get => _round;
        set
        {
            decimal? wanted = value is decimal typed ? decimal.Truncate(Math.Clamp(typed, 0, int.MaxValue)) : null;
            if (_round != wanted)
            {
                _round = wanted;
                OnPropertyChanged(nameof(HasInput));
            }

            OnPropertyChanged();
        }
    }

    public bool HasProblem => Problem.Length > 0;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Why the button that keeps the packet is off now.
    public string WhyNoWrite => _host.WhyNoWrite;

    // Typed values that differ from what the editor opened with.
    public bool HasInput =>
        !string.Equals(Name ?? string.Empty, _opened.Name, StringComparison.Ordinal) ||
        !string.Equals(Notes ?? string.Empty, _opened.Notes, StringComparison.Ordinal) ||
        _selectedVersion?.Id != _opened.Version?.Id ||
        _selectedProfile.Id != _opened.Profile.Id ||
        _selectedSubmission.Id != _opened.Submission.Id ||
        (_round ?? 0) != _opened.Round;

    // The round as the packet keeps it (SavePacket): only with a submission,
    // and none for 0.
    internal int? RoundValue => HasSubmission && _round is decimal round and > 0 ? (int)round : null;

    // New Packet...: the defaults, then what the scope names.
    internal static PacketEditor ForNew(PacketsList host, Manuscript manuscript, PacketScope? scope)
    {
        Lists lists = ReadLists(manuscript);
        var opened = new Opened(
            PacketTexts.DefaultName,
            string.Empty,
            Pick(lists.Versions, scope?.VersionId) ?? DefaultVersion(lists.Versions, manuscript),
            Pick(lists.Profiles, scope?.ReadinessProfileId) ?? lists.Profiles[0],
            Pick(lists.Submissions, scope?.SubmissionId) ?? lists.Submissions[0],
            0);
        return new PacketEditor(host, null, lists.Versions, lists.Profiles, lists.Submissions, opened);
    }

    // Edit: the packet as it stands (LoadExistingPacket). A link whose record
    // is gone shows the default, as 1.0.x's lists did.
    internal static PacketEditor ForEdit(PacketsList host, Manuscript manuscript, SubmissionPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        Lists lists = ReadLists(manuscript);
        PacketLinkChoice submission = Pick(lists.Submissions, packet.SubmissionId) ?? lists.Submissions[0];
        var opened = new Opened(
            packet.Label ?? string.Empty,
            packet.Notes ?? string.Empty,
            Pick(lists.Versions, packet.ManuscriptVersionId) ?? DefaultVersion(lists.Versions, manuscript),
            Pick(lists.Profiles, packet.ReadinessProfileId) ?? lists.Profiles[0],
            submission,
            submission.Id is null ? 0 : Math.Max(0, packet.RevisionRoundNumber ?? 0));
        return new PacketEditor(host, packet.Id, lists.Versions, lists.Profiles, lists.Submissions, opened);
    }

    // The keyboard asked for, if the view has not taken it yet.
    public PacketEditorFocus? TakeFocusWanted()
    {
        PacketEditorFocus? wanted = _focusWanted;
        _focusWanted = null;
        return wanted;
    }

    internal void RequestFocus(PacketEditorFocus part)
    {
        _focusWanted = part;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    internal void ShowProblem(string words) => Problem = words;

    // Save stopped on this editor: its line, under its button.
    internal void ShowUnfinished() => UnfinishedProblem = HasInput ? Unfinished : string.Empty;

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        SaveCommand.NotifyCanExecuteChanged();
    }

    // Create Packet, or Save Changes.
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private void Save() => _host.Commit(this);

    // Cancel: nothing is kept.
    [RelayCommand]
    private void Cancel() => _host.Cancel(this);

    private bool CanWrite() => _host.CanChange;

    private static PacketLinkChoice? Pick(IReadOnlyList<PacketLinkChoice> choices, Guid? id) =>
        id is null ? null : choices.FirstOrDefault(choice => choice.Id == id);

    // The current version, else the first (PopulateOptions).
    private static PacketLinkChoice? DefaultVersion(IReadOnlyList<PacketLinkChoice> versions, Manuscript manuscript) =>
        Pick(versions, manuscript.CurrentVersionId) ?? (versions.Count > 0 ? versions[0] : null);

    private static Lists ReadLists(Manuscript manuscript)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        return new Lists(
            manuscript.Versions is null ? [] : [.. ManuscriptVersionService.GetChronologicalVersions(manuscript).Select(version => new PacketLinkChoice(version.Id, PacketTexts.VersionName(version)))],
            [
                new PacketLinkChoice(null, PacketTexts.NoProfile),
                .. (manuscript.ReadinessProfiles ?? [])
                    .Where(profile => profile is not null)
                    .OrderBy(profile => profile.JournalName, StringComparer.CurrentCultureIgnoreCase)
                    .Select(profile => new PacketLinkChoice(profile.Id, PacketTexts.ProfileName(profile))),
            ],
            [
                new PacketLinkChoice(null, PacketTexts.NotSubmitted),
                .. (manuscript.Submissions ?? [])
                    .Where(submission => submission is not null)
                    .OrderByDescending(submission => submission.SubmittedDate)
                    .Select(submission => new PacketLinkChoice(submission.Id, PacketTexts.SubmissionName(submission))),
            ]);
    }

    private sealed record Lists(IReadOnlyList<PacketLinkChoice> Versions, IReadOnlyList<PacketLinkChoice> Profiles, IReadOnlyList<PacketLinkChoice> Submissions);

    // What the editor opened with.
    private sealed record Opened(string Name, string Notes, PacketLinkChoice? Version, PacketLinkChoice Profile, PacketLinkChoice Submission, decimal Round);
}
