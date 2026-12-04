using Avalonia.Controls;

namespace PaperRoute.Desktop.Shell;

// The notice strip (shell design B11). Its data context is the shell's
// NoticeStripViewModel. It is the strip's Border itself, so the strip's
// classes (Styles/Shell.axaml, Border.notice-strip) reach it as they reach
// the style gallery's strip, and the tree keeps one node for the strip.
public partial class NoticeStripView : Border
{
    public NoticeStripView()
    {
        InitializeComponent();
    }

    // Styled as the Border it is: a type selector names one type exactly.
    protected override Type StyleKeyOverride => typeof(Border);
}
