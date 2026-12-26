using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;

// Paste a Title Page (#425, build 10, TITLEPAGE; target map row 36, 5b): the
// new-manuscript page's "From a draft" row (AddManuscriptForm.vb:159-167,
// 254-290, 372-413) and today's Paste a Title Page dialog
// (TitlePageImportForm.vb) as a panel under it. The text pasted is read on
// this computer by the core's TitlePageParserService; the panel proposes a
// title, the authors in order (Use, Author, Affiliations, Corresponding,
// Library), the abstract, the keywords and the lines not placed, each
// editable, as today's dialog.
//
// Use These Details fills the working copy at once: the title when one is
// proposed, as today's UseTitlePageProposal (AddManuscriptForm.vb:55-65);
// the authors, the abstract (only when the copy has none) and the keywords,
// as today's TitlePageApplyService.Apply. The people and affiliations it
// makes go into the page's pending changes (WorkingCopy.EditLibrary), which
// Save writes to the author file before the manuscript and Discard drops.
//
// This changes today's order on purpose (the maintainer's answer 1(a) to
// question 5 of the target map): today the dialog only hands its proposal
// back, Add Manuscript applies it when the manuscript is created
// (AddManuscriptForm.vb:463-470), and Form1 saves the new people at once,
// before the manuscript (Form1.vb:3651-3674). Here Use applies it to the
// unsaved copy, so the new people wait with the page and are written only by
// its Save; Discard, or No on leaving, leaves no new person on disk.
//
// Because Use fills the copy at once, a second Use, or Clear beside the
// button (today's lnkClearProposal), first takes the earlier proposal back:
// its author rows, its abstract while unchanged, its keywords, and the new
// people and affiliations nothing on the page names any more. The title
// stays, as today's Clear leaves the Title box.
//
// While the library cannot be saved or a save or library work runs (the
// frame's IsReadOnly and IsInputBlocked) every command is off and refuses
// when it runs anyway, and the button says why.
//
// Today's dialog was modal, so nothing could leave the page or save it while
// it was open. Here the open panel with any text in it is the Overview's
// pending input, as the decision editor's typed values are
// (RevisionDeadlineEditing): the bar shows, leaving asks the save question,
// and the page's Save stops on it with the line under Use These Details,
// the keyboard on that button. An open panel with nothing in it asks
// nothing and closes on Save.
public sealed partial class TitlePagePanel : ObservableObject
{
    // The row's label and the button (AddManuscriptForm.vb:162, 263).
    public const string RowLabel = "From a draft";

    public const string OpenText = "Paste a Title Page...";

    // The line beside the button (AddManuscriptForm.vb:375, 381, 401-410).
    public const string Unavailable = "Unavailable because the author library could not be loaded.";

    public const string NoProposal = "Optional. Proposes authors, abstract, and keywords.";

    public const string TitleOnly = "Title only.";

    public const string ClearText = "Clear";

    // The panel's own texts (TitlePageImportForm.vb).
    public const string Heading = "Paste a title page";

    public const string SourceName = "Title page text";

    public const string SourceHint = "Copy the title page from Word or from your LaTeX source. It is read on this computer; nothing is sent anywhere.";

    public const string FoundHeading = "PaperRoute found";

    public const string TitleLabel = "Title";

    public const string TitleName = "Proposed title";

    public const string AuthorsLabel = "Authors, in order (separate affiliations with ;)";

    public const string AuthorsName = "Proposed authors";

    public const string AbstractLabel = "Abstract";

    public const string AbstractName = "Proposed abstract";

    public const string KeywordsLabel = "Keywords (separate with commas)";

    public const string KeywordsName = "Proposed keywords";

    public const string UnplacedLabel = "Not placed (shown for review; not saved)";

    public const string UnplacedName = "Text that was not placed";

    public const string CancelText = "Cancel";

    public const string UseText = "Use These Details";

    // The grid's columns (TitlePageImportForm.vb:17-21) and its Library words (:23-24).
    public const string UseColumn = "Use";

