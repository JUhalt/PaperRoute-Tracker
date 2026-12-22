using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ImportExport;

// Which export the panel makes.
public enum ExportPanelKind
{
    Publication,
    BibTeX,
    Ris,
}

// The Import & Export page's one Export panel (#434, build 19, EXPORT; the
// target map's rows 41 and 43, 5b and 5c): today's Publication & CV Export
// window (PublicationExportForm.vb) and today's choice of manuscripts for a
// BibTeX or RIS file (BibliographyExportSelectionForm.vb with
// Form1.Bibliography.vb:272-359), opened on the page in place of its list of
// commands, each with its own words, order, defaults and buttons.
//
// Publication & CV Export: the scope (Published only first), the style (CV
// section first), the format (Plain text first) and Group by type; the
// records of the scope, all checked after each change of scope, with Select
// All and Select None; the preview, the core's own export of the checked
// records, rebuilt after each change; Save Export... through the system's
// save picker, Copy to Clipboard through the window's clipboard, Close.
//
// BibTeX and RIS: every record by title, all checked, with Select All,
// Published Only and Select None; Export Selected through the system's save
// picker writes the core's BibTeX or RIS file of the checked records, after
// which the panel closes, as today's export ended there; Cancel.
//
// An export only reads the library, so it runs in every library, a snapshot
// included; it reads the records only while no library work runs, and while
// some does the panel is off and says so. Nothing chosen is refused in
// today's words; a file that cannot be written says why, and the chosen file
// is left as it was (ExportFile). What today said in a message box is a line
// in the window.
public sealed partial class ExportPanelViewModel : ObservableObject
{
    private readonly ShellServices _services;
    private readonly Action _close;

    // Set while the list is rebuilt or checked all at once, so the preview
    // is rebuilt once after, not once per record (today's #232).
    private bool _bulk;

    // The records or the preview were not read again because library work
    // ran; they are read when it ends.
    private bool _stale;

    [ObservableProperty]
    private ExportChoice<PublicationExportScope> _selectedScope;

    [ObservableProperty]
    private ExportChoice<PublicationExportStyle> _selectedStyle;

    [ObservableProperty]
    private ExportChoice<PublicationExportFormat> _selectedFormat;

    [ObservableProperty]
    private bool _groupByType;

    [ObservableProperty]
    private string _preview = string.Empty;

    // Why the panel is off now: the busy line while library work runs.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(HasWhyOff))]
    [NotifyCanExecuteChangedFor(nameof(SelectAllCommand), nameof(SelectPublishedCommand), nameof(SelectNoneCommand), nameof(ExportCommand), nameof(CopyCommand))]
    private string _whyOff = string.Empty;

