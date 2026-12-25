using System.Globalization;
using System.Text.RegularExpressions;

namespace PaperRoute.ViewModels.Stage.Adapters;

// How 1.0.x's letter windows wrote a sentence and a date of a decision letter
// (DecisionLetterForm.vb:1048-1085; AddDecisionForm.vb:520-535), for the
// panel's review and for the decision editor's banner (#422, build 7,
// ASSISTLETTERS).
internal static partial class LetterWords
{
    // A list's line: as long as 1.0.x's grid showed it (OneLine, :1056).
    public const int LongestLine = 400;

    // One space between words, none around them.
    public static string Collapse(string? value) => Spaces().Replace(value ?? string.Empty, " ").Trim();

    public static string OneLine(string? value)
    {
        string line = Collapse(value);
        return line.Length <= LongestLine ? line : line[..LongestLine] + "…";
    }

    // Each line end as this system writes it, as a text box's own
    // (AssistantDraftForm.TextBoxText).
    public static string OwnLines(string? value) => LineEnds().Replace(value ?? string.Empty, Environment.NewLine);

    public static string Quoted(string? value) => "“" + Collapse(value) + "”";

    public static string DateText(DateTime value) => value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    // "Stated in the letter" reads as "(stated in the letter)".
    public static string LowerFirst(string value) =>
        string.IsNullOrEmpty(value) || !char.IsUpper(value[0]) ? value : char.ToLower(value[0], CultureInfo.CurrentCulture) + value[1..];

    [GeneratedRegex(@"\r\n|\r|\n")]
    private static partial Regex LineEnds();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
