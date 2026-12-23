using System.Text.RegularExpressions;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Styles;

namespace PaperRoute.Desktop.Tests;

// The hints of the fields (#435, item 62): 1.0.x had a question mark beside
// a field's label; here the hint shows when the pointer rests on the field
// or on its label, as the maintainer chose.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed partial class HintTests : StorageCheckedTests
{
    // Every field with a hint of its own has it on its label too, a check box
    [TestMethod]
    public void EveryHintOfAFieldIsOnItsLabelToo()
    {
        var missing = new List<string>();
        int found = 0;
        foreach (string file in Directory.EnumerateFiles(TokenFile.AxamlRoot, "*.axaml", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            HashSet<string> labels = [.. Labels().Matches(text).Select(match => match.Groups["hint"].Value)];
            foreach (Match field in Fields().Matches(text))
            {
                found++;
                if (!labels.Contains(field.Groups["hint"].Value))
                {
                    missing.Add($"{Path.GetFileName(file)}: {field.Groups["hint"].Value}");
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(10, found, "The journal's four fields, the submission's one and the version's five were not all found.");
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, missing), "Nothing shows over these fields' labels.");
    }

    [GeneratedRegex(@"<(?:\w+:)?(?:TextBox|ComboBox|TypedDateBox|NumericUpDown|AutoCompleteBox|CheckBox)\s[^>]*?ToolTip\.Tip=""(?<hint>\{x:Static [^""]+\})""", RegexOptions.CultureInvariant)]
    private static partial Regex Fields();

    [GeneratedRegex(@"<TextBlock\s[^>]*?ToolTip\.Tip=""(?<hint>\{x:Static [^""]+\})""", RegexOptions.CultureInvariant)]
    private static partial Regex Labels();
}
