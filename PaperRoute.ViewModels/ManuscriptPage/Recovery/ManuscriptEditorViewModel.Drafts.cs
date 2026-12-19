using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The manuscript page's recovery drafts (#424, build 9, DRAFTS; the frame
// design's R1, the start-up design's D2), as today's page and Form1 keep them
// (Form1.RecoveryDraft.vb; EditManuscriptForm.vb:616-647, 3002-3102):
// - The page is the draft source (IDraftSource) the shutdown and the error
//   path ask: with unsaved work, the working copy with its pending input as
//   typed and the page's own records (WorkingCopy.ToRecoveryDraft); nothing
//   when nothing is unsaved. A new page's draft is keyed by its new id, so it
//   is kept and never offered (the library does not hold that id).
// - Before every load, by every route of opening (a card, the Library, a
//   waypoint, history, a notice's Open), the page asks the app's one
//   RecoveryDrafts for a waiting draft and, when there is one, loads it as
//   unsaved changes and adopts it (Open's line, TakeDraftFor).
// - A save of the record deletes this session's draft of it; Discard and a
//   No on leaving do too (the frame's FrameSaved and FrameDiscarded hooks).
// Nothing is offered or taken on a library that cannot be written.
public sealed partial class ManuscriptEditorViewModel : IDraftSource
{
    private IRecoveryDrafts? _drafts;

    // The app's one RecoveryDrafts (ShellServices.Recovery), read from the
    // shell's navigator unless one is given (a frame with no shell, in tests);
    // null for a session in memory, and then nothing is offered or deleted.
    public IRecoveryDrafts? Drafts
    {
        get => _drafts ?? (_navigator as Navigator)?.Services.Recovery;
        set => _drafts = value;
    }

    // IDraftSource: the page's unsaved work as a draft, or null with nothing
    // unsaved (today's WriteRecoveryDraft writes only then). Pending input
    // goes in as typed: each section's (ApplyPending with PendingUse.Draft,
    // on the draft's own clone, so nothing on the page changes), and the
    // Authors section's open New person and New affiliation forms as records
    // of the draft's library. A journal typed in the Overview's Add a journal
    // form cannot go as a journal (the core's draft holds none): its name
    // goes in as the target journal's text, unlinked.
    public RecoveryDraft? DraftForRecovery(string reason)
    {
        if (!HasUnsavedWork)
        {
            return null;
        }

        Guid id = Copy.Original?.Id ?? (Copy.IsNew ? Copy.Working.Id : Guid.Empty);
        return id == Guid.Empty ? null : Copy.ToRecoveryDraft(id, reason ?? string.Empty, DateTime.UtcNow, PendingAsTyped, TypedRecords());
    }

    // Open's line: the newest waiting draft of the record about to load, now
    // this session's (Adopt, which withdraws its notice); null when there is
    // none, or the library cannot be written. Its manuscript stands in for
    // the saved one under the saved record's id, as today's
    // (Form1.RecoveryDraft.vb:131-133); the draft kept on disk is not changed.
    private RecoveryDraft? TakeDraftFor(Guid id)
    {
        if (IsReadOnly || Drafts is not { } drafts || drafts.PendingDraftFor(id) is not { Manuscript: { } kept } waiting)
        {
            return null;
        }

        Manuscript copy = ManuscriptCloneService.CloneManuscript(kept);
        copy.Id = id;
        drafts.Adopt(id);
        return new RecoveryDraft
        {
            ManuscriptId = id,
            WrittenAtUtc = waiting.WrittenAtUtc,
            Reason = waiting.Reason,
            Manuscript = copy,
            UnsavedLibrary = waiting.UnsavedLibrary,
        };
    }

    partial void PageSavedForDrafts(Guid id) => Drafts?.PageSaved(id);

    partial void PageDiscardedForDrafts(Guid id) => Drafts?.PageDiscarded(id);

    private void PendingAsTyped(Manuscript target)
    {
        foreach (IManuscriptSection section in Sections)
        {
            section.ApplyPending(target, PendingUse.Draft);
        }

        // The Overview's open Add a journal form: its Add would make the
        // journal and choose it as the target. A draft holds no journals, so
        // the typed name goes in as the target journal's text, unlinked, as a
        // journal added on the page does (L-10).
        foreach (OverviewSection overview in Sections.OfType<OverviewSection>())
        {
            if (overview.HasPendingInput() && overview.Chooser is { HasFormInput: true } chooser && !string.IsNullOrWhiteSpace(chooser.NewName))
            {
                target.TargetJournal = chooser.NewName.Trim();
                target.TargetJournalId = null;
            }
        }
    }

    // The open New person and New affiliation forms as typed, each trimmed
    // as its Add builds it (AuthorEditForm.vb:248-323,
    // AffiliationEditForm.vb:219-255): a person once a name or a display
    // name is typed, with an ORCID iD only when it is a valid one; an
    // affiliation once its institution is typed. A form short of that holds
    // nothing a record can keep.
    private LibraryChanges TypedRecords()
    {
        var typed = new LibraryChanges();
        foreach (AuthorsSection section in Sections.OfType<AuthorsSection>())
        {
            if (section.Editor?.NewPerson is { HasInput: true } person &&
                !(string.IsNullOrWhiteSpace(person.DisplayOverride) && string.IsNullOrWhiteSpace(person.GivenName) && string.IsNullOrWhiteSpace(person.FamilyName)))
            {
                string orcid = OrcidIdentifierService.Normalize(person.Orcid);
                typed.Authors.Add(new AuthorRecord
                {
                    GivenName = person.GivenName.Trim(),
                    MiddleName = person.MiddleName.Trim(),
                    FamilyName = person.FamilyName.Trim(),
                    Suffix = person.Suffix.Trim(),
                    DisplayNameOverride = person.DisplayOverride.Trim(),
                    Orcid = !string.IsNullOrWhiteSpace(orcid) && OrcidIdentifierService.IsValid(orcid) ? orcid : string.Empty,
                    Notes = person.Notes.Trim(),
                    IsMe = person.IsMe,
                });
            }

            if (section.Editor?.NewAffiliation is { HasInput: true } affiliation && !string.IsNullOrWhiteSpace(affiliation.Institution))
            {
                typed.Affiliations.Add(new AffiliationRecord
                {
                    Institution = affiliation.Institution.Trim(),
                    Department = affiliation.Department.Trim(),
                    City = affiliation.City.Trim(),
                    Region = affiliation.Region.Trim(),
                    Country = affiliation.Country.Trim(),
                    Notes = affiliation.Notes.Trim(),
                });
            }
        }

        return typed;
    }
}
