using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Library;

namespace PaperRoute.ViewModels.ImportExport;

// ORCID Works... (#430, build 15, LIBORCID; target map row 68): today's
// command (Form1.Shell.vb:1981, OpenOrcidWorks in Form1.Welcome.vb:241-250)
// opens the Library on its Authors & Affiliations view, where the line in
// the window says to select an author and choose ORCID... The import itself
// is that view's (AuthorsAffiliationsViewModel.Orcid.cs). It is always on:
// it only opens a page.
public sealed partial class ImportExportViewModel
{
    // Today's row (Form1.Shell.vb:1981).
    public const string OrcidWorksText = "ORCID Works...";
    public const string OrcidWorksDescription = "Public works from an author's ORCID record, reviewed before anything is added. Opens Library > Authors & Affiliations: select the author, then choose ORCID...";

    public ImportExportRow OrcidWorksRow { get; }

    [RelayCommand]
    private Task OpenOrcidWorksAsync() => _services.Navigator.GoAsync(LibraryViewModel.OrcidWorksRequest);
}
