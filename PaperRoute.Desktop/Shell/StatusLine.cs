using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.Desktop.Shared;

namespace PaperRoute.Desktop.Shell;

// The status line's text, which a screen reader hears once it has settled
// (#442). Heard with NVDA on 2026-12-25: with two or three changes within a
// second ("Saving...", then "Saved locally") an older line was said again after
// the newest, so "Unsaved changes discarded." came straight after a save. The
// line draws each change at once, as before, and is said a moment after the
// last one, alone: the event carries no older text.
public sealed class StatusLine : TextBlock
{
    public static readonly TimeSpan Settles = TimeSpan.FromMilliseconds(300);

    private readonly UiThreadDebouncer _settled = new(Dispatcher.UIThread);

    // Whether a change waits to be said.
    public bool IsSettling { get; private set; }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    // The line's element, there once a reader has read the line. On Linux the
    // app itself says the line to Orca (AtSpiFollower), so there it is made with
    // the first change, which then settles too.
    private StatusLineAutomationPeer? Peer => (WindowVoice.For(this) is { SaysLines: false }
        ? ControlAutomationPeer.CreatePeerForElement(this)
        : ControlAutomationPeer.FromElement(this)) as StatusLineAutomationPeer;

    protected override AutomationPeer OnCreateAutomationPeer() => new StatusLineAutomationPeer(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty)
        {
            return;
        }

        if (IsLoaded)
        {
            WindowsReader.IsAboutToHear(this);
        }

        if (Peer is { } peer)
        {
            IsSettling = true;
            _settled.Restart(Settles, () =>
            {
                IsSettling = false;
                peer.SayIt();
            });
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _settled.Stop();
        IsSettling = false;
        base.OnDetachedFromVisualTree(e);
    }
}

public sealed class StatusLineAutomationPeer(StatusLine owner) : ControlAutomationPeer(owner)
{
    public void SayIt() => RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, null, GetName());

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

    protected override string GetClassNameCore() => nameof(TextBlock);

    protected override string? GetNameCore() => ((StatusLine)Owner).Text;
}