using System.Reflection;

namespace PaperRoute.ViewModels.Help;

// A place in the guide: a topic's file and, for a part of it, the heading's
// name in a link.
public sealed record HelpPlace(string File, string? Anchor = null);

// One topic: a page of the guide, by the name the list of topics gives it.
public sealed class GuideTopic
{
    internal GuideTopic(string file, string title, IReadOnlyList<GuideBlock> blocks)
    {
        File = file;
        Title = title;
        Blocks = blocks;
    }

    public string File { get; }

    public string Title { get; }

    public IReadOnlyList<GuideBlock> Blocks { get; }

    public GuideHeading? Heading(string anchor) =>
        Blocks.OfType<GuideHeading>().FirstOrDefault(heading => string.Equals(heading.Anchor, anchor, StringComparison.OrdinalIgnoreCase));

    // The whole topic as text, a line for each heading, paragraph, item and
    // row of a table, as it is copied.
    public string PlainText()
    {
        var lines = new List<string>();
        foreach (GuideBlock block in Blocks)
        {
            if (lines.Count > 0)
            {
                lines.Add(string.Empty);
            }

            lines.AddRange(block switch
            {
                GuideList list => list.Items.Select(item => new string(' ', item.Depth * 3) + item.Mark + " " + item.Text.Text),
                GuideTable table => table.Rows.Select((_, row) => table.RowName(row)),
                _ => block.Texts.Select(text => text.Text),
            });
        }

        return string.Join(Environment.NewLine, lines).ReplaceLineEndings();
    }
}

// One place a search found: a run of text of a topic and where in it.
public sealed record GuideMatch(GuideTopic Topic, GuideText Text, int Start, int Length);

// The User Guide the app carries: the pages of docs/guide-v11, embedded in
// this assembly when it is built (PaperRoute.ViewModels.csproj), so Help
// needs no internet and no file beside the program. index.md says which
// topics there are and in what order; its own words are for who writes the
// guide, so the list of topics is made from its links (Contents).
public sealed class Guide
{
    public const string IndexFile = "index.md";

    public const string ContentsTitle = "Topics";

    // Where the build puts the pages among the assembly's resources.
    private const string ResourcePrefix = "guide-v11/";

    private static readonly Lazy<Guide> s_shipped = new(() => new Guide(ShippedPages()));

    private readonly Dictionary<string, GuideTopic> _byFile;

    public Guide(IReadOnlyDictionary<string, string> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        IEnumerable<GuideSpan> links = pages.TryGetValue(IndexFile, out string? index)
            ? GuideParser.Parse(index).SelectMany(block => block.Texts).SelectMany(text => text.Spans).Where(span => span.Link is not null)
            : [];
        Topics = [.. links.Where(link => pages.ContainsKey(link.Link!)).DistinctBy(link => link.Link)
            .Select(link => new GuideTopic(link.Link!, link.Text, GuideParser.Parse(pages[link.Link!])))];
        Contents = new GuideTopic(IndexFile, ContentsTitle,
        [
            new GuideHeading(2, "topics", new GuideText([new GuideSpan(ContentsTitle)])),
            new GuideList([.. Topics.Select(topic => new GuideListItem(GuideParser.Bullet, 0, new GuideText([new GuideSpan(topic.Title, Link: topic.File)])))]),
        ]);
        _byFile = Topics.Append(Contents).ToDictionary(topic => topic.File, StringComparer.OrdinalIgnoreCase);
    }

    // The guide built into the app, read the first time it is asked for.
    public static Guide Shipped => s_shipped.Value;

    // The topics, in the order of index.md.
    public IReadOnlyList<GuideTopic> Topics { get; }

    // The list of topics, each a link to it.
    public GuideTopic Contents { get; }

    public GuideTopic? Topic(string file) => _byFile.GetValueOrDefault(file);

    // Every place the text stands in the topics, in the order they are read,
    // capitals or not, as 1.0.x's Find Next searched (HelpForm.FindNext).
    public IReadOnlyList<GuideMatch> Find(string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        var found = new List<GuideMatch>();
        foreach (GuideTopic topic in Topics)
        {
            foreach (GuideText part in topic.Blocks.SelectMany(block => block.Texts))
            {
                for (int at = part.Text.IndexOf(text, StringComparison.OrdinalIgnoreCase); at >= 0; at = part.Text.IndexOf(text, at + text.Length, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(new GuideMatch(topic, part, at, text.Length));
                }
            }
        }

        return found;
    }

    // The pages in the assembly, by file name.
    internal static IReadOnlyDictionary<string, string> ShippedPages()
    {
        Assembly assembly = typeof(Guide).Assembly;
        var pages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in assembly.GetManifestResourceNames().Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            pages[name[ResourcePrefix.Length..]] = reader.ReadToEnd();
        }

        return pages;
    }
}
