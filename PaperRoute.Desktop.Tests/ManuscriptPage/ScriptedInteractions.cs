using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// The page's questions answered by the test (build 9's design, section 5):
// each question is kept as asked, and answered with the next scripted
// answer, or, while Held is set, when the test gives the answer, as a person
// would while the question shows. A question with no answer scripted fails
// the test.
internal sealed class ScriptedInteractions : IPageInteractions
{
    public Queue<SaveChoice> Answers { get; } = new();

    public List<SaveQuestion> Questions { get; } = [];

    // The next question waits for this answer. A plain TaskCompletionSource:
    // giving the answer runs what awaits it on the test's own thread, inside
    // the call, so no test waits on the thread pool.
    public TaskCompletionSource<SaveChoice>? Held { get; set; }

    public Task<SaveChoice> AskToSaveAsync(string title, string hint)
    {
        Questions.Add(new SaveQuestion(title, hint));
        if (Held is { } held)
        {
            Held = null;
            return held.Task;
        }

        if (Answers.Count == 0)
        {
            throw new AssertFailedException($"The page asked to save '{title}' with no answer scripted.");
        }

        return Task.FromResult(Answers.Dequeue());
    }
}

// A save question as the page asked it.
internal sealed record SaveQuestion(string Title, string Hint);
