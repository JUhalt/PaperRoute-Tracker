using System.Net;
using System.Text;

namespace PaperRoute.ViewModels.Reports;

// What a report says, read from the web page the core wrote
// (ReportService.PipelineReport and RouteReport, used unchanged), for the
// preview the app draws with its own controls in place of today's browser
// control (ReportForm.vb:26; #433, build 18, REPORT). The preview and the
// saved file come from the same text, so the preview cannot say anything the
// file does not: every word the page shows is here, in the page's order, and
// nothing else is.
//
// The reader knows the few elements the core writes: the title (h1), a
// part's heading (h2), a line (p, and the text of the footer), the summary's
// figures (dl), and a table (its headings, and each row's cells with the
// class that says a cell is a title or a number). An element it does not
// know keeps its text: in the line it stands in, or as a line of its own
// where it stands in none, so a later change of the core's page can lose
// its look here, never its words.
public sealed class ReportDocument
{
    private ReportDocument(IReadOnlyList<ReportBlock> blocks) => Blocks = blocks;

    // The report with nothing in it, before the first is read.
    public static ReportDocument Empty { get; } = new([]);

    public IReadOnlyList<ReportBlock> Blocks { get; }

    // Every text the report shows, in its order: what the tests compare with
    // the page's own text.
    public IReadOnlyList<string> Texts => [.. Blocks.SelectMany(block => block.Texts).Where(text => text.Length > 0)];

    // Reads the page's body. Throws FormatException for a text that is not a
    // page the core wrote (no body).
    public static ReportDocument Read(string html)
    {
        ArgumentNullException.ThrowIfNull(html);
        int start = html.IndexOf("<body>", StringComparison.Ordinal);
        int end = html.LastIndexOf("</body>", StringComparison.Ordinal);
        if (start < 0 || end < start)
        {
            throw new FormatException("The report has no body.");
        }

        return new ReportDocument(new Reader().Read(html.AsSpan(start + "<body>".Length, end - start - "<body>".Length)));
    }

    // Runs of spaces, tabs and line ends read as one space, as a browser
    // shows them, and none at either end.
    private static string Clean(StringBuilder text)
    {
        var cleaned = new StringBuilder(text.Length);
        bool gap = false;
        foreach (char character in text.ToString())
        {
            if (character is ' ' or '\t' or '\r' or '\n')
            {
                gap = cleaned.Length > 0;
                continue;
            }

            if (gap)
            {
                cleaned.Append(' ');
                gap = false;
            }

            cleaned.Append(character);
        }

        return cleaned.ToString();
    }

    private sealed class Reader
    {
        private readonly List<ReportBlock> _blocks = [];
        private readonly StringBuilder _text = new();

        private bool _inFooter;

        // Inside a heading or a cell, whose bold words are its own text.
        private bool _inPart;
        private ReportLineKind _lineKind;
        private int _strongAt = -1;
        private string _lead = string.Empty;
        private string _term = string.Empty;
        private string _lastHeading = string.Empty;
        private string _cellClass = string.Empty;
        private List<ReportFigure>? _figures;
        private List<string>? _headers;
        private List<ReportRow>? _rows;
        private List<string>? _cells;
        private List<ReportColumnKind>? _kinds;
        private List<ReportColumnKind>? _firstKinds;

        public IReadOnlyList<ReportBlock> Read(ReadOnlySpan<char> body)
        {
            int at = 0;
            while (at < body.Length)
            {
                int open = body[at..].IndexOf('<');
                if (open < 0)
                {
                    Append(body[at..]);
                    break;
                }

                Append(body.Slice(at, open));
                int close = body[(at + open)..].IndexOf('>');
                if (close < 0)
                {
                    break;
                }

                Tag(body.Slice(at + open + 1, close - 1));
                at += open + close + 1;
            }

            LooseTextBecomesALine();
            return _blocks;
        }

        private void Append(ReadOnlySpan<char> encoded)
        {
            if (encoded.Length > 0)
            {
                _text.Append(WebUtility.HtmlDecode(encoded.ToString()));
            }
        }

