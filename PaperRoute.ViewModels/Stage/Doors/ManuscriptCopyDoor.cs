using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Stage.Doors;

// The door of a stage whose result lands in the manuscript page's working
// copy and waits there for the page's Save (build 7's design, 2.5; #422,
// FINDDOI): DOI & Crossref Metadata and Find Journals, as today's windows
// filled the edit form, which Save then kept (EditManuscriptForm.vb:2143-2196,
// 2640-2671). It holds the manuscript's id, never an object of the copy: the
// copy is a new object graph after each load, discard and save, so each read
// and each apply takes the copy as it is then.
//
// It refuses, changing nothing, while the page shows another manuscript or
// none, on a library that cannot be saved, while a save writes or library
// work runs, and while an editor of the page is open (PageEditors), whose
// button would else put back what the lookup just changed. New people and
// affiliations go into the page's own library records first
// (WorkingCopy.EditLibrary), then the manuscript's change through the edit
// door; nothing is saved here.
public sealed class ManuscriptCopyDoor
{
    public const string AnotherManuscript = "This manuscript is no longer the one shown. Nothing was changed.";

    private readonly ManuscriptEditorViewModel _frame;

    public ManuscriptCopyDoor(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        ManuscriptId = frame.Copy.Working.Id;
    }

    public Guid ManuscriptId { get; }

    // The copy as it is now, to read on the interface thread: never kept.
    public Manuscript Working => _frame.Copy.Working;

    // The author and journal library the page shows, the page's own unsaved
    // records included.
    public AuthorLibraryData Library => _frame.Copy.Library;

    // The library's manuscripts as the session holds them, for the person's
    // history with a journal.
    public IReadOnlyList<Manuscript> LibraryManuscripts => _frame.LibraryManuscripts;

    // Why nothing can be applied now; empty when it can.
    public string WhyNot() =>
        !_frame.IsLoaded || _frame.Copy.Working.Id != ManuscriptId ? AnotherManuscript
        : _frame.IsReadOnly ? (_frame.WhyReadOnly is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine)
        : _frame.IsSaving || _frame.IsLibraryBusy || _frame.IsInputBlocked || _frame.Copy.IsFrozen ? LibrarySaveReport.SavingText
        : _frame.Editors.WhyWaits;

    // Makes the change in the working copy, on the interface thread: the new
    // people and affiliations first, then the manuscript's. Empty when it was
    // made; else why not, with nothing changed.
    public string Apply(Action<Manuscript> change, IReadOnlyList<AuthorRecord>? people = null, IReadOnlyList<AffiliationRecord>? places = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        string whyNot = WhyNot();
        if (whyNot.Length > 0)
        {
            return whyNot;
        }

        WorkingCopy copy = _frame.Copy;
        if (people is { Count: > 0 } || places is { Count: > 0 })
        {
            bool joined = copy.EditLibrary(delta =>
            {
                delta.Authors.AddRange(people ?? []);
                delta.Affiliations.AddRange(places ?? []);
            });
            if (!joined)
            {
                return LibrarySaveReport.SavingText;
            }
        }

        return copy.Edit(change) ? string.Empty : LibrarySaveReport.SavingText;
    }
}
