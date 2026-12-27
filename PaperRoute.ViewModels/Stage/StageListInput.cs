using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage;

// The input part of a stage whose person chooses from a list before the run
// (ST7b): Fill Blanks' "Manuscripts with a DOI", and later Check for
// Publications' "Manuscripts to check". The rows are the review's (UseRow),
// so the panel shows, walks and reads both lists the same way. An adapter
// with other fields brings a part of its own with a data template.
public sealed partial class StageListInput : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRows))]
    private IReadOnlyList<UseRow> _rows = [];

    // A line under the list: what is not in it, and why. Empty for none.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    private string _note = string.Empty;

    public StageListInput(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    // Raised when a row's box changed or the rows were replaced.
    public event EventHandler? Changed;

    // The list's name for a screen reader, and its label.
    public string Name { get; }

    public bool HasRows => Rows.Count > 0;

    public bool HasNote => Note.Length > 0;

    public IEnumerable<UseRow> CheckedRows => Rows.Where(row => row.IsChecked);

    partial void OnRowsChanged(IReadOnlyList<UseRow>? oldValue, IReadOnlyList<UseRow> newValue)
    {
        foreach (UseRow row in oldValue ?? [])
        {
            row.PropertyChanged -= OnRowChanged;
        }

        foreach (UseRow row in newValue)
        {
            row.PropertyChanged += OnRowChanged;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UseRow.IsChecked))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
