namespace PaperRoute.Desktop.Tests.Parity;

// The lock on the parity map's keys: the old app's 85 views, fixed in
// old-app-views.tsv, each have one row in parity-map.tsv, so none can lose
// its place in the new interface unseen. Until that app left this code its
// own tests held the map to its live list of views (ParityMapKeyTests on
// release/v1.0.x).
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class OldAppViewsTests
{
    private const string ViewsFile = "old-app-views.tsv";

    [TestMethod]
    public void TheParityMapNamesEveryViewOfTheOldAppOnce()
    {
        string[] views = Views();
        string[] mapped = [.. ParityMap.Load().Views.Select(view => view.Part + "\t" + view.Key)];

        Assert.HasCount(ParityMap.CatalogParts.Values.Sum(), views, $"The views in {ViewsFile}.");
        foreach ((string part, int expected) in ParityMap.CatalogParts)
        {
            Assert.HasCount(expected, views.Where(view => view.StartsWith(part + "\t", StringComparison.Ordinal)).ToArray(), $"The {part} rows in {ViewsFile}.");
        }

        IReadOnlyList<string> findings = Differences(views, mapped);
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));

        // The check sees a view with no row, a row for no view, and a row twice.
        Assert.HasCount(1, Differences(views, mapped[1..]), "A view without a row is reported.");
        Assert.HasCount(1, Differences(views[1..], mapped), "A row for a view the old app did not have is reported.");
        Assert.HasCount(1, Differences(views, [.. mapped, mapped[0]]), "A second row for one view is reported.");
    }

    [TestMethod]
    public void TheOldAppsWordsAreReadByFile()
    {
        ILookup<string, string> words = OldAppWords.Parse("# a comment\nfile\tword\nA.vb\tKeep Working\nA.vb\tClose \nB.vb\tOpen\n");

        CollectionAssert.AreEqual(new[] { "Keep Working", "Close " }, OldAppWords.Of(words, "A.vb"));
        CollectionAssert.AreEqual(new[] { "Open", "Keep Working", "Close " }, OldAppWords.Of(words, "B.vb", "A.vb"));
        Assert.ThrowsExactly<AssertFailedException>(() => OldAppWords.Of(words, "A.vb", "C.vb"));
        Assert.ThrowsExactly<FormatException>(() => OldAppWords.Parse("file\tword\nA.vb\n"));
        Assert.IsNotEmpty(OldAppWords.Of("StartupFailureForm.vb"));
    }

    private static string[] Views() =>
        [.. File.ReadAllText(Path.Combine(ParityMap.Folder, ViewsFile)).ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Skip(1)];

    private static List<string> Differences(string[] views, string[] mapped) =>
    [
        .. views.Except(mapped, StringComparer.Ordinal).Select(view => $"no row for {view.Replace('\t', ' ')}"),
        .. mapped.Except(views, StringComparer.Ordinal).Select(view => $"a row for {view.Replace('\t', ' ')}, which the old app did not have"),
        .. mapped.GroupBy(view => view, StringComparer.Ordinal).Where(rows => rows.Count() > 1).Select(rows => $"{rows.Count()} rows for {rows.Key.Replace('\t', ' ')}"),
    ];
}
