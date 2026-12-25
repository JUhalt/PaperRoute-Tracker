using System.Text;

namespace PaperRoute.Desktop.Tests.Parity;

// The parity-map tests (harness design 2.3 and 5, "Parity"): the target
// catalog and the parity map are complete, their states match the code
// catalog, and every WinForms view whose place is not built yet is listed by
// the build issue that builds it. They prove the map complete and current,
// not right: the rows are judgement read from the target map's tables, each
// with where it was read.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ParityMapTests
{
    // The file beside the pictures (Pictures.Directory) that lists every view
    // not built yet, so the CI artifact carries the list.
    public const string UnbuiltListName = "parity-unbuilt.txt";

    // Inventory rows no target surface covers, each with its reason (critic N1).
    private static readonly IReadOnlyDictionary<int, string> s_rowsNoTargetSurfaceCovers = new Dictionary<int, string>
    {
        [96] = "System file pickers (20 call sites) stay the platform's own pickers (5d). PaperRoute draws none of them, so no factory can show one, and headless has no native dialogs.",
    };

    // The target surfaces not built yet, each with its build issue and why it
    // waits. The list only gets shorter: the pull request that builds one
    // takes its line out.
    private static readonly IReadOnlyDictionary<string, (string Issue, string Reason)> s_surfacesThatWait = new Dictionary<string, (string Issue, string Reason)>(StringComparer.Ordinal)
    {
        ["Stage/DecisionLetter"] = ("#422", AssistantPanel),
        ["Stage/SuggestStartingPoint"] = ("#422", AssistantPanel),
        ["Stage/CoverLetter"] = ("#422", AssistantPanel),
        ["Stage/AuthorInstructions"] = ("#422", AssistantPanel),
        ["Stage/BeforeSending"] = ("#422", AssistantPanel),
    };

    private const string AssistantPanel = "A panel of the AI assistant; the new interface has none of them yet.";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void EveryWinFormsViewHasADestinationOrANamedReason()
    {
        ParityMap map = ParityMap.Load();
        IReadOnlyList<string> findings = map.ViewsWithoutADestinationOrReason();
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));
        Assert.HasCount(ParityMap.CatalogParts.Values.Sum(), map.Views, "The map has one row per WinForms catalog key.");
    }

    [TestMethod]
    public void EveryDestinationIsATargetSurface()
    {
        IReadOnlyList<string> findings = ParityMap.Load().DestinationsThatAreNotSurfaces();
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));
    }

    [TestMethod]
    public void EveryTargetSurfaceIsBuiltOrPlanned()
    {
        IReadOnlyList<string> findings = ParityMap.Load().SurfacesNeitherBuiltNorPlanned();
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));

        // A build issue is one of the opened build issues, written "#NNN";
        // the plan's own numbering, once the issues are open, is not one.
        Assert.IsTrue(ParityMap.IsBuildIssue("#418") && ParityMap.IsBuildIssue("#439"), "The first and last build issues are build issues.");
        string[] notBuildIssues = ["plan 8.5", "#417", "#440", "#0420", "#", "420", "#420 "];
        Assert.IsEmpty(notBuildIssues.Where(ParityMap.IsBuildIssue), "Not build issues: " + string.Join(", ", notBuildIssues.Where(ParityMap.IsBuildIssue)));
    }

    // The state column cannot go stale: built means a factory in
    // TargetSurfaceCatalog, and a factory means built (critic S9).
    [TestMethod]
    public void EveryBuiltStateMatchesTheCodeCatalog()
    {
        ParityMap map = ParityMap.Load();
        string[] factories = [.. TargetSurfaceCatalog.Surfaces.Select(surface => surface.Key)];
        IReadOnlyList<string> findings = map.BuiltStatesThatDifferFrom(factories);
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));

        // The check sees a missing factory and a factory the data does not list.
        Assert.IsNotEmpty(map.BuiltStatesThatDifferFrom([]), "A built surface with no factory is reported.");
        Assert.IsNotEmpty(map.BuiltStatesThatDifferFrom([.. factories, "Board"]), "A factory whose key is not in the data is reported.");
    }

    // A row marked planned is outside every sweep, and nothing fails for it.
    // Fails when a planned surface is not named above, when a named one has
    // been built or is gone, or when its issue or its reason is wrong
    // (ShownViewsTests holds the other end, the views the app has).
    [TestMethod]
    public void EverySurfaceNotBuiltYetIsNamedWithItsReason()
    {
        ParityMap map = ParityMap.Load();
        IReadOnlyList<string> findings = map.PlannedSurfacesThatDifferFrom(s_surfacesThatWait);
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));
        TestContext.WriteLine($"{s_surfacesThatWait.Count} of {map.Surfaces.Count} target surfaces wait: {string.Join(", ", s_surfacesThatWait.Keys)}");

        // The check sees each kind of fault, on a small map made here.
        ParityMap probe = ParityMap.Parse(
            "key\tmap rows\tbuilt by\tstate\tread from\tnote\n"
            + "Page/Waits\t3\t#422\tplanned\there\n"
            + "Page/Built\t4\t#423\tbuilt\there\n",
            "part\tkey\tdestination\tmap row\tread from\treason\n");
        var right = new Dictionary<string, (string Issue, string Reason)> { ["Page/Waits"] = ("#422", "It waits.") };
        Assert.IsEmpty(probe.PlannedSurfacesThatDifferFrom(right));
        Assert.HasCount(1, probe.PlannedSurfacesThatDifferFrom(new Dictionary<string, (string Issue, string Reason)>()), "A planned surface that is not named is reported.");
        Assert.HasCount(1, probe.PlannedSurfacesThatDifferFrom(new Dictionary<string, (string Issue, string Reason)>(right) { ["Page/Built"] = ("#423", "It waits.") }), "A named surface that is built is reported.");
        Assert.HasCount(1, probe.PlannedSurfacesThatDifferFrom(new Dictionary<string, (string Issue, string Reason)>(right) { ["Page/Gone"] = ("#423", "It waits.") }), "A named surface that is gone is reported.");
        Assert.HasCount(1, probe.PlannedSurfacesThatDifferFrom(new Dictionary<string, (string Issue, string Reason)> { ["Page/Waits"] = ("#423", "It waits.") }), "Another issue is reported.");
        Assert.HasCount(1, probe.PlannedSurfacesThatDifferFrom(new Dictionary<string, (string Issue, string Reason)> { ["Page/Waits"] = ("#422", " ") }), "An empty reason is reported.");
    }

    // One row per closed interface issue: its last pull request adds the row
    // and quotes this test as its proof of "the Avalonia build's view catalog
    // matches the target map ... for the target-map rows it builds"
    // (Avalonia-Migration-Plan.md section 8). MSTest refuses a data-driven
    // test with no row, so issue 3 (#418), which builds no target surface,
    // holds the first. Each row checks that its issue is named as the data
    // names build issues and that no surface it builds is still planned, and
    // then, on a small map made here rather than the live data (which a later
    // issue changes), that the check reports a surface of that issue still
    // planned and leaves a built one out. An issue may hold a row while it is
    // still open: every target surface the data gives it is built.
    [TestMethod]
    [DataRow("#418")]
    // == The rail's collapse and Online button (#420, build 5, RAILLOOK): the main window's row ==
    [DataRow("#420")]
    [DataRow("#421")]
    [DataRow("#423")]
    [DataRow("#424")]
    [DataRow("#419")]
    [DataRow("#425")]
    [DataRow("#426")]
    [DataRow("#427")]
    [DataRow("#428")]
    [DataRow("#429")]
    [DataRow("#430")]
    [DataRow("#431")]
    [DataRow("#432")]
    [DataRow("#433")]
    [DataRow("#434")]
    [DataRow("#435")]
    public void TheSurfacesThisIssueBuildsAreBuilt(string issue)
    {
        Assert.IsTrue(ParityMap.IsBuildIssue(issue), $"\"{issue}\" is not a build issue as {ParityMap.SurfacesFile} names them.");
        IReadOnlyList<string> findings = ParityMap.Load().SurfacesStillPlannedFor(issue);
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));

        ParityMap probe = ParityMap.Parse(
            "key\tmap rows\tbuilt by\tstate\tread from\tnote\n"
            + $"Page/StillPlanned\t3\t{issue}\tplanned\there\n"
            + $"Page/AlreadyBuilt\t4\t{issue}\tbuilt\there\n",
            "part\tkey\tdestination\tmap row\tread from\treason\n"
            + "dialog\tStillPlanned\tPage/StillPlanned\t3\there\n"
            + "dialog\tAlreadyBuilt\tPage/AlreadyBuilt\t4\there\n");
        IReadOnlyList<string> planned = probe.SurfacesStillPlannedFor(issue);
        Assert.HasCount(1, planned, "Only the surface still planned is reported: " + string.Join(" | ", planned));
        Assert.Contains("Page/StillPlanned", planned[0]);
    }

    [TestMethod]
    public void EveryTargetSurfaceIsReachedOrSaysWhyNot()
    {
        IReadOnlyList<string> findings = ParityMap.Load().UnreachedSurfacesWithoutANote();
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));
    }

    [TestMethod]
    public void EveryInventoryRowIsCoveredOrNamed()
    {
        ParityMap map = ParityMap.Load();
        IReadOnlyList<string> findings = map.InventoryRowsNotCovered(s_rowsNoTargetSurfaceCovers);
        Assert.IsEmpty(findings, Environment.NewLine + string.Join(Environment.NewLine, findings));

        // The check sees an uncovered row that is not named, and a named row the data covers.
        Assert.IsNotEmpty(map.InventoryRowsNotCovered(new Dictionary<int, string>()), "Row 96, not named, is reported.");
        Assert.IsNotEmpty(map.InventoryRowsNotCovered(new Dictionary<int, string>(s_rowsNoTargetSurfaceCovers) { [3] = "the Board" }), "A named row the data covers is reported as stale.");
    }

    // "List every unmapped WinForms view", the reading that does not fail
    // yet: every view whose destination is not built is listed, grouped by
    // the build issue that builds it, in the test log and in
    // parity-unbuilt.txt beside the pictures. Issue 21 adds the line that
    // turns a non-empty list into a failure.
    [TestMethod]
    public void TheParityMapListsEveryWinFormsViewNotYetBuilt()
    {
        ParityMap map = ParityMap.Load();
        IReadOnlyList<UnbuiltView> unbuilt = map.UnbuiltViews();
        IReadOnlyList<ParityRow> built = map.BuiltViews();
        int removed = map.Views.Count(view => view.Destination == ParityMap.Removed);
        int catalog = ParityMap.CatalogParts.Values.Sum();

        Assert.AreEqual(catalog, unbuilt.Count + built.Count + removed, $"Listed ({unbuilt.Count}), built ({built.Count}) and removed ({removed}) are the catalog's {catalog} views.");
        string[] withoutIssue = [.. unbuilt.Where(view => !ParityMap.IsBuildIssue(view.BuiltBy)).Select(view => $"{view.Part} \"{view.Key}\"")];
        Assert.IsEmpty(withoutIssue, "Listed views without a build issue: " + string.Join(", ", withoutIssue));

        var text = new StringBuilder();
        text.AppendLine("# WinForms views whose place in the Avalonia interface is not built yet, by the build issue that builds it.");
        text.AppendLine($"# From parity-map.tsv and target-surfaces.tsv: {unbuilt.Count} not built, {built.Count} built, {removed} removed; {catalog} in all.");
        foreach (IGrouping<string, UnbuiltView> issue in unbuilt.GroupBy(view => view.BuiltBy).OrderBy(group => ParityMap.BuildIssueOrder(group.Key)))
        {
            text.AppendLine();
            text.AppendLine($"{issue.Key} ({issue.Count()})");
            foreach (UnbuiltView view in issue)
            {
                text.AppendLine($"  {view.Part}\t{view.Key}\t-> {view.Destination}");
            }
        }

        string folder = Pictures.Directory();
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, UnbuiltListName);
        File.WriteAllText(path, text.ToString());
        TestContext.WriteLine(text.ToString());
        TestContext.WriteLine($"Written to {path}");
    }

    [TestMethod]
    public void AMalformedOrMissingRowIsReported()
    {
        string surfaces = File.ReadAllText(Path.Combine(ParityMap.Folder, ParityMap.SurfacesFile));
        string map = File.ReadAllText(Path.Combine(ParityMap.Folder, ParityMap.MapFile));

        // A malformed line fails the reader with its file and line number.
        string[] mapLines = map.ReplaceLineEndings("\n").Split('\n');
        int form1 = Array.FindIndex(mapLines, line => line.StartsWith("dialog\tForm1\t", StringComparison.Ordinal));
        Assert.IsGreaterThanOrEqualTo(0, form1, "The map has a row for Form1.");

        string[] shortLine = [.. mapLines];
        shortLine[form1] = "dialog\tForm1\tPage/Board";
        FormatException malformed = Assert.ThrowsExactly<FormatException>(() => ParityMap.Parse(surfaces, string.Join("\n", shortLine)));
        Assert.Contains($"{ParityMap.MapFile}:{form1 + 1}: 3 cells", malformed.Message);

        string[] emptyCell = [.. mapLines];
        emptyCell[form1] = "dialog\tForm1\t\t3\tsomewhere";
        FormatException empty = Assert.ThrowsExactly<FormatException>(() => ParityMap.Parse(surfaces, string.Join("\n", emptyCell)));
        Assert.Contains($"{ParityMap.MapFile}:{form1 + 1}: the cell \"destination\" is empty", empty.Message);

        string[] padded = [.. mapLines];
        padded[form1] += " ";
        FormatException space = Assert.ThrowsExactly<FormatException>(() => ParityMap.Parse(surfaces, string.Join("\n", padded)));
        Assert.Contains($"{ParityMap.MapFile}:{form1 + 1}: the cell \"read from\" starts or ends with a space", space.Message);

        List<string> twiceInMap = [.. mapLines];
        twiceInMap.Insert(form1 + 1, mapLines[form1]);
        FormatException twiceView = Assert.ThrowsExactly<FormatException>(() => ParityMap.Parse(surfaces, string.Join("\n", twiceInMap)));
        Assert.Contains($"{ParityMap.MapFile}:{form1 + 2}: the key \"Form1\" is already on line {form1 + 1}", twiceView.Message);

        string[] surfaceLines = surfaces.ReplaceLineEndings("\n").Split('\n');
        int board = Array.FindIndex(surfaceLines, line => line.StartsWith("Page/Board\t3,12\t", StringComparison.Ordinal));
        Assert.IsGreaterThanOrEqualTo(0, board, "The catalog has a row for Page/Board with rows 3 and 12.");
        string[] badRowLines = [.. surfaceLines];
        badRowLines[board] = surfaceLines[board].Replace("\t3,12\t", "\t3,98\t", StringComparison.Ordinal);
        FormatException badRows = Assert.ThrowsExactly<FormatException>(() => ParityMap.Parse(string.Join("\n", badRowLines), map));
        Assert.Contains($"{ParityMap.SurfacesFile}:{board + 1}: the cell \"map rows\" is \"3,98\"", badRows.Message);

        List<string> twiceInSurfaces = [.. surfaceLines];
        twiceInSurfaces.Insert(board + 1, surfaceLines[board]);
        FormatException twiceSurface = Assert.ThrowsExactly<FormatException>(() => ParityMap.Parse(string.Join("\n", twiceInSurfaces), map));
        Assert.Contains($"{ParityMap.SurfacesFile}:{board + 2}: the key \"Page/Board\" is already on line {board + 1}", twiceSurface.Message);

        // A header with a column renamed.
        string[] renamed = [.. surfaceLines];
        int header = Array.FindIndex(renamed, line => !line.StartsWith('#'));
        Assert.StartsWith("key\tmap rows\tbuilt by\t", renamed[header], "The catalog's first line that is not a comment is its header.");
        renamed[header] = renamed[header].Replace("\tbuilt by\t", "\tissue\t", StringComparison.Ordinal);
        FormatException badHeader = Assert.ThrowsExactly<FormatException>(() => ParityMap.Parse(string.Join("\n", renamed), map));
        Assert.Contains($"{ParityMap.SurfacesFile}:{header + 1}: the header is not", badHeader.Message);

        // A missing row: a part one short of the catalog.
        string[] missing = [.. mapLines.Where((_, index) => index != form1)];
        Assert.Contains("62 dialog rows; the WinForms catalog has 63", string.Join("\n", ParityMap.Parse(surfaces, string.Join("\n", missing)).ViewsWithoutADestinationOrReason()));

        // A removed view with no reason, and a destination that is no surface.
        string[] noReason = [.. mapLines];
        noReason[form1] = "dialog\tForm1\tremoved\t3\tsomewhere";
        Assert.Contains("dialog \"Form1\" is removed with no reason", string.Join("\n", ParityMap.Parse(surfaces, string.Join("\n", noReason)).ViewsWithoutADestinationOrReason()));

        string[] unknown = [.. mapLines];
        unknown[form1] = "dialog\tForm1\tPage/Nowhere\t3\tsomewhere";
        Assert.Contains("goes to \"Page/Nowhere\"", string.Join("\n", ParityMap.Parse(surfaces, string.Join("\n", unknown)).DestinationsThatAreNotSurfaces()));
    }
}
