using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// The navigator (shell design 2.1, 3.1 rows 8 and 16 to 22): the page shown,
// the two history stacks and the leave guards, as a pure class with no
// window. Pages come from the catalog: a kept page is made once and shown
// again; any other is made afresh on each visit. Called on the interface
// thread; an await on a leave guard comes back to it.
public sealed class Navigator : INavigator
{
    private readonly PageCatalog _catalog;
    private readonly ILibrarySession _session;
    private readonly Dictionary<PageKey, IPage> _kept = [];
    private readonly Stack<PageRequest> _back = new();
    private readonly Stack<PageRequest> _forward = new();

    // A move is under way: its leave guard, the page being made, Hidden and
    // Shown. Another move is refused meanwhile.
    private bool _moving;

    // The shortcut names are the PC's unless the shell gives others (macOS
    // design MC4a).
    public Navigator(PageCatalog catalog, ILibrarySession session, IInteractions interactions, IUiDispatcher dispatcher, IDebouncer debouncer, ShortcutNames? shortcutNames = null, RecoveryDrafts? recovery = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(session);
        _catalog = catalog;
        _session = session;
        // The one gate of the app (Stage panel design 2.6) and the one busy
        // flag: made here, where the services every page is given are made,
        // from the same session.
        Services = new ShellServices(session, interactions, this, dispatcher, debouncer, new OnlineGate(session), shortcutNames ?? ShortcutNames.Pc, new LibraryBusy(session), recovery);
    }

    private enum Move
    {
        Refused,
        Stayed,
        Moved,
    }

    // Raised once a move has changed the page shown or its request (a new
    // section of the manuscript shown included), with both history stacks
    // already updated; never for a refusal or for the request already shown.
    // It is raised while the move is still under way, so a handler cannot
    // switch pages: the shell only reports the change to the page host.
    public event EventHandler? CurrentChanged;

    // What each page's factory is given.
    public ShellServices Services { get; }

    public PageRequest? Current { get; private set; }

    public IPage? CurrentPage { get; private set; }

    public IReadOnlyList<PageRequest> BackHistory => [.. _back];

    public IReadOnlyList<PageRequest> ForwardHistory => [.. _forward];

    public PageKey Origin { get; private set; } = PageKey.Board;

    // Whatever else holds the window, read live: the shell's update while it
    // installs. Every move is refused then, as while library work runs.
    public Func<bool>? Held { get; set; }

    public PageRequest? BackTarget => _back.FirstOrDefault(IsHeld);

    // Whether the page is one the navigator made and keeps, to show again on
    // the next visit; false for a page made afresh on each visit.
    public bool Keeps(IPage page) => _kept.ContainsValue(page);

    // Refused at once, with no text, while library work runs (library save
    // window design W-3): today's window was disabled then, so no page could
    // change (Form1.LibraryWork.vb RunLibraryWork).
    public async Task<bool> GoAsync(PageRequest request, bool recordHistory = true)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_moving || _session.IsWorking || Held?.Invoke() == true)
        {
            return false;
        }

        _moving = true;
        try
        {
            PageRequest? left = Current;
            Move move = await MoveAsync(request);
            if (move == Move.Moved && recordHistory && left is not null)
            {
                _back.Push(left);
                _forward.Clear();
            }

            if (!Equals(left, Current))
            {
                CurrentChanged?.Invoke(this, EventArgs.Empty);
            }

            return move != Move.Refused;
        }
        finally
        {
            _moving = false;
        }
    }

    public Task<bool> GoBackAsync() => WalkAsync(_back, _forward);

    public Task<bool> GoForwardAsync() => WalkAsync(_forward, _back);

    public IPage? KeptPage(PageKey key)
    {
        PageCatalogRow? row = _catalog.Rows.FirstOrDefault(candidate => candidate.Key == key);
        return row is { Kept: true } ? PageFor(row) : null;
    }

    // Back or Forward: the first entry still held is taken, the entries
    // skipped on the way (manuscripts since deleted) go with it, and the
    // page left goes on the other stack. A refusal leaves both as they were.
    // Today's GoBack, GoForward and PopExisting (Form1.Shell.vb:777-821).
    // Refused first while library work runs, before the stacks are read
    // against the library's manuscripts, which a save is changing.
    private async Task<bool> WalkAsync(Stack<PageRequest> from, Stack<PageRequest> to)
    {
        if (_moving || _session.IsWorking || Held?.Invoke() == true)
        {
            return false;
        }

        int skipped = 0;
        PageRequest? target = null;
        foreach (PageRequest entry in from)
        {
            if (IsHeld(entry))
            {
                target = entry;
                break;
            }

            skipped++;
        }

        if (target is null)
        {
            return false;
        }

        _moving = true;
        try
        {
            PageRequest? left = Current;
            if (await MoveAsync(target) == Move.Refused)
            {
                return false;
            }

            for (int i = 0; i <= skipped; i++)
            {
                from.Pop();
            }

            if (left is not null)
            {
                to.Push(left);
            }

            if (!Equals(left, Current))
            {
                CurrentChanged?.Invoke(this, EventArgs.Empty);
            }

            return true;
        }
        finally
        {
            _moving = false;
        }
    }

    // One switch, history aside. The page shown, asked again, only takes a
    // new section (3.1 row 17); otherwise the page shown is asked whether it
    // may be left, the page asked for is made, the page left is hidden, and
    // the page asked for is shown.
    private async Task<Move> MoveAsync(PageRequest request)
    {
        PageCatalogRow row = _catalog.Find(request.Page);
        if (Current is { } here && CurrentPage is { } shown && request.SamePlace(here))
        {
            if (request != here)
            {
                Current = request;
                shown.Shown(request);
            }

            return Move.Stayed;
        }

        IPage? leaving = CurrentPage;
        if (leaving is not null && !await leaving.CanLeaveAsync())
        {
            return Move.Refused;
        }

        // A save started during the page's question (its own Save among the
        // answers) is waited for, and the move goes on only right after a
        // check, in this turn, that no work runs (design W-3). With nothing
        // running nothing is awaited, so the first move ends at once.
        while (_session.IsWorking)
        {
            await LibraryWork.WhenIdleAsync(_session);
        }

        // The page is made before the page left is hidden, so a factory that
        // throws leaves the page shown as it was, never hidden while shown.
        IPage page = PageFor(row);
        leaving?.Hidden();
        if (request.Page == PageKey.Manuscript && Current is { } from && from.Page != PageKey.Manuscript)
        {
            Origin = from.Page;
        }

        Current = request;
        CurrentPage = page;
        page.Shown(request);
        return Move.Moved;
    }

    private IPage PageFor(PageCatalogRow row)
    {
        if (row.Kept && _kept.TryGetValue(row.Key, out IPage? kept))
        {
            return kept;
        }

        IPage page = row.Make(Services)
            ?? throw new InvalidOperationException($"The catalog's factory for {row.Key} made no page.");
        if (row.Kept)
        {
            _kept[row.Key] = page;
        }

        return page;
    }

    // A history entry can still be shown: any page but a manuscript the
    // library no longer holds (3.1 row 20).
    private bool IsHeld(PageRequest entry) =>
        entry.Page != PageKey.Manuscript
        || _session.Manuscripts.Any(manuscript => manuscript is not null && manuscript.Id == entry.ManuscriptId);
}
