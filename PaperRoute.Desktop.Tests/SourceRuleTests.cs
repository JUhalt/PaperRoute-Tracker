using System.Text.RegularExpressions;
using PaperRoute.Desktop.Tests.Keys;

namespace PaperRoute.Desktop.Tests;

// Rules of the interface's own source, read as text (KeyNameScan's files: the
// C# of both projects and the app's markup). The core's half is swept the
// same way in PaperRoute.Core.Tests: ExternalLinkSafetyTests,
// OnlineServicesTests, CountWordingTests, DeleteQuestionTests, ErrorReportTests
// and StorageFileSharingTests. Each rule is shown to report a source that
// breaks it.
[TestClass]
public sealed partial class SourceRuleTests
{
    // Print what a check found, for a build's log: no window shows it.
    private static readonly string[] s_checkOutput =
    [
        "PaperRoute.ViewModels/Platform/PlatformCheck.cs",
        "PaperRoute.ViewModels/Session/BoardSelfCheck.cs",
        "PaperRoute.ViewModels/Session/TrialStartup.cs",
    ];

    // A file, a folder or an address opened through the system's shell can
    // start a program. The interface opens them through Avalonia's launcher
    // or the core's ILauncher, whose Windows one asks before a program.
    [TestMethod]
    public void NothingIsStartedThroughTheShell()
    {
        Holds(ShellProblems, "The interface starts something through the system's shell",
            "var start = new ProcessStartInfo(path) { UseShellExecute = true };",
            "var start = new ProcessStartInfo(path) { UseShellExecute=anything };",
            "Process.Start(path);");
    }

    private static IEnumerable<string> ShellProblems(string path, string code)
    {
        // Unset is false in .NET; what is set must say false.
        int set = ShellExecute().Count(code);
        int off = ShellExecuteOff().Count(code);
        if (set != off)
        {
            yield return $"{path} sets UseShellExecute to something other than false";
        }

        if (StartOfAPath().IsMatch(code))
        {
            yield return $"{path} starts a process from a bare name";
        }
    }

    // Every request goes through the Online services gate: the interface
    // makes no client, handler or connection of its own, and the updater's
    // downloads use the gate's client.
    [TestMethod]
    public void EveryRequestOfTheInterfaceGoesThroughTheGate()
    {
        Holds(RequestProblems, "The interface reaches the network outside the Online services gate",
            "using var client = new HttpClient();",
            "using HttpClient client = new();",
            "var handler = new SocketsHttpHandler();",
            "var client = new TcpClient();",
            "var source = new GithubSource(address, null, false);",
            "var source = new GithubSource(address, null, false, new HttpClientFileDownloader());",
            "var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);");

        // The gate is where the updater's downloader gets its client.
        string updates = Sources().Single(file => file.Path == "PaperRoute.Desktop/Updates/GitHubSourceUpdates.cs").Code;
        StringAssert.Contains(updates, "HttpClient client = UpdateRequests.CreateClient(", "The updater's client is not the gate's.");
        StringAssert.Contains(updates, "new GatedDownloader())", "The update source does not use the gated downloader.");
        string requests = Sources().Single(file => file.Path == "PaperRoute.ViewModels/Updates/UpdateRequests.cs").Code;
        StringAssert.Contains(requests, "OnlineAccess.CreateClient(ServiceId,", "The updater's client is not made by the gate.");
    }

    private static IEnumerable<string> RequestProblems(string path, string code)
    {
        foreach (Match match in OwnConnection().Matches(code))
        {
            yield return $"{path} uses {match.Value.Trim()}";
        }

        // A socket only for the single instance's own file on this computer.
        int sockets = AnySocket().Count(code);
        if (sockets != UnixSocket().Count(code))
        {
            yield return $"{path} opens a socket that is not a Unix one";
        }

        foreach (Match match in UpdateSource().Matches(code).Where(match => !match.Value.EndsWith("new GatedDownloader())", StringComparison.Ordinal)))
        {
            yield return $"{path} downloads updates outside the gate: {match.Value}";
        }
    }

    // Counts in plain words (#245): "3 cards", never "3 card(s)".
    [TestMethod]
    public void NoTextSaysCardsInBrackets()
    {
        Holds((path, code) => s_checkOutput.Contains(path, StringComparer.Ordinal)
                ? []
                : Words(path, code).Where(word => word.Text.Contains("(s)", StringComparison.Ordinal)).Select(word => $"{path}:{word.Line}: \"{word.Text}\""),
            "A text a person sees counts with \"(s)\"",
            "string text = $\"{count} manuscript(s)\";");

        foreach (string path in s_checkOutput)
        {
            Assert.IsTrue(Sources().Any(file => file.Path == path && file.Code.Contains("(s)", StringComparison.Ordinal)),
                $"{path} no longer writes \"(s)\": take it off the list.");
        }
    }

    // PaperRoute moves a stored file to the removed folder (#223), so no text
    // says it is deleted for good.
    [TestMethod]
    public void NoTextSaysAFileIsDeletedForGood()
    {
        Holds((path, code) => Words(path, code)
                .Where(word => word.Text.Contains("physical deletion", StringComparison.OrdinalIgnoreCase)
                    || word.Text.Contains("staged for deletion", StringComparison.OrdinalIgnoreCase))
                .Select(word => $"{path}:{word.Line}: \"{word.Text}\""),
            "A text says a stored file is deleted, which PaperRoute moves to the removed folder",
            "string text = \"The file is staged for deletion.\";");
    }