    public const string AuthorColumn = "Author";

    public const string AffiliationsColumn = "Affiliations";

    public const string CorrespondingColumn = "Corresponding";

    public const string LibraryColumn = "Library";

    public const string InLibraryText = "In your library";

    public const string NewAuthorText = "New author";

    // The summary under the panel (TitlePageImportForm.vb:457-509).
    public const string PasteFirst = "Paste text to see what PaperRoute finds.";

    public const string NothingFound = "Nothing recognized yet. You can still type a title.";

    // The section a request names to open the new page with this panel
    // ready (the welcome's Paste a title page chip): no section has it, so
    // the frame shows the Overview and opens the panel (ManuscriptEditorViewModel.NewManuscript.cs).
    public const string RequestKey = "Overview.TitlePage";

    // Save stopped on the open panel's text, under this name: Use These
    // Details' automation id after "Manuscript.", so the page's view gives
    // it the keyboard.
    public const string EditorField = "New.TitlePage.Use";

    // What Save says then, in the words of the page's other editors
    // (DecisionTexts.EditUnfinished).
    public const string Unfinished = "Choose Use These Details to keep these details, or Cancel.";

    // What Save says while Use These Details is off, naming what the person
    // can do, in the panel's own words: before anything is pasted (the
    // summary's PasteFirst), and when nothing was recognized (NothingFound).
    public const string PasteFirstOrCancel = "Paste a title page first, or Cancel.";

    public const string TypeTitleOrCancel = "Type a title, or Cancel.";

    private readonly ManuscriptEditorViewModel _frame;
    private TitlePageParseResult _parsed = new();
    private Applied? _applied;
    private string _keptSource = string.Empty;
    private int _token;
    private bool _isOpen;
    private string _sourceText = string.Empty;
    private string _proposedTitle = string.Empty;
    private string _abstractText = string.Empty;
    private string _keywordsText = string.Empty;
    private string _unplacedText = string.Empty;
    private string _summary = PasteFirst;
    private bool _canUse;
    private bool _hadInput;
    private bool _useFocusWanted;
    private string _unfinishedProblem = string.Empty;

    public TitlePagePanel(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        _token = frame.Copy.Token;
        frame.Copy.Changed += OnCopyChanged;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;

        // A library that became read-only, or a save that began or ended.
        frame.CanSaveChanged += (_, _) => RefreshWriteState();
        frame.Editors.Join(this, nameof(IsOpen), () => IsOpen, PageEditors.FinishOrCancel(OverviewSection.SectionKey));
        frame.Editors.Changed += (_, _) => RefreshWriteState();
    }

    // The panel opened or closed; the view moves the keyboard into it, or
    // back to the button.
    public event EventHandler? OpenChanged;

    // Raised when the open panel's text begins or ends (HasInput).
    public event EventHandler? PendingChanged;

    // Save stopped on the panel: the view gives Use These Details the
    // keyboard (TakeUseFocusWanted).
    public event EventHandler? UseFocusRequested;

    // The panel shows (today's dialog is open).
    public bool IsOpen
    {
        get => _isOpen;
        private set
        {
            if (SetProperty(ref _isOpen, value))
            {
                if (!value)
                {
                    UnfinishedProblem = string.Empty;
                }

                OpenCommand.NotifyCanExecuteChanged();
                OpenChanged?.Invoke(this, EventArgs.Empty);
                NotePending();
            }
        }
    }

    // The panel is open with text in it: the text pasted, a field of what
    // PaperRoute found, or a cell of the authors' grid. This is the page's
    // pending input, which the bar, the leave question and Save see.
    public bool HasInput =>
        IsOpen && (HasText(_sourceText) || HasText(_proposedTitle) || HasText(_abstractText) || HasText(_keywordsText) ||
            Rows.Any(row => HasText(row.Author) || HasText(row.Affiliations)));

