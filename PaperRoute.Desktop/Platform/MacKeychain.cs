using ManuscriptPipeline;

namespace PaperRoute.Desktop.Platform;

// The macOS keyring (start-up design 2.7, pull request K3): one
// generic-password item in the person's login keychain, through the Security
// framework's SecItemCopyMatching, SecItemAdd and SecItemUpdate (the system
// calls are in MacSecurityFramework). Not the `security` tool: an item that
// tool makes trusts the tool, so any program that runs it could read the item.
// An app with no paid developer account can use only this file-based keychain;
// the data protection keychain needs a provisioning profile (Apple, TN3137).
//
// The keychain's access question. The file-based keychain lets a program read
// an item without asking when the program meets the item's access list, which
// it checks by the program's code signature. PaperRoute is signed ad hoc (as
// the .NET SDK signs a program built on a Mac) and not notarised, and "ad hoc
// signed code does not include a stable DR, and thus macOS is unable to tell
// that version N+1 of your app is the 'same code' as version N" (Quinn, Apple
// DTS, developer.apple.com/forums/thread/795739, 2025; also thread 732869).
// So the build that made the item reads it without a question, and after an
// update that changes the program's signature, the first key read asks the
// person once whether PaperRoute may use the item; Always Allow answers it
// until the next update. The maintainer accepted that question (the start-up
// design's question 2). A Deny reads as Refused, which never makes a new key.
//
// Every status code this maps is named below; any other reads as Refused, so
// an unknown answer never makes a new master key. Nothing here writes a log,
// and no exception it raises carries a secret.
public sealed class MacKeychain : IKeyring
{
    // The system's status codes (Security framework, SecBase.h; userCanceledErr
    // from MacErrors.h).
    public const int Success = 0;
    public const int ItemNotFound = -25300;
    public const int DuplicateItem = -25299;
    public const int InteractionNotAllowed = -25308;
    public const int AuthFailed = -25293;
    public const int UserCanceled = -128;
    public const int NotAvailable = -25291;
    public const int NoSuchKeychain = -25294;
    public const int InvalidKeychain = -25295;
    public const int NoDefaultKeychain = -25307;
    public const int MissingEntitlement = -34018;
    public const int ReadOnly = -25292;
    public const int WritePermission = -61;

    private readonly IMacKeychainCalls _calls;

    public MacKeychain()
        : this(new MacSecurityFramework())
    {
    }

    // Tests give the calls; the app uses the Security framework's.
    public MacKeychain(IMacKeychainCalls calls)
    {
        ArgumentNullException.ThrowIfNull(calls);
        _calls = calls;
    }

    // The protector for this Mac's session (DesktopPlatform.Register): the
    // session-only one for an isolated session, which never touches the
    // keychain; the keyring protector over the login keychain, made only when
    // asked, for the person's own library.
    public static ISecretProtector SecretsFor(bool isolatedSession, Func<bool> isInterfaceThread)
    {
        ArgumentNullException.ThrowIfNull(isInterfaceThread);
        return SessionKeyProtector.ForSession(isolatedSession, () => new KeyringSecretProtector(new MacKeychain(), isInterfaceThread));
    }

    // The answer a status code gives (each with its test in MacKeychainTests).
    public static KeyringAnswer AnswerFor(int status) => status switch
    {
        Success => KeyringAnswer.Found,
        ItemNotFound => KeyringAnswer.NotFound,

        // The keychain is locked and may not ask to be unlocked here.
        InteractionNotAllowed => KeyringAnswer.Locked,

        // No keychain to ask.
        NotAvailable or NoSuchKeychain or InvalidKeychain or NoDefaultKeychain => KeyringAnswer.Unreachable,

        // The person said no at the system's question (Deny, Cancel, a wrong
        // password), or the system refused the program.
        AuthFailed or UserCanceled or MissingEntitlement or ReadOnly or WritePermission => KeyringAnswer.Refused,
        _ => KeyringAnswer.Refused,
    };

    public string? WhyNotReachable()
    {
        try
        {
            return _calls.WhyNotLoadable();
        }
        catch (Exception ex) when (IsMissingFramework(ex))
        {
            return MacSecurityFramework.NotLoadable;
        }
    }

    public KeyringAnswer TryGet(string service, string account, out byte[]? secret)
    {
        CheckNames(service, account);
        secret = null;
        try
        {
            int status = _calls.CopyPassword(service, account, out byte[]? found);
            KeyringAnswer answer = AnswerFor(status);
            if (answer == KeyringAnswer.Found)
            {
                secret = found;
            }

            return answer;
        }
        catch (Exception ex) when (IsMissingFramework(ex))
        {
            return KeyringAnswer.Unreachable;
        }
    }

    // SecItemAdd, and SecItemUpdate when the item is there already.
    public KeyringAnswer TrySet(string service, string account, byte[] secret)
    {
        CheckNames(service, account);
        ArgumentNullException.ThrowIfNull(secret);
        try
        {
            int status = _calls.AddPassword(service, account, secret);
            if (status == DuplicateItem)
            {
                status = _calls.UpdatePassword(service, account, secret);
            }

            return AnswerFor(status);
        }
        catch (Exception ex) when (IsMissingFramework(ex))
        {
            return KeyringAnswer.Unreachable;
        }
    }

    private static void CheckNames(string service, string account)
    {
        ArgumentException.ThrowIfNullOrEmpty(service);
        ArgumentException.ThrowIfNullOrEmpty(account);
    }

    // Off a Mac, or on one whose framework cannot be loaded: no keychain.
    private static bool IsMissingFramework(Exception ex) =>
        ex is DllNotFoundException or EntryPointNotFoundException or PlatformNotSupportedException;
}

// The Security framework's calls on one generic-password item, as status
// codes (OSStatus), so that every path that does not need the framework is
// tested on any system (FakeKeychainCalls). MacSecurityFramework makes them.
public interface IMacKeychainCalls
{
    // Null when the framework is loaded; else why not, in a sentence.
    string? WhyNotLoadable();

    // SecItemCopyMatching, returning the item's data.
    int CopyPassword(string service, string account, out byte[]? secret);

    // SecItemAdd.
    int AddPassword(string service, string account, byte[] secret);

    // SecItemUpdate of the item's data.
    int UpdatePassword(string service, string account, byte[] secret);

    // SecItemDelete. The keyring protector never deletes its master key; the
    // macOS runner's keychain step uses it to show a delete and to clean up.
    int DeletePassword(string service, string account);
}
