namespace PaperRoute.ViewModels.ManuscriptPage;

// What the Overview's journal shortlist (#424, build 9, SHORTLIST) reads of
// the frame: the library's manuscripts as the session holds them, for the
// journal names the candidate editor suggests and for the person's history
// with a journal (today's _allManuscripts, EditManuscriptForm.vb:2056-2070);
// and the packets (#428), for a Library copy another manuscript uses.
public sealed partial class ManuscriptEditorViewModel
{
    internal IReadOnlyList<Manuscript> LibraryManuscripts => _store.Manuscripts ?? [];
}
