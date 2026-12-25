using Avalonia.Controls;
using Avalonia.VisualTree;
using PaperRoute.Desktop.ManuscriptPage.Overview.Lookups;
using PaperRoute.Desktop.ManuscriptPage.Readiness.Letters;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.ManuscriptPage;

// The manuscript page's view, for the Overview's lookups (#422, build 7,
// FINDDOI): where the keyboard belongs when the page comes back and the
// control that had it is gone (IKeyboardReturn), as a Stop button is once
// the lookup it stopped has ended: the open lookup's panel names the place.
public partial class ManuscriptPageView : IKeyboardReturn
{
    public Control? KeyboardPlace =>
        this.GetVisualDescendants().OfType<LookupPanel>()
            .FirstOrDefault(panel => panel is { IsEffectivelyVisible: true, DataContext: StageViewModel })?.Stage.KeyboardPlace
        ?? this.GetVisualDescendants().OfType<CoverLetterView>().FirstOrDefault()?.Stage?.KeyboardPlace; // ASSISTCOVER
}
