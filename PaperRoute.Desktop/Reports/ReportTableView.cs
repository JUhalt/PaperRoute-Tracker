using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using PaperRoute.ViewModels.Reports;

namespace PaperRoute.Desktop.Reports;

// One table of a report's preview (ReportPanelView), drawn by the app's own
// controls from the table the core's page holds (ReportTable): a heading row
// and the rows, every column lined up, as the page's table is. A column of
// names is the widest and bold, a column of numbers is as wide as its
// widest entry, at the right and never wrapped, and the others share what
// is left and wrap (the page's td.title, .num and plain cells).
//
// For a screen reader each row is one line, every cell under its heading
// ("Manuscript: A Study; Stage: Draft"); the cells themselves are not read a
// second time. Colours and sizes are the styles' (Styles\Reports.axaml).
public sealed class ReportTableView : Grid
{
    public static readonly StyledProperty<ReportTable?> TableProperty =
        AvaloniaProperty.Register<ReportTableView, ReportTable?>(nameof(Table));

    static ReportTableView()
    {
        TableProperty.Changed.AddClassHandler<ReportTableView>((view, _) => view.Build());
    }

    public ReportTable? Table
    {
        get => GetValue(TableProperty);
        set => SetValue(TableProperty, value);
    }

    private void Build()
    {
        Children.Clear();
        ColumnDefinitions.Clear();
        RowDefinitions.Clear();
        if (Table is not { } table)
        {
            return;
        }

        AutomationProperties.SetName(this, table.Name);
        foreach (ReportColumn column in table.Columns)
        {
            ColumnDefinitions.Add(new ColumnDefinition(column.Kind switch
            {
                ReportColumnKind.Title => new GridLength(3, GridUnitType.Star),
                ReportColumnKind.Number => GridLength.Auto,
                _ => new GridLength(2, GridUnitType.Star),
            }));
        }

        int columns = Math.Max(1, table.Columns.Count);
        RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var headings = new Border();
        headings.Classes.Add("report-heading-row");
        AutomationProperties.SetAccessibilityView(headings, AccessibilityView.Raw);
        Place(headings, 0, 0, columns);
        for (int index = 0; index < table.Columns.Count; index++)
        {
            Place(Cell(table.Columns[index].Header, "report-th", table.Columns[index].Kind, readAsText: true), 0, index, 1);
        }

        for (int rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            ReportRow row = table.Rows[rowIndex];
            RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var line = new Border();
            line.Classes.Add("report-row");
            AutomationProperties.SetName(line, row.Name);
            AutomationProperties.SetControlTypeOverride(line, AutomationControlType.Text);
            AutomationProperties.SetAccessibilityView(line, AccessibilityView.Control);
            Place(line, rowIndex + 1, 0, columns);
            for (int index = 0; index < row.Cells.Count && index < table.Columns.Count; index++)
            {
                Place(Cell(row.Cells[index], "report-td", table.Columns[index].Kind, readAsText: false), rowIndex + 1, index, 1);
            }
        }
    }

    private void Place(Control control, int row, int column, int span)
    {
        SetRow(control, row);
        SetColumn(control, column);
        SetColumnSpan(control, span);
        Children.Add(control);
    }

    private static TextBlock Cell(string text, string kindClass, ReportColumnKind kind, bool readAsText)
    {
        var cell = new TextBlock { Text = text };
        cell.Classes.Add(kindClass);
        if (kind == ReportColumnKind.Number)
        {
            cell.Classes.Add("number");
        }
        else if (kind == ReportColumnKind.Title)
        {
            cell.Classes.Add("title");
        }

        if (!readAsText)
        {
            AutomationProperties.SetAccessibilityView(cell, AccessibilityView.Raw);
        }

        return cell;
    }
}
