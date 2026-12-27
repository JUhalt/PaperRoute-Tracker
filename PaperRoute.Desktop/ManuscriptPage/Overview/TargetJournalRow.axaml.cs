using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace PaperRoute.Desktop.ManuscriptPage.Overview;

// The Overview's Target journal field (TargetJournalRow.axaml), its data
// context the Overview section. Clear link goes with the link it cleared, so
// the button beside it, which chooses another journal, takes the keyboard.
public partial class TargetJournalRow : UserControl
{
    public TargetJournalRow()
    {
        InitializeComponent();
        ClearLink.Click += (_, _) => Dispatcher.UIThread.Post(AfterClearLink, DispatcherPriority.Background);
    }

    private void AfterClearLink()
    {
        if (!ClearLink.IsEffectivelyVisible && ChooseFromLibrary.IsEffectivelyVisible && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null)
        {
            ChooseFromLibrary.Focus(NavigationMethod.Tab);
        }
    }
}
