using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Versions;

// One line of the version list (FormatVersionListItem): the date, the label,
// [CURRENT] on the current version, and where its file is. It holds the
// version's id, never the version (the design's rule 1).
public sealed class VersionRow : ObservableObject
{
    private string _text = string.Empty;

    internal VersionRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    internal void Show(string text) => Text = text;
}

// How a version keeps its file: the edit mode's three choices.
public enum VersionStorage
{
    ManagedCopy,
    LinkedFile,
    MetadataOnly,
}

// A choice of the Submission or the Decision list: None (no id), a recorded
// submission or decision, or one the record names and no longer has
// ("Unresolved historical ..."). A decision's SubmissionId is its submission's.
public sealed record VersionLink(Guid? Id, Guid? SubmissionId, string Text)
{
    public override string ToString() => Text;
}
