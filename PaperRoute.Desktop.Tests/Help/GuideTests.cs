using System.Text.RegularExpressions;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.ViewModels.Help;

namespace PaperRoute.Desktop.Tests.Help;

// The guide the app carries (#435, build 20, HELP): every page of
// docs/guide-v11 is in the app, word for word, and in the list of topics;
// every link leads somewhere; and the reader (GuideParser) knows everything
// the pages use, so no mark of the writing shows as text.
[TestClass]
public sealed partial class GuideTests
{
    private static readonly string s_folder = Path.Combine(ReleaseMatrix.RepositoryRoot(), "docs", "guide-v11");

    [TestMethod]
    public void TheAppHoldsEveryPageOfTheGuide()
    {
        IReadOnlyDictionary<string, string> shipped = Guide.ShippedPages();
        string[] files = [.. Directory.GetFiles(s_folder).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)];
        Assert.IsNotEmpty(files);
        CollectionAssert.AreEqual(files, shipped.Keys.Order(StringComparer.Ordinal).ToArray(), "docs/guide-v11 and the pages in the app differ.");
        foreach (string file in files)
        {
            Assert.AreEqual(File.ReadAllText(Path.Combine(s_folder, file)), shipped[file], file + " in the app is not the page in docs/guide-v11.");
        }
    }

    [TestMethod]
    public void IndexListsEveryPageOnce()
    {
        string[] pages = [.. Guide.ShippedPages().Keys.Where(file => file != Guide.IndexFile).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(pages, Guide.Shipped.Topics.Select(topic => topic.File).Order(StringComparer.Ordinal).ToArray(), "A page is not in index.md, or index.md names a page that is not there.");
        List<string> listed = [.. IndexLink().Matches(File.ReadAllText(Path.Combine(s_folder, Guide.IndexFile))).Select(match => match.Groups[1].Value)];
        CollectionAssert.AreEquivalent(pages, listed, "index.md lists a page twice, or one that is not there.");
        Assert.AreEqual("quick-start.md", Guide.Shipped.Topics[0].File, "The Quick Start is the first topic, as 1.0.x's guide begins with it.");
    }

    [TestMethod]
    public void NoLinkOfTheGuideIsDead()
    {
        var dead = new List<string>();
        int links = 0;
        foreach (GuideTopic topic in Guide.Shipped.Topics.Append(Guide.Shipped.Contents))
        {
            foreach (string link in Texts(topic).SelectMany(text => text.Spans).Select(span => span.Link).OfType<string>())
            {
                links++;
                string[] parts = link.Split('#', 2);
                bool lives = link.StartsWith("https://", StringComparison.Ordinal) && Uri.TryCreate(link, UriKind.Absolute, out _);
                if (!lives && !link.Contains("://", StringComparison.Ordinal))
                {
                    GuideTopic? target = parts[0].Length == 0 ? topic : Guide.Shipped.Topic(parts[0]);
                    lives = target is not null && (parts.Length == 1 || target.Heading(parts[1]) is not null);
                }

                if (!lives)
                {
                    dead.Add($"{topic.File}: {link}");
                }
            }
        }

        Assert.IsGreaterThan(20, links);
        Assert.IsEmpty(dead, string.Join(Environment.NewLine, dead));
    }

    // Every place F1 and the pages' links open: the topic is there, and so is
    // the heading.
    [TestMethod]
    public void EveryPlaceOfThePagesIsInTheGuide()
    {
        string[] missing = [.. HelpPlaces.All
            .Where(place => Guide.Shipped.Topic(place.File) is not { } topic || (place.Anchor is { } anchor && topic.Heading(anchor) is null))
            .Select(place => place.ToString())];
        Assert.IsEmpty(missing, string.Join(Environment.NewLine, missing));
    }

    // A mark left in the text means a page uses something the reader does not
    // know. A title is every page's first block, and no link stands in a
    // table, whose row a screen reader hears as one line (GuideTopicView).
    [TestMethod]
    public void TheReaderKnowsEverythingThePagesUse()
    {
        var problems = new List<string>();
        foreach (GuideTopic topic in Guide.Shipped.Topics)
        {
            if (topic.Blocks is not [GuideHeading { Level: 2 }, ..])
            {
                problems.Add(topic.File + ": does not begin with its title, a heading of level 2");
            }

            problems.AddRange(Texts(topic)
                .Where(text => text.Spans.Any(span => !span.IsCode && LeftOver().IsMatch(span.Text)))
                .Select(text => $"{topic.File}: {text.Text}"));
            problems.AddRange(topic.Blocks.OfType<GuideTable>().SelectMany(table => table.Texts)
                .Where(text => text.Spans.Any(span => span.Link is not null))
                .Select(text => $"{topic.File}: a link in a table: {text.Text}"));
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    // The questions of Choosing a journal are the shortlist's own (JournalChoiceGuide):
    // the same headings, as many questions under each, the source and its licence.
    [TestMethod]
    public void ChoosingAJournalHasTheShortlistsQuestions()
    {
        GuideTopic topic = Guide.Shipped.Topic(HelpPlaces.ChoosingAJournal.File)!;
        foreach ((string heading, int questions) in new[] { (JournalChoiceGuide.TrustHeading, JournalChoiceGuide.TrustChecks.Count), (JournalChoiceGuide.FitHeading, JournalChoiceGuide.FitChecks.Count) })
        {
            GuideList list = topic.Blocks.SkipWhile(block => block is not GuideHeading at || at.Text.Text != heading).OfType<GuideList>().FirstOrDefault()
                ?? throw new AssertFailedException("Choosing a journal has no questions under " + heading);
            Assert.HasCount(questions, list.Items, heading);
        }

        string[] links = [.. Texts(topic).SelectMany(text => text.Spans).Select(span => span.Link).OfType<string>()];
        CollectionAssert.Contains(links, JournalChoiceGuide.SourceUrl);
        CollectionAssert.Contains(links, JournalChoiceGuide.LicenseUrl);
    }

    // What each "?" of 1.0.x explained (WorkflowHelpCatalog) is a tooltip now,
    // which the keyboard alone does not show; F1 there opens a topic that
    // names the same thing.
    [TestMethod]
    [DataRow("manuscript-page.md", "Version date", "Submission", "Decision", "Track revision round", "Set Current", "CURRENT VERSION", "CURRENT STATE", "Journal manuscript ID")]
    [DataRow("journals.md", "Requirement title", "Category", "Instructions / details", "Importance")]
    [DataRow("readiness.md", "Not Applicable", "Add New Template Requirements")]
    public void WhatTheOldQuestionMarksExplainedIsInTheGuide(string file, params string[] names)
    {
        string[] bold = [.. Texts(Guide.Shipped.Topic(file)!).SelectMany(text => text.Spans).Where(span => span.IsBold).Select(span => span.Text)];
        Assert.IsEmpty(names.Except(bold), file + " does not explain: " + string.Join(", ", names.Except(bold)));
    }

    // The blocks and the words in them, on a page that uses each once.
    // The guide's table of shortcuts is the window's key map (#420): the same
    // rows in the same order, each with its name on Windows and Linux and its
    // name on a Mac, and what it does.
    [TestMethod]
    public void TheShortcutsOfTheGuideAreTheKeyMap()
    {
        GuideTable table = Guide.Shipped.Topic("keyboard.md")!.Blocks.OfType<GuideTable>().Single();
        Assert.HasCount(13, table.Rows);
        CollectionAssert.AreEqual(
            ShellKeys.Table.Select(row => row.GuideName + " / " + row.MacName).ToArray(),
            table.Rows.Select(row => row[0].Text + " / " + row[1].Text).ToArray(),
            "The guide's shortcuts and the window's keys differ.");
        Assert.IsTrue(table.Rows.All(row => row[2].Text.Length > 0), "A shortcut does not say what it does.");
    }

    [TestMethod]
    public void TheReaderReadsEachKindOfBlock()
    {
        IReadOnlyList<GuideBlock> blocks = GuideParser.Parse("""
            <!-- for the writer -->
            ## One topic

            Some **bold** and `code` and a [link](other.md#part).
            The same paragraph.

            - first
              - under it
            - second

            1. one
            2. two

            | Name | What |
            | --- | --- |
            | A | B **b** |

            > A quote.

            ```
            line 1
            line 2
            ```

            ### Part & part
            ### Part & part
            """);

        string found = string.Join("\n", blocks.Select(block => block.GetType().Name + ": " + string.Join(" / ", block switch
        {
            GuideHeading heading => [heading.Level + " " + heading.Anchor + " " + heading.Text.Text],
            GuideList list => list.Items.Select(item => item.Mark + item.Depth + " " + item.Text.Text),
            GuideTable table => table.Rows.Select((_, row) => table.RowName(row)),
            _ => block.Texts.Select(text => string.Join("|", text.Spans.Select(span => (span.IsBold ? "*" : string.Empty) + (span.IsCode ? "`" : string.Empty) + span.Text + (span.Link is null ? string.Empty : ">" + span.Link)))),
        }))).ReplaceLineEndings("\n");
        Assert.AreEqual(
            """
            GuideHeading: 2 one-topic One topic
            GuideParagraph: Some |*bold| and |`code| and a |link>other.md#part|. The same paragraph.
            GuideList: •0 first / •1 under it / •0 second
            GuideList: 1.0 one / 2.0 two
            GuideTable: Name: A; What: B b
            GuideQuote: A quote.
            GuideCode: `line 1
            line 2
            GuideHeading: 3 part--part Part & part
            GuideHeading: 3 part--part-1 Part & part
            """.ReplaceLineEndings("\n"),
            found);
    }

    private static IEnumerable<GuideText> Texts(GuideTopic topic) => topic.Blocks.SelectMany(block => block.Texts);

    [GeneratedRegex(@"\]\(([^)]+)\)")]
    private static partial Regex IndexLink();

    [GeneratedRegex(@"\*\*|`|\]\(|<!--|-->|^\s*(#{1,6}\s|>\s|\|)|\\[*_`\[\]#]")]
    private static partial Regex LeftOver();
}
