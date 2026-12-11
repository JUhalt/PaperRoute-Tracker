using Avalonia;
using Avalonia.Controls;
using PaperRoute.ViewModels.Settings.About;

namespace PaperRoute.Desktop.Settings.About;

// Settings' Diagnostics section (#435, build 20, ABOUTDIAG). Its data context
// is the page's DiagnosticsSectionViewModel; the view gives it the window's
// clipboard, save picker and launcher once it is in a window, unless a test
// gave the model its own.
public partial class DiagnosticsSectionView : UserControl
{
    public DiagnosticsSectionView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        GivePlatform();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        GivePlatform();
    }

    private void GivePlatform()
    {
        if (DataContext is DiagnosticsSectionViewModel { Platform: null } model && TopLevel.GetTopLevel(this) is { } window)
        {
            model.Platform = new WindowAboutPlatform(window);
        }
    }
}
