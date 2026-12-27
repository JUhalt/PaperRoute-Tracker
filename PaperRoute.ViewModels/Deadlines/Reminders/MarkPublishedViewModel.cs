using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.ViewModels.Deadlines.Reminders;

// Mark Published from a Deadlines row (target map 5b, row 46): today's window
// (Forms\MarkPublishedForm.vb) as the row's publication result expanded, in
// its order: the question, the match, "PaperRoute will:" and each change it
// will make, the line that recorded submissions and decisions are left as
// they are, then Cancel and Mark Published. Mark Published changes the
// manuscript and saves at once (DeadlinesViewModel.MarkPublishedAsync);
// Cancel and Esc close it and change nothing.
public sealed partial class MarkPublishedViewModel : ObservableObject
{
    private readonly DeadlinesViewModel _page;

    internal MarkPublishedViewModel(DeadlinesViewModel page, string rowKey, Manuscript manuscript, PublicationMatch match, DateTime today)
    {
        _page = page;
        RowKey = rowKey;
        Manuscript = manuscript;
        Match = match;
        Heading = PublicationWords.MarkQuestion(PublicationWords.TitleOf(manuscript));
        Description = PublicationWords.Describe(match);
        Changes = [.. PublicationMatchService.DescribeMarkPublished(manuscript, match, today)];
        MarkCommand = new AsyncRelayCommand(() => _page.MarkPublishedAsync(this), () => CanMark);
        CancelCommand = new RelayCommand(() => _page.CloseMarkPublished(this));
    }

    // The row it is open in (DeadlineRowViewModel.Key).
    public string RowKey { get; }

    internal Manuscript Manuscript { get; }

    internal PublicationMatch Match { get; }

    public string Heading { get; }

    public string Description { get; }

    public string WillChange => PublicationWords.WillChange;

    // What Mark Published will change, one line each (PublicationMatchService.DescribeMarkPublished).
    public IReadOnlyList<string> Changes { get; }

    public string LeftAsRecorded => PublicationWords.LeftAsRecorded;

    public string MarkText => PublicationWords.MarkPublished;

    public string CancelText => PublicationWords.Cancel;

    // What a screen reader calls the whole: the window's title.
    public string Name => PublicationWords.MarkPublishedCaption;

    // Why Mark Published is off now (the read-only rule's line); empty while it can act.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMark), nameof(Tip))]
    [NotifyCanExecuteChangedFor(nameof(MarkCommand))]
    private string _whyOff = string.Empty;

    public string? Tip => WhyOff.Length > 0 ? WhyOff : null;

    public bool CanMark => WhyOff.Length == 0;

    public IAsyncRelayCommand MarkCommand { get; }

    public IRelayCommand CancelCommand { get; }
}
