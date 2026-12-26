using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.Desktop.Shell;

namespace PaperRoute.Desktop.Shared;

// A text for a screen reader alone: what changed, said once as the text
// changes (AutomationProperties.LiveSetting), for a change a person sees
// elsewhere. It is always there, since a reader says only the change of a
// text that is, and takes one pixel that draws nothing. While it is empty no
// reader is offered it.
//
// It is said once it has settled, as the status line is, and a reader is given
// the words it was told of until the next are said (#629): NVDA reads them a
// moment after it is told, and when a word typed quickly in a search gave two
// counts, it read the second one twice. On Linux the app itself tells Orca of
// each change, with the words in it (AtSpiFollower).
public sealed class SpokenText : TextBlock
{
    private readonly UiThreadDebouncer _settled = new(Dispatcher.UIThread);

    public SpokenText()
    {
        Width = 1;
        Height = 1;
        Opacity = 0;
        IsHitTestVisible = false;
    }

    // What a reader was told of last.
    public string Said { get; private set; } = string.Empty;

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new SpokenTextAutomationPeer(this);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        ArgumentNullException.ThrowIfNull(change);
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty)
        {
            return;
        }

        if (WindowVoice.For(this) is { SaysLines: true })
        {
            _settled.Restart(StatusLine.Settles, SayIt);
        }
        else
        {
            SayIt();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _settled.Stop();
        Said = Text ?? string.Empty;
        base.OnDetachedFromVisualTree(e);
    }

    private void SayIt()
    {
        string text = Text ?? string.Empty;
        if (text != Said)
        {
            Said = text;
            (ControlAutomationPeer.FromElement(this) as SpokenTextAutomationPeer)?.SayIt();
        }
    }
}

public sealed class SpokenTextAutomationPeer(SpokenText owner) : ControlAutomationPeer(owner)
{
    private string Said => ((SpokenText)Owner).Said;

    private bool SaysSomething => !string.IsNullOrWhiteSpace(Said);

    public void SayIt() => RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, null, Said);

    protected override AutomationControlType GetAutomationControlTypeCore() =>
        SaysSomething ? AutomationControlType.Text : AutomationControlType.None;

    protected override string? GetNameCore() => Said;

    protected override bool IsContentElementCore() => SaysSomething;

    protected override bool IsControlElementCore() => SaysSomething;
}
