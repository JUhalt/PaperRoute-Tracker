using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Recovery.Notices;

// The recovery drafts' notices in the window (start-up design 2.5 and D2;
// the target map's line 469), in place of today's "Recovered Changes" box
// (Form1.RecoveryDraft.vb:101-147), which asked once after the Board's first
// render and deleted the draft after either answer. Here each draft an
// earlier session kept and nobody answered is one standing notice, newest
// first, that stays until it is answered:
//   "PaperRoute closed before your changes to '<title>' were saved (<when>)."
// with Open, which opens the manuscript (the page then shows the draft as
// unsaved changes and adopts it, which withdraws the notice), and Discard,
// which withdraws it and puts up "Discarded the kept changes to '<title>'."
// with Undo, until PaperRoute closes. A draft whose manuscript was saved in
// this session after the draft was kept says so (rule 6). The title is the
// library's record's, as today's box named it.
//
// It also tells the drafts what the library holds after each change, so a
// manuscript deleted (from the page's More menu or a card) takes this
// session's draft of it along (RecoveryDrafts.LibraryHolds).
public sealed class DraftNotices
{
    // A draft's notice: this, then the manuscript's id.
    public const string KeyPrefix = "recovery-draft:";

    // A discarded draft's notice, with Undo: this, then the manuscript's id.
    public const string DiscardedKeyPrefix = "recovery-draft-discarded:";

    public const string OpenText = "Open";

    public const string DiscardText = "Discard";

    public const string UndoText = "Undo";

    private readonly RecoveryDrafts _drafts;
    private readonly ILibrarySession _session;
    private readonly IInteractions _interactions;

    // The offers' notices as shown, newest first: key and text.
    private readonly List<(string Key, string Text)> _shown = [];

    private bool _started;

    public DraftNotices(RecoveryDrafts drafts, ILibrarySession session, IInteractions interactions)
    {
        _drafts = drafts ?? throw new ArgumentNullException(nameof(drafts));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _interactions = interactions ?? throw new ArgumentNullException(nameof(interactions));
    }

    // The offers' keys as shown, newest first (the tests' view of the order).
    public IReadOnlyList<string> ShownKeys => [.. _shown.Select(shown => shown.Key)];

    public static string KeyOf(Guid manuscriptId) => KeyPrefix + manuscriptId.ToString("D");

    public static string DiscardedKeyOf(Guid manuscriptId) => DiscardedKeyPrefix + manuscriptId.ToString("D");

    // Today's sentence (Form1.RecoveryDraft.vb:121-125) as a notice, with
    // when the draft was kept, in this computer's time, and rule 6's sentence
    // when a save of the manuscript came after it.
    public static string OfferText(string title, DateTime writtenAtUtc, string? savedAfter)
    {
        DateTime utc = writtenAtUtc.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(writtenAtUtc, DateTimeKind.Utc) : writtenAtUtc;
        string when = utc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        return "PaperRoute closed before your changes to '" + title + "' were saved (" + when + ")." +
            (string.IsNullOrWhiteSpace(savedAfter) ? string.Empty : " " + savedAfter);
    }

    public static string DiscardedText(string title) => "Discarded the kept changes to '" + title + "'.";

    // What a screen reader names each button: what it acts on, with the
    // manuscript's title (start-up design D2, the accessibility table).
    public static string OpenName(string title) => "Open the kept changes to '" + title + "'";

    public static string DiscardName(string title) => "Discard the kept changes to '" + title + "'";

    public static string UndoName(string title) => "Undo discarding the changes to '" + title + "'";

    // Step 13's recovery offer, once, after the first render: every slot is
    // read against the library's manuscripts, open is registered as the way
    // a notice opens its manuscript (the navigator, to the manuscript page),
    // and the notices show. The caller has checked that the library may be
    // written (LibraryWrites): on any other nothing is read or offered.
    public void Start(Func<Guid, Task<bool>> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        if (_started)
        {
            return;
        }

        _started = true;
        _drafts.OffersChanged += OnOffersChanged;
        _session.LibraryChanged += OnLibraryChanged;
        _drafts.ReadAtStart(LibraryIds());
        _drafts.OpenWith(open);
        Sync();
    }

    // Discard on a draft's notice: no longer offered, its file kept until
    // PaperRoute closes, and Undo offered meanwhile (rule 8).
    public void Discard(Guid manuscriptId)
    {
        string title = TitleOf(manuscriptId, _drafts.Offers.FirstOrDefault(offer => offer.ManuscriptId == manuscriptId)?.Title);
        if (!_drafts.Discard(manuscriptId))
        {
            Sync();
            return;
        }

        _interactions.Show(new StandingNotice(DiscardedKeyOf(manuscriptId), DiscardedText(title), NoticeKind.Info,
            [new NoticeAction(UndoText, new RelayCommand(() => Undo(manuscriptId)), UndoName(title))]));
    }

    // Undo on a discarded draft's notice: offered again, as before Discard.
    public void Undo(Guid manuscriptId)
    {
        _interactions.Withdraw(DiscardedKeyOf(manuscriptId));
        _ = _drafts.Undo(manuscriptId);
        Sync();
    }

    // The notices follow the offers: a notice whose draft is no longer
    // offered goes; when the rest are not exactly what is offered, in order
    // and wording, every one is shown again, the oldest first, so the newest
    // stands on top (the strip puts a new notice above those of its kind).
    private void Sync()
    {
        List<(string Key, string Text, Guid Id, string Title)> wanted = [.. _drafts.Offers.Select(offer =>
        {
            string title = TitleOf(offer.ManuscriptId, offer.Title);
            return (KeyOf(offer.ManuscriptId), OfferText(title, offer.WrittenAtUtc, offer.SavedAfter), offer.ManuscriptId, title);
        })];
        foreach ((string Key, string Text) gone in _shown.Where(shown => !wanted.Any(offer => offer.Key == shown.Key)).ToList())
        {
            _interactions.Withdraw(gone.Key);
            _shown.Remove(gone);
        }

        if (_shown.SequenceEqual(wanted.Select(offer => (offer.Key, offer.Text))))
        {
            return;
        }

        foreach ((string Key, string Text) shown in _shown)
        {
            _interactions.Withdraw(shown.Key);
        }

        _shown.Clear();
        for (int index = wanted.Count - 1; index >= 0; index--)
        {
            (string key, string text, Guid id, string title) = wanted[index];
            _interactions.Show(new StandingNotice(key, text, NoticeKind.Info,
            [
                new NoticeAction(OpenText, new AsyncRelayCommand(() => _drafts.OpenAsync(id)), OpenName(title)),
                new NoticeAction(DiscardText, new RelayCommand(() => Discard(id)), DiscardName(title)),
            ]));
        }

        _shown.AddRange(wanted.Select(offer => (offer.Key, offer.Text)));
    }

    private void OnOffersChanged(object? sender, EventArgs e) => Sync();

    // A manuscript deleted takes this session's draft of it along; a title
    // saved anew renames its notice.
    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        _drafts.LibraryHolds(LibraryIds());
        Sync();
    }

    private Guid[] LibraryIds() => [.. _session.Manuscripts.OfType<Manuscript>().Select(manuscript => manuscript.Id)];

    // The library's record's title, as today's box names it; the draft's own
    // when the library has none.
    private string TitleOf(Guid manuscriptId, string? fallback)
    {
        string? saved = _session.Manuscripts.FirstOrDefault(manuscript => manuscript is not null && manuscript.Id == manuscriptId)?.Title;
        return (string.IsNullOrWhiteSpace(saved) ? fallback : saved) ?? string.Empty;
    }
}