    // An error report names the version that wrote it: the service has none
    // of its own, so whoever makes it passes the app's version text.
    [TestMethod]
    public void EveryErrorReportIsGivenTheAppsVersion()
    {
        Holds((path, code) => ReportService().Matches(code)
                .Where(match => match.Groups[1].Value != "VersionText")
                .Select(match => $"{path}: {match.Value}"),
            "An error report is written without the app's version",
            "var reports = new ErrorReportService(() => \"unknown\");");

        Assert.IsGreaterThanOrEqualTo(2, Sources().Sum(file => ReportService().Count(file.Code)), "The scan finds no error reports: it is broken.");
    }

    // A file the person chose that another program holds open is named, with
    // what to do (StorageFile's words), after every write to such a file.
    [TestMethod]
    public void EveryExportThatFailsSaysWhy()
    {
        Holds(ExportProblems, "An export that fails does not say which program holds the file",
            "ExportFile.WriteText(path, text);\n} catch (IOException ex) { Notice(ex.Message); }",
            "ExportFile.WriteText(path, text);\nExportFile.Write(path, write);\nNotice(WriteFailureText(path, ex));");

        Assert.IsGreaterThanOrEqualTo(8, Sources().Sum(file => ExportWrite().Count(file.Code)), "The scan finds no exports: it is broken.");
    }

    // Each write to the chosen path, up to the next, has its failure's words.
    private static IEnumerable<string> ExportProblems(string path, string code)
    {
        Match[] writes = ExportWrite().Matches(code).ToArray();
        for (int i = 0; i < writes.Length; i++)
        {
            int end = i + 1 < writes.Length ? writes[i + 1].Index : code.Length;
            if (!code[writes[i].Index..end].Contains("WriteFailureText(path, ex)", StringComparison.Ordinal))
            {
                yield return $"{path}: {writes[i].Value}";
            }
        }
    }

    // The rule holds for every source, and each faulty line is reported.
    private static void Holds(Func<string, string, IEnumerable<string>> rule, string message, params string[] faults)
    {
        string[] problems = [.. Sources().SelectMany(file => rule(file.Path, file.Code))];
        Assert.IsEmpty(problems, message + ":" + Environment.NewLine + string.Join(Environment.NewLine, problems));
        foreach (string fault in faults)
        {
            Assert.IsNotEmpty(rule("PaperRoute.Desktop/Made/Up.cs", fault), $"The rule does not report: {fault}");
        }
    }

    // Each source with its comment lines left out, line ends as one.
    private static IReadOnlyList<(string Path, string Code)> Sources()
    {
        (string Path, string Code)[] files = [.. KeyNameScan.InterfaceFiles()
            .Select(file => (file.Path, CommentLine().Replace(file.Text.Replace("\r\n", "\n", StringComparison.Ordinal), string.Empty)))];
        Assert.IsGreaterThan(200, files.Length, "Too few sources were read.");
        return files;
    }

    private static IEnumerable<(int Line, string Text)> Words(string path, string code) =>
        path.EndsWith(".axaml", StringComparison.Ordinal) ? KeyNameScan.MarkupTexts(code) : KeyNameScan.CodeStrings(code);

    // A line that is only a comment keeps its line, so the numbers stay true.
    [GeneratedRegex(@"(?m)^[ \t]*//.*$")]
    private static partial Regex CommentLine();

    [GeneratedRegex(@"\bUseShellExecute\s*=")]
    private static partial Regex ShellExecute();

    [GeneratedRegex(@"\bUseShellExecute\s*=\s*false\b")]
    private static partial Regex ShellExecuteOff();

    // Process.Start takes the start information, which says UseShellExecute.
    [GeneratedRegex(@"\bProcess\.Start\((?!start\))")]
    private static partial Regex StartOfAPath();

    [GeneratedRegex(@"\bnew (HttpClient|HttpClientHandler|SocketsHttpHandler|WebClient|TcpClient|TcpListener|UdpClient|ClientWebSocket)\b|\bHttpClient \w+ = new\b|\b(WebRequest|HttpWebRequest)\b|\bnew HttpClientFileDownloader\b")]
    private static partial Regex OwnConnection();

    [GeneratedRegex(@"\bnew Socket\(")]
    private static partial Regex AnySocket();

    [GeneratedRegex(@"\bnew Socket\(AddressFamily\.Unix,")]
    private static partial Regex UnixSocket();

    // Velopack's own GitHub source, made by name or as the return of a method.
    [GeneratedRegex(@"(?<=\bGithubSource (?:\w+\([^)]*\) =>|\w+ =)\s*)new\([^;]*\)|\bnew GithubSource\([^;]*\)")]
    private static partial Regex UpdateSource();

    [GeneratedRegex(@"\bnew ErrorReportService\(([^;]*)\)")]
    private static partial Regex ReportService();

    [GeneratedRegex(@"\bExportFile\.Write(?:Text)?\(path,|\bFile\.WriteAllText(?:Async)?\(path, (?!ToJson)")]
    private static partial Regex ExportWrite();
}
