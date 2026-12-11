using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The File Drawer card (build 9's design O1 and 6; EditManuscriptForm.vb:
// 1316-1386, 2325-2349): shown only while the working copy is in the File
// Drawer, so a step that takes the record out hides it (#207, :2410-2415).
// "Filed on" is read-only; Reason is typed text, written to the working copy
// as it is typed, and Save trims it and adds today's history event
// (WorkingCopy.BuildCandidate).
public sealed partial class OverviewSection
{
    public const string DateNotRecorded = "Date not recorded";

    private TypedText? _fileDrawerReasonText;

    public bool ShowsFileDrawer => _frame.Copy.Working.Location == ManuscriptLocation.FileDrawer;

    public string FiledOnText => _frame.Copy.Working.FileDrawerDate is DateTime filed
        ? filed.ToString(DateFormat, CultureInfo.CurrentCulture)
        : DateNotRecorded;

    // The Reason box's text.
    public TypedText FileDrawerReasonText => _fileDrawerReasonText ??= new TypedText(_frame.Copy, TypedField.FileDrawerReason);

    private void RefreshFileDrawer()
    {
        OnPropertyChanged(nameof(ShowsFileDrawer));
        OnPropertyChanged(nameof(FiledOnText));
    }
}
