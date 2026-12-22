using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Readiness;

// The page's questions answered by the test, never by a window or a
// browser: the answer to Delete Profile's question, and whether Open
// Submission Portal's launcher takes the address. Each records what it was
// asked.
internal sealed class ReadinessInteractions : IPageInteractions
{
    public bool DeleteAnswer { get; set; }

    public bool Opens { get; set; } = true;

    public List<string> Questions { get; } = [];

    public List<Uri> Opened { get; } = [];

    public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);

    public Task<bool> ConfirmDeleteReadinessProfileAsync(string question)
    {
        Questions.Add(question);
        return Task.FromResult(DeleteAnswer);
    }

    public Task<bool> OpenLinkAsync(Uri address)
    {
        Opened.Add(address);
        return Task.FromResult(Opens);
    }
}
