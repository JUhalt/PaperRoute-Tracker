using Avalonia.Controls;

namespace PaperRoute.Desktop.Settings.OnlineAndAssistant;

// Settings' AI assistant tab (#435, build 20, SETTINGSONLINE). Its data
// context is the page's OnlineSettingsViewModel, which holds every rule; the
// page's view gives the keyboard to the field a refused save names
// (SettingsPageView.axaml.cs), and each key row keeps Enter and Escape in
// its own panel (KeyRowView).
public partial class AssistantTabView : UserControl
{
    public AssistantTabView()
    {
        InitializeComponent();
    }
}
