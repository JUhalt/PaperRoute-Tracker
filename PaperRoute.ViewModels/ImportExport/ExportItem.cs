using CommunityToolkit.Mvvm.ComponentModel;
using ManuscriptPipeline.Models;

namespace PaperRoute.ViewModels.ImportExport;

// One record in the Export panel's list, a check box in today's checked list
// (PublicationExportForm.vb:809-843, BibliographyExportSelectionForm.vb:218-234):
// its words, and whether it goes into the export. The panel hears each change.
public sealed partial class ExportItem : ObservableObject
{
    private readonly Action<ExportItem>? _changed;

    [ObservableProperty]
    private bool _isChecked;

    public ExportItem(Manuscript record, string text, bool isChecked, Action<ExportItem>? changed)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(text);
        Record = record;
        Text = text;
        _isChecked = isChecked;
        _changed = changed;
    }

    public Manuscript Record { get; }

    public string Text { get; }

    partial void OnIsCheckedChanged(bool value) => _changed?.Invoke(this);
}

// One choice of a list box of options (today's OptionItem,
// PublicationExportForm.vb:780-806): its value and its words.
public sealed record ExportChoice<T>(T Value, string Text)
{
    public override string ToString() => Text;
}
