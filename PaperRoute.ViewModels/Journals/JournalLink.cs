using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Journals;

// One of a journal's saved links as the page shows it: its words, the
// address it opens (its tooltip), and the command that opens it in the
// browser.
public sealed class JournalLink
{
    internal JournalLink(string text, string address, Func<string, Task> open)
    {
        Text = text;
        Address = address;
        OpenCommand = new AsyncRelayCommand(() => open(address));
    }

    public string Text { get; }

    public string Address { get; }

    public IAsyncRelayCommand OpenCommand { get; }
}
