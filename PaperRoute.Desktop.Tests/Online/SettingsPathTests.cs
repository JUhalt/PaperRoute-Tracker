using System.Net;
using System.Text.RegularExpressions;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.Desktop.Tests.Online;

// The core's sentences that send a person to a setting name the Settings page
// of this app, not 1.0.x's Preferences window (#435, build 20): the core
// reads the place's name from PlatformServices.SettingsPath, which start-up
// sets (DesktopPlatform.Register) and AssemblySetup sets for the tests.
[TestClass]
public sealed partial class SettingsPathTests
{
    [TestInitialize]
    public void ResetBefore() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void ResetAfter() => OnlineAccess.ResetForTests();

    // Every reason a service is off and every failure in words, as the app
    // shows them: none names Preferences, and those that name a setting name
    // its tab.
    [TestMethod]
    public void NoSentenceNamesThePreferencesWindow()
    {
        List<string> said = [];
        foreach (OnlineService service in OnlineServiceCatalog.Services)
        {
            said.AddRange(Enum.GetValues<OnlineBlockReason>().Select(reason => OnlineAccess.BlockedMessage(service, reason)));
        }

        Exception[] failures =
        [
            new OnlineServiceBusyException("OpenAlex", TimeSpan.FromSeconds(30), dailyAllowanceUsed: false),
            new OnlineServiceBusyException("OpenAlex", null, dailyAllowanceUsed: true),
            new HttpRequestException("refused", null, HttpStatusCode.Unauthorized),
            new HttpRequestException("refused", null, HttpStatusCode.Forbidden),
            new OnlineServiceBlockedException(OnlineServiceCatalog.Find(OnlineServiceCatalog.AssistantClaude), OnlineBlockReason.NotTurnedOn),
        ];
        said.AddRange(failures.Select(failure => FailureWords.For(failure, "OpenAlex") ?? throw new AssertFailedException("A failure has no words: " + failure)));

        Assert.IsEmpty(said.Where(text => text.Contains("Preferences", StringComparison.Ordinal)), "A sentence names 1.0.x's Preferences.");
        Assert.Contains("The AI assistant is off. To use it, turn it on and choose a service in Settings > AI assistant.", said);
        Assert.Contains("OpenAlex refused the request. If you added a key, check it in Settings > Online services.", said);
        Assert.Contains("OpenAlex is busy and asked PaperRoute to wait about 30 seconds. A free OpenAlex key, added in Settings > Online services, raises the allowance.", said);
    }

    // The same for sentences no test above says: no text of the core or of
    // this app writes the path out. The core's one is the default 1.0.x
    // keeps; the app's one is the text SettingsWords looks for.
    [TestMethod]
    public void NoTextInTheSourcesWritesThePathOut()
    {
        string root = ReleaseMatrix.RepositoryRoot();
        List<string> found = [];
        int read = 0;
        foreach (string project in new[] { "PaperRoute.Core", "PaperRoute.ViewModels", "PaperRoute.Desktop" })
        {
            foreach (string path in Directory.EnumerateFiles(Path.Combine(root, project), "*.*", SearchOption.AllDirectories))
            {
                string name = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (!name.EndsWith(".vb", StringComparison.Ordinal) && !name.EndsWith(".cs", StringComparison.Ordinal) && !name.EndsWith(".axaml", StringComparison.Ordinal)
                    || name.Contains("/obj/", StringComparison.Ordinal) || name.Contains("/bin/", StringComparison.Ordinal))
                {
                    continue;
                }

                read++;
                found.AddRange(File.ReadLines(path).Where(line => PathInText().IsMatch(line)).Select(line => name + ": " + line.Trim()));
            }
        }

        Assert.IsGreaterThan(300, read, "The scan read too few files.");
        CollectionAssert.AreEquivalent(
            new[]
            {
                "PaperRoute.Core/Seams/PlatformServices.vb: Private Const DefaultSettingsPath As String = \"Settings > Preferences\"",
                "PaperRoute.ViewModels/Settings/OnlineAndAssistant/AssistantTestWords.cs: .Replace(\"Settings > Preferences > \", \"Settings > \", StringComparison.Ordinal)",
            },
            found,
            "A text writes 1.0.x's path to a setting; use PlatformServices.SettingsPath: " + string.Join(Environment.NewLine, found));
    }

    // The path inside a string of a line that is no comment.
    [GeneratedRegex("^(?!\\s*('|//)).*\"[^\"]*(> Preferences|Preferences >)")]
    private static partial Regex PathInText();
}
