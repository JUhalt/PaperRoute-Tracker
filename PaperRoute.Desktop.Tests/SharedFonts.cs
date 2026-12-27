using System.Reflection;
using Avalonia;
using Avalonia.Media;

namespace PaperRoute.Desktop.Tests;

// One set of loaded fonts for every headless test (#600). With PerTest
// isolation each body gets a fresh application, and with it a font manager
// that loads the app's fonts anew and is disposed at the body's end. The
// toolkit (Avalonia 12.1.6) keeps a loaded typeface's shaping tables pinned
// after that, about 200 KB for each weight a body shows, so the heap of a
// whole run grew past 4 GB, and on GitHub's Apple silicon Mac past its memory:
// every full garbage collection there stopped the tests for 12 to 43 seconds.
// The app itself has one application and loads its fonts once.
//
// So the first body's font manager is kept, lent to each body, and put away
// before the application goes: what is disposed with it is the body's own.
internal static class SharedFonts
{
    private static readonly MethodInfo s_bind = (typeof(AvaloniaLocator).GetMethod("BindToSelf", BindingFlags.Public | BindingFlags.Instance)
        ?? throw new InvalidOperationException("AvaloniaLocator has no BindToSelf.")).MakeGenericMethod(typeof(FontManager));

    private static FontManager? s_fonts;

    // Runs on the dispatcher thread, inside the body's own application.
    public static T During<T>(Func<T> body)
    {
        FontManager own = FontManager.Current;
        if (s_fonts is null)
        {
            s_fonts = own;
            own = Another(own);
        }

        Bind(s_fonts);
        try
        {
            return body();
        }
        finally
        {
            Bind(own);
        }
    }

    // A font manager over the same platform fonts, for the first body's
    // application to dispose in place of the one that is kept.
    private static FontManager Another(FontManager fonts)
    {
        object platform = typeof(FontManager).GetProperty("PlatformImpl", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(fonts)
            ?? throw new InvalidOperationException("FontManager has no PlatformImpl.");
        return (FontManager)Activator.CreateInstance(typeof(FontManager), platform)!;
    }

    private static void Bind(FontManager fonts)
    {
        object locator = typeof(AvaloniaLocator).GetProperty("CurrentMutable", BindingFlags.Public | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("AvaloniaLocator has no CurrentMutable.");
        s_bind.Invoke(locator, [fonts]);
    }
}