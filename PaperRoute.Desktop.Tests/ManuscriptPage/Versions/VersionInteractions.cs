using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Versions;

// The page's questions answered by the test, never by a window: the file
// Browse... gets (null is Cancel), whether Open File's launcher takes the
// file, and the answer to Delete Version's question. Each records what it
// was asked.
internal sealed class VersionInteractions : IPageInteractions
{
    public string? ChosenFile { get; set; }

    public bool Opens { get; set; } = true;

    public bool DeleteAnswer { get; set; }

    public int Choices { get; private set; }

    public List<string> Opened { get; } = [];

    public List<string> Questions { get; } = [];

    public Task<SaveChoice> AskToSaveAsync(string title, string hint) => Task.FromResult(SaveChoice.Cancel);

    public Task<string?> ChooseVersionFileAsync()
    {
        Choices++;
        return Task.FromResult(ChosenFile);
    }

    public Task<bool> OpenVersionFileAsync(string path)
    {
        Opened.Add(path);
        return Task.FromResult(Opens);
    }

    public Task<bool> ConfirmDeleteVersionAsync(string question)
    {
        Questions.Add(question);
        return Task.FromResult(DeleteAnswer);
    }

    // The answer to Open File's question before a program or script.
    public bool ProgramAnswer { get; set; }

    public List<string> ProgramsAsked { get; } = [];

    public Task<bool> ConfirmOpenProgramAsync(string path)
    {
        ProgramsAsked.Add(path);
        return Task.FromResult(ProgramAnswer);
    }
}
