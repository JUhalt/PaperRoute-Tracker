using System.Text;
using System.Windows.Input;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using PaperRoute.ViewModels.Help;

namespace PaperRoute.Desktop.Help;

// One text of the guide drawn as the Help panel shows it: plain, bold and
// code words, and each link a button of its own inside the line, so that Tab
// reaches it and Enter follows it. The text can be selected with the pointer
// and copied (Ctrl+C or its menu); it is no Tab stop, as a topic holds
// many of them.
//
// A link stands in the drawn text as one place, so a place in the guide's
// text and a place in the drawing differ after a link: Drawn and Selected
// change one into the other, for the search's match and for what is copied.
public sealed class GuideTextBlock : SelectableTextBlock
{
    private readonly GuideText _guideText;

    public GuideTextBlock(GuideText text, ICommand follow)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(follow);
        _guideText = text;
        Classes.Add("guide-text");
        IsTabStop = false;
        foreach (GuideSpan span in text.Spans)
        {
            if (span.Link is { } link)
            {
                Inlines!.Add(new InlineUIContainer(new GuideLink(span, link, follow)) { BaselineAlignment = BaselineAlignment.Baseline });
            }
            else
            {
                var run = new Run(span.Text);
                if (span.IsBold)
                {
                    run.FontWeight = FontWeight.Bold;
                }

                if (span.IsCode)
                {
                    run.Classes.Add("guide-code");
                }

                Inlines!.Add(run);
            }
        }
    }

    // Its styles are a selectable text's.
    protected override Type StyleKeyOverride => typeof(SelectableTextBlock);

    public GuideText GuideText => _guideText;

    public bool HasSelection => SelectionStart != SelectionEnd;

    // Selects a part of the guide's text, as Find Next shows its match.
    public void Select(int start, int length)
    {
        SelectionStart = Drawn(start, end: false);
        SelectionEnd = Drawn(start + length, end: true);
    }

    // What is selected, the links' words in it: what the panel copies (HelpPanelView).
    public string SelectedGuideText()
    {
        int from = Math.Min(SelectionStart, SelectionEnd);
        int to = Math.Max(SelectionStart, SelectionEnd);
        var selected = new StringBuilder();
        int at = 0;
        foreach (GuideSpan span in _guideText.Spans)
        {
            int length = span.Link is null ? span.Text.Length : 1;
            int first = Math.Max(from, at);
            int last = Math.Min(to, at + length);
            if (first < last)
            {
                selected.Append(span.Link is null ? span.Text[(first - at)..(last - at)] : span.Text);
            }

            at += length;
        }

        return selected.ToString();
    }

    // Where the drawing has a place of the guide's text; the end of a part
    // that ends inside a link is after the whole link.
    internal int Drawn(int place, bool end)
    {
        int text = 0;
        int drawn = 0;
        foreach (GuideSpan span in _guideText.Spans)
        {
            int next = text + span.Text.Length;
            if (end ? place <= next : place < next)
            {
                int inside = place - text;
                return drawn + (span.Link is null ? inside : end && inside > 0 ? 1 : 0);
            }

            text = next;
            drawn += span.Link is null ? span.Text.Length : 1;
        }

        return drawn;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new GuideTextPeer(this);

    // Read as its whole text, the links' words in it; each link is a child.
    private sealed class GuideTextPeer(GuideTextBlock owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string? GetNameCore() => owner._guideText.Text;
    }
}

// A link of the guide inside a line of text.
public sealed class GuideLink : Button
{
    private readonly TextBlock _words;

    public GuideLink(GuideSpan span, string target, ICommand follow)
    {
        ArgumentNullException.ThrowIfNull(span);
        Classes.Add("link");
        Classes.Add("guide-link-in-text");
        _words = new TextBlock { Text = span.Text };
        _words.Classes.Add("guide-link-words");
        if (span.IsBold)
        {
            _words.FontWeight = FontWeight.Bold;
        }

        Content = _words;
        Command = follow;
        CommandParameter = target;
        AutomationProperties.SetName(this, span.Text);
        AutomationProperties.SetControlTypeOverride(this, AutomationControlType.Hyperlink);
        AutomationProperties.SetAccessibilityView(_words, AccessibilityView.Raw);
    }

    protected override Type StyleKeyOverride => typeof(Button);

    // The link's words stand on the line's own baseline.
    protected override Avalonia.Size MeasureOverride(Avalonia.Size availableSize)
    {
        Avalonia.Size size = base.MeasureOverride(availableSize);
        TextBlock.SetBaselineOffset(this, _words.TextLayout.Baseline + Padding.Top + Margin.Top);
        return size;
    }
}
