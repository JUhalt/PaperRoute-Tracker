using System.Text;
using System.Text.RegularExpressions;

namespace PaperRoute.Desktop.Tests.Keys;

// The scan behind NoViewOrViewModelWritesAKeyName (macOS design MC4a, 5.1):
// the names of shortcuts come from one table (PaperRoute.ViewModels.Keys,
// ShortcutNames), so no view or view model writes "Ctrl+", "Alt+",
// "Command-", "Option-" or "Control-" itself. It reads the two interface
// projects' sources as the test output holds them (Source, Axaml,
// ViewModelSources): in C#, the text of every string literal (regular,
// verbatim, interpolated, with the strings inside its holes, and raw),
// never a comment or a character literal; in .axaml, every attribute value
// and every text between tags, never a comment. Each finding names the file
// by its repository path, the line and the literal.
internal static partial class KeyNameScan
{
    public static readonly string[] KeyWords = ["Ctrl+", "Alt+", "Command-", "Option-", "Control-"];

    // The files that write key names, and why. Nothing else is exempt, and
    // an exempt file must still write one, so an exemption cannot outlive
    // its reason.
    public static readonly IReadOnlyDictionary<string, string> ExemptFiles = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["PaperRoute.ViewModels/Keys/ShortcutNames.cs"] = "the table itself",
        ["PaperRoute.Desktop/Shell/ShellKeys.cs"] = "the window's key map, whose rows carry the User Guide's names (MC4b gives them the Mac's)",
    };

    // Every .cs file of both projects and every .axaml file of the app, by
    // repository path, with its text.
    public static IReadOnlyList<(string Path, string Text)> InterfaceFiles()
    {
        var files = new List<(string Path, string Text)>();
        foreach ((string folder, string pattern, string project) in new[]
        {
            ("Source", "*.cs", "PaperRoute.Desktop/"),
            ("Axaml", "*.axaml", "PaperRoute.Desktop/"),
            ("ViewModelSources", "*.cs", "PaperRoute.ViewModels/"),
        })
        {
            string root = Path.Combine(AppContext.BaseDirectory, folder);
            Assert.IsTrue(Directory.Exists(root), $"{root} was not copied to the test output.");
            foreach (string file in Directory.GetFiles(root, pattern, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                files.Add((project + Path.GetRelativePath(root, file).Replace('\\', '/'), File.ReadAllText(file)));
            }
        }

        return files;
    }

    // Each literal that writes a key name, as "path:line: "literal"", and the
    // number of such literals in each exempt file.
    public static (List<string> Findings, Dictionary<string, int> Exempt) Scan(IEnumerable<(string Path, string Text)> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var findings = new List<string>();
        var exempt = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((string path, string text) in files)
        {
            string normal = text.Replace("\r\n", "\n", StringComparison.Ordinal);
            List<(int Line, string Text)> literals = path.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase) ? MarkupTexts(normal) : CodeStrings(normal);
            List<string> named = [.. literals
                .Where(literal => KeyWords.Any(word => literal.Text.Contains(word, StringComparison.Ordinal)))
                .Select(literal => $"{path}:{literal.Line}: \"{literal.Text}\"")];
            if (ExemptFiles.ContainsKey(path))
            {
                exempt[path] = named.Count;
            }
            else
            {
                findings.AddRange(named);
            }
        }

        return (findings, exempt);
    }

    // The string literals of C# source, each with the line it starts on.
    public static List<(int Line, string Text)> CodeStrings(string source)
    {
        var found = new List<(int Line, string Text)>();
        int at = 0;
        Code(source, ref at, found, inHole: false);
        return found;
    }

    // Attribute values and the text between tags, comments left out.
    public static List<(int Line, string Text)> MarkupTexts(string markup)
    {
        string blank = XmlComment().Replace(markup, match => new string('\n', match.Value.Count(c => c == '\n')));
        var found = new List<(int Line, string Text)>();
        foreach (Match match in MarkupText().Matches(blank))
        {
            Group value = match.Groups["attribute"].Success ? match.Groups["attribute"] : match.Groups["text"];
            if (value.Value.Trim().Length > 0)
            {
                found.Add((LineOf(blank, value.Index), value.Value.Trim()));
            }
        }

        return found;
    }

    // Reads code from at until the end, or, in an interpolation hole, until
    // the brace that closes it (consumed).
    private static void Code(string s, ref int at, List<(int Line, string Text)> found, bool inHole)
    {
        int depth = 0;
        while (at < s.Length)
        {
            char c = s[at];
            if (c == '/' && Next(s, at) == '/')
            {
                int end = s.IndexOf('\n', at);
                at = end < 0 ? s.Length : end;
                continue;
            }

            if (c == '/' && Next(s, at) == '*')
            {
                int end = s.IndexOf("*/", at + 2, StringComparison.Ordinal);
                at = end < 0 ? s.Length : end + 2;
                continue;
            }

            if (c == '\'')
            {
                at++;
                while (at < s.Length && s[at] != '\'' && s[at] != '\n')
                {
                    at += s[at] == '\\' ? 2 : 1;
                }

                at++;
                continue;
            }

            if (c == '"' || ((c == '$' || c == '@') && StringStartsAt(s, at)))
            {
                StringLiteral(s, ref at, found);
                continue;
            }

            if (inHole && c == '{')
            {
                depth++;
            }
            else if (inHole && c == '}')
            {
                if (depth == 0)
                {
                    at++;
                    return;
                }

                depth--;
            }

            at++;
        }
    }

    // A run of '$' and '@' that a quote follows starts a string; '@' alone
    // before a name is a verbatim identifier.
    private static bool StringStartsAt(string s, int at)
    {
        while (at < s.Length && (s[at] == '$' || s[at] == '@'))
        {
            at++;
        }

        return at < s.Length && s[at] == '"';
    }

    private static void StringLiteral(string s, ref int at, List<(int Line, string Text)> found)
    {
        int line = LineOf(s, at);
        int dollars = 0;
        bool verbatim = false;
        while (s[at] is '$' or '@')
        {
            if (s[at] == '$')
            {
                dollars++;
            }
            else
            {
                verbatim = true;
            }

            at++;
        }

        int quotes = 0;
        while (at < s.Length && s[at] == '"')
        {
            quotes++;
            at++;
        }

        var text = new StringBuilder();
        if (quotes == 2)
        {
            // "", an empty string.
        }
        else if (quotes >= 3)
        {
            string close = new('"', quotes);
            while (at < s.Length && !s.AsSpan(at).StartsWith(close, StringComparison.Ordinal))
            {
                int braces = 0;
                while (dollars > 0 && at + braces < s.Length && s[at + braces] == '{')
                {
                    braces++;
                }

                if (dollars > 0 && braces >= dollars)
                {
                    at += braces;
                    Code(s, ref at, found, inHole: true);
                    at += dollars - 1;
                    continue;
                }

                text.Append(s[at]);
                at++;
            }

            at += quotes;
        }
        else
        {
            while (at < s.Length)
            {
                char c = s[at];
                if (verbatim && c == '"')
                {
                    if (Next(s, at) == '"')
                    {
                        text.Append('"');
                        at += 2;
                        continue;
                    }

                    at++;
                    break;
                }

                if (!verbatim && c == '\\')
                {
                    text.Append(c).Append(Next(s, at));
                    at += 2;
                    continue;
                }

                if (!verbatim && (c == '"' || c == '\n'))
                {
                    at++;
                    break;
                }

                if (dollars > 0 && c == '{')
                {
                    if (Next(s, at) == '{')
                    {
                        text.Append('{');
                        at += 2;
                        continue;
                    }

                    at++;
                    Code(s, ref at, found, inHole: true);
                    text.Append("{…}");
                    continue;
                }

                if (dollars > 0 && c == '}' && Next(s, at) == '}')
                {
                    text.Append('}');
                    at += 2;
                    continue;
                }

                text.Append(c);
                at++;
            }
        }

        found.Add((line, text.ToString()));
    }

    private static char Next(string s, int at) => at + 1 < s.Length ? s[at + 1] : '\0';

    private static int LineOf(string s, int at) => s.AsSpan(0, Math.Min(at, s.Length)).Count('\n') + 1;

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex XmlComment();

    // An attribute's value (name="value"), or the text between two tags.
    [GeneratedRegex(@"[\w:.]+\s*=\s*""(?<attribute>[^""]*)""|>(?<text>[^<>]+)<")]
    private static partial Regex MarkupText();
}
