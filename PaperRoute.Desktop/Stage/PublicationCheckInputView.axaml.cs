using Avalonia.Controls;

namespace PaperRoute.Desktop.Stage;

// The input part of Check for Publications (#422, build 7, PUBCHECK).
// Everything it shows is bound to the PublicationCheckInput; the list is the
// Stage panel's own (StageListInput's template), so its keys and what a
// screen reader is told are the panel's.
public partial class PublicationCheckInputView : UserControl
{
    public PublicationCheckInputView()
    {
        InitializeComponent();
    }
}
