using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.ViewModels.Settings.About;

namespace PaperRoute.Desktop.Settings.About;

// Settings' About section (#435, build 20, ABOUTDIAG). Its data context is the
// page's AboutSectionViewModel; the view gives it the window's clipboard once
// it is in a window, unless a test gave the model its own.
public partial class AboutSectionView : UserControl
{
    public AboutSectionView()
    {
        InitializeComponent();

        // Opened, the section is scrolled into view, as today's window opened
        // in front: below the General tab's other cards it would otherwise
        // open out of sight. After the layout that shows it, so its height is known.
        AboutBody.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && AboutBody.IsVisible)
            {
                Dispatcher.UIThread.Post(() => this.BringIntoView(), DispatcherPriority.Background);
            }
        };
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
        if (DataContext is AboutSectionViewModel { Platform: null } model && TopLevel.GetTopLevel(this) is { } window)
        {
            model.Platform = new WindowAboutPlatform(window);
        }
    }
}
