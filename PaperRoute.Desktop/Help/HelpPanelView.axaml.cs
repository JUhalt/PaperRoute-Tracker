using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Help;
using PaperRoute.ViewModels.Keys;

namespace PaperRoute.Desktop.Help;

// The Help panel's view (HelpPanelView.axaml), its data context the panel
// (HelpPanelViewModel). Its code is what a view alone can do: it draws the
// topic, scrolls to where the panel arrived and gives the keyboard to the
// topic there, marks the search's match, and takes the panel's keys: Esc
// closes it, Enter in the search box is Find Next and Ctrl+F (Command-F on a
// Mac) goes to that box, as in 1.0.x's window (HelpForm.ProcessCmdKey), the
// arrows and Page keys scroll the topic, and the copy key in the topic
// copies what is selected or, with nothing selected, all of it.
public partial class HelpPanelView : UserControl
{
    // A line of the topic, for the arrow keys.
    private const double LineStep = 48;

    // Room kept over a heading or a match that is scrolled to.
    private const double RoomAbove = 8;

    private readonly KeyBinding _findKey;
    private HelpPanelViewModel? _panel;

    // Whether the control that had the keyboard before the topic was drawn
    // again showed it, for the control that takes it next.
    private bool _showsFocus;

    public HelpPanelView()
    {
        InitializeComponent();
        MacScreenReader.MarkHeading(HelpTitle, MacScreenReader.Applies);
        _findKey = new KeyBinding { Command = new RelayCommand(FocusTheSearch) };
        KeyBindings.Add(_findKey);
        UseKeys(KeyStyle.Pc);
        DataContextChanged += (_, _) => Follow(DataContext as HelpPanelViewModel);
        AddHandler(SelectableTextBlock.CopyingToClipboardEvent, OnCopying);
        AddHandler(KeyDownEvent, OnPanelKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        HelpFindBox.AddHandler(KeyDownEvent, OnFindKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        HelpReading.AddHandler(KeyDownEvent, OnReadingCopyKey, RoutingStrategies.Tunnel);
        HelpReading.AddHandler(KeyDownEvent, OnReadingKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        HelpReading.ScrollChanged += (_, _) =>
        {
            if (_panel is { IsOpen: true } panel)
            {
                panel.Position = HelpReading.Offset.Y;
            }
        };
    }

    // The key of the search box in a key style: the window's own (ShellKeys).
    public void UseKeys(KeyStyle style) =>
        _findKey.Gesture = new KeyGesture(Key.F, style == KeyStyle.Mac ? KeyModifiers.Meta : KeyModifiers.Control);

    // Shows where the panel arrived last: for a panel just put on the screen,
    // with whether the control that had the keyboard showed it.
    public void ShowArrival(bool showsFocus)
    {
        _showsFocus = showsFocus;
        Arrive();
    }

    private void Follow(HelpPanelViewModel? panel)
    {
        if (_panel is not null)
        {
            _panel.PropertyChanged -= OnPanelChanged;
            _panel.Arrived -= OnArrived;
            _panel.FindRequested -= OnFindRequested;
        }

        _panel = panel;
        if (panel is not null)
        {
            panel.PropertyChanged += OnPanelChanged;
            panel.Arrived += OnArrived;
            panel.FindRequested += OnFindRequested;
            HelpTopic.Show(panel.Topic, panel.FollowLinkCommand);
        }
    }

    private void OnPanelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HelpPanelViewModel.Topic) && _panel is { } panel)
        {
            HelpTopic.Show(panel.Topic, panel.FollowLinkCommand);
        }
    }

    // Only a panel on the screen moves: one being opened is shown first
    // (ShowArrival).
    private void OnArrived(object? sender, EventArgs e)
    {
        if (IsEffectivelyVisible)
        {
            Arrive();
        }
    }

    private void Arrive()
    {
        if (_panel?.Arrival is not { } arrival)
        {
            return;
        }

        UpdateLayout();
        double to = arrival.Position;
        if (arrival.Text is { } text && HelpTopic.BlockOf(text) is { } block)
        {
            to = PlaceOf(block, arrival) - RoomAbove;
            if (arrival.Length > 0)
            {
                // A match in the middle of the view reads better than one at
                // its edge; a match already in view stays where it is.
                double top = HelpReading.Offset.Y;
                double bottom = top + HelpReading.Viewport.Height - LineStep;
                to = to >= top && to <= bottom ? top : to - (HelpReading.Viewport.Height / 3);
            }
        }

        ScrollTo(to);
        if (arrival.TakesKeyboard)
        {
            HelpReading.Focus(_showsFocus ? NavigationMethod.Tab : NavigationMethod.Unspecified);
        }
    }

