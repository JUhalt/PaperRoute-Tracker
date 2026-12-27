using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;

// One row of the Correspondence & Files list, as today's list wrote it
// (FormatCorrespondenceRow, SubmissionDetailsForm.vb:1859-1909): "Mar 5, 2026
// - Decision Letter - Title", then how its file is kept (LIBRARY, LIBRARY
// COPY PENDING, LINKED) and FILE MISSING when the file is not there. A
// screen reader reads the same line. It holds the item's id, never the
// item, because the working copy is a new object graph after each load,
// discard and save.
public sealed class CorrespondenceRow : ObservableObject
{
    private string _text = string.Empty;

    internal CorrespondenceRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    public override string ToString() => Text;

    internal void Show(string text) => Text = text;
}
