using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace PaperRoute.Desktop.Styles;

// The Fluent bridge (decision 10; the harness and style design, part 3.3):
// Fluent's menus, tooltips, scroll bars and focus visuals draw in
// PaperRoute's colours in every theme, as the maintainer chose on
// 2026-11-28 (question 6, "all themes"), so a card's menu matches the card.
// Since #587 the parts Fluent draws in the system's accent colour are here
// too: check boxes, radio buttons, selected text, a drop-down's chosen item
// and the calendar, so a desktop's accent setting changes nothing in the app.
//
// One row for every colour key of fluent-colour-keys.txt (beside this file),
// the keys Fluent 12.1.6 reads in those parts: the token it takes, or "same
// as Fluent" with the reason. App.Initialize writes the rows into all four
// theme dictionaries of Tokens.axaml (Light, Dark and both contrast
// variants) once ContrastTheme has registered the contrast ones. An
// application looks in its own resources before its styles, so a key here
// wins over Fluent's. A key written only in Light and Dark would be found
// under contrast through the variants' inheritance, in the Light or Dark
// colour, so every row goes into all four.
//
// A brush row is the token's own brush object: it follows every change of
// the token, a contrast set's included, with nothing more to do. A colour row
// (a key Fluent defines as a Color, written as one) is a value copied from
// the token's brush, so ContrastTheme.Fill calls Refresh after each fill of
// a contrast dictionary; otherwise the row would keep the colours of the
// fallback set the dictionary was registered with.
//
// Under a contrast theme the hover fill is the window colour, which would
// hide a hovered menu item, so there a hovered or pressed item is drawn in
// the selection pair (the accent and the text on it), as Windows draws its
// own menus: the rows with a contrast token.
//
// A menu's separators are not a row: Fluent's Separator reads a key that
// many of its parts share, so a rule of Board.axaml draws a menu's separators
// in the card border instead (FluentPopupTests checks them).
//
// FluentBridgeTests holds the table to the list and to Fluent, in every
// variant; the style gallery shows each part so the legibility rules judge it.
public static class FluentBridge
{
    // Every row, in the list's order.
    public static IReadOnlyList<FluentBridgeRow> Rows { get; } =
    [
        // The drop-down list of a ComboBox: a menu's look, as the contrast
        // rules of Contrast.axaml already give it.
        Brush("ComboBoxDropDownBackground", "CardBackgroundBrush"),
        Brush("ComboBoxDropDownBorderBrush", "CardBorderBrush"),

        // A menu item: on the menu's card colour; hovered or pressed on the
        // hover fill, or in the selection pair under contrast.
        Same("MenuFlyoutItemBackground", "Transparent in Fluent: an item at rest shows the menu's own background, the card colour."),
        Same("MenuFlyoutItemBackgroundDisabled", "Transparent in Fluent: an off item shows the menu's own background, the card colour."),
        Brush("MenuFlyoutItemBackgroundPointerOver", "HoverBackgroundBrush", "AccentBrush"),
        Brush("MenuFlyoutItemBackgroundPressed", "HoverBackgroundBrush", "AccentBrush"),
        Brush("MenuFlyoutItemForeground", "PrimaryTextBrush"),
        Brush("MenuFlyoutItemForegroundDisabled", "MutedTextBrush"),
        Brush("MenuFlyoutItemForegroundPointerOver", "PrimaryTextBrush", "OnAccentTextBrush"),
        Brush("MenuFlyoutItemForegroundPressed", "PrimaryTextBrush", "OnAccentTextBrush"),
        Brush("MenuFlyoutItemKeyboardAcceleratorTextForeground", "SecondaryTextBrush"),
        Brush("MenuFlyoutItemKeyboardAcceleratorTextForegroundDisabled", "MutedTextBrush"),
        Brush("MenuFlyoutItemKeyboardAcceleratorTextForegroundPointerOver", "SecondaryTextBrush", "OnAccentTextBrush"),
        Brush("MenuFlyoutItemKeyboardAcceleratorTextForegroundPressed", "SecondaryTextBrush", "OnAccentTextBrush"),

        // The menu itself, as a card.
        Brush("MenuFlyoutPresenterBackground", "CardBackgroundBrush"),
        Brush("MenuFlyoutPresenterBorderBrush", "CardBorderBrush"),

        // A submenu's chevron, in the item's text colour.
        Brush("MenuFlyoutSubItemChevron", "PrimaryTextBrush"),
        Brush("MenuFlyoutSubItemChevronDisabled", "MutedTextBrush"),
        Brush("MenuFlyoutSubItemChevronPointerOver", "PrimaryTextBrush", "OnAccentTextBrush"),
        Brush("MenuFlyoutSubItemChevronPressed", "PrimaryTextBrush", "OnAccentTextBrush"),
        Brush("MenuFlyoutSubItemChevronSubMenuOpened", "PrimaryTextBrush", "OnAccentTextBrush"),

        // A scroll bar: the page's background behind it, its thumb in the
        // muted text colour, hovered or pressed in the secondary text colour,
        // its outlines (drawn at no thickness by Fluent today) in the card
        // border.
        Same("ScrollBarBackground", "Transparent in Fluent: the bar shows what lies beneath it, the page's own background."),
        Same("ScrollBarBackgroundPointerOver", "Transparent in Fluent: the expanded bar shows what lies beneath it, the page's own background."),
        Brush("ScrollBarBorderBrush", "CardBorderBrush"),
        Brush("ScrollBarButtonArrowForeground", "SecondaryTextBrush"),
        Brush("ScrollBarButtonArrowForegroundDisabled", "MutedTextBrush"),
        Brush("ScrollBarButtonArrowForegroundPointerOver", "SecondaryTextBrush"),
        Brush("ScrollBarButtonArrowForegroundPressed", "SecondaryTextBrush"),
        Same("ScrollBarButtonBackground", "Transparent in Fluent: a line button at rest shows the track beneath it."),
        Same("ScrollBarButtonBackgroundDisabled", "Fluent 12.1.6 reads it but defines none, so an off line button draws no background, as the Transparent of 12.2.1 does."),
        Brush("ScrollBarButtonBackgroundPointerOver", "BoardBackgroundBrush"),
        Brush("ScrollBarButtonBackgroundPressed", "HoverBackgroundBrush"),
        Brush("ScrollBarButtonBorderBrush", "CardBorderBrush"),
        Brush("ScrollBarButtonBorderBrushDisabled", "CardBorderBrush"),
        Brush("ScrollBarButtonBorderBrushPointerOver", "CardBorderBrush"),
        Brush("ScrollBarButtonBorderBrushPressed", "CardBorderBrush"),
        Brush("ScrollBarForeground", "SecondaryTextBrush"),
        Brush("ScrollBarPanningThumbBackground", "MutedTextBrush"),
        Colour("ScrollBarThumbBackgroundColor", "MutedTextBrush"),
        Brush("ScrollBarThumbFillDisabled", "MutedTextBrush"),
        Brush("ScrollBarThumbFillPointerOver", "SecondaryTextBrush"),
        Brush("ScrollBarThumbFillPressed", "SecondaryTextBrush"),
        Brush("ScrollBarTrackFill", "BoardBackgroundBrush"),
        Brush("ScrollBarTrackFillPointerOver", "BoardBackgroundBrush"),
        Brush("ScrollBarTrackStroke", "CardBorderBrush"),
        Brush("ScrollBarTrackStrokePointerOver", "CardBorderBrush"),

        // Fluent's default focus frame (AdornerLayer), for a control with no
        // focus ring of its own: the hyperlink colour, inside a line of the
        // card colour, as the trial's own focus rings are drawn.
        Brush("SystemControlFocusVisualPrimaryBrush", "AccentSecondaryBrush"),
        Brush("SystemControlFocusVisualSecondaryBrush", "CardBackgroundBrush"),

        // A tooltip, as a card.
        Brush("ToolTipBackground", "CardBackgroundBrush"),
        Brush("ToolTipBorderBrush", "CardBorderBrush"),
        Brush("ToolTipForeground", "PrimaryTextBrush"),

        // The system's accent colour and its shades (SystemAccentColors),
        // which Fluent takes from the person's desktop: PaperRoute's own
        // accent on every system, so that setting never shows in the app.
        Colour("SystemAccentColor", "AccentBrush"),
        Colour("SystemAccentColorDark1", "AccentBrush"),
        Colour("SystemAccentColorDark2", "AccentBrush"),
        Colour("SystemAccentColorDark3", "AccentBrush"),
        Colour("SystemAccentColorLight1", "AccentBrush"),
        Colour("SystemAccentColorLight2", "AccentBrush"),
        Colour("SystemAccentColorLight3", "AccentBrush"),
        Brush("SystemControlHighlightAccentBrush", "AccentBrush"),
        Brush("TextControlSelectionHighlightColor", "AccentBrush"),

        // A check box: framed in the secondary text colour while empty, and
        // filled with the accent, its mark in the text on it, once ticked or
        // mixed; under contrast its frame is the window's text (R9).
        Brush("CheckBoxCheckBackgroundFillChecked", "AccentBrush"),
        Brush("CheckBoxCheckBackgroundFillCheckedDisabled", "MutedTextBrush"),
        Brush("CheckBoxCheckBackgroundFillCheckedPointerOver", "AccentBrush"),
        Brush("CheckBoxCheckBackgroundFillCheckedPressed", "AccentBrush"),
        Brush("CheckBoxCheckBackgroundFillIndeterminate", "AccentBrush"),
        Brush("CheckBoxCheckBackgroundFillIndeterminateDisabled", "MutedTextBrush"),
        Brush("CheckBoxCheckBackgroundFillIndeterminatePointerOver", "AccentBrush"),
        Brush("CheckBoxCheckBackgroundFillIndeterminatePressed", "AccentBrush"),
        Brush("CheckBoxCheckBackgroundFillUncheckedPressed", "HoverBackgroundBrush"),
        Brush("CheckBoxCheckBackgroundStrokeCheckedDisabled", "MutedTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeCheckedPointerOver", "AccentBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeCheckedPressed", "AccentBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeIndeterminate", "AccentBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeIndeterminateDisabled", "MutedTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeIndeterminatePointerOver", "AccentBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeIndeterminatePressed", "AccentBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeUnchecked", "SecondaryTextBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeUncheckedDisabled", "MutedTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeUncheckedPointerOver", "SecondaryTextBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckBackgroundStrokeUncheckedPressed", "SecondaryTextBrush", "PrimaryTextBrush"),
        Brush("CheckBoxCheckGlyphForegroundChecked", "OnAccentTextBrush"),
        Brush("CheckBoxCheckGlyphForegroundCheckedDisabled", "CardBackgroundBrush"),
        Brush("CheckBoxCheckGlyphForegroundCheckedPointerOver", "OnAccentTextBrush"),
        Brush("CheckBoxCheckGlyphForegroundCheckedPressed", "OnAccentTextBrush"),
        Brush("CheckBoxCheckGlyphForegroundIndeterminate", "OnAccentTextBrush"),
        Brush("CheckBoxCheckGlyphForegroundIndeterminateDisabled", "CardBackgroundBrush"),
        Brush("CheckBoxCheckGlyphForegroundIndeterminatePointerOver", "OnAccentTextBrush"),
        Brush("CheckBoxCheckGlyphForegroundIndeterminatePressed", "OnAccentTextBrush"),

        // A radio button, as a check box.
        Brush("RadioButtonCheckGlyphFill", "OnAccentTextBrush"),
        Brush("RadioButtonCheckGlyphFillDisabled", "CardBackgroundBrush"),
        Brush("RadioButtonCheckGlyphFillPointerOver", "OnAccentTextBrush"),
        Brush("RadioButtonCheckGlyphFillPressed", "OnAccentTextBrush"),
        Brush("RadioButtonOuterEllipseCheckedFill", "AccentBrush"),
        Brush("RadioButtonOuterEllipseCheckedFillDisabled", "MutedTextBrush"),
        Brush("RadioButtonOuterEllipseCheckedFillPointerOver", "AccentBrush"),
        Brush("RadioButtonOuterEllipseCheckedFillPressed", "AccentBrush"),
        Brush("RadioButtonOuterEllipseCheckedStroke", "AccentBrush", "PrimaryTextBrush"),
        Brush("RadioButtonOuterEllipseCheckedStrokeDisabled", "MutedTextBrush"),
        Brush("RadioButtonOuterEllipseCheckedStrokePointerOver", "AccentBrush", "PrimaryTextBrush"),
        Brush("RadioButtonOuterEllipseCheckedStrokePressed", "AccentBrush", "PrimaryTextBrush"),
        Brush("RadioButtonOuterEllipseFillPressed", "HoverBackgroundBrush"),
        Brush("RadioButtonOuterEllipseStroke", "SecondaryTextBrush", "PrimaryTextBrush"),
        Brush("RadioButtonOuterEllipseStrokeDisabled", "MutedTextBrush"),
        Brush("RadioButtonOuterEllipseStrokePointerOver", "SecondaryTextBrush", "PrimaryTextBrush"),
        Brush("RadioButtonOuterEllipseStrokePressed", "SecondaryTextBrush", "PrimaryTextBrush"),

        // The pointed row of an open drop-down list, as a menu's; under
        // contrast the selection pair, as the rules of Contrast.axaml have it.
        Brush("ComboBoxItemBackgroundPointerOver", "HoverBackgroundBrush", "AccentBrush"),
        Brush("ComboBoxItemBackgroundPressed", "HoverBackgroundBrush", "AccentBrush"),
        Brush("ComboBoxItemForegroundPointerOver", "PrimaryTextBrush", "OnAccentTextBrush"),
        Brush("ComboBoxItemForegroundPressed", "PrimaryTextBrush", "OnAccentTextBrush"),

        // The chosen item of an open drop-down list, as a chosen row; under
        // contrast the selection pair, as the rules of Contrast.axaml have it.
        Brush("ComboBoxItemBackgroundSelected", "AccentMutedBackgroundBrush", "AccentBrush"),
        Brush("ComboBoxItemBackgroundSelectedPointerOver", "AccentMutedBackgroundBrush", "AccentBrush"),
        Brush("ComboBoxItemBackgroundSelectedPressed", "AccentMutedBackgroundBrush", "AccentBrush"),
        Brush("ComboBoxItemForegroundSelected", "PrimaryTextBrush", "OnAccentTextBrush"),
        Brush("ComboBoxItemForegroundSelectedPointerOver", "PrimaryTextBrush", "OnAccentTextBrush"),
        Brush("ComboBoxItemForegroundSelectedPressed", "PrimaryTextBrush", "OnAccentTextBrush"),

        // The list of suggestions under a text box, as a drop-down list.
        Brush("AutoCompleteBoxSuggestionsListBackground", "CardBackgroundBrush"),
        Brush("AutoCompleteBoxSuggestionsListBorderBrush", "CardBorderBrush"),

        // The date box's calendar: today and the chosen day.
        Brush("CalendarViewSelectedBorderBrush", "AccentBrush"),
        Brush("CalendarViewSelectedHoverBorderBrush", "AccentBrush"),
        Brush("CalendarViewSelectedPressedBorderBrush", "AccentBrush"),
        Brush("CalendarViewTodayForeground", "OnAccentTextBrush"),
    ];