    // Under Use These Details: Save stopped on the panel's text.
    public string UnfinishedProblem
    {
        get => _unfinishedProblem;
        private set
        {
            if (SetProperty(ref _unfinishedProblem, value))
            {
                OnPropertyChanged(nameof(HasUnfinishedProblem));
            }
        }
    }

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // The text pasted; every change is read again at once (today after a
    // 350 ms pause in typing, ParseNow), and the fields below are rebuilt.
    public string SourceText
    {
        get => _sourceText;
        set
        {
            if (SetProperty(ref _sourceText, value ?? string.Empty))
            {
                ParseNow();
            }
        }
    }

    public string ProposedTitle
    {
        get => _proposedTitle;
        set
        {
            if (SetProperty(ref _proposedTitle, value ?? string.Empty))
            {
                UpdateSummary();
            }
        }
    }

    public ObservableCollection<TitlePageAuthorRow> Rows { get; } = [];

    public string AbstractText
    {
        get => _abstractText;
        set
        {
            if (SetProperty(ref _abstractText, value ?? string.Empty))
            {
                UpdateSummary();
            }
        }
    }

    public string KeywordsText
    {
        get => _keywordsText;
        set
        {
            if (SetProperty(ref _keywordsText, value ?? string.Empty))
            {
                UpdateSummary();
            }
        }
    }

    // The lines not placed, then each warning as "Check: ...", read only.
    public string UnplacedText
    {
        get => _unplacedText;
        private set => SetProperty(ref _unplacedText, value);
    }

    // The line beside Cancel and Use These Details.
    public string Summary
    {
        get => _summary;
        private set => SetProperty(ref _summary, value);
    }

    // Use These Details is on once something is recognized or typed.
    public bool CanUse
    {
        get => _canUse;
        private set
        {
            if (SetProperty(ref _canUse, value))
            {
                UseCommand.NotifyCanExecuteChanged();
            }
        }
    }

    // The reviewed proposal last used, until Clear or a new start.
    public TitlePageParseResult? Proposal => _applied?.Proposal;

    public bool HasProposal => _applied is not null;

    // The line beside the button.
    public string ProposalSummary =>
        _frame.NewLibraryUnreadable ? Unavailable
        : _applied is { } applied ? Describe(applied.Proposal)
        : NoProposal;

    // The page may change the copy now: a new manuscript is loaded, the
    // library can be saved, and no save writes and no library work runs.
    public bool CanChange => _frame.IsNewManuscript && !_frame.IsReadOnly && !_frame.IsInputBlocked;

    // Why the button is off: the read-only line, the busy line, today's line
    // for an author file that cannot be read, or, while this panel is closed,
    // the editor of the page that is finished first; empty while it is on.
    public string WhyOff =>
        !_frame.IsNewManuscript ? string.Empty
        : _frame.IsReadOnly ? _frame.WhyReadOnly
        : _frame.IsInputBlocked ? LibrarySaveReport.SavingText
        : _frame.NewLibraryUnreadable ? Unavailable
        : IsOpen ? string.Empty
        : _frame.Editors.WhyWaits;

    // What a screen reader says with the buttons: why they are off, or the
    // line beside them.
    public string OpenHelp => WhyOff is { Length: > 0 } why ? why : ProposalSummary;

    // Today's AddManuscriptForm.UpdateProposalSummary, from a reviewed
    // proposal: "Will add 2 authors, the abstract and 3 keywords.", or
    // "Title only." when it has none of them.
    public static string Describe(TitlePageParseResult proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        List<string> parts = [];
        if (proposal.Authors.Count > 0)
        {
            parts.Add(Count(proposal.Authors.Count, "author"));
        }

        if (proposal.AbstractText.Length > 0)
        {
            parts.Add("the abstract");
        }

        if (proposal.Keywords.Count > 0)
        {
            parts.Add(Count(proposal.Keywords.Count, "keyword"));
        }

        return parts.Count switch
        {
            0 => TitleOnly,
            1 => "Will add " + parts[0] + ".",
            _ => "Will add " + string.Join(", ", parts.Take(parts.Count - 1)) + (parts.Count > 2 ? "," : string.Empty) + " and " + parts[^1] + ".",
        };
    }

