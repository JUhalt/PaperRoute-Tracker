namespace PaperRoute.ViewModels.Settings.About;

// The words of the button that opens and closes the About and Diagnostics
// sections on the General tab (#435, build 20, ABOUTDIAG). Today each was a
// window of its own; on the page each opens in place, under its line, so the
// tab still fits the window without a scroll bar while both are closed (#375).
public static class SectionToggle
{
    public const string ShowText = "Show";
    public const string HideText = "Hide";
}
