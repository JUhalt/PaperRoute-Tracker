using System.Runtime.InteropServices;

namespace PaperRoute.Desktop.Styles;

// Whether a Mac's "Increase contrast" (System Settings, Accessibility,
// Display) is on, asked of macOS itself.
//
// Avalonia 12.1.6 has a place for it in its colour report, but on a real Mac
// (macOS 26.7.3, pull request 547) the report did not say so. Its native
// library compares the name of the application's effective appearance with
// AppKit's high-contrast names. Apple gives those names only for
// bestMatchFromAppearancesWithNames, which that library does not call.
// Avalonia also keeps its last report until its own values differ, so reading
// it again does not help. NSWorkspace's
// accessibilityDisplayShouldIncreaseContrast is Apple's own answer to the
// question, and is read anew each time.
public static class MacIncreaseContrast
{
    private const string AppKitPath = "/System/Library/Frameworks/AppKit.framework/AppKit";

    // On or off; null when this is not a Mac or macOS could not be asked,
    // which leaves Avalonia's report alone to decide.
    public static bool? Read()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }

        try
        {
            // The app has AppKit loaded already; a headless test does not.
            if (!NativeLibrary.TryLoad(AppKitPath, out _))
            {
                return null;
            }

            IntPtr workspaceClass = NativeMethods.GetClass("NSWorkspace");
            IntPtr workspace = workspaceClass == IntPtr.Zero
                ? IntPtr.Zero
                : NativeMethods.SendForObject(workspaceClass, NativeMethods.GetSelector("sharedWorkspace"));
            return workspace == IntPtr.Zero
                ? null
                : NativeMethods.SendForBool(workspace, NativeMethods.GetSelector("accessibilityDisplayShouldIncreaseContrast")) != 0;
        }
        catch (Exception problem) when (problem is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    // objc_msgSend is declared once for each return type it is used with, as
    // Apple asks. A BOOL is one byte on both kinds of Mac.
    private static class NativeMethods
    {
        private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

        [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
        public static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
        public static extern IntPtr GetSelector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        public static extern IntPtr SendForObject(IntPtr receiver, IntPtr selector);

        [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
        public static extern byte SendForBool(IntPtr receiver, IntPtr selector);
    }
}