    // The keyboard asked for Use These Details, if the view has not taken it yet.
    public bool TakeUseFocusWanted()
    {
        bool wanted = _useFocusWanted;
        _useFocusWanted = false;
        return wanted;
    }

    // Save (step 3): an open panel with nothing in it closes, as an
    // untouched editor of the page does.
    internal void CloseIfUntouched()
    {
        if (IsOpen && !HasInput)
        {
            IsOpen = false;
        }
    }

    // Discard, a No on leaving, or a new record: the panel closes and keeps
    // nothing, as Cancel.
    internal void ClearPending() => IsOpen = false;

    // Save (step 5): the open panel's text stops it.
    internal void AddProblems(List<FieldProblem> found)
    {
        if (HasInput)
        {
            found.Add(new FieldProblem(EditorField, UnfinishedText));
        }
    }

    // What Save says of the open panel's text: Use These Details while it is
    // on, else what comes first.
    private string UnfinishedText =>
        CanUse ? Unfinished
        : _sourceText.Length == 0 ? PasteFirstOrCancel
        : TypeTitleOrCancel;

    // Paste a Title Page...: the panel opens on the text last used, read
    // again, as today's dialog opens on it (AddManuscriptForm.vb:360).
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Open()
    {
        if (!CanOpen())
        {
            return;
        }

        _sourceText = string.Empty;
        SourceText = _keptSource;
        if (_keptSource.Length == 0)
        {
            ParseNow();
        }

        IsOpen = true;
    }

    // Cancel: the panel closes and nothing changes; the text pasted is not
    // kept, as today's Cancel keeps nothing.
    [RelayCommand]
    private void Cancel() => IsOpen = false;

    // Use These Details (TitlePageImportForm.vb:511-545, then
    // AddManuscriptForm.vb:55-65 and :463-470): the reviewed proposal fills
    // the copy and the panel closes. Refused, changing nothing, while the
    // page may not change the copy.
    [RelayCommand(CanExecute = nameof(CanUseNow))]
    private void Use()
    {
        if (!CanUseNow() || _frame.Copy.IsFrozen)
        {
            return;
        }

        TitlePageParseResult reviewed = Reviewed();
        TakeBack();
        Apply(reviewed);
        _keptSource = SourceText;
        IsOpen = false;
        Announce();
    }

    // Clear (AddManuscriptForm.vb:278-282): the proposal is taken back out
    // of the copy; the text last used is kept for the next paste.
    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        if (!CanClear() || _frame.Copy.IsFrozen)
        {
            return;
        }