    // Writes every row into each theme dictionary of Tokens.axaml (found
    // under the given resources): Light, Dark and the two contrast variants,
    // which ContrastTheme.Register must have added first. Call once, before
    // any control looks a key up (App.Initialize). Returns how many
    // dictionaries it wrote.
    public static int Apply(IResourceDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        IResourceDictionary tokens = ContrastTheme.FindTokens(resources)
            ?? throw new InvalidOperationException("No theme dictionary holds Light: Tokens.axaml is not merged.");
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark, ContrastTheme.HighContrastDark, ContrastTheme.HighContrastLight })
        {
            if (!tokens.ThemeDictionaries.TryGetValue(variant, out IThemeVariantProvider? provider) || provider is not IResourceDictionary)
            {
                throw new InvalidOperationException($"The {variant} dictionary is missing: Tokens.axaml defines Light and Dark, and ContrastTheme.Register adds the contrast ones first.");
            }
        }

        int written = 0;
        foreach (KeyValuePair<ThemeVariant, IThemeVariantProvider> entry in tokens.ThemeDictionaries)
        {
            if (entry.Value is IResourceDictionary dictionary)
            {
                Write(dictionary, ContrastTheme.IsContrast(entry.Key), coloursOnly: false);
                written++;
            }
        }

        return written;
    }

    // Writes the colour rows of a contrast dictionary again from its tokens'
    // current colours (ContrastTheme.Fill, after each fill). The brush rows
    // are the tokens' own brushes and follow by themselves.
    public static void Refresh(IResourceDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        Write(dictionary, contrast: true, coloursOnly: true);
    }

    private static void Write(IResourceDictionary dictionary, bool contrast, bool coloursOnly)
    {
        foreach (FluentBridgeRow row in Rows)
        {
            if (row.Kind == FluentBridgeKind.SameAsFluent || (coloursOnly && row.Kind != FluentBridgeKind.Colour))
            {
                continue;
            }

            string token = row.TokenIn(contrast)!;
            if (!dictionary.TryGetValue(token, out object? value) || value is not ISolidColorBrush brush)
            {
                throw new InvalidOperationException($"The Fluent bridge's row {row.FluentKey} names {token}, which this theme dictionary does not hold as a solid brush.");
            }

            dictionary[row.FluentKey] = row.Kind == FluentBridgeKind.Colour ? brush.Color : brush;
        }
    }

    private static FluentBridgeRow Brush(string fluentKey, string token, string? contrastToken = null) =>
        new(fluentKey, FluentBridgeKind.Brush, token, contrastToken, null);

    private static FluentBridgeRow Colour(string fluentKey, string token) =>
        new(fluentKey, FluentBridgeKind.Colour, token, null, null);

    private static FluentBridgeRow Same(string fluentKey, string reason) =>
        new(fluentKey, FluentBridgeKind.SameAsFluent, null, null, reason);
}

// What a row of the Fluent bridge writes: the token's brush, the token's
// colour (for a key Fluent defines as a Color), or nothing, Fluent's own
// value being kept for the reason the row gives.
public enum FluentBridgeKind
{
    Brush,
    Colour,
    SameAsFluent,
}

// One row of the Fluent bridge: Fluent's key, what it writes, the token it
// takes in Light and Dark, the token it takes under a contrast theme when
// that differs, and, for a key left as Fluent has it, why.
public sealed record FluentBridgeRow(string FluentKey, FluentBridgeKind Kind, string? Token, string? ContrastToken, string? Reason)
{
    // The token the row takes in a contrast dictionary or in Light and Dark;
    // none for a row left as Fluent has it.
    public string? TokenIn(bool contrast) => contrast && ContrastToken is not null ? ContrastToken : Token;
}
