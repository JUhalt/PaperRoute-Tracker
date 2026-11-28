using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PaperRoute.Desktop.Platform;

// The Security framework's SecItem calls on one generic-password item, by
// P/Invoke with CoreFoundation dictionaries (start-up design 2.7, pull request
// K3; the way Git Credential Manager calls the keychain). The item is found
// by its class, service and account; its data is the secret. The query names
// no keychain, so SecItemAdd writes to the user's default keychain (the login
// keychain) and the lookups search the user's keychain list. The macOS
// runner's keychain step makes a keychain of its own, the default and only
// one for the step, so CI never touches the runner's login keychain.
//
// Off macOS every call throws PlatformNotSupportedException, which MacKeychain
// reads as Unreachable. A failure message names what failed, never a value.
public sealed class MacSecurityFramework : IMacKeychainCalls
{
    public const string NotLoadable = "PaperRoute can't keep keys on this computer: the system's keychain could not be loaded.";

    private const string SecurityPath = "/System/Library/Frameworks/Security.framework/Security";
    private const string CoreFoundationPath = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    // kCFStringEncodingUTF8.
    private const uint Utf8 = 0x08000100;

    private static readonly Lazy<Symbols> s_symbols = new(Symbols.Load, LazyThreadSafetyMode.ExecutionAndPublication);

