using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.ManuscriptPage.Readiness.Letters;

// The letter of Draft Cover Letter (#422, build 7, ASSISTCOVER). What it
// shows is bound to the CoverLetterDraft; the code here brings its line into
// view when it says something: in a low window the letter's box is most of
// what shows, and why a save failed must not lie just outside. Enter in the
// letter is a new line, the box's; Esc is the panel's (CoverLetterView).
public partial class CoverLetterDraftView : UserControl
{
    private CoverLetterDraft? _letter;

    public CoverLetterDraftView()
    {
        InitializeComponent();
    }

    // The line, once more in view if it says something.
    public void ShowTheLine()
    {
        if (_letter is { Line.Length: > 0 } && IsEffectivelyVisible)
        {
            UpdateLayout();
            LetterLine.BringIntoView();
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_letter is not null)
        {
            _letter.PropertyChanged -= OnLetterChanged;
        }

        _letter = DataContext as CoverLetterDraft;
        if (_letter is not null)
        {
            _letter.PropertyChanged += OnLetterChanged;
        }
    }

    private void OnLetterChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CoverLetterDraft.Line))
        {
            Dispatcher.UIThread.Post(ShowTheLine, DispatcherPriority.Background);
        }
    }
}
