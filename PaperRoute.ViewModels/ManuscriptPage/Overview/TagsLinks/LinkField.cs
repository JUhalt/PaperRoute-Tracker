using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

// The Links card's three boxes.
public enum LinkFieldKind
{
    ManuscriptUrl,
    PreprintDoi,
    PreprintUrl,
}

// One box of the Links card over the working copy: the manuscript's own
// address, the preprint's DOI or the preprint's address. In 1.0.x the three
// wait in the Journal, Preprint & Links window until its Save & Close checks
// them (ManuscriptLinksForm.vb:1085-1143); here what is typed waits in its box,
// as the section's pending input, until the page's Save checks it: text that
// passes joins the record in the form 1.0.x keeps (an address trimmed, a DOI
// as DoiNormalizer writes it), and text that does not stops Save with 1.0.x's
// message under the box. So the record never holds an address or a DOI that
// was not checked. Text typed back to the record's value is no change.
public sealed partial class LinkField : ObservableObject
{
    private readonly ManuscriptLinks _card;
    private string _text = string.Empty;
    private string _stored = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string _problem = string.Empty;

    internal LinkField(ManuscriptLinks card, LinkFieldKind kind)
    {
        _card = card;
        Kind = kind;
    }

    public LinkFieldKind Kind { get; }

    // Where Save's problem is filed.
    public string Field => "Overview.Links." + Kind;

    // The box's text, as typed.
    public string Text
    {
        get => _text;
        set
        {
            if (SetProperty(ref _text, value ?? string.Empty))
            {
                Problem = string.Empty;
                _card.FieldTyped();
            }
        }
    }

    // Under the box: why Save stopped on it.
    public bool HasProblem => Problem.Length > 0;

    // The text differs from the record's value.
    public bool IsPending => !string.Equals(_text.Trim(), _stored.Trim(), StringComparison.Ordinal);

    // The text as Save keeps it; false, with 1.0.x's message, when it does
    // not pass its check. Empty passes: each of the three may be left blank.
    internal bool TryRead(out string value, out string message)
    {
        message = string.Empty;
        if (Kind == LinkFieldKind.PreprintDoi)
        {
            value = DoiNormalizer.Normalize(_text) ?? string.Empty;
            if (value.Length > 0 && !DoiNormalizer.IsValid(value))
            {
                message = TagsLinksTexts.InvalidPreprintDoi;
                return false;
            }

            return true;
        }

        value = _text.Trim();
        if (value.Length > 0 && !UrlSafetyService.IsSafeHttpUrl(value))
        {
            message = Kind == LinkFieldKind.ManuscriptUrl ? TagsLinksTexts.InvalidManuscriptUrl : TagsLinksTexts.InvalidPreprintUrl;
            return false;
        }

        return true;
    }

    internal string Read(Manuscript record) => Kind switch
    {
        LinkFieldKind.ManuscriptUrl => record.ManuscriptUrl,
        LinkFieldKind.PreprintDoi => record.Metadata?.PreprintDoi,
        _ => record.Metadata?.PreprintUrl,
    } ?? string.Empty;

    internal void Write(Manuscript record, string value)
    {
        if (Kind == LinkFieldKind.ManuscriptUrl)
        {
            record.ManuscriptUrl = value;
            return;
        }

        record.Metadata ??= new ManuscriptMetadata();
        if (Kind == LinkFieldKind.PreprintDoi)
        {
            record.Metadata.PreprintDoi = value;
        }
        else
        {
            record.Metadata.PreprintUrl = value;
        }
    }

    // After the copy's Changed: a box with nothing typed follows the record;
    // after a load, a discard or a save (reset) every box does.
    internal void Show(string stored, bool reset)
    {
        bool follows = reset || !IsPending;
        _stored = stored;
        if (follows && !string.Equals(stored.Trim(), _text.Trim(), StringComparison.Ordinal))
        {
            SetProperty(ref _text, stored, nameof(Text));
        }

        if (reset)
        {
            Problem = string.Empty;
        }
    }

    // Save put the checked value into the record: the box shows it.
    internal void Joined(string value)
    {
        _stored = value;
        SetProperty(ref _text, value, nameof(Text));
        Problem = string.Empty;
    }

    // Discard, or a No on leaving: what was typed goes.
    internal void Reset()
    {
        SetProperty(ref _text, _stored, nameof(Text));
        Problem = string.Empty;
    }
}
