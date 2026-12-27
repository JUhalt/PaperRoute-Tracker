namespace PaperRoute.Desktop.Tests.Parity;

// The words of the 1.0.x app's windows as data (old-app-words.tsv). The tests
// that hold a text of this interface to the old one's, word for word, read
// them here: the old app's source left this code for release/v1.0.x, and what
// its windows say no longer changes. A file is asked for by the name of the
// old source file, and one that the data does not hold is a failure, so a
// test can never compare with nothing.
// Limits of headless: HeadlessLimits.md
internal static class OldAppWords
{
    public const string WordsFile = "old-app-words.tsv";

    private const string Header = "file\tword";

    private static readonly Lazy<ILookup<string, string>> s_words = new(() =>
        Parse(File.ReadAllText(Path.Combine(ParityMap.Folder, WordsFile))));

    public static string[] Of(params string[] files) => Of(s_words.Value, files);

    internal static string[] Of(ILookup<string, string> words, params string[] files)
    {
        foreach (string file in files)
        {
            Assert.IsTrue(words.Contains(file), $"{WordsFile} holds no word of {file}.");
        }

        return [.. files.SelectMany(file => words[file])];
    }

    internal static ILookup<string, string> Parse(string text)
    {
        string[] lines = [.. text.ReplaceLineEndings("\n").Split('\n').Where(line => line.Length > 0 && !line.StartsWith('#'))];
        Assert.IsNotEmpty(lines, $"{WordsFile} is empty.");
        Assert.AreEqual(Header, lines[0], $"The header of {WordsFile}.");
        return lines.Skip(1)
            .Select(line => line.Split('\t'))
            .ToLookup(
                cells => cells.Length == 2 && cells[0].Length > 0 && cells[1].Length > 0
                    ? cells[0]
                    : throw new FormatException($"{WordsFile}: \"{string.Join('\t', cells)}\" is not a file and a word."),
                cells => cells[1],
                StringComparer.Ordinal);
    }
}
