using System.Diagnostics;
using System.Text.Json;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The clone of one manuscript that the manuscript page edits (build 9's
// design, 2.2). Nothing else sees it until a save succeeds. It is built anew
// for the new interface: today's edit window keeps the same state in a
// private class (EditManuscriptForm.vb:20-64, RecordState), which stays as it
// is in the Windows Forms app; nothing here shares code with it.
//
// One working copy serves a page host and is loaded record after record, as
// today's kept editor is (LoadRecord). Edit is the one way to change the
// record it holds, and it refuses while a save writes (Freeze). After Load,
// Discard or AcceptSaved, Working is a new object graph, so rows and editors
// hold ids, never objects inside Working, and change it as
// Edit(w => ...find by id...).
//
// There is no save here: BuildCandidate makes what Save writes, without
// changing the working copy, and AcceptSaved starts again from what was
// written once the store reports success. The write is the session's; no
// view model calls a core save (lock 3).
public sealed class WorkingCopy
{
    private int _freezes;

    // No manuscript until the first is loaded: a working copy of nothing, with
    // nothing unsaved (EditManuscriptForm.vb:66-67).
    public WorkingCopy()
    {
        Working = new Manuscript();
        Baseline = Snapshot();
        Stamps = HeldValues.Of(Working);
        Loaded = TypedValues.Of(Working);
    }

    // The session's own record. Never changed here. Null until a record is
    // loaded (unit 4 adds a start with none).
    public Manuscript? Original { get; private set; }

    // The clone every edit changes. Sections read it; they change it only
    // through Edit.
    public Manuscript Working { get; private set; }

    // Working as JSON when it was loaded or last saved; empty for a recovered
    // draft not saved yet, which is unsaved on purpose
    // (EditManuscriptForm.vb:482-485).
    public string Baseline { get; private set; }

    // A stage chosen and not yet applied. BuildCandidate completes it
    // through the stage rules and AcceptSaved clears it; a step that changes
    // the stage clears it too (2.4).
    public PaperStage? HeldStage { get; private set; }

    // Target journal text, stage and File Drawer reason as the last load,
    // discard or save left them, and the stage as the last step that changed
    // it left it.
    public HeldValues Stamps { get; private set; }

    // Title, target journal and File Drawer reason as the last load, discard
    // or save left Working, not trimmed: what text typed back to them writes
    // (TypedText). Taken with the baseline: after the reconciliation at a
    // load or a discard, and from the record as written, with no reconcile,
    // at a save.
    public TypedValues Loaded { get; private set; }

    // The people, affiliations, journals and tag colours made on the page and
    // not saved yet: a recovered draft's own records, and the page's.
    public LibraryChanges Delta { get; private set; } = new();

    // The author library read at load, with the delta in it, for names and
    // pickers.
    public AuthorLibraryData Library { get; private set; } = new();

    // Changes at each load, discard and save. Work started for an older token
    // changes nothing (Edit(int, ...)), as today's RecordToken does.
    public int Token { get; private set; }

    // A recovery draft is loaded and not yet saved or discarded.
    public bool IsRecovered { get; private set; }

    // A save is writing: every edit is refused until each Freeze is disposed.
    public bool IsFrozen => _freezes > 0;

    // After every Edit, HoldStage, delta change, load, discard and save; boxes and
    // rows reread the working copy then.
    public event EventHandler? Changed;

    // Loads a record: a clone of it, or of the recovery draft given, put right
    // from its latest submission or decision before the baseline is taken, so
    // the reconciliation alone is not an unsaved change but the next Save
    // writes it (EditManuscriptForm.vb:2316-2319, 482-485). The library is the
    // author library just read from disk; a draft's own people and
    // affiliations join it only where the disk lacks their id, and its tag
    // colours are set (EditManuscriptForm.vb:3030-3099). The library given
    // becomes Library and the delta is added into it, so it must be a fresh
    // read that nothing else holds (IManuscriptStore.ReadAuthorLibrary, F1a);
    // Discard takes the same.
    public void Load(Manuscript original, AuthorLibraryData libraryOnDisk, RecoveryDraft? draft = null)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(libraryOnDisk);
        if (draft is not null && draft.Manuscript is null)
        {
            throw new ArgumentException("A recovery draft without a manuscript cannot be loaded.", nameof(draft));
        }

        if (IsFrozen)
        {
            throw new InvalidOperationException("No other record can be loaded while a save writes this one.");
        }

        Start(original, libraryOnDisk, draft);
    }

    // Returns to the saved record and a fresh read of the author library, as
    // Load with no draft: the edits, the held stage and the page's own
    // records are dropped.
    public bool Discard(Manuscript saved, AuthorLibraryData libraryOnDisk)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(libraryOnDisk);
        if (IsFrozen)
        {
            return Refuse("a discard");
        }

        Start(saved, libraryOnDisk, draft: null);
        return true;
    }

    // The edit door. While frozen it refuses: it returns false, changes
    // nothing and writes a log line; it never throws (2.2). Otherwise it
    // applies the change, lets a step's stage win over a held one (2.4) and
    // raises Changed.
    public bool Edit(Action<Manuscript> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (IsFrozen)
        {
            return Refuse("an edit");
        }

        change(Working);
        FollowAStepsStage();
        OnChanged();
        return true;
    }

    // The edit door for work started earlier, which read Token then: false,
    // and nothing changed, when another record or a discard came since.
    public bool Edit(int token, Action<Manuscript> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return token == Token && Edit(change);
    }

    // A stage chosen in the stage list. It waits for Save; choosing the
    // working copy's own stage clears it.
    public bool HoldStage(PaperStage stage)
    {
        if (IsFrozen)
        {
            return Refuse("a stage choice");
        }

        HeldStage = stage == Working.CurrentStage ? null : stage;
        OnChanged();
        return true;
    }

    // The door for the page's own library records: the change is made to the
    // delta, which then joins Library. Joining only adds, so the delta only
    // grows until a save or a discard: a later step that would take a record
    // out of it (undoing a new person, changing or clearing a held tag
    // colour) must rebuild Library from a fresh read too, or Library would
    // still show what Save no longer writes.
    public bool EditLibrary(Action<LibraryChanges> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (IsFrozen)
        {
            return Refuse("a library change");
        }

        change(Delta);
        Delta.ApplyTo(Library);
        OnChanged();
        return true;
    }

    // The page's own library records (EditLibrary, the delta and Library)
    // are the one editable copy of the author and journal library that the
    // sections share: a new person or affiliation (Authors), a journal added
    // inline (Overview's chooser). Save writes the delta into the author file
    // first, then the manuscripts (IManuscriptStore); Discard and a No on
    // leaving drop it. A build that needs more of this door adds it under its
    // own line.

    // == Authors: new person and affiliation in place (#424, build 9, AUTHORS) ==

    // == Recovery drafts: a draft's copy and its offer (#424, build 9, DRAFTS) ==
    // The copy as a recovery draft (build 9's design R1; today's
    // EditManuscriptForm.RecoveryCopy and RecoveryLibrary, :616-647 and
    // :3002-3025): a clone of Working with the pending input given put in as
    // typed, the title trimmed (the saved title when none is typed), the
    // target journal's text trimmed and its link kept by today's rule, the
    // File Drawer reason trimmed while filed; the held stage is left out, as
    // Save completes it. The page's people, affiliations and tag colours go
    // with it, and typed records too; journals cannot (the core's draft
    // holds none), so a link to a journal only the page has made falls back
    // to the text. Nothing here changes the copy.
    public RecoveryDraft ToRecoveryDraft(Guid id, string reason, DateTime writtenAtUtc, Action<Manuscript>? pending = null, LibraryChanges? typed = null)
    {
        Manuscript draft = ManuscriptCloneService.CloneManuscript(Working);
        pending?.Invoke(draft);
        draft.Id = id;
        draft.Title = ManuscriptRules.IsTitleMissing(draft.Title) ? (Original?.Title ?? string.Empty).Trim() : draft.Title.Trim();
        string journalText = (draft.TargetJournal ?? string.Empty).Trim();
        Guid? link = ManuscriptRules.TargetJournalIdFor(draft.TargetJournalId, Stamps.TargetJournal, journalText, Library.Journals);
        draft.TargetJournalId = link is Guid kept && Delta.Journals.OfType<JournalRecord>().Any(journal => journal.Id == kept) ? null : link;
        draft.TargetJournal = journalText;
        if (draft.Location == ManuscriptLocation.FileDrawer)
        {
            draft.FileDrawerReason = (draft.FileDrawerReason ?? string.Empty).Trim();
        }

        return new RecoveryDraft
        {
            ManuscriptId = id,
            WrittenAtUtc = writtenAtUtc,
            Reason = reason ?? string.Empty,
            Manuscript = draft,
            UnsavedLibrary = ToRecoveryLibrary(typed),
        };
    }

    // The draft's library: the delta's people, affiliations and tag colours,
    // then the typed records given; null when there are none (the shape of a
    // 1.0.0 draft, L-3).
    public RecoveryDraftLibrary? ToRecoveryLibrary(LibraryChanges? typed = null)
    {
        List<AuthorRecord> authors = [.. Delta.Authors.OfType<AuthorRecord>(), .. typed?.Authors.OfType<AuthorRecord>() ?? Enumerable.Empty<AuthorRecord>()];
        List<AffiliationRecord> affiliations = [.. Delta.Affiliations.OfType<AffiliationRecord>(), .. typed?.Affiliations.OfType<AffiliationRecord>() ?? Enumerable.Empty<AffiliationRecord>()];
        List<TagColor> colors = [.. Delta.TagColors.OfType<TagColor>(), .. typed?.TagColors.OfType<TagColor>() ?? Enumerable.Empty<TagColor>()];
        return authors.Count == 0 && affiliations.Count == 0 && colors.Count == 0
            ? null
            : new RecoveryDraftLibrary { Authors = authors, Affiliations = affiliations, TagColors = colors };
    }

    // == Versions: managed copies waiting for Save (#426, build 11, VERSIONS) ==

    // == Submissions: a submission recorded or edited inline (#427, build 12, SUBMISSIONS) ==

    // == Overview: a journal added inline from the chooser (#424, build 9, OVERVIEW) ==
    // A journal chosen from the Journal Library as the target journal: its
    // name and id through the edit door, and the name as the text the link is
    // made under (Stamps.TargetJournal), so typing that name back keeps the
    // link and other text drops it at Save (TargetJournalIdFor, C-6), as
    // today's chooser writes the box and the link together
    // (ManuscriptLinksForm.vb:653-659). A journal added inline joins the
    // delta first (EditLibrary). Refused, changing nothing, while frozen.
    public bool ChooseTargetJournal(JournalRecord journal)
    {
        ArgumentNullException.ThrowIfNull(journal);
        if (IsFrozen)
        {
            return Refuse("a journal choice");
        }

        string name = (journal.Name ?? string.Empty).Trim();
        Stamps = Stamps with { TargetJournal = name };
        return Edit(working =>
        {
            working.TargetJournal = name;
            working.TargetJournalId = journal.Id;
        });
    }

    // == Journal shortlist: Make Target Journal (#424, build 9, SHORTLIST) ==
    // The shortlisted journal of that id made the target journal
    // (JournalShortlistService.MakeTarget): its name and its library link,
    // and the name as the text the link is made under (Stamps.TargetJournal),
    // as today's MakeShortlistTarget writes the box and its shown value
    // together (EditManuscriptForm.vb:2129-2136). Nothing else changes.
    // Refused, changing nothing, while frozen or for an id not on the list.
    public bool MakeShortlistTarget(Guid candidateId)
    {
        if (IsFrozen)
        {
            return Refuse("a target journal from the shortlist");
        }

        if ((Working.JournalShortlist ?? []).FirstOrDefault(item => item is not null && item.Id == candidateId) is not { } candidate)
        {
            return false;
        }

        Stamps = Stamps with { TargetJournal = (candidate.JournalName ?? string.Empty).Trim() };
        return Edit(working => JournalShortlistService.MakeTarget(working, working.JournalShortlist.First(item => item is not null && item.Id == candidateId)));
    }

    // == New manuscript: StartNew and IsNew (#425, build 10, NEWMS) ==

    // A new manuscript the library does not hold yet (Add Manuscript,
    // AddManuscriptForm.vb): StartNew was the last start, which alone leaves
    // Original null once a start has run (Token). Load and Discard set
    // Original, and Adopt after the first save, so either ends it. No state
    // of its own, so nothing here escapes the unsaved check.
    public bool IsNew => Original is null && Token > 0;

    // Starts a new manuscript under the id given, as today's Add Manuscript
    // dialog opens (AddManuscriptForm.vb:88-160): an empty title and target
    // journal, Draft, in the Pipeline. The library is a fresh read of the
    // author file, which becomes Library. The baseline is taken here, so an
    // untouched new page has nothing unsaved and is left without a question.
    public void StartNew(Guid id, AuthorLibraryData libraryOnDisk)
    {
        ArgumentNullException.ThrowIfNull(libraryOnDisk);
        if (IsFrozen)
        {
            throw new InvalidOperationException("No new manuscript can start while a save writes this one.");
        }

        Original = null;
        Working = new Manuscript
        {
            Id = id,
            Title = string.Empty,
            TargetJournal = string.Empty,
            CurrentStage = PaperStage.Draft,
            Location = ManuscriptLocation.Pipeline,
        };
        Delta = new LibraryChanges();
        Library = libraryOnDisk;
        IsRecovered = false;
        Baseline = Snapshot();
        HeldStage = null;
        Stamps = HeldValues.Of(Working);
        Loaded = TypedValues.Of(Working);
        Token++;
        OnChanged();
    }

    // What a new manuscript's first save adds to its candidate, as today's
    // AddManuscript does (AddManuscriptForm.vb:427-450): the Pipeline, the
    // stage entered now, and one history event at the starting stage, stamped
    // as created. Only for a new manuscript's candidate; nothing else.
    public static void StampNew(Manuscript candidate, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        candidate.Location = ManuscriptLocation.Pipeline;
        candidate.StageEnteredDate = now;
        var added = new HistoryEvent
        {
            EventDate = now,
            Stage = candidate.CurrentStage,
            Note = AddedNote,
        };
        ChronologyProvenanceService.StampCreated(added);
        candidate.History.Add(added);
    }

    // The created event's note (AddManuscriptForm.vb:441).
    public const string AddedNote = "Manuscript added to PaperRoute.";

    // After a new manuscript's first save: the session's record, which the
    // save added, becomes Original, so the next save is an ordinary one and
    // IsNew is false. A record with another id changes nothing.
    public void Adopt(Manuscript stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        if (IsNew && stored.Id == Working.Id)
        {
            Original = stored;
        }
    }

    // Something is unsaved: a held stage, a page-made library record, or a
    // working copy that differs from its baseline. Pending input is not in
    // the copy; the page counts it on top.
    public bool HasUnsavedChanges() =>
        HeldStage is not null ||
        !Delta.IsEmpty ||
        !string.Equals(Snapshot(), Baseline, StringComparison.Ordinal);

    // EditManuscriptForm.Snapshot (:698-700): System.Text.Json with the
    // default options; there is no core member for it.
    public string Snapshot() => JsonSerializer.Serialize(Working);

    // What Save writes (2.5), in today's order (EditManuscriptForm.vb:
    // 4535-4687): a fresh clone of Working with Save's rules applied
    // (ManuscriptRules), or why nothing is written. It never changes the
    // working copy, the held stage or the delta, so a save that fails or is
    // refused leaves every edit as it was, and a retry builds anew from the
    // same state: it cannot add an event twice. Now is the core's clock
    // (CoreClock.Now, D9), given by the caller.
    public SaveAttempt BuildCandidate(DateTime now)
    {
        if (ManuscriptRules.IsTitleMissing(Working.Title))
        {
            return SaveAttempt.TitleRequired();
        }

        Manuscript candidate = ManuscriptCloneService.CloneManuscript(Working);
        PaperStage oldStage = candidate.CurrentStage;
        PaperStage newStage = HeldStage ?? oldStage;
        if (newStage != oldStage && ManuscriptRules.StepNeededFor(candidate, newStage) is { } requirement)
        {
            return SaveAttempt.NeedsStep(requirement);
        }

        candidate.Location = ManuscriptRules.LocationFor(newStage, candidate.Location);

        candidate.Title = (candidate.Title ?? string.Empty).Trim();
        string journalText = (candidate.TargetJournal ?? string.Empty).Trim();
        candidate.TargetJournalId = ManuscriptRules.TargetJournalIdFor(candidate.TargetJournalId, Stamps.TargetJournal, journalText, Library.Journals);
        candidate.TargetJournal = journalText;

        if (newStage != oldStage)
        {
            candidate.CurrentStage = newStage;
            candidate.StageEnteredDate = now;
            candidate.History.Add(ManuscriptRules.StageChanged(oldStage, newStage, now));
        }

        // By location, as today: Save may be pressed on any section. The
        // saved record's reason, not the one loaded, so a recovered draft's
        // reason gets its event (D16).
        if (candidate.Location == ManuscriptLocation.FileDrawer &&
            ManuscriptRules.FileDrawerReasonChanged(Original?.FileDrawerReason, candidate.FileDrawerReason, candidate.CurrentStage, now) is { } reasonChange)
        {
            candidate.FileDrawerReason = (candidate.FileDrawerReason ?? string.Empty).Trim();
            candidate.History.Add(reasonChange);
        }

        // The clone leaves the matches empty, and the candidate, not the
        // original, goes into the list written to disk: without them a page
        // save would erase a publication check's matches on disk. The
        // candidate gets its own list, holding the original's items.
        candidate.PublicationMatches = [.. Original?.PublicationMatches ?? []];
        return SaveAttempt.Ready(candidate);
    }

    // After the store reports that the candidate was written (2.2): the
    // working copy starts again from the record as written, which the
    // repository may have normalised in place. Working becomes a clone of
    // it, the baseline, the stamps and the typed values are retaken from
    // that clone, the held stage and the delta are cleared, a recovered
    // draft is saved, and Token changes. No reconcile runs, as today's
    // commit retakes the baseline straight after the copy
    // (EditManuscriptForm.vb:4667-4670). Original is the session's to
    // change (ManuscriptCommit), not this. It is called while the save's
    // Freeze is still held, so it is not refused when frozen.
    public void AcceptSaved(Manuscript written)
    {
        ArgumentNullException.ThrowIfNull(written);
        Working = ManuscriptCloneService.CloneManuscript(written);
        Baseline = Snapshot();
        Stamps = HeldValues.Of(Working);
        Loaded = TypedValues.Of(Working);
        HeldStage = null;
        Delta = new LibraryChanges();
        IsRecovered = false;
        Token++;
        OnChanged();
    }

    // Stops every edit until the result is disposed, for a save's write.
    public IDisposable Freeze()
    {
        _freezes++;
        return new Thaw(this);
    }

    private void Start(Manuscript original, AuthorLibraryData libraryOnDisk, RecoveryDraft? draft)
    {
        Original = original;
        Working = ManuscriptCloneService.CloneManuscript(draft?.Manuscript ?? original);
        ManuscriptLifecycleService.ReconcileFromLatestWorkflow(Working);
        Delta = Carried(draft?.UnsavedLibrary, libraryOnDisk);
        Delta.ApplyTo(libraryOnDisk);
        Library = libraryOnDisk;
        IsRecovered = draft is not null;
        Baseline = IsRecovered ? string.Empty : Snapshot();
        HeldStage = null;
        Stamps = HeldValues.Of(Working);
        Loaded = TypedValues.Of(Working);
        Token++;
        OnChanged();
    }

    // A step that changed the stage (a submission or decision recorded, a
    // lifecycle reconcile) wins: a stage chosen and not saved is dropped, and
    // the stage stamp follows the step, so a stage chosen after it is held.
    // A step that left the stage leaves a held stage alone.
    private void FollowAStepsStage()
    {
        if (Working.CurrentStage != Stamps.Stage)
        {
            HeldStage = null;
            Stamps = Stamps with { Stage = Working.CurrentStage };
        }
    }

    // A recovery draft's own records that a library read from disk lacks:
    // people and affiliations whose id the disk does not hold, each id once,
    // and every tag colour.
    private static LibraryChanges Carried(RecoveryDraftLibrary? draft, AuthorLibraryData onDisk)
    {
        var delta = new LibraryChanges();
        if (draft is null)
        {
            return delta;
        }

        var authorIds = (onDisk.Authors ?? Enumerable.Empty<AuthorRecord>()).OfType<AuthorRecord>().Select(author => author.Id).ToHashSet();
        delta.Authors.AddRange((draft.Authors ?? Enumerable.Empty<AuthorRecord>()).OfType<AuthorRecord>()
            .Where(author => author.Id != Guid.Empty && authorIds.Add(author.Id)));

        var affiliationIds = (onDisk.Affiliations ?? Enumerable.Empty<AffiliationRecord>()).OfType<AffiliationRecord>().Select(affiliation => affiliation.Id).ToHashSet();
        delta.Affiliations.AddRange((draft.Affiliations ?? Enumerable.Empty<AffiliationRecord>()).OfType<AffiliationRecord>()
            .Where(affiliation => affiliation.Id != Guid.Empty && affiliationIds.Add(affiliation.Id)));

        delta.TagColors.AddRange((draft.TagColors ?? Enumerable.Empty<TagColor>()).OfType<TagColor>());
        return delta;
    }

    // A refusal while a save writes: a log line, never an exception. In a
    // Debug build under a debugger it also stops as an assertion does (a
    // Release build compiles Debug.Fail out); without a debugger it does not,
    // because a failed assertion ends a process that has no debugger. Tests
    // check the log line instead of an assertion (W-8).
    private static bool Refuse(string what)
    {
        string message = $"The manuscript page refused {what} to its working copy while a save was writing it.";
        Trace.TraceWarning(message);
        if (Debugger.IsAttached)
        {
            Debug.Fail(message);
        }

        return false;
    }

    private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private sealed class Thaw(WorkingCopy copy) : IDisposable
    {
        private WorkingCopy? _copy = copy;

        public void Dispose()
        {
            if (_copy is not null)
            {
                _copy._freezes--;
                _copy = null;
            }
        }
    }
}
