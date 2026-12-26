using System.Diagnostics;
using System.Reflection;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace PaperRoute.Desktop.Shared;

// Lets a screen reader on Windows hear a line that no one asked for yet (#442).
// Avalonia 12.1.6 tells Windows of a change only for an element it has made a
// UI Automation node for, and it makes the node when a reader first asks for
// the element. A reader seldom asks for a status line or for the window's
// voice, as neither takes the keyboard. Heard with NVDA on 2026-12-26: they
// were silent until something had read the whole window once.
//
// So the element is given its node just before it says something. The method
// that makes it is internal to Avalonia: where it is missing, or throws,
// nothing is done and the app is as it was without this. It is on only in the
// app itself on Windows; the tests give a method of their own.
public static class WindowsReader
{
    private const string Library = "Avalonia.Win32.Automation";
    private const string Node = "Avalonia.Win32.Automation.AutomationNode";
    private const string Maker = "GetOrCreate";

    // What makes the node; null while this is off.
    public static Action<AutomationPeer>? Make { get; set; }

    // For the app's own start.
    public static void Register()
    {
        if (OperatingSystem.IsWindows())
        {
            Make = Find();
        }
    }

    // Avalonia's own maker of nodes, null where a version has none.
    public static Action<AutomationPeer>? Find()
    {
        try
        {
            MethodInfo? maker = Assembly.Load(Library).GetType(Node)?
                .GetMethod(Maker, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(AutomationPeer)]);
            return maker is null ? null : peer => maker.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [peer], null);
        }
        catch (Exception exception) when (exception is IOException or BadImageFormatException or AmbiguousMatchException)
        {
            return null;
        }
    }

    // Called before the element's name changes, so that the change is told.
    public static void IsAboutToHear(Control control)
    {
        if (Make is not { } make)
        {
            return;
        }

        try
        {
            make(ControlAutomationPeer.CreatePeerForElement(control));
        }
        catch (Exception exception)
        {
            // A reader hears less; a person must never lose the app for it.
            Make = null;
            Trace.WriteLine("Screen reader lines on Windows are off: " + exception.GetType().Name);
        }
    }
}
