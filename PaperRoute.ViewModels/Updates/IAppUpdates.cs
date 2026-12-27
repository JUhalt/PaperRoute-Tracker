using ManuscriptPipeline.Models;

namespace PaperRoute.ViewModels.Updates;

// What the update offer (#435) asks of the program's updater, so the view
// model names no Velopack type and a test gives a fake that reaches no
// network. The real one is the Desktop's GitHubSourceUpdates, over
// VelopackUpdates and a GitHub release source. Each step that fails throws
// UpdateStepException, whose words were put together on the worker that ran
// the step (FailureWords can read the key store, Stage panel design 2.6 rule 3).
public interface IAppUpdates
{
    // True when this copy was installed by a release (a copy that can update
    // itself); a developer build cannot.
    bool IsInstalled { get; }

    // The version this copy is, as an update changes it.
    string CurrentVersion { get; }

    // The newest release of the track's channel when it is newer than this
    // copy, or null when there is none.
    Task<UpdateRelease?> CheckAsync(AppUpdateChannel track);

    // Downloads the release, reporting how far it got (0 to 100) from any
    // thread.
    Task DownloadAsync(UpdateRelease release, Action<int> progress);

    // Hands the downloaded release to the updater, which waits for this
    // process to end, puts the new version in place and starts it. The caller
    // then ends the app.
    void ApplyAndRestart(UpdateRelease release);
}

// A release the updater found: its version, its notes as Markdown (empty when
// it has none), and what the updater needs to download and apply it.
public sealed record UpdateRelease(string Version, string NotesMarkdown, object? Handle = null);

// A step of an update that failed, with its words for a person.
public sealed class UpdateStepException : Exception
{
    public UpdateStepException()
    {
        Words = string.Empty;
    }

    public UpdateStepException(string words)
        : base(words)
    {
        Words = words;
    }

    public UpdateStepException(string words, Exception inner)
        : base(words, inner)
    {
        Words = words;
    }

    public string Words { get; }
}
