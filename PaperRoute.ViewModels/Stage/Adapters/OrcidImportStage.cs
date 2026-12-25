using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The ORCID public-profile import (#430, build 15, LIBORCID; build 7's
// design ST16; target map row 68): for one reusable author, reads the public
// ORCID record and offers what today's window offers
// (Forms\OrcidLookupForm.vb), in today's words, order and rules, as a stage:
// the iD in a box, filled with the author's; Look Up; then the Profile
// choices (the public name, the credit name, the employment affiliations)
// and the Works to bring in as new manuscripts, each with its box; and Apply
// Selected, which keeps the iD that was looked up whatever is checked.
//
// What is new (the design's changes C4 and C6): the lookup has a Stop, and an
// iD that is not valid is said under its box instead of in a message box.
// Today's two tabs are two headed groups of the one list, and what the tabs
// held beside their boxes (the profile's details, the works' note and "Import
// selected works with a publication date as Published") is the part above
// the list.
public sealed class OrcidImportStage : StageAdapter<string, OrcidProfileSuggestion>
{
    // The window's title (OrcidLookupForm.vb:72), its line under the heading
    // (:168) and the box's label (:135).
    public const string Title = "ORCID Public Profile";
    public const string PublicDataOnly = "PaperRoute reads ORCID public data only. A successful lookup checks that the iD exists; it does not authenticate ownership and never writes back to ORCID.";
    public const string OrcidLabel = "ORCID iD";

    // An iD that is not valid (:387).
    public const string InvalidOrcid = "Enter a valid ORCID iD, such as 0000-0002-1825-0097.";

    // The run (:402, 416, 447).
    public const string Reading = "Reading the public ORCID record...";
    public const string Found = "Public ORCID record found. Review each proposed change before applying it. This is a registry existence check, not record-holder authentication.";
    public const string NothingApplied = "No ORCID changes have been applied.";
    public const string StoppedText = "The lookup was stopped. " + NothingApplied;

    // The client's own words for an answer that is not a record (OrcidClient.vb:173).
    public const string UnexpectedAnswer = "ORCID returned an unexpected response.";

    // The two tabs (:236, 281), and the choices of the first (:251-258, 474-520).
    public const string ProfileGroup = "Profile";
    public const string WorksGroup = "Works";
    public const string ApplyName = "Apply public name";
    public const string NoName = "Public name is not available";
    public const string ApplyCredit = "Apply credit/display name";
    public const string NoCredit = "Public credit name is not available";
    public const string AddAffiliations = "Add public employment affiliations to reusable library";

    // The Works tab (:296-304) and the buttons (:150, 196, 336, 340).
    public const string WorksNote = "Check works to create as new PaperRoute manuscripts. You control whether dated works enter the Published shelf; undated works always enter as Idea.";
    public const string ImportAsPublished = "Import selected works with a publication date as Published";
    public const string OpenProfile = "Open Profile";
    public const string CouldNotOpenProfile = "PaperRoute could not open the ORCID profile.";

    private readonly ILibrarySession _session;
    private readonly AuthorImportDoor _door;
    private readonly Guid _authorId;
    private readonly Func<Uri, Task<bool>> _openLink;
    private readonly Func<string, CancellationToken, Task<OrcidProfileSuggestion>> _lookup;
    private readonly StageTexts _texts;

    // lookup gives the public record: ORCID through the core's guarded
    // client under the ORCID import's own switch, as today
    // (OrcidLookupForm.vb:17, 406); tests give a lookup of their own.
    public OrcidImportStage(
        ILibrarySession session,
        AuthorImportDoor door,
        AuthorRecord author,
        Func<Uri, Task<bool>> openLink,
        Func<string, CancellationToken, Task<OrcidProfileSuggestion>>? lookup = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(door);
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(openLink);
        _session = session;
        _door = door;
        _authorId = author.Id;
        _openLink = openLink;
        _lookup = lookup ?? (static (orcid, cancel) => new OrcidClient().LookupAsync(orcid, cancel));
        _texts = new StageTexts(
            title: Title,
            runLabel: "Look Up",
            stopped: StoppedText,
            stoppedEarly: StoppedText,
            nothingFound: string.Empty,
            applyLabel: static _ => "Apply Selected",
            backLabel: "Back")
        {
            Lead = HeadingFor(author.DisplayName) + ". " + PublicDataOnly,
            ReviewLead = Found,
            CloseLabel = "Cancel",
        };
        Input = new OrcidLookupInput(author.Orcid ?? string.Empty);
        Input.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OrcidLookupInput.Orcid))
            {
                OnInputChanged();
            }
        };
    }

    // Raised on the interface thread when an apply has ended, whatever it
    // ended in: the page reads the author library again.
    public event EventHandler? ApplyEnded;

    public OrcidLookupInput Input { get; }

    public override StageTexts Texts => _texts;

    public override string? ServiceId => OnlineServiceCatalog.OrcidImport;

    // Today's window has no default button, on purpose (KeyboardAccessTests.vb:43-52).
    public override bool HasDefaultButton => false;

    // Select All and Select None set the works alone (:344-356).
    public override SelectAction? Select { get; } = new("Select All", "Select None") { Scope = static row => row.Id is OrcidWorkChoice };

    public override object? InputPart => Input;

    // The window's heading (:117).
    public static string HeadingFor(string name) => "Import public ORCID metadata for " + name;

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        Input.IsValid ? [] : [new FieldProblem(OrcidLabel, InvalidOrcid)];

    // Exactly what a lookup sends (OrcidClient.LookupAsync): the iD in the
    // address of its public record, and the gate's one user agent, which is
    // the program's name, its version and the address of its page.
    public override string WhatIsSent() =>
        !Input.IsValid
            ? "Nothing: the ORCID iD is not a valid one."
            : "To ORCID (orcid.org): this ORCID iD, " + Input.Normalized + ". With it goes PaperRoute's name, version, and web address. Nothing else from your library is sent.";

    public override string TakeSnapshot() => Input.Normalized;

    // LookupOrcidAsync (:373-461), on the worker, from the iD alone. A failure
    // is put into words by the machine, through the gate's own sentences.
    public override async Task<OrcidProfileSuggestion> RunAsync(string snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(Reading);
        try
        {
            return await _lookup(snapshot, run.Cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException || IsWrongShape(ex))
        {
            // An answer that is not a record: the reader's own technical
            // sentence is no use to a person.
            throw new InvalidOperationException(UnexpectedAnswer, ex);
        }
    }

    private static bool IsWrongShape(Exception failure) =>
        failure is InvalidOperationException && failure.Source?.StartsWith("System.Text.Json", StringComparison.Ordinal) == true;

    // PopulatePreview (:464-570).
    public override StageReview ReviewOf(OrcidProfileSuggestion result)
    {
        ArgumentNullException.ThrowIfNull(result);

        // The box shows the iD as ORCID gave it back (:409-410).
        Input.Orcid = result.Orcid;
        AuthorRecord? author = Author();
        string publicName = result.PublicName;
        string creditName = (result.CreditName ?? string.Empty).Trim();
        int affiliations = result.Affiliations.Count;
        var rows = new List<UseRow>
        {
            new(OrcidProfileChoice.Name,
                publicName.Length > 0 ? ApplyName + ": " + publicName : ApplyName,
                canUse: publicName.Length > 0,
                reason: NoName,
                startsChecked: author is not null && string.IsNullOrWhiteSpace(author.GivenName) && string.IsNullOrWhiteSpace(author.FamilyName),
                group: ProfileGroup),
            new(OrcidProfileChoice.Credit,
                creditName.Length > 0 ? ApplyCredit + ": " + creditName : ApplyCredit,
                canUse: creditName.Length > 0,
                reason: NoCredit,
                startsChecked: author is not null && string.IsNullOrWhiteSpace(author.DisplayNameOverride),
                group: ProfileGroup),
            new(OrcidProfileChoice.Affiliations,
                AddAffiliations + " (" + Number(affiliations) + ")",
                canUse: affiliations > 0,
                reason: "Public employment affiliations: 0",
                group: ProfileGroup),
        };
        rows.AddRange(result.Works
            .Where(work => work is not null)
            .OrderByDescending(work => work.PublishedDate)
            .ThenBy(work => work.Title, StringComparer.CurrentCultureIgnoreCase)
            .Select(work => new UseRow(new OrcidWorkChoice(work.PutCode), work.DisplayName, group: WorksGroup)));

        var part = new OrcidReviewPart(Details(result, author), rows.Count > 3);
        return new StageReview(
            result,
            rows,
            part,
            actions: [new ReviewAction(OpenProfile, _ => OpenProfileAsync(result.Orcid), closesWhenDone: false)])
        {
            // Apply Selected is on as soon as a record is found (:419-420):
            // it keeps the iD that was looked up, whatever is checked.
            AppliesWithNothingChecked = true,
        };
    }

    // The details under the choices (:522-560), a line each.
    private static string Details(OrcidProfileSuggestion found, AuthorRecord? author)
    {
        var lines = new List<string>
        {
            "ORCID iD: " + found.Orcid,
            "Public name: " + (string.IsNullOrWhiteSpace(found.PublicName) ? "(not public)" : found.PublicName),
            "Credit name: " + (string.IsNullOrWhiteSpace(found.CreditName) ? "(not public)" : found.CreditName),
            "Public keywords: " + Number(found.Keywords.Count),
            "Public researcher URLs: " + Number(found.ResearcherUrls.Count),
            "Public employment affiliations: " + Number(found.Affiliations.Count),
            "Candidate works: " + Number(found.Works.Count),
        };
        if (author?.OrcidLastCheckedUtc is { } checkedAt)
        {
            lines.Add("PaperRoute last checked this author's ORCID record: " + checkedAt.ToLocalTime().ToString("g", CultureInfo.CurrentCulture));
        }

        return string.Join(Environment.NewLine, lines);
    }

    // ApplySelected (:590-626), through the door.
    public override async Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        var found = (OrcidProfileSuggestion)review.Result;
        HashSet<object> chosen = [.. review.CheckedRows.Select(row => row.Id)];
        var options = new OrcidApplyOptions
        {
            ApplyName = chosen.Contains(OrcidProfileChoice.Name),
            ApplyCreditName = chosen.Contains(OrcidProfileChoice.Credit),
            AddAffiliations = chosen.Contains(OrcidProfileChoice.Affiliations),
            ImportDatedWorksAsPublished = review.ExtraPart is OrcidReviewPart { ImportDatedAsPublished: true },
            SelectedWorkPutCodes = [.. chosen.OfType<OrcidWorkChoice>().Select(work => work.PutCode)],
        };
        try
        {
            return await _door.ApplyAsync(_authorId, found, options);
        }
        finally
        {
            ApplyEnded?.Invoke(this, EventArgs.Empty);
        }
    }

    // OpenProfile (:629-661): the record's page at orcid.org, in the browser.
    private async Task<StageOutcome> OpenProfileAsync(string orcid) =>
        await _openLink(new Uri("https://orcid.org/" + orcid)) ? StageOutcome.Done(null) : StageOutcome.Failed(CouldNotOpenProfile);

    // The author as the library holds them now; null once they have left it.
    private AuthorRecord? Author() =>
        (_session.AuthorLibrary?.Authors ?? []).FirstOrDefault(person => person is not null && person.Id == _authorId);

    private static string Number(int count) => count.ToString(CultureInfo.CurrentCulture);
}

