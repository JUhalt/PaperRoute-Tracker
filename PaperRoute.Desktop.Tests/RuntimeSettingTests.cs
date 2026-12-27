using System.Text.Json;

namespace PaperRoute.Desktop.Tests;

// How .NET runs the app (#634). Profile-guided recompiling made a new
// process's first searches, shelf switches and scrolls on the Board a third
// to nearly twice as long again, so it is off, in the app and in the tests
// that time it.
[TestClass]
public sealed class RuntimeSettingTests
{
    [TestMethod]
    [DataRow("PaperRoute.Desktop")]
    [DataRow("PaperRoute.Desktop.Tests")]
    public void ProfileGuidedRecompilingIsOff(string program)
    {
        string file = Path.Combine(AppContext.BaseDirectory, program + ".runtimeconfig.json");
        using JsonDocument settings = JsonDocument.Parse(File.ReadAllText(file));
        JsonElement properties = settings.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties");

        Assert.IsTrue(properties.TryGetProperty("System.Runtime.TieredPGO", out JsonElement value), $"{program} leaves the setting to .NET, which turns it on.");
        Assert.IsFalse(value.GetBoolean(), $"{program} runs with profile-guided recompiling.");
    }
}