        private void Tag(ReadOnlySpan<char> tag)
        {
            bool closes = tag.Length > 0 && tag[0] == '/';
            ReadOnlySpan<char> rest = closes ? tag[1..] : tag;
            int nameEnd = 0;
            while (nameEnd < rest.Length && char.IsAsciiLetterOrDigit(rest[nameEnd]))
            {
                nameEnd++;
            }

            string name = rest[..nameEnd].ToString();
            if (closes)
            {
                Close(name);
            }
            else
            {
                Open(name, ClassOf(rest[nameEnd..]));
            }
        }

        // The value of class="..." among a tag's attributes, or none.
        private static string ClassOf(ReadOnlySpan<char> attributes)
        {
            const string Marker = "class=\"";
            int at = attributes.IndexOf(Marker, StringComparison.Ordinal);
            if (at < 0)
            {
                return string.Empty;
            }

            ReadOnlySpan<char> value = attributes[(at + Marker.Length)..];
            int end = value.IndexOf('"');
            return end < 0 ? string.Empty : value[..end].ToString();
        }

        private void Open(string name, string @class)
        {
            switch (name)
            {
                case "h1" or "h2" or "dt" or "dd" or "th":
                    LooseTextBecomesALine();
                    _inPart = true;
                    break;
                case "p":
                    LooseTextBecomesALine();
                    _lineKind = @class == "meta" ? ReportLineKind.Meta : _inFooter ? ReportLineKind.Note : ReportLineKind.Body;
                    break;
                case "strong":
                    _strongAt = _text.Length;
                    break;
                case "footer":
                    LooseTextBecomesALine();
                    _inFooter = true;
                    break;
                case "dl":
                    LooseTextBecomesALine();
                    _figures = [];
                    break;
                case "table":
                    LooseTextBecomesALine();
                    _headers = [];
                    _rows = [];
                    _firstKinds = null;
                    break;
                case "tr":
                    _cells = [];
                    _kinds = [];
                    break;
                case "td":
                    LooseTextBecomesALine();
                    _inPart = true;
                    _cellClass = @class;
                    break;
            }
        }

        private void Close(string name)
        {
            if (name is "h1" or "h2" or "dt" or "dd" or "th" or "td")
            {
                _inPart = false;
            }

            switch (name)
            {
                case "h1":
                    _blocks.Add(new ReportHeading(Clean(_text), IsTitle: true));
                    _text.Clear();
                    break;
                case "h2":
                    _lastHeading = Clean(_text);
                    _blocks.Add(new ReportHeading(_lastHeading, IsTitle: false));
                    _text.Clear();
                    break;
                case "strong":
                    // A line's opening words in bold are its lead; bold words
                    // further in stay in the line as they are.
                    if (!_inPart && _lead.Length == 0
                        && (_strongAt == 0 || (_strongAt > 0 && Clean(new StringBuilder(_text.ToString(0, _strongAt))).Length == 0)))
                    {
                        _lead = Clean(new StringBuilder(_text.ToString(_strongAt, _text.Length - _strongAt)));
                        _text.Clear();
                    }

                    _strongAt = -1;
                    break;
                case "p":
                    AddLine(_lineKind);
                    break;
                case "footer":
                    LooseTextBecomesALine();
                    _inFooter = false;
                    break;
                case "dt":
                    _term = Clean(_text);
                    _text.Clear();
                    break;
                case "dd":
                    _figures?.Add(new ReportFigure(_term, Clean(_text)));
                    _term = string.Empty;
                    _text.Clear();
                    break;
                case "dl":
                    if (_figures is { Count: > 0 } figures)
                    {
                        _blocks.Add(new ReportSummary(figures));
                    }

                    _figures = null;
                    break;
                case "th":
                    _headers?.Add(Clean(_text));
                    _text.Clear();
                    break;
                case "td":
                    _cells?.Add(Clean(_text));
                    _kinds?.Add(_cellClass switch
                    {
                        "title" => ReportColumnKind.Title,
                        "num" => ReportColumnKind.Number,
                        _ => ReportColumnKind.Text,
                    });
                    _text.Clear();
                    break;
                case "tr":
                    if (_cells is { Count: > 0 } cells && _rows is not null && _headers is not null)
                    {
                        _firstKinds ??= _kinds;
                        _rows.Add(new ReportRow(cells, RowName(_headers, cells)));
                    }

                    _cells = null;
                    _kinds = null;
                    break;
                case "table":
                    if (_headers is not null && _rows is not null)
                    {
                        List<ReportColumnKind>? kinds = _firstKinds;
                        _blocks.Add(new ReportTable(
                            _lastHeading,
                            [.. _headers.Select((header, index) => new ReportColumn(header, kinds is not null && index < kinds.Count ? kinds[index] : ReportColumnKind.Text))],
                            _rows));
                    }

                    _headers = null;
                    _rows = null;
                    _firstKinds = null;
                    _text.Clear();
                    break;
            }
        }

