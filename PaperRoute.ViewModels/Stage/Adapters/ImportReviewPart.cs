using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The extra part of an import's review (#434, build 19, IMPORTBIB), above
// its records: the review's one check box (1.0.x's "Import records with
// publication metadata as Published", BibliographyImportForm.vb:138-145) and
// what the file as a whole had to say (its "File-level warnings:", :334-341),
// one line each after a bullet. The page that hosts the panel brings its
// data template (ImportExportView).
public sealed partial class ImportReviewPart : ObservableObject
{
    [ObservableProperty]
    private bool _isOptionChecked;

    public ImportReviewPart(string optionLabel, bool optionStartsChecked, string warningsHeading, IReadOnlyList<string> warnings)
    {
        ArgumentNullException.ThrowIfNull(optionLabel);
        ArgumentNullException.ThrowIfNull(warningsHeading);
        ArgumentNullException.ThrowIfNull(warnings);
        OptionLabel = optionLabel;
        _isOptionChecked = optionLabel.Length > 0 && optionStartsChecked;
        WarningsHeading = warningsHeading;
        Warnings = warnings;
    }

    public string OptionLabel { get; }

    public bool HasOption => OptionLabel.Length > 0;

    public string WarningsHeading { get; }

    public IReadOnlyList<string> Warnings { get; }

    public bool HasWarnings => Warnings.Count > 0;

    // The lines as the panel shows them, each after a bullet as 1.0.x's.
    public string WarningsText => string.Join(Environment.NewLine, Warnings.Select(line => "• " + line));
}
