using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;

// One row of the proposed authors' grid (TitlePageImportForm.vb:247-317):
// Use, Author, Affiliations (separated by ;), Corresponding, and Library,
// which says whether the name is in the author library and is read again
// whenever the name is changed (AuthorCellChanged, :428-444). Every change
// tells the panel, whose summary and Use These Details follow it.
public sealed class TitlePageAuthorRow : ObservableObject
{
    private readonly Func<string, string> _libraryStatus;
    private readonly Action _changed;
    private bool _use;
    private string _author;
    private string _affiliations;
    private bool _corresponding;
    private string _library;

    public TitlePageAuthorRow(int number, bool use, string author, string affiliations, bool corresponding, Func<string, string> libraryStatus, Action changed)
    {
        ArgumentNullException.ThrowIfNull(libraryStatus);
        ArgumentNullException.ThrowIfNull(changed);
        Number = number;
        _use = use;
        _author = author ?? string.Empty;
        _affiliations = affiliations ?? string.Empty;
        _corresponding = corresponding;
        _libraryStatus = libraryStatus;
        _changed = changed;
        _library = libraryStatus(_author);
    }

    // The row's place in the grid, from 1, as the screen reader names each cell.
    public int Number { get; }

    public bool Use
    {
        get => _use;
        set
        {
            if (SetProperty(ref _use, value))
            {
                _changed();
            }
        }
    }

    public string Author
    {
        get => _author;
        set
        {
            if (SetProperty(ref _author, value ?? string.Empty))
            {
                Library = _libraryStatus(_author);
                _changed();
            }
        }
    }

    public string Affiliations
    {
        get => _affiliations;
        set
        {
            if (SetProperty(ref _affiliations, value ?? string.Empty))
            {
                _changed();
            }
        }
    }

    public bool Corresponding
    {
        get => _corresponding;
        set
        {
            if (SetProperty(ref _corresponding, value))
            {
                _changed();
            }
        }
    }

    // "In your library", "New author", or empty for a blank name.
    public string Library
    {
        get => _library;
        private set
        {
            if (SetProperty(ref _library, value))
            {
                OnPropertyChanged(nameof(LibraryName));
            }
        }
    }

    // Each cell's name for a screen reader: its column and its row, as a
    // grid's cell is read ("Use, author 2").
    public string UseName => Cell(TitlePagePanel.UseColumn);

    public string AuthorName => Cell(TitlePagePanel.AuthorColumn);

    public string AffiliationsName => Cell(TitlePagePanel.AffiliationsColumn);

    public string CorrespondingName => Cell(TitlePagePanel.CorrespondingColumn);

    public string LibraryName => Cell(TitlePagePanel.LibraryColumn) + ": " + Library;

    private string Cell(string column) => column + ", author " + Number.ToString(CultureInfo.CurrentCulture);
}
