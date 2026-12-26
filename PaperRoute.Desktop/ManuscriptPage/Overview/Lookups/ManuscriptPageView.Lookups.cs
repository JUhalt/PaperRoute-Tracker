using Avalonia.Controls;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Stage;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.ManuscriptPage;

// The manuscript page's view, for the Overview's lookups (#422, build 7,
// FINDDOI), Draft Cover Letter (ASSISTCOVER) and the Submissions section's
// assistant panels (ASSISTLETTERS):
// where the keyboard belongs when the page comes back and the control that
// had it is gone (IKeyboardReturn), as a Stop button is once the run it
// stopped has ended: the open panel in sight names the place.
public partial class ManuscriptPageView : IKeyboardReturn
{
    public Control? KeyboardPlace =>
        this.GetVisualDescendants().OfType<StagePanel>()
            .FirstOrDefault(panel => panel is { IsEffectivelyVisible: true, DataContext: StageViewModel })?.KeyboardPlace;
}
