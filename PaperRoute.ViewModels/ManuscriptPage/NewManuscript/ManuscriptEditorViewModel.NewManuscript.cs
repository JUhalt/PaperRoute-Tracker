using System.ComponentModel;
using System.Text.Json;
using ManuscriptPipeline;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// The manuscript page in its new-manuscript state (#425, build 10; the
// target map's 5c row 35): today's Add Manuscript dialog
// (AddManuscriptForm.vb) as the page itself. Add Manuscript on the Board and
// the welcome asks the navigator for PageRequest.NewManuscript(), a fresh id
// the library does not hold, and the page starts a new working copy under it
// (WorkingCopy.StartNew). Its fields are the Overview's (the title, and the
// target journal, starting stage and first deadline of its NEWMS part).
//
// - Save creates the record: the frame's own save, with the created event
//   and the Pipeline added to the candidate (WorkingCopy.StampNew); the
//   store adds the record the library lacks (IManuscriptStore, 2.7), and the
//   notice says 'Added "<title>".' as today (Form1.vb:3668-3690).
// - Discard returns to an empty new page, and No on leaving drops it; either
//   writes nothing. An untouched new page has nothing unsaved, so it is left
//   without a question. The question names "this manuscript", the record
//   not being in the library (Form1.ManuscriptPage.vb:1269).
// - Back and Forward skip an abandoned new page: the library never held its
//   id (Navigator.IsHeld).
//
// The frame's body calls into this part at four lines, each marked NEWMS:
// Shown notes a new request, Open starts it, Discard and SaveAsync divert.
public sealed partial class ManuscriptEditorViewModel
{
    // The page's heading while it is new: the dialog's caption
    // (AddManuscriptForm.vb:78).
    public const string NewManuscriptTitle = "Add Manuscript";

    // The dialog's note under its fields (AddManuscriptForm.vb:174-179), word for word.
    public const string NewManuscriptHelp =
        "New manuscripts begin as an Idea or Draft. Add a Journal Submission to enter the submission workflow; " +
        "editorial decisions then drive Revision, Accepted, and rejection outcomes. " +
        "Authors can come from a pasted title page or be added after the manuscript is created.";

    // The id of the new manuscript the last request asked for; null for a
    // request of a saved record.
    private Guid? _newId;

    // The last request for a new manuscript asked for Paste a Title Page
    // ready (TitlePagePanel.RequestKey, the welcome's chip).
    private bool _pasteAsked;

    // The author file could not be read when the new page started, so it
    // edits an empty library and Paste a Title Page is off, as today's
    // (AddManuscriptForm.vb:24-26, 374-378).
    private bool _newLibraryUnreadable;

    public bool NewLibraryUnreadable
    {
        get => _newLibraryUnreadable;
        private set => SetProperty(ref _newLibraryUnreadable, value);
    }

    // The page shows a new manuscript the library does not hold yet.
    public bool IsNewManuscript => IsLoaded && Copy.IsNew;

    // The notice after a new manuscript's save (Form1.vb:3668-3690,
    // ReportSavedAction): 'Added "<title>".', then the save's warning, if any.
    public static string AddedNotice(string title, string? warning) =>
        "Added \"" + (title ?? string.Empty).Trim() + "\"." +
        (string.IsNullOrWhiteSpace(warning) ? string.Empty : " " + warning);

    // Shows a new manuscript under this id: an empty working copy (Draft, in
    // the Pipeline) over a fresh read of the author file. An author file that
    // cannot be read leaves an empty library, as today's Add still works then
    // (Form1.vb:3634-3641). False, changing nothing, while a save writes; false,
    // with the read-only line as the page's state, on a library that cannot
    // be saved (Add is off there; LibraryWrites).
    public bool OpenNew(Guid id)
    {
        if (IsSaving)
        {
            return false;
        }

        _newId = id;
        _shownId = id;
        foreach (IManuscriptSection section in Sections)
        {
            section.ClearPending();
        }

        ShowHeader(null);
        if (!_store.CanSave)
        {
            ShowProblem(WhyReadOnly);
            OnPropertyChanged(nameof(IsNewManuscript));
            return false;
        }

        AuthorLibraryData library = ReadLibraryForNew();
        LoadProblem = string.Empty;
        Restart(() => Copy.StartNew(id, library));
        OnPropertyChanged(nameof(IsNewManuscript));
        if (_pasteAsked)
        {
            _pasteAsked = false;
            Sections.OfType<OverviewSection>().FirstOrDefault()?.TitlePage.OpenCommand.Execute(null); // TITLEPAGE (#425)
        }

        return true;
    }

    // Shown's line: a request for a new manuscript names its id. One that
    // names Paste a Title Page (TitlePagePanel.RequestKey) shows the
    // Overview, where the panel is, and opens the panel once the page has
    // started (OpenNew).
    private void NoteNewRequest(PageRequest request)
    {
        _newId = request.IsNew ? request.ManuscriptId : null;
        _pasteAsked = request.IsNew && string.Equals(request.Section, TitlePagePanel.RequestKey, StringComparison.Ordinal);
        if (_pasteAsked)
        {
            _requestedSection = OverviewSection.SectionKey;
        }
    }

    // Open's line: the id of the new request, and the library has no record
    // of it yet (once saved, the request opens the saved record).
    private bool IsNewRequest(Guid id) => id == _newId && _store.Find(id) is null;

    // Discard on a new page: back to an empty new page, as today's Cancel
    // leaves nothing; nothing is written.
    private void DiscardNew(Guid id)
    {
        foreach (IManuscriptSection section in Sections)
        {
            section.ClearPending();
        }

        AuthorLibraryData library = ReadLibraryForNew();
        Restart(() => Copy.StartNew(id, library));
        OnPropertyChanged(nameof(IsNewManuscript));
        _interactions.Notice(Discarded);
        FrameDiscarded(id);
    }

    // SaveAsync's line for a new page: the created event and the Pipeline
    // join the candidate, the frame's write runs, and after it went through
    // the session's new record becomes the copy's original and the notice
    // says it was added.
    private async Task<bool> CreateAsync(Manuscript candidate)
    {
        WorkingCopy.StampNew(candidate, CoreClock.Now);
        string? warning = null;
        bool saved = await WriteAsync(
            async () =>
            {
                ManuscriptSaveResult result = await _store.SaveManuscriptAsync(candidate, Copy.Delta, CancellationToken.None);
                warning = result.Warning;
                return result;
            },
            candidate);
        if (!saved)
        {
            return false;
        }

        if (_store.Find(candidate.Id) is { } stored)
        {
            Copy.Adopt(stored);
        }

        _newId = null;
        OnPropertyChanged(nameof(IsNewManuscript));
        _interactions.Notice(AddedNotice(candidate.Title, warning));
        return true;
    }

    // A fresh read of the author file for a new page, or an empty library
    // when it cannot be read.
    private AuthorLibraryData ReadLibraryForNew()
    {
        AuthorLibraryData library;
        try
        {
            library = _store.ReadAuthorLibrary();
        }
        catch (InvalidDataException)
        {
            library = new AuthorLibraryData();
            NewLibraryUnreadable = true;
            _libraryOnDisk = JsonSerializer.Serialize(library);
            return library;
        }

        NewLibraryUnreadable = false;
        _libraryOnDisk = JsonSerializer.Serialize(library);
        return library;
    }

    // IsNewManuscript follows IsLoaded and the header, which change as a
    // record is opened, abandoned or saved.
    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsLoaded) or nameof(Header))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(IsNewManuscript)));
        }
    }
}