// The input of the ORCID import: the iD's box, with today's label.
public sealed partial class OrcidLookupInput : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Problem))]
    private string _orcid;

    public OrcidLookupInput(string orcid)
    {
        ArgumentNullException.ThrowIfNull(orcid);
        _orcid = orcid;
    }

    public string Label => OrcidImportStage.OrcidLabel;

    // The iD as a lookup sends it: trimmed, without an orcid.org address, in
    // upper case (OrcidIdentifierService.Normalize).
    public string Normalized => OrcidIdentifierService.Normalize(Orcid);

    public bool IsValid => OrcidIdentifierService.IsValid(Normalized);

    // The box's help text: why Look Up is off; empty for a valid iD.
    public string Problem => IsValid ? string.Empty : OrcidImportStage.InvalidOrcid;
}

// The part above the review's list: the record's details, and for a record
// with works what today's Works tab says and its one option.
public sealed partial class OrcidReviewPart : ObservableObject
{
    // Checked at first, as today (OrcidLookupForm.vb:309-310).
    [ObservableProperty]
    private bool _importDatedAsPublished = true;

    public OrcidReviewPart(string details, bool hasWorks)
    {
        ArgumentNullException.ThrowIfNull(details);
        Details = details;
        HasWorks = hasWorks;
    }

    public string DetailsName => "Public profile details";

    public string Details { get; }

    public bool HasWorks { get; }

    public string WorksNote => OrcidImportStage.WorksNote;

    public string ImportAsPublishedText => OrcidImportStage.ImportAsPublished;
}

// The three choices of the Profile group, as the ids of their rows.
public enum OrcidProfileChoice
{
    Name,
    Credit,
    Affiliations,
}

// One work of the Works group, by ORCID's own number for it.
public sealed record OrcidWorkChoice(long PutCode);
