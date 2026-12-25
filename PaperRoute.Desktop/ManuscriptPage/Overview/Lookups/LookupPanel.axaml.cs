using Avalonia.Controls;
using Avalonia.Input;
using PaperRoute.Desktop.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.Lookups;

// The place of one of the Overview's lookups (LookupPanel.axaml): the Stage
// panel and the two lookups' own parts. The code here is one key: Enter in
// Find Journals' keyword box adds the keyword and does not search, as today
// (JournalSuggestionsForm.vb:237-244).
public partial class LookupPanel : UserControl
{
    public LookupPanel()
    {
        InitializeComponent();
    }

    // The Stage panel, for the keyboard.
    public StagePanel Stage => Panel;

    private void OnAddKeywordKeyDown(object? sender, KeyEventArgs e)
    {
        if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None } && sender is TextBox { DataContext: FindJournalsInput input })
        {
            input.AddKeywordCommand.Execute(null);
            e.Handled = true;
        }
    }
}
