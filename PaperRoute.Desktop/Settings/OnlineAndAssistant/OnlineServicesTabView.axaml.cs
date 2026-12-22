using Avalonia.Controls;

namespace PaperRoute.Desktop.Settings.OnlineAndAssistant;

// Settings' Online services tab (#435, build 20, SETTINGSONLINE). Its data
// context is the page's OnlineSettingsViewModel, which holds every rule; the
// key row's own view keeps Enter and Escape in its panel (KeyRowView).
public partial class OnlineServicesTabView : UserControl
{
    public OnlineServicesTabView()
    {
        InitializeComponent();
    }
}