        // Text that stands in no element the reader knows (the footer's own
        // text, or an element's the core may write one day) is a line of its
        // own, before whatever opens next: a note in the footer, a line of
        // the report elsewhere.
        private void LooseTextBecomesALine() => AddLine(_inFooter ? ReportLineKind.Note : ReportLineKind.Body);

        private void AddLine(ReportLineKind kind)
        {
            string text = Clean(_text);
            if (text.Length > 0 || _lead.Length > 0)
            {
                _blocks.Add(new ReportLine(_lead, text, kind));
            }

            _text.Clear();
            _lead = string.Empty;
            _strongAt = -1;
        }

        // A row as a screen reader says it: each cell that holds something
        // under its heading, "Manuscript: A Study; Stage: Draft".
        private static string RowName(List<string> headers, List<string> cells) =>
            string.Join("; ", cells
                .Select((cell, index) => (Cell: cell, Header: index < headers.Count ? headers[index] : string.Empty))
                .Where(item => item.Cell.Length > 0)
                .Select(item => item.Header.Length > 0 ? item.Header + ": " + item.Cell : item.Cell));
    }
}

// One part of a report, in the page's order.
public abstract record ReportBlock
{
    // The texts the part shows, in order.
    public abstract IReadOnlyList<string> Texts { get; }
}

// The report's title (the page's h1), or the heading of one of its parts (h2).
public sealed record ReportHeading(string Text, bool IsTitle) : ReportBlock
{
    // Its level in the page that shows it: under the page's title (1) and
    // the panel's heading (2).
    public int Level => IsTitle ? 3 : 4;

    public override IReadOnlyList<string> Texts => [Text];
}

public enum ReportLineKind
{
    // The line under the title: the day, who prepared it, how many manuscripts.
    Meta,

    // A line of the report itself ("No submissions are recorded yet.").
    Body,

    // A line of the foot: where the figures come from and what is left out.
    Note,
}

// A line of text; Lead is its opening words in bold ("How this is calculated."), or empty.
public sealed record ReportLine(string Lead, string Text, ReportLineKind Kind) : ReportBlock
{
    public bool IsMeta => Kind == ReportLineKind.Meta;

    public bool IsNote => Kind == ReportLineKind.Note;

    // The lead as the line begins with it: its words and the space after them, or nothing.
    public string LeadWithGap => Lead.Length > 0 && Text.Length > 0 ? Lead + " " : Lead;

    // The line as one text, for a screen reader.
    public string Whole => Lead.Length == 0 ? Text : Text.Length == 0 ? Lead : Lead + " " + Text;

    public override IReadOnlyList<string> Texts => [Lead, Text];
}

// One figure of the Route Report's summary: "Journals", "2".
public sealed record ReportFigure(string Term, string Value)
{
    public string Name => Term + ": " + Value;
}

public sealed record ReportSummary(IReadOnlyList<ReportFigure> Figures) : ReportBlock
{
    public override IReadOnlyList<string> Texts => [.. Figures.SelectMany(figure => new[] { figure.Term, figure.Value })];
}

public enum ReportColumnKind
{
    Text,

    // The manuscript's or the journal's name: bold, and the widest column.
    Title,

    // A count or a number of days: at the right, never wrapped.
    Number,
}

public sealed record ReportColumn(string Header, ReportColumnKind Kind);

// A row's cells in the columns' order, and the row as a screen reader says it.
public sealed record ReportRow(IReadOnlyList<string> Cells, string Name);

// A table under the heading Name ("Pipeline", "Submissions").
public sealed record ReportTable(string Name, IReadOnlyList<ReportColumn> Columns, IReadOnlyList<ReportRow> Rows) : ReportBlock
{
    public override IReadOnlyList<string> Texts => [.. Columns.Select(column => column.Header), .. Rows.SelectMany(row => row.Cells)];
}