    // How far down the topic a text's top is, or its match's, which it marks.
    private double PlaceOf(GuideTextBlock block, HelpArrival arrival)
    {
        double y = block.TranslatePoint(default, HelpTopic)?.Y ?? 0;
        if (arrival.Length > 0)
        {
            if (_marked is { } marked && !ReferenceEquals(marked, block))
            {
                marked.ClearSelection();
            }

            block.Select(arrival.Start, arrival.Length);
            _marked = block;
            y += block.TextLayout.HitTestTextPosition(block.SelectionStart).Y;
        }

        return y;
    }

    // The text whose match is marked.
    private GuideTextBlock? _marked;

    private void ScrollTo(double y)
    {
        double most = Math.Max(0, HelpReading.Extent.Height - HelpReading.Viewport.Height);
        HelpReading.Offset = new Vector(HelpReading.Offset.X, Math.Clamp(y, 0, most));
    }

    private void OnFindRequested(object? sender, EventArgs e) => FocusTheSearch();

    // The search box, its text selected to be typed over (HelpForm.vb).
    private void FocusTheSearch()
    {
        HelpFindBox.Focus(NavigationMethod.Tab);
        HelpFindBox.SelectAll();
    }

    // A link followed goes with the topic it was in, so whether the keyboard
    // brought the person to it is kept here, for the topic it opens.
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        _showsFocus = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
    }

    private void OnPanelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && _panel is { } panel)
        {
            e.Handled = true;
            panel.CloseCommand.Execute(null);
        }
    }

    private void OnFindKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && _panel is { } panel)
        {
            e.Handled = true;
            panel.FindNextCommand.Execute(null);
        }
    }

    // The copy key anywhere in the topic, a link or a paragraph clicked in
    // too: the part selected in that paragraph, else the match Find marked
    // (as 1.0.x's guide selected it), else the whole topic. On its way down,
    // as a paragraph with nothing selected takes the key and copies nothing.
    private void OnReadingCopyKey(object? sender, KeyEventArgs e)
    {
        if (Copies(e) && CopiesFrom(e.Source))
        {
            e.Handled = true;
            CopyFrom(e.Source);
        }
    }

    // Whether the copy key copies from a control: anywhere in the topic.
    public bool CopiesFrom(object? focused) =>
        _panel is { Topic: not null } && focused is Visual at && (ReferenceEquals(at, HelpReading) || HelpReading.IsVisualAncestorOf(at));

    // What the copy key does with the keyboard on that control; a Mac's
    // Edit > Copy asks for the same (TextEditing).
    public void CopyFrom(object? focused)
    {
        if (_panel is not { Topic: { } topic } panel)
        {
            return;
        }

        if (focused is GuideTextBlock { HasSelection: true } selected)
        {
            CopyPart(selected);
        }
        else if (_marked is { HasSelection: true } marked && HelpTopic.IsVisualAncestorOf(marked))
        {
            CopyPart(marked);
        }
        else
        {
            CopyAll(panel, topic);
        }
    }

    // The topic is read, not edited: the keys scroll it.
    private void OnReadingKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        double page = Math.Max(LineStep, HelpReading.Viewport.Height - LineStep);
        double? to = e.Key switch
        {
            Key.Down => HelpReading.Offset.Y + LineStep,
            Key.Up => HelpReading.Offset.Y - LineStep,
            Key.PageDown => HelpReading.Offset.Y + page,
            Key.PageUp => HelpReading.Offset.Y - page,
            Key.Home => 0,
            Key.End => HelpReading.Extent.Height,
            _ => null,
        };
        if (to is double y)
        {
            ScrollTo(y);
            e.Handled = true;
        }
    }

    private static bool Copies(KeyEventArgs e) =>
        Application.Current?.PlatformSettings?.HotkeyConfiguration.Copy.Any(gesture => gesture.Matches(e)) == true;

    private async void CopyAll(HelpPanelViewModel panel, GuideTopic topic) => panel.SayCopied(await CopyAsync(topic.PlainText()));

    // Copy in a paragraph's own menu.
    private void OnCopying(object? sender, RoutedEventArgs e)
    {
        if (e.Source is GuideTextBlock text)
        {
            e.Handled = true;
            CopyPart(text);
        }
    }

    // A selected part copied: the guide's words, the links' too, which the
    // drawn text alone has no letters for (GuideTextBlock).
    private async void CopyPart(GuideTextBlock text)
    {
        if (!await CopyAsync(text.SelectedGuideText()))
        {
            _panel?.SayCopied(false);
        }
    }

    // False when another program holds the clipboard, as the manuscript
    // page's Copy Citation answers.
    private async Task<bool> CopyAsync(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return false;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Runtime.InteropServices.ExternalException or TimeoutException)
        {
            return false;
        }
    }
}
