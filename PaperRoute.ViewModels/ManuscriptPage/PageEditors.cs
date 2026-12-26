using System.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage;

// One editor or panel of the page that joined the page's rule: the property
// of its list or card that holds it, whether it is open now, and what the
// page's other buttons say while they wait for it.
public sealed record PageEditor(INotifyPropertyChanged Owner, string Property, Func<bool> IsOpen, string Waits);

// The page's one rule for its inline editors (#424, build 9): one is open at
// a time, as each was a modal window in 1.0.x, which could not be left, and
// under which the manuscript could not be saved or closed.
//
// While an editor or panel is open, on whichever tab, every button of the
// page that opens another one, or that changes a list of the record, is off
// and says why in WhyWaits: so what is typed in one is never dropped, and
// never kept over what another just changed. What a person types into the
// page itself (the title, the stage, the tags, the Links card's boxes), the
// tabs and what only reads stay on, Export Markdown... included, whose text
// is a file's alone and which stays beside the one already open. Save,
// Discard and leaving the page ask each section, as before
// (IManuscriptSection.HasPendingInput and Problems).
//
// Each list or card joins with its own editor where it is made, and asks
// WhyWaits before it opens one; no part of the page names another's editor.
// An editor that is not joined fails OneEditorRuleTests.
public sealed class PageEditors
{
    private readonly List<PageEditor> _joined = [];

    // An editor opened or closed: every waiting button is read again.
    public event EventHandler? Changed;

    public IReadOnlyList<PageEditor> Joined => _joined;

    // The one open now, if any.
    public PageEditor? Open => _joined.FirstOrDefault(editor => editor.IsOpen());

    public bool IsAnyOpen => Open is not null;

    // Why a button of the page waits; empty while no editor is open.
    public string WhyWaits => Open?.Waits ?? string.Empty;

    // What a button says while it waits for an editor of that tab.
    public static string FinishOrCancel(string tab) => "Finish or cancel the open editor on the " + tab + " tab first.";

    // The same for a panel that writes a file, whose button is Close.
    public static string FinishOrClose(string tab) => "Finish or close the export on the " + tab + " tab first.";

    // The same for the packets' export, whose button is Cancel.
    public static string FinishOrCancelExport(string tab) => "Finish or cancel the export on the " + tab + " tab first.";

    // Why a button waits for the others than its own list's editor, for the
    // Authors section, which finishes its own open editor itself.
    internal string WhyWaitsBeside(PageEditor own) =>
        _joined.FirstOrDefault(editor => !ReferenceEquals(editor, own) && editor.IsOpen())?.Waits ?? string.Empty;

    // The editor held by owner's property joins. Its owner raises
    // PropertyChanged for that property whenever it opens or closes.
    internal PageEditor Join(INotifyPropertyChanged owner, string property, Func<bool> isOpen, string waits)
    {
        var editor = new PageEditor(owner, property, isOpen, waits);
        _joined.Add(editor);
        bool said = isOpen();
        owner.PropertyChanged += (_, e) =>
        {
            bool now = isOpen();
            if (e.PropertyName == property && now != said)
            {
                said = now;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        };
        return editor;
    }
}
