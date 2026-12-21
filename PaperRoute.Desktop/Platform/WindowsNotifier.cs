using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia.Threading;
using PaperRoute.ViewModels.Reminders;

namespace PaperRoute.Desktop.Platform;

// The start-up reminder's system notification on Windows (#432, build 17; the
// target map's row 97): 1.0.x's WindowsNotificationService
// (Services\WindowsNotificationService.vb:16-110) without Windows Forms. Today's
// NotifyIcon is a wrapper over the shell's Shell_NotifyIconW; this calls it
// directly, with today's values: an icon in the notification area with the
// system's information icon and the tip "PaperRoute", a balloon with the title
// (or "PaperRoute reminder" when blank) and the message, both trimmed, shown
// for 8 seconds, which Windows 10 and 11 show as a toast; the icon is taken
// away after 12 seconds, and every icon still there when the notifier is
// disposed (the main window's close, as today's FormClosed). The icon belongs
// to the main window's handle and asks for no messages, so nothing comes back
// to the window. The toast API itself would want an application identity
// this unpackaged app does not register and a package this project does not
// take, so the balloon is kept, as today's is.
//
// Nothing is called off Windows, without a window handle, for a blank
// message, or once disposed: TryShow answers false. A system that refuses
// answers false too, as today's Catch does.
public sealed class WindowsNotifier : INotifier, IDisposable
{
    // Today's values (WindowsNotificationService.vb:39-60).
    public const string IconTip = "PaperRoute";
    public const string BlankTitle = "PaperRoute reminder";
    public const int BalloonMilliseconds = 8000;
    public const int RemoveAfterMilliseconds = 12000;

    // NOTIFYICONDATAW's size in a 64-bit process, and in a 32-bit one.
    public const int DataSize64 = 976;
    public const int DataSize32 = 956;

    private const uint NimAdd = 0x0;
    private const uint NimDelete = 0x2;
    private const uint NifIcon = 0x2;
    private const uint NifTip = 0x4;
    private const uint NifInfo = 0x10;
    private const uint NiifInfo = 0x1;
    private const int IdiInformation = 32516;

    private readonly Func<IntPtr> _windowHandle;
    private readonly List<(IntPtr Window, uint Id)> _shown = [];
    private uint _nextId;
    private bool _disposed;

    // Over the handle of the window the icons belong to: the main window's,
    // read when a notification is shown.
    public WindowsNotifier(Func<IntPtr> windowHandle)
    {
        _windowHandle = windowHandle ?? throw new ArgumentNullException(nameof(windowHandle));
    }

    // The size the shell is told NOTIFYICONDATAW has in this process.
    public static int DataSize => Marshal.SizeOf<NotifyIconData>();

    // How many icons are in the notification area now.
    public int Showing => _shown.Count;

    public bool TryShow(string title, string message)
    {
        if (_disposed || string.IsNullOrWhiteSpace(message) || !OperatingSystem.IsWindows())
        {
            return false;
        }

        IntPtr window = _windowHandle();
        if (window == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            uint id = ++_nextId;
            NotifyIconData data = Data(window, id);
            data.Flags = NifIcon | NifTip | NifInfo;
            data.Icon = LoadIconW(IntPtr.Zero, new IntPtr(IdiInformation));
            data.Tip = IconTip;
            data.InfoTitle = string.IsNullOrWhiteSpace(title) ? BlankTitle : title.Trim();
            data.Info = message.Trim();
            data.Timeout = BalloonMilliseconds;
            data.InfoFlags = NiifInfo;
            if (!Shell_NotifyIconW(NimAdd, ref data))
            {
                return false;
            }

            _shown.Add((window, id));
            DispatcherTimer.RunOnce(() => Remove(window, id), TimeSpan.FromMilliseconds(RemoveAfterMilliseconds));
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach ((IntPtr window, uint id) in _shown.ToArray())
        {
            Remove(window, id);
        }
    }

    private void Remove(IntPtr window, uint id)
    {
        if (!_shown.Remove((window, id)) || !OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            NotifyIconData data = Data(window, id);
            _ = Shell_NotifyIconW(NimDelete, ref data);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or ExternalException)
        {
            // An icon that cannot be taken away goes with the window.
        }
    }

    private static NotifyIconData Data(IntPtr window, uint id) => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(),
        Window = window,
        Id = id,
        Tip = string.Empty,
        Info = string.Empty,
        InfoTitle = string.Empty,
    };

    // NOTIFYICONDATAW (shellapi.h), as NotifyIcon passes it.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public uint Flags;
        public uint CallbackMessage;
        public IntPtr Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Tip;
        public uint State;
        public uint StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string Info;
        public uint Timeout;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public IntPtr BalloonIcon;
    }

    [SupportedOSPlatform("windows")]
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);

    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr LoadIconW(IntPtr instance, IntPtr name);
}