        TakeBack();
        Announce();
    }

    private bool CanOpen() => CanChange && !_frame.NewLibraryUnreadable && !_frame.Editors.IsAnyOpen;

    private bool CanClear() => CanChange && _applied is not null && !_frame.Editors.IsAnyOpen;

    private bool CanUseNow() => CanUse && CanChange;

    // Today's ParseNow (TitlePageImportForm.vb:388-422).
    private void ParseNow()
    {
        _parsed = TitlePageParserService.Parse(_sourceText);
        _proposedTitle = _parsed.Title;
        _abstractText = _parsed.AbstractText;
        _keywordsText = string.Join(", ", _parsed.Keywords);
        OnPropertyChanged(nameof(ProposedTitle));
        OnPropertyChanged(nameof(AbstractText));
        OnPropertyChanged(nameof(KeywordsText));
        Rows.Clear();
        int number = 0;
        foreach (TitlePageAuthor author in _parsed.Authors)
        {
            Rows.Add(new TitlePageAuthorRow(
                ++number,
                use: true,
                author.Name.DisplayName,
                string.Join("; ", author.Affiliations),
                author.IsCorrespondingAuthor,
                LibraryStatus,
                UpdateSummary));
        }

        UnplacedText = string.Join(Environment.NewLine, _parsed.UnplacedLines.Concat(_parsed.Warnings.Select(warning => "Check: " + warning)));
        UpdateSummary();
    }

    // Today's LibraryStatus: "In your library" when the author library holds
    // the name, as Use will match it, else "New author". The people the
    // proposal in use made are left out: Use takes them back first.
    private string LibraryStatus(string author)
    {
        BibliographyAuthor name = BibliographyTextService.ParsePersonName(BibliographyTextService.CollapseWhitespace(author), null);
        if (string.IsNullOrWhiteSpace(name.DisplayName))
        {
            return string.Empty;
        }

        AuthorLibraryData library = _frame.Copy.Library;
        AuthorLibraryData held = _applied is { } applied
            ? new AuthorLibraryData { Authors = [.. (library.Authors ?? []).Where(person => person is not null && !applied.People.Contains(person.Id))] }
            : library;
        return TitlePageApplyService.FindLibraryAuthor(name, held) is not null ? InLibraryText : NewAuthorText;
    }

    private IEnumerable<TitlePageAuthorRow> UsedRows() =>
        Rows.Where(row => row.Use && BibliographyTextService.CollapseWhitespace(row.Author).Length > 0);

    // Today's UpdateSummary (TitlePageImportForm.vb:457-509). A line under
    // Use These Details from a stopped Save then says what comes first now.
    private void UpdateSummary()
    {
        UpdateSummaryAndUse();
        if (HasUnfinishedProblem)
        {
            UnfinishedProblem = UnfinishedText;
        }
    }

    private void UpdateSummaryAndUse()
    {
        NotePending();
        if (_sourceText.Length == 0)
        {
            Summary = PasteFirst;
            CanUse = false;
            return;
        }

        List<TitlePageAuthorRow> used = [.. UsedRows()];
        int inLibrary = used.Count(row => row.Library == InLibraryText);
        int keywordCount = BibliographyTextService.SplitKeywords(_keywordsText).Count;
        List<string> parts = [];
        if (_proposedTitle.Trim().Length > 0)
        {
            parts.Add("title");
        }

        if (used.Count > 0)
        {
            parts.Add(Count(used.Count, "author") + (inLibrary > 0 ? " (" + inLibrary.ToString(CultureInfo.CurrentCulture) + " in your library)" : string.Empty));
        }

        if (_abstractText.Trim().Length > 0)
        {
            parts.Add("abstract");
        }

        if (keywordCount > 0)
        {
            parts.Add(Count(keywordCount, "keyword"));
        }

        if (_parsed.UnplacedLines.Count > 0)
        {
            parts.Add(Count(_parsed.UnplacedLines.Count, "line") + " not placed");
        }

        Summary = parts.Count == 0 ? NothingFound : "Found: " + string.Join(" " + '·' + " ", parts);
        CanUse = _proposedTitle.Trim().Length > 0 || used.Count > 0 || _abstractText.Trim().Length > 0 || keywordCount > 0;
    }

    // Today's UseDetails (TitlePageImportForm.vb:511-545): the title's
    // spaces collapsed, the abstract trimmed, the keywords split, and only
    // the rows in use, each name read again and its affiliations split on ;.
    private TitlePageParseResult Reviewed()
    {
        var reviewed = new TitlePageParseResult
        {
            SourceFormat = _parsed.SourceFormat,
            Title = BibliographyTextService.CollapseWhitespace(_proposedTitle),
            AbstractText = _abstractText.Trim(),
        };
        reviewed.Keywords.AddRange(BibliographyTextService.SplitKeywords(_keywordsText));
        reviewed.UnplacedLines.AddRange(_parsed.UnplacedLines);
        reviewed.Warnings.AddRange(_parsed.Warnings);
        foreach (TitlePageAuthorRow row in UsedRows())
        {
            var author = new TitlePageAuthor
            {
                Name = BibliographyTextService.ParsePersonName(BibliographyTextService.CollapseWhitespace(row.Author), null),
                IsCorrespondingAuthor = row.Corresponding,
            };
            author.Affiliations.AddRange(row.Affiliations.Split(';')
                .Select(BibliographyTextService.CollapseWhitespace)
                .Where(item => item.Length > 0));
            reviewed.Authors.Add(author);
        }

        return reviewed;
    }

    // The proposal into the copy: TitlePageApplyService.Apply runs on a clone
    // of the working copy and a copy of the library's lists, so nothing of
    // the page's changes outside its two doors; what it added then goes in
    // through them, the new people and affiliations first.
    private void Apply(TitlePageParseResult reviewed)
    {
        WorkingCopy copy = _frame.Copy;
        AuthorLibraryData library = copy.Library;
        var scratch = new AuthorLibraryData
        {
            Authors = [.. library.Authors ?? []],
            Affiliations = [.. library.Affiliations ?? []],
        };
        Manuscript trial = ManuscriptCloneService.CloneManuscript(copy.Working);
        int authorsBefore = trial.Authors.Count;
        int keywordsBefore = trial.Metadata?.Keywords?.Count ?? 0;
        bool hadAbstract = !string.IsNullOrWhiteSpace(trial.Metadata?.AbstractText);
        TitlePageApplyService.Apply(reviewed, trial, scratch);

        HashSet<Guid> heldPeople = [.. (library.Authors ?? []).Where(person => person is not null).Select(person => person.Id)];
        HashSet<Guid> heldPlaces = [.. (library.Affiliations ?? []).Where(place => place is not null).Select(place => place.Id)];
        List<AuthorRecord> people = [.. scratch.Authors.Where(person => person is not null && !heldPeople.Contains(person.Id))];
        List<AffiliationRecord> places = [.. scratch.Affiliations.Where(place => place is not null && !heldPlaces.Contains(place.Id))];
        List<ManuscriptAuthor> links = [.. trial.Authors.Skip(authorsBefore)];
        ManuscriptMetadata proposed = trial.Metadata ?? new ManuscriptMetadata();
        string? abstractText = !hadAbstract && !string.IsNullOrWhiteSpace(proposed.AbstractText) ? proposed.AbstractText : null;
        List<string> keywords = [.. (proposed.Keywords ?? []).Skip(keywordsBefore)];

        if (people.Count > 0 || places.Count > 0)
        {
            copy.EditLibrary(delta =>
            {
                delta.Authors.AddRange(people);
                delta.Affiliations.AddRange(places);
            });
        }

        copy.Edit(working =>
        {
            if (reviewed.Title.Length > 0)
            {
                working.Title = reviewed.Title;
            }

            working.Authors.AddRange(links);
            working.Metadata ??= new ManuscriptMetadata();
            working.Metadata.Keywords ??= [];
            if (abstractText is not null)
            {
                working.Metadata.AbstractText = abstractText;
            }

            working.Metadata.Keywords.AddRange(keywords);
        });

        _applied = new Applied(
            reviewed,
            [.. links.Select(link => link.AuthorId)],
            abstractText,
            keywords,
            [.. people.Select(person => person.Id)],
            [.. places.Select(place => place.Id)]);
    }

    // The proposal in use out of the copy again: its author rows, its
    // abstract while it is still the copy's, its keywords, and then the
    // people and affiliations it made that nothing in the copy names now,
    // from the pending changes and from the library the page shows.
    private void TakeBack()
    {
        if (_applied is not { } applied)
        {
            return;
        }

        _applied = null;
        WorkingCopy copy = _frame.Copy;
        copy.Edit(working =>
        {
            foreach (Guid person in applied.Links)
            {
                int at = working.Authors.FindIndex(link => link is not null && link.AuthorId == person);
                if (at >= 0)
                {
                    working.Authors.RemoveAt(at);
                }
            }

            if (working.Metadata is { } metadata)
            {
                if (applied.AbstractText is not null && string.Equals(metadata.AbstractText, applied.AbstractText, StringComparison.Ordinal))
                {
                    metadata.AbstractText = string.Empty;
                }

                foreach (string keyword in applied.Keywords)
                {
                    metadata.Keywords?.Remove(keyword);
                }
            }
        });

        Manuscript now = copy.Working;
        HashSet<Guid> namedPeople = [.. now.Authors.Where(link => link is not null).Select(link => link.AuthorId)];
        HashSet<Guid> namedPlaces = [.. now.Authors.Where(link => link?.AffiliationIds is not null).SelectMany(link => link.AffiliationIds)];
        HashSet<Guid> people = [.. applied.People.Where(id => !namedPeople.Contains(id))];
        HashSet<Guid> places = [.. applied.Places.Where(id => !namedPlaces.Contains(id))];
        if (people.Count == 0 && places.Count == 0)
        {
            return;
        }

        // Joining the delta only adds, so the records are taken out of the
        // library the page shows here too (WorkingCopy.EditLibrary).
        AuthorLibraryData library = copy.Library;
        copy.EditLibrary(delta =>
        {
            delta.Authors.RemoveAll(person => person is not null && people.Contains(person.Id));
            delta.Affiliations.RemoveAll(place => place is not null && places.Contains(place.Id));
            library.Authors?.RemoveAll(person => person is not null && people.Contains(person.Id));
            library.Affiliations?.RemoveAll(place => place is not null && places.Contains(place.Id));
        });
    }

    private void Announce()
    {
        OnPropertyChanged(nameof(Proposal));
        OnPropertyChanged(nameof(HasProposal));
        OnPropertyChanged(nameof(ProposalSummary));
        OnPropertyChanged(nameof(OpenHelp));
        ClearCommand.NotifyCanExecuteChanged();
    }

    private static string Count(int count, string noun) =>
        count.ToString(CultureInfo.CurrentCulture) + " " + noun + (count == 1 ? string.Empty : "s");

    private static bool HasText(string? text) => !string.IsNullOrWhiteSpace(text);

    // The open panel's text began or ended: the page hears it (the bar and
    // the leave question), and a panel left with nothing in it no longer
    // says that Save stopped on it.
    private void NotePending()
    {
        bool now = HasInput;
        if (now == _hadInput)
        {
            return;
        }

        _hadInput = now;
        if (!now)
        {
            UnfinishedProblem = string.Empty;
        }

        OnPropertyChanged(nameof(HasInput));
        PendingChanged?.Invoke(this, EventArgs.Empty);
    }

    // Save stopped on the panel's text: the Overview is shown, and the
    // keyboard goes to Use These Details, its line under it.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && HasInput)
        {
            _frame.ShowSection(OverviewSection.SectionKey);
            _useFocusWanted = true;
            UseFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    // A new start (a new page, a discard, a save, another record): the panel
    // closes and forgets the text and the proposal, as each Add Manuscript
    // dialog began empty.
    private void OnCopyChanged(object? sender, EventArgs e)
    {
        if (_frame.Copy.Token == _token)
        {
            return;
        }

        _token = _frame.Copy.Token;
        _applied = null;
        _keptSource = string.Empty;
        IsOpen = false;
        Announce();
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsNewManuscript):
            case nameof(ManuscriptEditorViewModel.IsLoaded):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.NewLibraryUnreadable):
                RefreshWriteState();
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                UnfinishedProblem = HasInput ? UnfinishedText : string.Empty;
                break;
        }
    }

    private void RefreshWriteState()
    {
        OnPropertyChanged(nameof(CanChange));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(ProposalSummary));
        OnPropertyChanged(nameof(OpenHelp));
        OpenCommand.NotifyCanExecuteChanged();
        UseCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }

    // What the proposal in use put into the copy: the people its author rows
    // name, the abstract it set, the keywords it added, and the people and
    // affiliations it made.
    private sealed record Applied(
        TitlePageParseResult Proposal,
        List<Guid> Links,
        string? AbstractText,
        List<string> Keywords,
        HashSet<Guid> People,
        HashSet<Guid> Places);
}
