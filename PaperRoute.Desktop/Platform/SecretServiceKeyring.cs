using System.Buffers.Text;
using System.Security.Cryptography;
using ManuscriptPipeline;

namespace PaperRoute.Desktop.Platform;

// The Linux keyring: the Secret Service (GNOME Keyring, KDE Wallet and
// others), reached through the system's libsecret (start-up design 2.7, pull
// request K2). KeyringSecretProtector keeps its master key here; this class
// only answers. Its rules, each with its test in SecretServiceKeyringTests:
// - The probe (WhyNotReachable) says why keys can't be kept: libsecret is
//   missing or too old, no session bus is reachable, or no Secret Service
//   provider answers on it. Each has its own sentence for the person, which
//   the protector's WhyNotAvailable passes on to Settings (#435). Without a
//   usable keyring PaperRoute keeps no keys on Linux, and says why: no file,
//   no obfuscated store (the maintainer's answer to question 1).
// - A locked item is Locked, never NotFound, so the protector never makes a
//   new master key beside a locked one: a lookup that finds no unlocked item,
//   or fails after the keyring answered, is followed by a search that unlocks
//   nothing, and a locked match answers Locked. If that search fails too, the
//   answer is the error's, never NotFound.
// - Each error libsecret gives maps to one answer (AnswerFor).
// - The secret is kept as text (base64), because libsecret keeps passwords as
//   text; what comes back is decoded, and text that is not a key reads as an
//   item PaperRoute cannot use.
// - No answer carries a secret, and no exception names one.
public sealed class SecretServiceKeyring : IKeyring
{
    public const string MissingLibrary = "PaperRoute can't keep keys on this computer: the keyring library libsecret is not installed.";
    public const string OldLibrary = "PaperRoute can't keep keys on this computer: the installed keyring library libsecret is too old.";
    public const string NoSessionBus = "PaperRoute can't keep keys on this computer: this session has no session bus, so no keyring can be reached.";
    public const string NoProvider = "PaperRoute can't keep keys on this computer: no keyring is running.";
    public const string NoAnswer = "PaperRoute can't keep keys on this computer: the keyring did not answer.";
    public const string RefusedRequest = "PaperRoute can't keep keys on this computer: the keyring refused PaperRoute's request.";

    // GLib's error domains, as g_quark_to_string names them.
    public const string SecretErrors = "secret-error";
    public const string DbusErrors = "g-dbus-error-quark";
    public const string IoErrors = "g-io-error-quark";

    private readonly ISecretServiceCalls _calls;

    // The Secret Service through the system's libsecret.
    public SecretServiceKeyring()
        : this(new LibsecretCalls())
    {
    }

    // Nothing is loaded or asked until a member is called.
    public SecretServiceKeyring(ISecretServiceCalls calls)
    {
        ArgumentNullException.ThrowIfNull(calls);
        _calls = calls;
    }

    // The last error libsecret gave this keyring, by domain and code only, for
    // the keys-linux job's log and a bug report. Never a message, never a key.
    public GlibError? LastError { get; private set; }

    // The protector for the session registered on Linux (DesktopPlatform):
    // the example and the check modes, whose sessions are isolated, get the
    // session-only protector and never touch the keyring; the person's own
    // library gets the keyring protector over the Secret Service, which asks
    // nothing until a key is first needed.
    public static ISecretProtector ProtectorForSession(bool isolatedSession, Func<bool> isInterfaceThread) =>
        ProtectorForSession(isolatedSession, isInterfaceThread, new LibsecretCalls());

    public static ISecretProtector ProtectorForSession(bool isolatedSession, Func<bool> isInterfaceThread, ISecretServiceCalls calls)
    {
        ArgumentNullException.ThrowIfNull(isInterfaceThread);
        ArgumentNullException.ThrowIfNull(calls);
        return SessionKeyProtector.ForSession(isolatedSession, () => new KeyringSecretProtector(new SecretServiceKeyring(calls), isInterfaceThread));
    }

    // What each libsecret error means for a request. A keyring that answered
    // with an error refused; one that could not be reached is Unreachable.
    public static KeyringAnswer AnswerFor(GlibError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Domain switch
        {
            SecretErrors => error.Code switch
            {
                2 => KeyringAnswer.Locked, // SECRET_ERROR_IS_LOCKED: the item or collection is locked
                // SECRET_ERROR_NO_SUCH_OBJECT: no collection to keep it in. A
                // keyring is running and answered: libsecret's store asks it to
                // make the default collection when the alias names none, so
                // this error means the keyring would not make or name one. It
                // is never Unreachable, whose sentence says no keyring runs.
                3 => KeyringAnswer.Refused,
                _ => KeyringAnswer.Refused, // a protocol error, or another the keyring gave
            },
            DbusErrors => error.Code switch
            {
                // SERVICE_UNKNOWN, NAME_HAS_NO_OWNER, NO_REPLY: no provider, or none answered;
                // NO_SERVER, DISCONNECTED: the bus went away.
                2 or 3 or 4 or 11 or 15 => KeyringAnswer.Unreachable,

                // TIMEOUT, TIMED_OUT: a time-out the bus itself reports. GDBus
                // reports its own wait for a reply as G_IO_ERROR_TIMED_OUT.
                12 or 20 => KeyringAnswer.Unreachable,

                // SPAWN_EXEC_FAILED to SPAWN_NO_MEMORY: the provider could not be started.
                >= 23 and <= 34 => KeyringAnswer.Unreachable,
                _ => KeyringAnswer.Refused, // ACCESS_DENIED among them
            },
            IoErrors => error.Code switch
            {
                19 => KeyringAnswer.Refused, // G_IO_ERROR_CANCELLED: the person dismissed the prompt
                36 => KeyringAnswer.Refused, // G_IO_ERROR_DBUS_ERROR: the keyring answered with its own error

                // G_IO_ERROR_TIMED_OUT (24): GDBus waited for a reply in vain;
                // the others: the bus could not be reached.
                _ => KeyringAnswer.Unreachable,
            },
            _ => KeyringAnswer.Refused,
        };
    }

