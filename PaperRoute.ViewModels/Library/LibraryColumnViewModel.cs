using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Library;

// The Library table's eight columns, in today's order
// (ShowLibraryManuscripts, Form1.Shell.vb:1710-1717).
public enum LibraryColumn
{
    Title,
    Stage,
    Shelf,
    Journal,
    Route,
    Type,
    Tags,
    Days,
}

// How a column is sorted: not at all, or as the grid's automatic sort does,
// up or down.
public enum LibrarySort
{
    None,
    Ascending,
    Descending,
}

// The columns' headings (Form1.Shell.vb:1710-1717), word for word.
public static class LibraryColumns
{
    public static IReadOnlyList<LibraryColumn> All { get; } = Enum.GetValues<LibraryColumn>();

    public static string Header(LibraryColumn column) => column switch
    {
        LibraryColumn.Title => "Title",
        LibraryColumn.Stage => "Stage",
        LibraryColumn.Shelf => "Shelf",
        LibraryColumn.Journal => "Target journal",
        LibraryColumn.Route => "Route",
        LibraryColumn.Type => "Type",
        LibraryColumn.Tags => "Tags",
        LibraryColumn.Days => "Days in stage",
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "The Library has no such column."),
    };

    // Stage, Shelf, Type and Days are as wide as their widest text; the
    // others share what is left (LibraryFillWeights, :1694-1698).
    public static bool IsFitted(LibraryColumn column) =>
        column is LibraryColumn.Stage or LibraryColumn.Shelf or LibraryColumn.Type or LibraryColumn.Days;

    // The share of the width left over each other column takes: Title 220,
    // Target journal 55, Route 70, Tags 45 (:1696-1698); none for a fitted one.
    public static double FillWeight(LibraryColumn column) => column switch
    {
        LibraryColumn.Title => 220,
        LibraryColumn.Journal => 55,
        LibraryColumn.Route => 70,
        LibraryColumn.Tags => 45,
        _ => 0,
    };

    // Title is never narrower than 220 (:1710).
    public const double TitleMinimumWidth = 220;

    // Up to this width the titles come before the other columns' texts, once
    // every heading is whole: they say which manuscript a row is (#587).
    public const double TitleFirstWidth = 400;
}

// One column's heading: its text, and whether the table is sorted by it.
// Activating the heading sorts by the column (LibraryViewModel.SortCommand).
public sealed partial class LibraryColumnViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSorted), nameof(IsAscending), nameof(IsDescending), nameof(SortStatus), nameof(HelpText))]
    private LibrarySort _sort;

    internal LibraryColumnViewModel(LibraryColumn column)
    {
        Column = column;
        Header = LibraryColumns.Header(column);
    }

    public LibraryColumn Column { get; }

    public string Header { get; }

    // Days in stage is a number, drawn at the right of its cells (:1718).
    public bool IsNumber => Column == LibraryColumn.Days;

    public string AutomationId => "Column." + Column;

    // The order the table is in, where it is sorted by the column, and what
    // activating the heading does, for a screen reader (#442).
    public string HelpText => (IsSorted ? SortStatus + ". " : string.Empty) + "Sorts the table by " + Header + ".";

    // The heading makes room for its sort glyph only while it shows one.
    public bool IsSorted => Sort != LibrarySort.None;

    public bool IsAscending => Sort == LibrarySort.Ascending;

    public bool IsDescending => Sort == LibrarySort.Descending;

    // The sort glyph's words: "Sorted ascending", "Sorted descending", or
    // nothing while the table is not sorted by the column.
    public string SortStatus => Sort switch
    {
        LibrarySort.Ascending => "Sorted ascending",
        LibrarySort.Descending => "Sorted descending",
        _ => string.Empty,
    };
}
