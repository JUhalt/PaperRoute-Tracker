using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The input part of Check for Publications (PUBCHECK; build issue #422, build
// 7): today's first step (Forms\PublicationCheckForm.vb, ShowChoices,
// :150-257) in its order: the manuscripts to check, "Select all" and "Select
// none" with "N of M selected", then "Also look in the ORCID record" beside
// the iD's box. Typing an iD checks the box and clearing it clears the box,
// as today (:201).
public sealed partial class PublicationCheckInput : ObservableObject
{
    // Today's names (:160, 175, 192-200).
    public const string ListName = "Manuscripts to check";
    public const string SelectAllText = "Select all";
    public const string SelectNoneText = "Select none";
    public const string OrcidCheckText = "Also look in the ORCID record";
    public const string OrcidName = "ORCID iD";
    public const string OrcidPlaceholder = "0000-0000-0000-0000";

    [ObservableProperty]
    private bool _includeOrcid;

    [ObservableProperty]
    private string _orcid;

    // "3 of 7 selected" (:252); empty while there is nothing to list.
    [ObservableProperty]
    private string _selectedLine = string.Empty;

    public PublicationCheckInput(string ownOrcid)
    {
        ArgumentNullException.ThrowIfNull(ownOrcid);
        _orcid = ownOrcid;
        _includeOrcid = !string.IsNullOrWhiteSpace(ownOrcid);
        List.Changed += (_, _) =>
        {
            ReadSelection();
            Changed?.Invoke(this, EventArgs.Empty);
        };
    }

    // A box, the rows or the iD changed.
    public event EventHandler? Changed;

    public StageListInput List { get; } = new(ListName);

    // The iD to ask ORCID about, as typed; empty when ORCID is not asked (:297).
    public string OrcidToAsk => IncludeOrcid && !string.IsNullOrWhiteSpace(Orcid) ? Orcid.Trim() : string.Empty;

    [RelayCommand]
    private void SelectAll() => SetAll(true);

    [RelayCommand]
    private void SelectNone() => SetAll(false);

    private void SetAll(bool isChecked)
    {
        foreach (UseRow row in List.Rows)
        {
            row.IsChecked = isChecked;
        }
    }

    private void ReadSelection() =>
        SelectedLine = !List.HasRows ? string.Empty
            : List.CheckedRows.Count().ToString(CultureInfo.CurrentCulture) + " of " + List.Rows.Count.ToString(CultureInfo.CurrentCulture) + " selected";

    partial void OnOrcidChanged(string value)
    {
        // A cleared box may give no text at all.
        IncludeOrcid = !string.IsNullOrEmpty(value);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnIncludeOrcidChanged(bool value) => Changed?.Invoke(this, EventArgs.Empty);
}