    // The probe's sentence for an error of secret_service_get_sync.
    public static string ReasonFor(GlibError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (AnswerFor(error) != KeyringAnswer.Unreachable)
        {
            return RefusedRequest;
        }

        return error switch
        {
            // G_IO_ERROR_TIMED_OUT: the bus answered, and the provider that
            // holds the name kept silent past GDBus's own time.
            { Domain: IoErrors, Code: 24 } => NoAnswer,
            { Domain: IoErrors } => NoSessionBus,

            // NO_REPLY, TIMEOUT, TIMED_OUT: a provider is there and kept silent.
            { Domain: DbusErrors, Code: 4 or 12 or 20 } => NoAnswer,
            _ => NoProvider,
        };
    }

    public string? WhyNotReachable()
    {
        LibsecretState state = _calls.Load();
        if (state != LibsecretState.Loaded)
        {
            return state == LibsecretState.TooOld ? OldLibrary : MissingLibrary;
        }

        GlibError? error = Noted(_calls.Connect());
        return error is null ? null : ReasonFor(error);
    }

    public KeyringAnswer TryGet(string service, string account, out byte[]? secret)
    {
        Check(service, account);
        secret = null;
        if (_calls.Load() != LibsecretState.Loaded)
        {
            return KeyringAnswer.Unreachable;
        }

        GlibError? error = Noted(_calls.Lookup(service, account, out byte[]? text));
        try
        {
            if (error is null && text is not null)
            {
                secret = Decoded(text);
                return KeyringAnswer.Found;
            }
        }
        finally
        {
            if (text is not null)
            {
                CryptographicOperations.ZeroMemory(text);
            }
        }

        KeyringAnswer answer = error is null ? KeyringAnswer.NotFound : AnswerFor(error);
        if (answer == KeyringAnswer.Unreachable)
        {
            return answer;
        }

        // No unlocked item, or a keyring that answered with an error (a
        // dismissed unlock prompt among them): a locked item is Locked.
        GlibError? searchError = Noted(_calls.AnyLocked(service, account, out bool locked));
        if (searchError is not null)
        {
            return answer == KeyringAnswer.NotFound ? AnswerFor(searchError) : answer;
        }

        return locked ? KeyringAnswer.Locked : answer;
    }

    public KeyringAnswer TrySet(string service, string account, byte[] secret)
    {
        Check(service, account);
        ArgumentNullException.ThrowIfNull(secret);
        if (_calls.Load() != LibsecretState.Loaded)
        {
            return KeyringAnswer.Unreachable;
        }

        byte[] text = new byte[Base64.GetMaxEncodedToUtf8Length(secret.Length)];
        try
        {
            Base64.EncodeToUtf8(secret, text, out _, out _);
            GlibError? error = Noted(_calls.Store(service, account, Label(account), text, out bool stored));
            if (error is not null)
            {
                return AnswerFor(error);
            }

            return stored ? KeyringAnswer.Found : KeyringAnswer.Refused;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(text);
        }
    }

    // Removes the item: Found when one was removed, NotFound when none was
    // there. The app never calls it yet; the keys-linux job does, to show the
    // whole round and to leave its throwaway keyring empty.
    public KeyringAnswer TryDelete(string service, string account)
    {
        Check(service, account);
        if (_calls.Load() != LibsecretState.Loaded)
        {
            return KeyringAnswer.Unreachable;
        }

        GlibError? error = Noted(_calls.Clear(service, account, out bool removed));
        if (error is not null)
        {
            return AnswerFor(error);
        }

        return removed ? KeyringAnswer.Found : KeyringAnswer.NotFound;
    }

    // What the keyring's own window shows for PaperRoute's item.
    public static string Label(string account) => $"PaperRoute Tracker: the key that protects stored keys ({account})";

    private static void Check(string service, string account)
    {
        ArgumentException.ThrowIfNullOrEmpty(service);
        ArgumentException.ThrowIfNullOrEmpty(account);
    }

    // The stored text as bytes, or an empty array when it is not base64: an
    // item that is there and that PaperRoute cannot use.
    private static byte[] Decoded(byte[] text)
    {
        byte[] key = new byte[Base64.GetMaxDecodedFromUtf8Length(text.Length)];
        try
        {
            if (Base64.DecodeFromUtf8(text, key, out int consumed, out int written) != System.Buffers.OperationStatus.Done || consumed != text.Length)
            {
                return [];
            }

            return key[..written];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private GlibError? Noted(GlibError? error)
    {
        if (error is not null)
        {
            LastError = error;
        }

        return error;
    }
}