    public string? WhyNotLoadable()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return NotLoadable;
        }

        try
        {
            _ = s_symbols.Value;
            return null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return NotLoadable;
        }
    }

    public int CopyPassword(string service, string account, out byte[]? secret)
    {
        secret = null;
        if (!OperatingSystem.IsMacOS())
        {
            throw NotOnThisSystem();
        }

        Symbols s = s_symbols.Value;
        IntPtr serviceRef = IntPtr.Zero, accountRef = IntPtr.Zero, query = IntPtr.Zero, result = IntPtr.Zero;
        try
        {
            serviceRef = MakeString(service);
            accountRef = MakeString(account);
            query = MakeDictionary(
                s,
                [s.Class, s.Service, s.Account, s.ReturnData, s.MatchLimit],
                [s.GenericPassword, serviceRef, accountRef, s.True, s.MatchLimitOne]);
            int status = SecItemCopyMatching(query, out result);
            if (status == MacKeychain.Success && result != IntPtr.Zero && CFGetTypeID(result) == CFDataGetTypeID())
            {
                secret = CopyBytes(result);
            }

            return status;
        }
        finally
        {
            Release(result);
            Release(query);
            Release(accountRef);
            Release(serviceRef);
        }
    }

    public int AddPassword(string service, string account, byte[] secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (!OperatingSystem.IsMacOS())
        {
            throw NotOnThisSystem();
        }

        Symbols s = s_symbols.Value;
        IntPtr serviceRef = IntPtr.Zero, accountRef = IntPtr.Zero, data = IntPtr.Zero, attributes = IntPtr.Zero;
        try
        {
            serviceRef = MakeString(service);
            accountRef = MakeString(account);
            data = MakeData(secret);
            attributes = MakeDictionary(
                s,
                [s.Class, s.Service, s.Account, s.ValueData],
                [s.GenericPassword, serviceRef, accountRef, data]);
            return SecItemAdd(attributes, IntPtr.Zero);
        }
        finally
        {
            Release(attributes);
            Release(data);
            Release(accountRef);
            Release(serviceRef);
        }
    }

    public int UpdatePassword(string service, string account, byte[] secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (!OperatingSystem.IsMacOS())
        {
            throw NotOnThisSystem();
        }

        Symbols s = s_symbols.Value;
        IntPtr serviceRef = IntPtr.Zero, accountRef = IntPtr.Zero, data = IntPtr.Zero, query = IntPtr.Zero, changes = IntPtr.Zero;
        try
        {
            serviceRef = MakeString(service);
            accountRef = MakeString(account);
            data = MakeData(secret);
            query = MakeDictionary(s, [s.Class, s.Service, s.Account], [s.GenericPassword, serviceRef, accountRef]);
            changes = MakeDictionary(s, [s.ValueData], [data]);
            return SecItemUpdate(query, changes);
        }
        finally
        {
            Release(changes);
            Release(query);
            Release(data);
            Release(accountRef);
            Release(serviceRef);
        }
    }

    public int DeletePassword(string service, string account)
    {
        if (!OperatingSystem.IsMacOS())
        {
            throw NotOnThisSystem();
        }

        Symbols s = s_symbols.Value;
        IntPtr serviceRef = IntPtr.Zero, accountRef = IntPtr.Zero, query = IntPtr.Zero;
        try
        {
            serviceRef = MakeString(service);
            accountRef = MakeString(account);
            query = MakeDictionary(s, [s.Class, s.Service, s.Account], [s.GenericPassword, serviceRef, accountRef]);
            return SecItemDelete(query);
        }
        finally
        {
            Release(query);
            Release(accountRef);
            Release(serviceRef);
        }
    }

    private static PlatformNotSupportedException NotOnThisSystem() => new("The Security framework is only on macOS.");

    [SupportedOSPlatform("macos")]
    private static IntPtr MakeString(string text)
    {
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        IntPtr made = CFStringCreateWithBytes(IntPtr.Zero, bytes, bytes.Length, Utf8, 0);
        return made != IntPtr.Zero ? made : throw new InvalidOperationException("CoreFoundation could not make a string for a keychain query.");
    }

    [SupportedOSPlatform("macos")]
    private static IntPtr MakeData(byte[] bytes)
    {
        IntPtr made = CFDataCreate(IntPtr.Zero, bytes, bytes.Length);
        return made != IntPtr.Zero ? made : throw new InvalidOperationException("CoreFoundation could not hold the data of a keychain item.");
    }

    [SupportedOSPlatform("macos")]
    private static IntPtr MakeDictionary(Symbols s, IntPtr[] keys, IntPtr[] values)
    {
        IntPtr made = CFDictionaryCreate(IntPtr.Zero, keys, values, keys.Length, s.KeyCallBacks, s.ValueCallBacks);
        return made != IntPtr.Zero ? made : throw new InvalidOperationException("CoreFoundation could not make a keychain query.");
    }

    [SupportedOSPlatform("macos")]
    private static byte[] CopyBytes(IntPtr data)
    {
        int length = checked((int)CFDataGetLength(data));
        byte[] bytes = new byte[length];
        if (length > 0)
        {
            Marshal.Copy(CFDataGetBytePtr(data), bytes, 0, length);
        }

        return bytes;
    }

    [SupportedOSPlatform("macos")]
    private static void Release(IntPtr reference)
    {
        if (reference != IntPtr.Zero)
        {
            CFRelease(reference);
        }
    }

    [SupportedOSPlatform("macos")]
    [DllImport(SecurityPath)]
    private static extern int SecItemCopyMatching(IntPtr query, out IntPtr result);

    [SupportedOSPlatform("macos")]
    [DllImport(SecurityPath)]
    private static extern int SecItemAdd(IntPtr attributes, IntPtr result);

    [SupportedOSPlatform("macos")]
    [DllImport(SecurityPath)]
    private static extern int SecItemUpdate(IntPtr query, IntPtr attributesToUpdate);

    [SupportedOSPlatform("macos")]
    [DllImport(SecurityPath)]
    private static extern int SecItemDelete(IntPtr query);

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern IntPtr CFStringCreateWithBytes(IntPtr allocator, byte[] bytes, nint length, uint encoding, byte isExternalRepresentation);

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern IntPtr CFDataCreate(IntPtr allocator, byte[] bytes, nint length);

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern nint CFDataGetLength(IntPtr data);

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern IntPtr CFDataGetBytePtr(IntPtr data);

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern nuint CFDataGetTypeID();

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern nuint CFGetTypeID(IntPtr reference);

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern IntPtr CFDictionaryCreate(IntPtr allocator, IntPtr[] keys, IntPtr[] values, nint count, IntPtr keyCallBacks, IntPtr valueCallBacks);

    [SupportedOSPlatform("macos")]
    [DllImport(CoreFoundationPath)]
    private static extern void CFRelease(IntPtr reference);

    // The framework's constant keys and values, read once from its exports.
    private sealed record Symbols(
        IntPtr Class,
        IntPtr GenericPassword,
        IntPtr Service,
        IntPtr Account,
        IntPtr ValueData,
        IntPtr ReturnData,
        IntPtr MatchLimit,
        IntPtr MatchLimitOne,
        IntPtr True,
        IntPtr KeyCallBacks,
        IntPtr ValueCallBacks)
    {
        public static Symbols Load()
        {
            IntPtr security = NativeLibrary.Load(SecurityPath);
            IntPtr coreFoundation = NativeLibrary.Load(CoreFoundationPath);
            return new Symbols(
                Constant(security, "kSecClass"),
                Constant(security, "kSecClassGenericPassword"),
                Constant(security, "kSecAttrService"),
                Constant(security, "kSecAttrAccount"),
                Constant(security, "kSecValueData"),
                Constant(security, "kSecReturnData"),
                Constant(security, "kSecMatchLimit"),
                Constant(security, "kSecMatchLimitOne"),
                Constant(coreFoundation, "kCFBooleanTrue"),
                NativeLibrary.GetExport(coreFoundation, "kCFTypeDictionaryKeyCallBacks"),
                NativeLibrary.GetExport(coreFoundation, "kCFTypeDictionaryValueCallBacks"));
        }

        // An exported CFStringRef or CFBooleanRef: the export is the variable's
        // address, and the variable holds the reference.
        private static IntPtr Constant(IntPtr library, string name) => Marshal.ReadIntPtr(NativeLibrary.GetExport(library, name));
    }
}
