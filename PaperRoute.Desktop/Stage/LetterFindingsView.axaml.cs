using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Stage;

// What Read Decision Letter found, above the comments (#422, build 7,
// ASSISTLETTERS). In the round's box Enter and Esc are the edit's, as in the
// boxes under the list: Enter goes on to the comments and Esc takes back what
// was typed, so that neither adds the comments nor closes the panel half way
// through a review.
public partial class LetterFindingsView : UserControl
{
    private decimal? _before;

    public LetterFindingsView()
    {
        InitializeComponent();
        LetterRoundBox.GotFocus += (_, _) => _before = LetterRoundBox.Value;
        LetterRoundBox.KeyDown += OnRoundKeyDown;
    }

    private void OnRoundKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            this.FindAncestorOfType<StagePanel>()?.KeyboardPlace?.Focus(NavigationMethod.Tab);
        }
        else if (e.Key == Key.Escape && (LetterRoundBox.Value != _before || LetterRoundBox.Text != Written(_before)))
        {
            e.Handled = true;
            LetterRoundBox.Value = _before;
            LetterRoundBox.Text = Written(_before);
        }
    }

    private static string Written(decimal? value) => value?.ToString("0", System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
}
