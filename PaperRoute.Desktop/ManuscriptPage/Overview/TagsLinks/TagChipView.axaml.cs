using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.TagsLinks;

// One tag's chip (TagChipView.axaml), its data context a TagChip. Besides its
// bindings it has the chip's menu and keys of today's chip
// (Controls\TagChips.vb:320-347): Delete and Backspace remove the tag; the
// menu holds Color, with the eight colours and the tag's own checked, and
// Remove Tag. Today the menu is the chip's context menu; here a press of the
// chip, Enter and Space open it too, so it is reached the same way on every
// system, beside a right-click, the menu key and Shift with F10. An item
// acts once its menu has closed. The tag's colour is the Board's class on
// its face (Chip.axaml).
public partial class TagChipView : UserControl
{
    private static readonly string[] s_paletteClasses = [.. TagChip.Colors.Select(choice => TagChip.ClassOf(choice.Color))];

    private readonly MenuItem _colorItem;
    private readonly MenuItem _removeItem;
    private TagChip? _chip;
    private bool _attached;

    public TagChipView()
    {
        InitializeComponent();

        // The items are made with the chip: a menu's first showing does not
        // show items added as it opens (DeadlineRowView).
        _colorItem = new MenuItem { Header = TagsLinksTexts.ColorMenuText };
        foreach (TagColorChoice choice in TagChip.Colors)
        {
            var item = new MenuItem { Header = choice.Name, Tag = choice, ToggleType = MenuItemToggleType.CheckBox };
            item.Click += (_, _) => Later(chip => chip.SetColor(choice.Color));
            _colorItem.Items.Add(item);
        }

        _removeItem = new MenuItem { Header = TagsLinksTexts.RemoveTagText };
        _removeItem.Click += (_, _) => Later(Remove);
        ChipMenu = new MenuFlyout();
        ChipMenu.Items.Add(_colorItem);
        ChipMenu.Items.Add(_removeItem);
        ChipMenu.Opening += (_, _) => ShowItems();
        TagButton.Flyout = ChipMenu;
        TagButton.KeyDown += OnChipKeyDown;
        TagButton.ContextRequested += OnContextRequested;
    }

    // The chip's menu: Color, then Remove Tag.
    public MenuFlyout ChipMenu { get; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Follow(DataContext as TagChip);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Follow(null);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_attached)
        {
            Follow(DataContext as TagChip);
        }
    }

    private static void Remove(TagChip chip)
    {
        if (chip.RemoveCommand.CanExecute(null))
        {
            chip.RemoveCommand.Execute(null);
        }
    }

    private void Follow(TagChip? chip)
    {
        if (_chip is not null)
        {
            _chip.PropertyChanged -= OnChipChanged;
        }

        _chip = chip;
        if (_chip is not null)
        {
            _chip.PropertyChanged += OnChipChanged;
        }

        ShowPalette();
    }

    private void OnChipChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TagChip.Palette))
        {
            ShowPalette();
        }
    }

    private void ShowPalette()
    {
        TagFace.Classes.RemoveAll(s_paletteClasses);
        if (_chip is not null)
        {
            TagFace.Classes.Add(_chip.PaletteClass);
        }

        ShowItems();
    }

    // Each opening shows the items as they are then: the tag's colour
    // checked, and all of them off while the tags cannot be changed.
    private void ShowItems()
    {
        bool on = _chip is { CanEdit: true };
        _colorItem.IsEnabled = on;
        _removeItem.IsEnabled = on;
        foreach (MenuItem item in _colorItem.Items.OfType<MenuItem>())
        {
            item.SetCurrentValue(MenuItem.IsCheckedProperty, _chip is not null && item.Tag is TagColorChoice choice && choice.Color == _chip.Palette);
        }
    }

    // The action runs once the menu has closed and given the keyboard back.
    private void Later(Action<TagChip> action)
    {
        if (_chip is not { } chip)
        {
            return;
        }

        Dispatcher.UIThread.Post(() => action(chip), DispatcherPriority.Background);
    }

    private void OnChipKeyDown(object? sender, KeyEventArgs e)
    {
        if (_chip is not { } chip)
        {
            return;
        }

        if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Delete or Key.Back)
        {
            Remove(chip);
            e.Handled = true;
        }
        else if ((e.Key == Key.Apps && e.KeyModifiers == KeyModifiers.None) || (e.Key == Key.F10 && e.KeyModifiers == KeyModifiers.Shift))
        {
            OpenMenu();
            e.Handled = true;
        }
    }

    // A right-click, and the system's own context-menu key.
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        OpenMenu();
        e.Handled = true;
    }

    private void OpenMenu()
    {
        if (!ChipMenu.IsOpen)
        {
            ChipMenu.ShowAt(TagButton);
        }
    }
}
