using PaperRoute.ViewModels.Platform;

namespace PaperRoute.Desktop.Tests.Platform;

// The relauncher in memory (start-up design 2.3; build 6, L1): it starts
// nothing, records every call with its arguments, and answers as it is told,
// started or not with a reason.
internal sealed class FakeRelauncher : IRelauncher
{
    private readonly List<(string Call, string[] Arguments)> _calls = [];

    public RelaunchTarget Target { get; init; } = RelaunchTarget.For(null, null, "/opt/paperroute/PaperRoute.Desktop", _ => true);

    // Null starts the copy; a reason refuses it with that reason.
    public string? Refuse { get; init; }

    // Every call, in order: "another" or "replacement", with its arguments.
    public IReadOnlyList<(string Call, string[] Arguments)> Calls => _calls;

    public StartResult StartAnotherCopy(IReadOnlyList<string> arguments) => Record("another", arguments);

    public StartResult StartReplacement(IReadOnlyList<string> arguments) => Record("replacement", arguments);

    private StartResult Record(string call, IReadOnlyList<string> arguments)
    {
        _calls.Add((call, [.. arguments]));
        return Refuse is null ? new StartResult(true, null) : new StartResult(false, Refuse);
    }
}
