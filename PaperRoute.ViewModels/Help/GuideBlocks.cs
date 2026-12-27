namespace PaperRoute.ViewModels.Help;

// A piece of a text of the guide drawn in one way: plain, bold, code, or a
// link with its target as the guide writes it ("packets.md", "#general", or
// a web address).
public sealed record GuideSpan(string Text, bool IsBold = false, bool IsCode = false, string? Link = null);

// One run of text of the guide: a heading, a paragraph, a list item or a
// table's cell. It is the unit a search finds in and the view draws as one
// block, so the two speak of the same places in Text.
public sealed class GuideText
{
    public GuideText(IReadOnlyList<GuideSpan> spans)
    {
        ArgumentNullException.ThrowIfNull(spans);
        Spans = [.. spans];
        Text = string.Concat(Spans.Select(span => span.Text));
    }

    public IReadOnlyList<GuideSpan> Spans { get; }

    // What a person reads: the spans' texts, with no markup.
    public string Text { get; }

    public override string ToString() => Text;
}

// One block of a topic, in the few kinds the guide uses. Texts are its runs
// of text in reading order.
public abstract class GuideBlock
{
    public abstract IReadOnlyList<GuideText> Texts { get; }
}

// A heading, "##" to "####", with the name a link reaches it by, made as
// GitHub makes it, so one link works here and there.
public sealed class GuideHeading(int level, string anchor, GuideText text) : GuideBlock
{
    public int Level { get; } = level;

    public string Anchor { get; } = anchor;

    public GuideText Text { get; } = text;

    public override IReadOnlyList<GuideText> Texts => [Text];
}

public sealed class GuideParagraph(GuideText text) : GuideBlock
{
    public GuideText Text { get; } = text;

    public override IReadOnlyList<GuideText> Texts => [Text];
}

// An example set apart ("> ").
public sealed class GuideQuote(GuideText text) : GuideBlock
{
    public GuideText Text { get; } = text;

    public override IReadOnlyList<GuideText> Texts => [Text];
}

// Lines to type as they stand, from a fence, their line breaks kept.
public sealed class GuideCode(GuideText text) : GuideBlock
{
    public GuideText Text { get; } = text;

    public override IReadOnlyList<GuideText> Texts => [Text];
}

// One item: its mark ("•", "1.") and how deep it is set in (0 or more).
public sealed record GuideListItem(string Mark, int Depth, GuideText Text);

public sealed class GuideList(IReadOnlyList<GuideListItem> items) : GuideBlock
{
    public IReadOnlyList<GuideListItem> Items { get; } = items;

    public override IReadOnlyList<GuideText> Texts => [.. Items.Select(item => item.Text)];
}

public sealed class GuideTable(IReadOnlyList<GuideText> headers, IReadOnlyList<IReadOnlyList<GuideText>> rows) : GuideBlock
{
    public IReadOnlyList<GuideText> Headers { get; } = headers;

    public IReadOnlyList<IReadOnlyList<GuideText>> Rows { get; } = rows;

    public override IReadOnlyList<GuideText> Texts => [.. Headers, .. Rows.SelectMany(row => row)];

    // A row as one line, every cell under its heading ("Key: Enter; What it
    // does: ..."), as a report's row is read (ReportTableView).
    public string RowName(int row) =>
        string.Join("; ", Rows[row].Select((cell, column) => column < Headers.Count && Headers[column].Text.Length > 0 ? Headers[column].Text + ": " + cell.Text : cell.Text));
}
