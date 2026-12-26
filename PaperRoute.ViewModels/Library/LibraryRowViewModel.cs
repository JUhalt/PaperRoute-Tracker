using System.Globalization;
using System.Text;

namespace PaperRoute.ViewModels.Library;

// One row of the Library's table: what a manuscript's row shows, column by
// column (LibraryRowValues, Form1.Shell.vb:1830-1852), read from the record
// when the table is filled, so a change no fill followed shows at the next.
public sealed class LibraryRowViewModel
{
    internal LibraryRowViewModel(Manuscript manuscript, DateTime today)
    {
        Manuscript = manuscript;
        Id = manuscript.Id;
        Title = manuscript.Title ?? string.Empty;
        Stage = LibraryRules.FormatStage(manuscript.CurrentStage);
        Shelf = LibraryRules.FormatShelf(manuscript.Location);
        Journal = manuscript.TargetJournal ?? string.Empty;
        Route = LibraryRules.RouteText(manuscript);
        Type = LibraryRules.TypeText(manuscript.WorkType);
        Tags = LibraryRules.TagsText(manuscript.Tags);
        Days = LibraryRules.DaysInStage(manuscript, today);
        Texts = [Title, Stage, Shelf, Journal, Route, Type, Tags];
    }

    // The record the row was read from: the one a fill keeps selected.
    internal Manuscript Manuscript { get; }

    // The manuscript the row opens.
    public Guid Id { get; }

    public string Title { get; }

    public string Stage { get; }

    public string Shelf { get; }

    public string Journal { get; }

    public string Route { get; }

    public string Type { get; }

    public string Tags { get; }

    // Days in the stage, or none (a blank cell).
    public int? Days { get; }

    public string DaysText => Days?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;

    // The texts the filter searches, in column order (Days is a number).
    internal IReadOnlyList<string> Texts { get; }

    // The row's name for a screen reader: its title, or the core's word for
    // a manuscript without one (ReminderService.SafeManuscriptTitle).
    public string AccessibleName => ReminderService.SafeManuscriptTitle(Manuscript);

    // The rest of the row, each value after its column's heading, the blank
    // ones left out: "Stage: Draft. Shelf: Pipeline. Days in stage: 12."
    public string HelpText
    {
        get
        {
            var text = new StringBuilder();
            foreach (LibraryColumn column in LibraryColumns.All.Skip(1))
            {
                string value = Text(column);
                if (value.Length > 0)
                {
                    text.Append(text.Length > 0 ? " " : string.Empty)
                        .Append(LibraryColumns.Header(column)).Append(": ").Append(value).Append('.');
                }
            }

            return text.ToString();
        }
    }

    // The row as Ctrl+C copies it.
    public string CopyText => CopyOf(LibraryColumns.All.Select(Text));

    // A row's cells as today's grid copied them (DataGridView, CreatePageGrid,
    // Form1.Shell.vb:1656-1693), for the Library's table and Insights': in
    // column order with a tab between them, no headings, a blank cell left
    // empty, and a tab inside a cell turned into a space.
    internal static string CopyOf(IEnumerable<string> cells) => string.Join('\t', cells.Select(cell => cell.Replace('\t', ' ')));

    // The text the row shows in a column.
    public string Text(LibraryColumn column) => column switch
    {
        LibraryColumn.Title => Title,
        LibraryColumn.Stage => Stage,
        LibraryColumn.Shelf => Shelf,
        LibraryColumn.Journal => Journal,
        LibraryColumn.Route => Route,
        LibraryColumn.Type => Type,
        LibraryColumn.Tags => Tags,
        LibraryColumn.Days => DaysText,
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "The Library has no such column."),
    };
}
