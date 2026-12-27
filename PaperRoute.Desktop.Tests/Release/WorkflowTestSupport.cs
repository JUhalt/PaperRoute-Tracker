using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Release;

// One step of a workflow's job as the release checks read it: its name and
// its lines without the comment lines, each without its line end.
internal sealed record WorkflowStep(string Name, IReadOnlyList<string> Lines)
{
    // The value of one of the step's own keys ("if", "timeout-minutes"), or
    // null when the step does not have it.
    public string? Value(string key) =>
        Lines.FirstOrDefault(line => line.StartsWith("        " + key + ": ", StringComparison.Ordinal))?[(key.Length + 10)..].TrimEnd();

    public int Minutes => int.TryParse(Value("timeout-minutes"), NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) ? minutes : 0;

    // The run block's lines, without its ten spaces of indent; empty when the
    // step runs a command on its "run:" line or none.
    public IReadOnlyList<string> Script
    {
        get
        {
            int run = Lines.ToList().FindIndex(line => line.TrimEnd() == "        run: |");
            return run < 0 ? [] : [.. Lines.Skip(run + 1).TakeWhile(line => line.Length == 0 || line.StartsWith("          ", StringComparison.Ordinal)).Select(line => line.Length == 0 ? line : line[10..])];
        }
    }

    // The step's text, for a search across its lines.
    public string Text => string.Join('\n', Lines);
}

// A workflow file as text (ReleaseMatrix.ReadRepositoryFile gives it plain
// line endings). GitHub runs a workflow; a test here can only read it.
internal static class WorkflowText
{
    // A job's text, from the line after "  <id>:" to the next job; empty when
    // the workflow has no such job.
    public static string Job(string workflow, string id)
    {
        Match match = Regex.Match(workflow, $@"^  {Regex.Escape(id)}:\n(.*?)(?=^  [a-z][a-z-]*:\n|\z)", RegexOptions.Multiline | RegexOptions.Singleline);
        return match.Success ? match.Groups[1].Value : string.Empty;
    }

    public static List<WorkflowStep> Steps(string job) =>
        [.. Regex.Matches(job, @"^      - name: (?<name>[^\n]+)\n(?<body>.*?)(?=^      - name: |\z)", RegexOptions.Multiline | RegexOptions.Singleline)
            .Select(match => new WorkflowStep(
                match.Groups["name"].Value.TrimEnd(),
                [.. match.Groups["body"].Value.TrimEnd('\n').Split('\n').Where(line => !line.TrimStart().StartsWith('#'))]))];

    // The job's own limit, or 0 when it states none.
    public static int JobMinutes(string job)
    {
        Match match = Regex.Match(job, @"^    timeout-minutes: (\d+)$", RegexOptions.Multiline);
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
    }
}

// Runs a PowerShell 7 script that calls the repository's own release scripts
// with stand-ins for the programs they start. The variables of a CI job are
// taken out first, so its values never reach the script, and its summary is
// never written to.
internal static class PwshDriver
{
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(4);

    // A folder of the test's own, made as TestRoot's rule wants one.
    public static string MakeRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        return root;
    }

    public static void DeleteRoot(string root)
    {
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file still held open; the temporary folder is cleared in time.
        }
    }

    // The script's output, or a failure that shows it when it did not end
    // with exit code 0 or wrote errors.
    public static string Run(string root, string script, IReadOnlyDictionary<string, string>? environment = null)
    {
        string file = Path.Combine(root, "driver.ps1");
        File.WriteAllText(file, script, new UTF8Encoding(false));
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = root };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", file })
        {
            start.ArgumentList.Add(argument);
        }

        foreach (string name in start.Environment.Keys.Where(name => name.StartsWith("GITHUB_", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(name);
        }

        foreach ((string name, string value) in environment ?? new Dictionary<string, string>())
        {
            start.Environment[name] = value;
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new AssertFailedException("pwsh could not be started.");
        }
        catch (Win32Exception ex)
        {
            throw new AssertFailedException($"PowerShell 7 (pwsh) is not on PATH, and the release scripts' tests need it: {ex.Message}");
        }

        using (process)
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(s_limit))
            {
                process.Kill(entireProcessTree: true);
                throw new AssertFailedException($"pwsh did not end within {s_limit.TotalMinutes} minutes.");
            }

            string text = output.GetAwaiter().GetResult().Replace("\r\n", "\n", StringComparison.Ordinal);
            string errors = error.GetAwaiter().GetResult();
            Assert.AreEqual(0, process.ExitCode, $"The driver failed:\n{text}\n{errors}");
            Assert.AreEqual("", errors.Trim(), $"The driver wrote errors:\n{errors}\nafter:\n{text}");
            return text;
        }
    }

    // The driver's result lines "CASE <name> | <outcome>", by name.
    public static Dictionary<string, string> Cases(string output) =>
        output.Split('\n')
            .Where(line => line.StartsWith("CASE ", StringComparison.Ordinal))
            .Select(line => line[5..].Split(" | ", 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);

    // The text as a PowerShell literal.
    public static string Quote(string text) => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";
}
