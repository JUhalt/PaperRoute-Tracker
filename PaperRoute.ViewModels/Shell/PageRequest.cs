namespace PaperRoute.ViewModels.Shell;

// Where to go (shell design 2.1): a page, and for the manuscript page a
// manuscript and, optionally, one of its sections ("Route" for View route).
// History stores these, as today's PageRequest (Form1.Shell.vb:44-45).
//
// IsNew asks the manuscript page for a new manuscript under this id (#425,
// build 10): Add Manuscript on the Board and the welcome. Its id is fresh,
// so until a save adds the record the library does not hold it, and Back
// and Forward skip the entry (the navigator's IsHeld): an abandoned new page
// is never shown again. Once saved, the entry opens the saved record.
public sealed record PageRequest(PageKey Page, Guid ManuscriptId = default, string? Section = null, bool IsNew = false)
{
    // A new manuscript's page, under a fresh id.
    public static PageRequest NewManuscript() => new(PageKey.Manuscript, Guid.NewGuid(), IsNew: true);

    // A page that shows no manuscript, such as Journals or Deadlines.
    public static PageRequest ForPage(PageKey page) => new(page);

    // A saved manuscript's page, at a section (ManuscriptSectionKeys) or at
    // the one it shows when the section is null.
    public static PageRequest ManuscriptAt(Guid manuscriptId, string? section = null) => new(PageKey.Manuscript, manuscriptId, section);

    // The same page, and for the manuscript page the same manuscript. The
    // section is not compared: another section of the manuscript shown is
    // not a new place, so it is no new history entry (3.1 row 17).
    public bool SamePlace(PageRequest other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Page == other.Page && ManuscriptId == other.ManuscriptId;
    }
}
