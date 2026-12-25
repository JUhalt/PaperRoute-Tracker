using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace PaperRoute.Desktop.Shared;

// A text for a screen reader alone: what changed, said once as the text
// changes (AutomationProperties.LiveSetting), for a change a person sees
// elsewhere. It is always there, since a reader says only the change of a
// text that is, and takes one pixel that draws nothing. While it is empty no
// reader is offered it.
public sealed class SpokenText : TextBlock
{
    public SpokenText()
    {
        Width = 1;
        Height = 1;
        Opacity = 0;
        IsHitTestVisible = false;
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new SpokenTextAutomationPeer(this);
}

public sealed class SpokenTextAutomationPeer(SpokenText owner) : TextBlockAutomationPeer(owner)
{
    protected override AutomationControlType GetAutomationControlTypeCore() =>
        SaysSomething() ? base.GetAutomationControlTypeCore() : AutomationControlType.None;

    protected override bool IsContentElementCore() => SaysSomething() && base.IsContentElementCore();

    protected override bool IsControlElementCore() => SaysSomething() && base.IsControlElementCore();

    private bool SaysSomething() => !string.IsNullOrWhiteSpace(Owner.Text);
}
