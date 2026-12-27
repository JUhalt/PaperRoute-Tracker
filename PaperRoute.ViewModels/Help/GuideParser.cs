using System.Text;
using System.Text.RegularExpressions;

namespace PaperRoute.ViewModels.Help;

// Reads one page of the guide (docs/guide-v11) into blocks: exactly the
// Markdown that guide uses, which GuideTests holds every page to, and no
// HTML. The core's UserGuideService.ToPlainText gives one flat text, with no
// headings, lists or links to draw, so the panel reads the page here.
//
//   #, ## to ####    a heading
//   - and 1.         a list, an item set in under another by its spaces
//   | a | b |        a table, its first row the headings
//   > text           a quoted example
//   ```              lines of code
//   **b**, `c`, [t](u)   bold, code and a link inside a text
//   <!-- ... -->     a note for who writes the guide: not shown
//
// Any other line is a paragraph; the lines of one join with a space.
public static partial class GuideParser
{
    // The mark of an unnumbered item.
    public const string Bullet = "\u2022";

    public static IReadOnlyList<GuideBlock> Parse(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        string[] lines = Comments().Replace(markdown.ReplaceLineEndings("\n"), string.Empty).Split('\n');
        var blocks = new List<GuideBlock>();
        var anchors = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int at = 0; at < lines.Length;)
        {
            string line = lines[at];
            if (string.IsNullOrWhiteSpace(line))
            {
                at++;
            }
            else if (line.StartsWith("```", StringComparison.Ordinal))
            {
                at = ReadCode(lines, at + 1, blocks);
            }
            else if (Heading().Match(line) is { Success: true } heading)
            {
                GuideText text = Text(heading.Groups[2].Value);
                blocks.Add(new GuideHeading(heading.Groups[1].Length, Anchor(text.Text, anchors), text));
                at++;
            }
            else if (IsTableRow(line) && at + 1 < lines.Length && TableRule().IsMatch(lines[at + 1]))
            {
                at = ReadTable(lines, at, blocks);
            }
            else if (Item().IsMatch(line))
            {
                at = ReadList(lines, at, blocks);
            }
            else if (line.StartsWith('>'))
            {
                at = ReadWhile(lines, at, next => next.StartsWith('>'), next => next[1..], text => blocks.Add(new GuideQuote(text)));
            }
            else
            {
                at = ReadWhile(lines, at, IsPlain, next => next, text => blocks.Add(new GuideParagraph(text)));
            }
        }

