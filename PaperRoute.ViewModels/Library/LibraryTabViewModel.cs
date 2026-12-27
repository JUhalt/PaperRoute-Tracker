using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Library;

// One of the Library page's two views, as its tab names it
// (BuildLibraryPage, Form1.Shell.vb:1543-1546): "Manuscripts (7)", the count
// painted apart from the name as the shelf tabs paint theirs, and
// "Authors & Affiliations", with no count.
public sealed partial class LibraryTabViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TabText), nameof(HasCount))]
    private string _tabCount;

    internal LibraryTabViewModel(string key, string tabName, string tabCount = "")
    {
        Key = key;
        TabName = tabName;
        _tabCount = tabCount;
    }

    // "Manuscripts" or "Authors".
    public string Key { get; }

    public string TabName { get; }

    public bool HasCount => TabCount.Length > 0;

    // The tab's whole text, its accessible name: "Manuscripts (7)".
    public string TabText => HasCount ? TabName + " (" + TabCount + ")" : TabName;

    public string AutomationId => "View." + Key;
}
