using Avalonia.Controls;
using Avalonia.Input;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.ManuscriptPage.Readiness.Letters;

// The letter of Draft Cover Letter (#422, build 7, ASSISTCOVER). What it
// shows is bound to the CoverLetterDraft; the code here is Esc: in the letter
// and on its two buttons, over a letter changed and neither copied nor saved,
// it says so and closes nothing, because one key would drop what was typed.
// Close does close, as in 1.0.x. Enter in the letter is a new line, the box's.
public partial class CoverLetterDraftView : UserControl
{
    public CoverLetterDraftView()
    {
        InitializeComponent();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e is { Handled: false, Key: Key.Escape, KeyModifiers: KeyModifiers.None } && DataContext is CoverLetterDraft { HasUnkeptChanges: true } letter)
        {
            letter.SayNotKept();
            e.Handled = true;
        }
    }
}