        return blocks;
    }

    // One text with its bold, its code and its links.
    public static GuideText Text(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var spans = new List<GuideSpan>();
        ReadSpans(markdown.Trim(), bold: false, link: null, spans);
        return new GuideText(spans);
    }

    private static void ReadSpans(string text, bool bold, string? link, List<GuideSpan> spans)
    {
        var plain = new StringBuilder();
        void Flush()
        {
            if (plain.Length > 0)
            {
                spans.Add(new GuideSpan(plain.ToString(), bold, Link: link));
                plain.Clear();
            }
        }

        for (int at = 0; at < text.Length;)
        {
            if (text[at] == '\\' && at + 1 < text.Length && char.IsPunctuation(text[at + 1]))
            {
                plain.Append(text[at + 1]);
                at += 2;
            }
            else if (text[at] == '`' && text.IndexOf('`', at + 1) is var end and > 0)
            {
                Flush();
                spans.Add(new GuideSpan(text[(at + 1)..end], bold, IsCode: true, link));
                at = end + 1;
            }
            else if (text.AsSpan(at).StartsWith("**") && EndOfBold(text, at + 2) is var close and > 0)
            {
                Flush();
                ReadSpans(text[(at + 2)..close], bold: true, link, spans);
                at = close + 2;
            }
            else if (link is null && text[at] == '[' && Link().Match(text, at) is { Success: true } found)
            {
                Flush();
                ReadSpans(found.Groups[1].Value, bold, found.Groups[2].Value, spans);
                at += found.Length;
            }
            else
            {
                plain.Append(text[at]);
                at++;
            }
        }

        Flush();
    }

    // Where the bold that began before from ends; stars inside code are code.
    private static int EndOfBold(string text, int from)
    {
        bool code = false;
        for (int at = from; at < text.Length - 1; at++)
        {
            if (text[at] == '`')
            {
                code = !code;
            }
            else if (!code && text[at] == '*' && text[at + 1] == '*')
            {
                return at;
            }
        }

        return -1;
    }

    // A heading's name in a link, as GitHub makes it: small letters, digits,
    // hyphens and underscores, each space a hyphen; a second heading of the
    // same words has "-1".
    private static string Anchor(string heading, Dictionary<string, int> anchors)
    {
        string anchor = string.Concat(heading.ToLowerInvariant()
            .Where(letter => char.IsLetterOrDigit(letter) || letter is ' ' or '-' or '_')
            .Select(letter => letter == ' ' ? '-' : letter));
        int seen = anchors.GetValueOrDefault(anchor);
        anchors[anchor] = seen + 1;
        return seen == 0 ? anchor : FormattableString.Invariant($"{anchor}-{seen}");
    }

    private static int ReadCode(string[] lines, int from, List<GuideBlock> blocks)
    {
        int end = from;
        while (end < lines.Length && !lines[end].StartsWith("```", StringComparison.Ordinal))
        {
            end++;
        }

        blocks.Add(new GuideCode(new GuideText([new GuideSpan(string.Join('\n', lines[from..end]), IsCode: true)])));
        return end + 1;
    }

    private static int ReadTable(string[] lines, int from, List<GuideBlock> blocks)
    {
        var rows = new List<IReadOnlyList<GuideText>>();
        int at = from + 2;
        for (; at < lines.Length && IsTableRow(lines[at]); at++)
        {
            rows.Add(Cells(lines[at]));
        }

        blocks.Add(new GuideTable(Cells(lines[from]), rows));
        return at;
    }

    private static IReadOnlyList<GuideText> Cells(string line) =>
        [.. CellEnd().Split(line.Trim()[1..^1]).Select(Text)];

    // The items of a list: those after a blank line too, as Markdown has it,
    // up to one of the other kind (numbered or not), which begins a list of
    // its own. A line set in under an item is more of the item.
    private static int ReadList(string[] lines, int from, List<GuideBlock> blocks)
    {
        var items = new List<(string Mark, int Indent, StringBuilder Text)>();
        int at = from;
        for (; at < lines.Length; at++)
        {
            string line = lines[at];
            if (Item().Match(line) is { Success: true } item)
            {
                string mark = item.Groups[2].Value;
                if (items.Count > 0 && item.Groups[1].Length <= items[0].Indent && (mark == "-") != (items[0].Mark == Bullet))
                {
                    break;
                }

                items.Add((mark == "-" ? Bullet : mark, item.Groups[1].Length, new StringBuilder(item.Groups[3].Value)));
            }
            else if (string.IsNullOrWhiteSpace(line))
            {
                int next = Array.FindIndex(lines, at, text => !string.IsNullOrWhiteSpace(text));
                if (next < 0 || !Item().IsMatch(lines[next]))
                {
                    break;
                }
            }
            else if (line.StartsWith(' '))
            {
                items[^1].Text.Append(' ').Append(line.Trim());
            }
            else
            {
                break;
            }
        }

        // An item is one deeper than the nearest item before it that is set
        // in less.
        var open = new Stack<int>();
        var made = new List<GuideListItem>();
        foreach ((string mark, int indent, StringBuilder text) in items)
        {
            while (open.Count > 0 && open.Peek() >= indent)
            {
                open.Pop();
            }

            made.Add(new GuideListItem(mark, open.Count, Text(text.ToString())));
            open.Push(indent);
        }

        blocks.Add(new GuideList(made));
        return at;
    }

    private static int ReadWhile(string[] lines, int from, Func<string, bool> belongs, Func<string, string> content, Action<GuideText> add)
    {
        int at = from + 1;
        while (at < lines.Length && belongs(lines[at]))
        {
            at++;
        }

        add(Text(string.Join(' ', lines[from..at].Select(line => content(line).Trim()))));
        return at;
    }

    private static bool IsTableRow(string line) => line.StartsWith('|') && line.TrimEnd().EndsWith('|') && line.Trim().Length > 1;

    private static bool IsPlain(string line) =>
        !string.IsNullOrWhiteSpace(line) && line[0] is not ('>' or '|') && !line.StartsWith("```", StringComparison.Ordinal)
        && !Heading().IsMatch(line) && !Item().IsMatch(line);

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex("^(#{1,6}) +(.+?) *$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^( *)(-|\d+\.) +(.+)$")]
    private static partial Regex Item();

    [GeneratedRegex(@"^\|( *:?-+:? *\|)+ *$")]
    private static partial Regex TableRule();

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex CellEnd();

    [GeneratedRegex(@"\G\[([^\]]+)\]\(([^)\s]+)\)")]
    private static partial Regex Link();
}
