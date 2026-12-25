using Avalonia.Controls;
using PaperRoute.Desktop.Stage;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Assistant;

// The place of one of the Submissions section's assistant panels
// (AssistantPanel.axaml), its data context the panel's StageViewModel.
public partial class AssistantPanel : UserControl
{
    public AssistantPanel()
    {
        InitializeComponent();
    }

    // The Stage panel, for the keyboard.
    public StagePanel Stage => Panel;
}