    public ExportPanelViewModel(ShellServices services, ExportPanelKind kind, Action close)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(close);
        _services = services;
        _close = close;
        Kind = kind;
        _selectedScope = Scopes[0];
        _selectedStyle = Styles[0];
        _selectedFormat = Formats[0];
        ReadBusy();
        Reload(keepChecks: false);
    }

    public ExportPanelKind Kind { get; }

    public bool IsPublication => Kind == ExportPanelKind.Publication;

    public bool IsBibliography => !IsPublication;

    // The format's name in the bibliography's words ("BibTeX", "RIS").
    public string FormatName => Kind == ExportPanelKind.BibTeX ? ExportWords.BibTeXName : ExportWords.RisName;

    // Today's window title: "Publication & CV Export", "Export BibTeX", "Export RIS".
    public string Heading => IsPublication ? ExportWords.PublicationHeading : ExportWords.ExportStart + FormatName;

    // Today's buttons: Save Export... and Close, or Export Selected and Cancel.
    public string ExportText => IsPublication ? ExportWords.SaveExportText : ExportWords.ExportSelectedText;

    public string CloseText => IsPublication ? ExportWords.CloseText : ExportWords.CancelText;

    // Today's choices, in today's order (PublicationExportForm.vb:129-215).
    public IReadOnlyList<ExportChoice<PublicationExportScope>> Scopes { get; } =
    [
        new(PublicationExportScope.PublishedOnly, ExportWords.PublishedOnlyText),
        new(PublicationExportScope.AcceptedAndPublished, ExportWords.AcceptedAndPublishedText),
        new(PublicationExportScope.AllManuscripts, ExportWords.AllManuscriptsText),
    ];

    public IReadOnlyList<ExportChoice<PublicationExportStyle>> Styles { get; } =
    [
        new(PublicationExportStyle.CvSection, ExportWords.CvSectionText),
        new(PublicationExportStyle.PublicationList, ExportWords.PublicationListText),
    ];

    public IReadOnlyList<ExportChoice<PublicationExportFormat>> Formats { get; } =
    [
        new(PublicationExportFormat.PlainText, ExportWords.PlainTextText),
        new(PublicationExportFormat.Markdown, ExportWords.MarkdownText),
        new(PublicationExportFormat.Html, ExportWords.HtmlText),
    ];

    // The records the panel offers, in today's order.
    public ObservableCollection<ExportItem> Items { get; } = [];

    public bool IsIdle => WhyOff.Length == 0;

    public bool HasWhyOff => WhyOff.Length > 0;

    // How many times the preview was built (today's PreviewCount, #232).
    public int PreviewCount { get; private set; }

    // The window's clipboard (the view gives it; tests give their own):
    // throws when the clipboard refuses the text.
    public Func<string, Task>? PutOnClipboard { get; set; }

    // The records checked, in the list's order.
    public List<Manuscript> Checked() => [.. Items.Where(item => item.IsChecked).Select(item => item.Record)];

    // What the preview shows and Save Export... writes: the core's own export
    // of the checked records (PublicationExportForm.vb:562-591).
    public string CurrentExport() =>
        PublicationExportService.Export(Checked(), AuthorLibrary, Format, SelectedStyle?.Value ?? PublicationExportStyle.CvSection, GroupByType);

    private AuthorLibraryData AuthorLibrary => _services.Session.AuthorLibrary ?? new AuthorLibraryData();

    // A list box being let go may write null into its choice; today's
    // first choice then stands in for it.
    private PublicationExportFormat Format => SelectedFormat?.Value ?? PublicationExportFormat.PlainText;

    partial void OnSelectedScopeChanged(ExportChoice<PublicationExportScope> value)
    {
        if (value is not null)
        {
            Reload(keepChecks: false);
        }
    }

    partial void OnSelectedStyleChanged(ExportChoice<PublicationExportStyle> value) => RefreshPreview();

    partial void OnSelectedFormatChanged(ExportChoice<PublicationExportFormat> value) => RefreshPreview();

    partial void OnGroupByTypeChanged(bool value) => RefreshPreview();

    // Select All (both of today's windows).
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void SelectAll() => CheckEach(_ => true);

    // Published Only (BibliographyExportSelectionForm.vb:92-108): the records
    // on the Published shelf, and no other.
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void SelectPublished() => CheckEach(record => record.Location == ManuscriptLocation.Published);

    // Select None.
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void SelectNone() => CheckEach(_ => false);

    // Save Export... or Export Selected.
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task ExportAsync() => IsPublication ? SavePublicationAsync() : ExportBibliographyAsync();

    // Copy to Clipboard (PublicationExportForm.vb:608-653): today's says
    // nothing when the copy goes through.
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task CopyAsync()
    {
        if (!IsIdle || !IsPublication)
        {
            return;
        }

        string content = CurrentExport();
        if (Checked().Count == 0 || string.IsNullOrWhiteSpace(content))
        {
            _services.Interactions.Notice(ExportWords.SelectFirst);
            return;
        }

        try
        {
            if (PutOnClipboard is not { } put)
            {
                throw new InvalidOperationException("This window has no clipboard.");
            }

            await put(content);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ExportWords.With(ExportWords.CouldNotCopy, ex.Message));
        }
    }

    // Close or Cancel: the page's list of commands again; nothing is written.
    [RelayCommand]
    private void Close() => _close();

    // The library changed under the panel (a load, a save of the manuscript
    // page elsewhere): its records are read again, those unchecked staying so.
    internal void LibraryChanged()
    {
        if (!IsIdle)
        {
            _stale = true;
            return;
        }

        Reload(keepChecks: true);
    }

    // Library work began or ended: the panel is off while it runs, and reads
    // what it missed when it ends.
    internal void BusyChanged()
    {
        ReadBusy();
        if (IsIdle && _stale)
        {
            Reload(keepChecks: true);
        }
    }

    // Save Export... (PublicationExportForm.vb:656-777).
    private async Task SavePublicationAsync()
    {
        if (!IsIdle)
        {
            return;
        }

        string content = CurrentExport();
        if (Checked().Count == 0 || string.IsNullOrWhiteSpace(content))
        {
            _services.Interactions.Notice(ExportWords.SelectFirst);
            return;
        }

        string? path = await ChooseAsync(ExportPicker.ForPublication(Format), ExportWords.CouldNotSavePublication);
        if (path is null)
        {
            return;
        }

        try
        {
            ExportFile.WriteText(path, content);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ExportWords.With(ExportWords.CouldNotSavePublication, DiagnosticsSectionViewModel.WriteFailureText(path, ex)));
            return;
        }

        _services.Interactions.Notice(ExportWords.PublicationSaved + " " + path);
    }

    // Export Selected, then the save picker and the file
    // (BibliographyExportSelectionForm.vb:188-216, Form1.Bibliography.vb:282-358).
    private async Task ExportBibliographyAsync()
    {
        if (!IsIdle)
        {
            return;
        }

        List<Manuscript> chosen = Checked();
        if (chosen.Count == 0)
        {
            _services.Interactions.Notice(ExportWords.SelectOneToExport);
            return;
        }

        string? path = await ChooseAsync(ExportPicker.ForBibliography(Kind == ExportPanelKind.BibTeX), ExportWords.CouldNotExportBibliography);
        if (path is null)
        {
            return;
        }

        // A save begun while the picker showed ends before the records are read.
        await ImportExportViewModel.WhenNoLibraryWorkRunsAsync(_services.Session);
        try
        {
            string content = Kind == ExportPanelKind.BibTeX
                ? BibTeXService.Export(chosen, AuthorLibrary)
                : RisService.Export(chosen, AuthorLibrary);
            ExportFile.WriteText(path, content);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ExportWords.With(ExportWords.CouldNotExportBibliography, DiagnosticsSectionViewModel.WriteFailureText(path, ex)));
            return;
        }

        _services.Interactions.Notice(ExportWords.BibliographyExported(FormatName, chosen.Count));
        _close();
    }

    // The system's save picker: the path, or null when none was chosen or
    // the picker could not open, which says why.
    private async Task<string?> ChooseAsync(ExportPicker picker, string couldNot)
    {
        try
        {
            string? path = await _services.Interactions.Dialogs.ChooseExportFileAsync(picker);
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _services.Interactions.Notice(ExportWords.With(couldNot, ex.Message));
            return null;
        }
    }

    private void CheckEach(Func<Manuscript, bool> check)
    {
        if (!IsIdle)
        {
            return;
        }

        _bulk = true;
        try
        {
            foreach (ExportItem item in Items)
            {
                item.IsChecked = check(item.Record);
            }
        }
        finally
        {
            _bulk = false;
        }

        RefreshPreview();
    }

    // The records of the scope, or every record by title, read again: all
    // checked (today's RefreshItems and Populate), or, after the library
    // changed, all but those the person had unchecked.
    private void Reload(bool keepChecks)
    {
        if (!IsIdle)
        {
            _stale = true;
            return;
        }

        _stale = false;
        HashSet<Guid> left = keepChecks ? [.. Items.Where(item => !item.IsChecked).Select(item => item.Record.Id)] : [];
        IReadOnlyList<Manuscript> library = _services.Session.Manuscripts;
        IEnumerable<Manuscript> records = IsPublication
            ? PublicationExportService.SelectByScope(library, SelectedScope?.Value ?? PublicationExportScope.PublishedOnly)
            : library.Where(record => record is not null).OrderBy(record => record.Title, StringComparer.CurrentCultureIgnoreCase);
        _bulk = true;
        try
        {
            Items.Clear();
            foreach (Manuscript record in records)
            {
                Items.Add(new ExportItem(record, TextOf(record), !left.Contains(record.Id), OnItemChanged));
            }
        }
        finally
        {
            _bulk = false;
        }

        RefreshPreview();
    }

    // Today's words for a record: "2025 — Title  [Published]" for a
    // publication (PublicationExportForm.vb:824-841), "Title  [File Drawer]"
    // for a bibliography (BibliographyExportSelectionForm.vb:222-232).
    private string TextOf(Manuscript record)
    {
        if (IsPublication)
        {
            string year = record.Metadata?.PublishedDate is { } published
                ? published.Year.ToString(CultureInfo.CurrentCulture)
                : ExportWords.NoDate;
            return year + " \u2014 " + record.Title + "  [" + record.CurrentStage.ToString() + "]";
        }

        return record.Title + "  [" + ReportService.ShelfName(record.Location) + "]";
    }

    private void OnItemChanged(ExportItem item)
    {
        if (!_bulk)
        {
            RefreshPreview();
        }
    }

    private void RefreshPreview()
    {
        if (!IsPublication)
        {
            return;
        }

        if (!IsIdle)
        {
            _stale = true;
            return;
        }

        PreviewCount++;
        Preview = CurrentExport();
    }

    private void ReadBusy() => WhyOff = _services.Busy.IsLibraryBusy ? LibrarySaveReport.SavingText : string.Empty;
}
