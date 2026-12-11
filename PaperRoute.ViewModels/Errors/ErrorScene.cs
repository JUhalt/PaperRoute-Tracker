using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Errors;

// What the error path reads of the app when an error comes (build 6 E1): the
// library session, the page shown and the library's data folder, whose
// recovery folder holds the drafts (today Path.GetDirectoryName of the
// library file, Form1.RecoveryDraft.vb:33-38). Each may be missing: an error
// can come before the library is open or after the window has closed.
// Drafts is the shell's one RecoveryDrafts (ShellServices.Recovery), when
// the shell has one; the error path writes through it, so the page and the
// shutdown see the same drafts (#424, build 9, DRAFTS).
public sealed record ErrorScene(ILibrarySession? Session, IPage? Page, string? LibraryDataFolder, RecoveryDrafts? Drafts = null)
{
    // Nothing open: no session, no page, nowhere to write a draft.
    public static ErrorScene None { get; } = new(null, null, null);

    // Today's test (Form1.ManuscriptPage.vb:1315): the page has unsaved edits,
    // or a library save failed since the last good one.
    public bool HasUnsavedChanges => Page is IPageGuard { HasUnsavedWork: true } || Session is { SaveFailed: true };

    // What can give the page's unsaved work as a draft: the page itself once
    // it is a draft source (#424's R1), the manuscript page until then, and
    // nothing on any other page, which holds no unsaved edits.
    public IDraftSource? DraftSource => Page switch
    {
        IDraftSource source => source,
        ManuscriptEditorViewModel manuscript => new ManuscriptPageDraft(manuscript),
        _ => null,
    };

    // A draft is written only into the data folder of a library this build
    // may save (the example): a draft is a file PaperRoute 1.0.x reads and
    // offers at its next start, and a person's own library, which stays read
    // only until its guard is lifted (OwnLibraryGuard), and a snapshot are
    // written nothing.
    public bool MayWriteDraft => Session is { IsReadOnly: false } && !string.IsNullOrWhiteSpace(LibraryDataFolder);
}
