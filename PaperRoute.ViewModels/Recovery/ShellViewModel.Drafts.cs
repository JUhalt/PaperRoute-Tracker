using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Recovery.Notices;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels;

// The shell's part of the recovery drafts (#424, build 9, DRAFTS; the
// start-up design's D2), through the app's one RecoveryDrafts
// (Services.Recovery), which the error path and the manuscript page use too:
// - After the first render (start-up's step 13, "recovery-offer"), the drafts
//   an earlier session kept show as notices (DraftNotices), as today's
//   OfferRecoveryDraft (Form1.vb:226) asked.
// - At the operating system's shutdown, between the end of the library's
//   work and the retry of a failed save, the page shown writes its unsaved
//   work as a draft, as today's OnFormClosing (Form1.ManuscriptPage.vb:
//   1424-1436); a window handing over to another copy deletes this
//   session's drafts instead, since its page belongs to the library being
//   replaced.
// - Once the window has closed by any other close (a person's, the error
//   window's Close PaperRoute, a hand-off), this session's drafts end: every
//   file it owns is deleted (today's DiscardRecoveryDraft at a close,
//   Form1.ManuscriptPage.vb:1441-1446, 1466-1470), and nothing is written
//   after.
// On a library that cannot be written (a snapshot) nothing is read, offered,
// written or deleted; a person's own library, which saves since
// 1.1.0-preview.1 lifted its guard, keeps drafts as the example does.
public sealed partial class ShellViewModel
{
    // The notices of the drafts, once offered; null before step 13, and for
    // a library with no drafts or one that cannot be written.
    public DraftNotices? DraftNotices { get; private set; }

    // Step 13's "recovery-offer": once.
    public void OfferRecoveryDrafts()
    {
        if (DraftNotices is not null || Services.Recovery is not { } drafts || drafts.HasEnded || !LibraryWrites.MayWrite(_session))
        {
            return;
        }

        DraftNotices = new DraftNotices(drafts, _session, this);
        DraftNotices.Start(id => _navigator.GoAsync(PageRequest.ManuscriptAt(id)));
    }

    // After the main window has closed. A shutdown's close keeps the draft
    // it wrote; any other close ends this session's drafts.
    public void DraftsAtWindowClosed()
    {
        if (!_shuttingDown)
        {
            Services.Recovery?.End();
        }
    }

    partial void WriteDraftAtShutdown()
    {
        if (Services.Recovery is not { } drafts)
        {
            return;
        }

        if (IsHandingOver)
        {
            drafts.End();
            return;
        }

        if (LibraryWrites.MayWrite(_session))
        {
            _ = drafts.WriteFrom(CurrentPage as IDraftSource, RecoveryReasons.Shutdown);
        }
    }
}
