using System.Collections.Concurrent;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.Desktop.Tests.Stage;

// The gate as the Stage machine sees it, set by the test: which services are
// blocked and why, which assistant features ask before sending, what was
// kept, and on which thread each failure was put into words.
internal sealed class FakeOnlineServices : IOnlineServices
{
    public const string WordsPrefix = "PaperRoute couldn't reach the fake service: ";

    public Dictionary<string, string> Blocked { get; } = new(StringComparer.Ordinal);

    public HashSet<string> AsksBeforeSending { get; } = new(StringComparer.Ordinal);

    public List<string> Kept { get; } = [];

    // == The AI assistant (#422, build 7, ASSISTBASE) ==
    // Claude, and a server at an address of the documentation's own.
    public static AssistantSetup Claude { get; } = new("assistant-claude", "Claude at api.anthropic.com", "api.anthropic.com", "https://api.anthropic.com/", "claude-opus-5-5", IsClaude: true, IsOnThisComputer: false);

    public static AssistantSetup Server { get; } = new("assistant-compatible", "the server at models.example", "models.example", "https://models.example/v1", "example-model", IsClaude: false, IsOnThisComputer: false);

    public AssistantSetup? CurrentAssistant { get; set; }

    // Why the assistant is not ready, once Asked has ended.
    public string? NotReady { get; set; }

    public Task Asked { get; set; } = Task.CompletedTask;

    public async Task<string?> WhyAssistantNotReadyAsync()
    {
        await Asked;
        return NotReady;
    }

    public ConcurrentQueue<int> WordThreads { get; } = new();

    public event EventHandler? Changed;

    // Changes a choice and raises Changed, as the gate does after a settings
    // change; on the test's interface thread.
    public void Change(Action<FakeOnlineServices> change)
    {
        change(this);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public string? BlockReason(string serviceId) => Blocked.TryGetValue(serviceId, out string? reason) ? reason : null;

    public bool NeedsBeforeSending(string feature) => AsksBeforeSending.Contains(feature);

    public Task KeepDontAskAgainAsync(string feature)
    {
        Kept.Add(feature);
        AsksBeforeSending.Remove(feature);
        return Task.CompletedTask;
    }

    public string DescribeFailure(string? serviceId, Exception error)
    {
        WordThreads.Enqueue(Environment.CurrentManagedThreadId);
        return WordsPrefix + error.Message;
    }
}
