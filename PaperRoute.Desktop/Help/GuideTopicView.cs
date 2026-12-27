using System.Windows.Input;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using PaperRoute.ViewModels.Help;

namespace PaperRoute.Desktop.Help;

// One topic of the guide in the Help panel, its blocks one under another
// (Styles\Help.axaml has their sizes and colours). For a screen reader a
// heading is a heading of its level, a list is a list whose items are read
// with their marks, a link is a link, and a table's row is one line with each
// cell under its heading, as the reports' rows are (ReportTableView).
public sealed class GuideTopicView : StackPanel
{
    private readonly Dictionary<GuideText, GuideTextBlock> _blocks = new(ReferenceEqualityComparer.Instance);

    public GuideTopicView()
    {
        Classes.Add("guide-topic");
    }

    protected override Type StyleKeyOverride => typeof(StackPanel);

    // The block that draws a text of the topic shown.
    public GuideTextBlock? BlockOf(GuideText text) => _blocks.GetValueOrDefault(text);

    public void Show(GuideTopic? topic, ICommand follow)
    {
        Children.Clear();
        _blocks.Clear();
        foreach (GuideBlock block in topic?.Blocks ?? [])
        {
            Children.Add(block switch
            {
                GuideHeading heading => Heading(heading, follow),
                GuideList list => List(list, follow),
                GuideTable table => Table(table, follow),
                GuideQuote quote => Framed(quote.Text, "guide-quote", follow),
                GuideCode code => Framed(code.Text, "guide-code-lines", follow),
                GuideParagraph paragraph => Block(paragraph.Text, "guide-paragraph", follow),
                _ => throw new InvalidOperationException($"No view for {block.GetType().Name}."),
            });
        }
    }

    private GuideTextBlock Block(GuideText text, string kind, ICommand follow)
    {
        var block = new GuideTextBlock(text, follow);
        block.Classes.Add(kind);
        _blocks.Add(text, block);
        return block;
    }

    private GuideTextBlock Heading(GuideHeading heading, ICommand follow)
    {
        GuideTextBlock block = Block(heading.Text, "guide-heading", follow);
        block.Classes.Add("level" + Math.Clamp(heading.Level, 2, 4).ToString(System.Globalization.CultureInfo.InvariantCulture));
        AutomationProperties.SetHeadingLevel(block, heading.Level);
        MacScreenReader.MarkHeading(block, MacScreenReader.Applies);
        return block;
    }

    private Border Framed(GuideText text, string kind, ICommand follow)
    {
        var frame = new Border { Child = Block(text, kind + "-text", follow) };
        frame.Classes.Add(kind);
        return frame;
    }

    private StackPanel List(GuideList list, ICommand follow)
    {
        var lines = new StackPanel();
        lines.Classes.Add("guide-list");
        AutomationProperties.SetControlTypeOverride(lines, AutomationControlType.List);
        AutomationProperties.SetAccessibilityView(lines, AccessibilityView.Control);
        foreach (GuideListItem item in list.Items)
        {
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(18 * item.Depth, 0, 0, 0) };
            line.Classes.Add("guide-item");
            AutomationProperties.SetControlTypeOverride(line, AutomationControlType.ListItem);
            AutomationProperties.SetAccessibilityView(line, AccessibilityView.Control);
            AutomationProperties.SetName(line, item.Mark == GuideParser.Bullet ? item.Text.Text : item.Mark + " " + item.Text.Text);
            var mark = new TextBlock { Text = item.Mark };
            mark.Classes.Add("guide-mark");
            AutomationProperties.SetAccessibilityView(mark, AccessibilityView.Raw);
            GuideTextBlock text = Block(item.Text, "guide-item-text", follow);
            AutomationProperties.SetAccessibilityView(text, AccessibilityView.Raw);
            Grid.SetColumn(text, 1);
            line.Children.Add(mark);
            line.Children.Add(text);
            lines.Children.Add(line);
        }

        return lines;
    }

    private Grid Table(GuideTable table, ICommand follow)
    {
        var grid = new Grid();
        grid.Classes.Add("guide-table");
        for (int column = 0; column < table.Headers.Count; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(column == 0 ? 2 : 3, GridUnitType.Star));
        }

        void AddRow(IReadOnlyList<GuideText> cells, string kind, string? name)
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var line = new Border();
            line.Classes.Add(kind);
            Grid.SetRow(line, row);
            Grid.SetColumnSpan(line, Math.Max(1, table.Headers.Count));
            AutomationProperties.SetAccessibilityView(line, name is null ? AccessibilityView.Raw : AccessibilityView.Control);
            if (name is not null)
            {
                AutomationProperties.SetName(line, name);
                AutomationProperties.SetControlTypeOverride(line, AutomationControlType.Text);
            }

            grid.Children.Add(line);
            for (int column = 0; column < cells.Count && column < table.Headers.Count; column++)
            {
                GuideTextBlock cell = Block(cells[column], kind + "-cell", follow);
                AutomationProperties.SetAccessibilityView(cell, AccessibilityView.Raw);
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        AddRow(table.Headers, "guide-table-headings", name: null);
        for (int row = 0; row < table.Rows.Count; row++)
        {
            AddRow(table.Rows[row], "guide-table-row", table.RowName(row));
        }

        return grid;
    }
}
