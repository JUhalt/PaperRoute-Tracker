using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;

namespace PaperRoute.Desktop.Tests.Keys;

// The Linux keyring's rules (start-up design 2.7, pull request K2), with
// libsecret's calls played by a fake, so the class runs the same on all four
// runners: the probe's answers when no keyring can be used (a missing or old
// library, no session bus, no provider), the mapping of each error libsecret
// gives, a locked item read as Locked and never as NotFound, the key kept as
// text, the registration on Linux, and no exception that names a key. The
// real store is shown by SecretServiceJobTests in CI's keys-linux job. Every
// key is made here and never printed.
[TestClass]
public sealed class SecretServiceKeyringTests
{
    private const string Service = KeyringSecretProtector.Service;
    private const string Account = "PaperRoute-K2-Test";
    private const string Name = ProtectedKeyStore.OpenAlex;
    private const string Locked = "The keyring is locked, so PaperRoute could not use it. Unlock it and try again.";

    // A library name no system has, so the real loader meets a missing
    // libsecret on every runner, Linux included.
    private const string NoSuchLibrary = "libsecret-paperroute-test-missing.so.0";

    [TestMethod]
    public void AMissingLibsecretIsUnreachable()
    {
        var keyring = new SecretServiceKeyring(new LibsecretCalls(NoSuchLibrary));

        Assert.AreEqual(SecretServiceKeyring.MissingLibrary, keyring.WhyNotReachable(), "The probe did not say that libsecret is missing.");
        Assert.AreEqual(KeyringAnswer.Unreachable, keyring.TryGet(Service, Account, out byte[]? found), "A lookup without libsecret was not Unreachable.");
        Assert.IsNull(found, "A lookup without libsecret returned a secret.");
        Assert.AreEqual(KeyringAnswer.Unreachable, keyring.TrySet(Service, Account, RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize)), "A store without libsecret was not Unreachable.");
        Assert.AreEqual(KeyringAnswer.Unreachable, keyring.TryDelete(Service, Account), "A removal without libsecret was not Unreachable.");

        // No keys are kept, the person is told why, and no file is written
        // (the maintainer's answer to question 1).
        var protector = Protector(keyring);
        string folder = NewFolder();
        Assert.IsFalse(protector.IsAvailable, "Keys were said to be kept without libsecret.");
        Assert.AreEqual(SecretServiceKeyring.MissingLibrary, protector.WhyNotAvailable, "Settings would not be told that libsecret is missing.");
        InvalidOperationException refused = Assert.ThrowsExactly<InvalidOperationException>(() => new ProtectedKeyStore(folder, protector).Save(Name, NewKey()));
        Assert.AreEqual(SecretServiceKeyring.MissingLibrary, refused.Message, "A save without libsecret did not say why it failed.");
        Assert.IsEmpty(FilesIn(folder), "A save without libsecret left a file.");
    }

    [TestMethod]
    public void AnOldLibsecretIsUnreachable()
    {
        var calls = new FakeSecretServiceCalls { State = LibsecretState.TooOld };
        var keyring = new SecretServiceKeyring(calls);

        Assert.AreEqual(SecretServiceKeyring.OldLibrary, keyring.WhyNotReachable(), "The probe did not say that libsecret is too old.");
        Assert.AreEqual(KeyringAnswer.Unreachable, keyring.TryGet(Service, Account, out _), "A lookup with an old libsecret was not Unreachable.");
        Assert.AreEqual(KeyringAnswer.Unreachable, keyring.TrySet(Service, Account, RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize)), "A store with an old libsecret was not Unreachable.");
        Assert.AreEqual(0, calls.Calls, "A call was made into a libsecret that lacks PaperRoute's calls.");
    }

    // The errors secret_service_get_sync gives when no keyring can be used,
    // and the sentence each one gives the person.
    [TestMethod]
    [DataRow(SecretServiceKeyring.IoErrors, 1, SecretServiceKeyring.NoSessionBus, DisplayName = "No socket where the bus address points (G_IO_ERROR_NOT_FOUND)")]
    [DataRow(SecretServiceKeyring.IoErrors, 0, SecretServiceKeyring.NoSessionBus, DisplayName = "No bus address and no display to start one (G_IO_ERROR_FAILED)")]
    [DataRow(SecretServiceKeyring.IoErrors, 39, SecretServiceKeyring.NoSessionBus, DisplayName = "The bus refused the connection (G_IO_ERROR_CONNECTION_REFUSED)")]
    [DataRow(SecretServiceKeyring.DbusErrors, 2, SecretServiceKeyring.NoProvider, DisplayName = "No provider can be started (G_DBUS_ERROR_SERVICE_UNKNOWN)")]
    [DataRow(SecretServiceKeyring.DbusErrors, 3, SecretServiceKeyring.NoProvider, DisplayName = "No provider owns the name (G_DBUS_ERROR_NAME_HAS_NO_OWNER)")]
    [DataRow(SecretServiceKeyring.DbusErrors, 31, SecretServiceKeyring.NoProvider, DisplayName = "The provider's service file is missing (G_DBUS_ERROR_SPAWN_SERVICE_NOT_FOUND)")]
    [DataRow(SecretServiceKeyring.DbusErrors, 4, SecretServiceKeyring.NoAnswer, DisplayName = "The provider did not reply (G_DBUS_ERROR_NO_REPLY)")]
    [DataRow(SecretServiceKeyring.IoErrors, 24, SecretServiceKeyring.NoAnswer, DisplayName = "GDBus's own time-out (G_IO_ERROR_TIMED_OUT) gives \"did not answer\"")]
    [DataRow(SecretServiceKeyring.DbusErrors, 9, SecretServiceKeyring.RefusedRequest, DisplayName = "The bus denied access (G_DBUS_ERROR_ACCESS_DENIED)")]
    [DataRow(SecretServiceKeyring.SecretErrors, 1, SecretServiceKeyring.RefusedRequest, DisplayName = "The provider broke the protocol (SECRET_ERROR_PROTOCOL)")]
    [DataRow("none", 0, SecretServiceKeyring.RefusedRequest, DisplayName = "No service and no error")]
    public void TheProbeSaysWhyNoKeyringCanBeUsed(string domain, int code, string expected)
    {
        var calls = new FakeSecretServiceCalls { ConnectError = new GlibError(domain, code) };
        var keyring = new SecretServiceKeyring(calls);

        Assert.AreEqual(expected, keyring.WhyNotReachable(), $"The probe gave the wrong reason for {domain} {code}.");
        Assert.AreEqual(new GlibError(domain, code), keyring.LastError, "The probe's error was not kept by domain and code.");

        var protector = Protector(keyring);
        Assert.IsFalse(protector.IsAvailable, $"Keys were said to be kept after {domain} {code}.");
        Assert.AreEqual(expected, protector.WhyNotAvailable, "Settings would not be told the probe's reason.");
    }

    [TestMethod]
    public void AReachableKeyringHasNoReason()
    {
        var calls = new FakeSecretServiceCalls();
        var keyring = new SecretServiceKeyring(calls);

        Assert.IsNull(keyring.WhyNotReachable(), "A keyring that answers was said to be unreachable.");
        Assert.AreEqual(1, calls.Calls, "The probe made other calls than connecting.");
        Assert.IsTrue(Protector(keyring).IsAvailable, "Keys were said not to be kept with a keyring that answers.");
    }

    // Each error the design names, and the others libsecret documents, with
    // the answer the keyring protector acts on. Locked, Unreachable and
    // Refused never make a new master key; only NotFound may.
    [TestMethod]
    [DataRow(SecretServiceKeyring.SecretErrors, 2, KeyringAnswer.Locked, DisplayName = "SECRET_ERROR_IS_LOCKED is Locked")]
    [DataRow(SecretServiceKeyring.SecretErrors, 3, KeyringAnswer.Refused, DisplayName = "SECRET_ERROR_NO_SUCH_OBJECT (no collection) is Refused: a keyring answered")]
    [DataRow(SecretServiceKeyring.SecretErrors, 1, KeyringAnswer.Refused, DisplayName = "SECRET_ERROR_PROTOCOL is Refused")]
    [DataRow(SecretServiceKeyring.SecretErrors, 4, KeyringAnswer.Refused, DisplayName = "SECRET_ERROR_ALREADY_EXISTS is Refused")]
    [DataRow(SecretServiceKeyring.DbusErrors, 2, KeyringAnswer.Unreachable, DisplayName = "No provider can be started: Unreachable")]
    [DataRow(SecretServiceKeyring.DbusErrors, 3, KeyringAnswer.Unreachable, DisplayName = "No provider owns the name: Unreachable")]
    [DataRow(SecretServiceKeyring.DbusErrors, 4, KeyringAnswer.Unreachable, DisplayName = "No reply: Unreachable")]
    [DataRow(SecretServiceKeyring.DbusErrors, 15, KeyringAnswer.Unreachable, DisplayName = "Disconnected: Unreachable")]
    [DataRow(SecretServiceKeyring.DbusErrors, 25, KeyringAnswer.Unreachable, DisplayName = "The provider exited as it started: Unreachable")]
    [DataRow(SecretServiceKeyring.DbusErrors, 9, KeyringAnswer.Refused, DisplayName = "Access denied: Refused")]
    [DataRow(SecretServiceKeyring.IoErrors, 19, KeyringAnswer.Refused, DisplayName = "A dismissed prompt (G_IO_ERROR_CANCELLED): Refused")]
    [DataRow(SecretServiceKeyring.IoErrors, 36, KeyringAnswer.Refused, DisplayName = "The keyring's own error (G_IO_ERROR_DBUS_ERROR): Refused")]
    [DataRow(SecretServiceKeyring.IoErrors, 1, KeyringAnswer.Unreachable, DisplayName = "No bus socket: Unreachable")]
    [DataRow(SecretServiceKeyring.IoErrors, 24, KeyringAnswer.Unreachable, DisplayName = "GDBus's own time-out (G_IO_ERROR_TIMED_OUT): Unreachable")]
    [DataRow("none", 0, KeyringAnswer.Refused, DisplayName = "A failure with no error: Refused")]
    public void EachNamedErrorMapsToItsAnswer(string domain, int code, KeyringAnswer expected)
    {
        Assert.AreEqual(expected, SecretServiceKeyring.AnswerFor(new GlibError(domain, code)), $"{domain} {code} maps to the wrong answer.");
    }

    [TestMethod]
    public void ALockedItemIsLockedNotNotFound()
    {
        var calls = new FakeSecretServiceCalls { ItemsLocked = true };
        calls.Hold(Service, Account, Encoded(RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize)));
        var keyring = new SecretServiceKeyring(calls);

        Assert.AreEqual(KeyringAnswer.Locked, keyring.TryGet(Service, Account, out byte[]? found), "A locked item was not read as Locked.");
        Assert.IsNull(found, "A locked item returned a secret.");

        // So the protector makes no new master key beside the locked one.
        var protector = Protector(keyring);
        InvalidOperationException refused = Assert.ThrowsExactly<InvalidOperationException>(() => protector.Protect([1, 2, 3]));
        Assert.AreEqual(Locked, refused.Message, "A save with a locked keyring did not say it is locked.");
        Assert.IsEmpty(calls.Offered, "A new master key was stored beside a locked one.");
    }

    [TestMethod]
    public void ADismissedUnlockOfALockedItemIsLocked()
    {
        var calls = new FakeSecretServiceCalls { ItemsLocked = true, LookupError = new GlibError(SecretServiceKeyring.IoErrors, 19) };
        calls.Hold(Service, Account, Encoded(RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize)));

        Assert.AreEqual(KeyringAnswer.Locked, new SecretServiceKeyring(calls).TryGet(Service, Account, out _), "A dismissed unlock of a locked item was not Locked.");

        calls.ItemsLocked = false;
        Assert.AreEqual(KeyringAnswer.Refused, new SecretServiceKeyring(calls).TryGet(Service, Account, out _), "A dismissed prompt over no locked item was not Refused.");
    }

    [TestMethod]
    public void AFailedSearchAfterAnEmptyLookupIsNeverNotFound()
    {
        var calls = new FakeSecretServiceCalls { SearchError = new GlibError(SecretServiceKeyring.DbusErrors, 4) };
        var keyring = new SecretServiceKeyring(calls);

        Assert.AreEqual(KeyringAnswer.Unreachable, keyring.TryGet(Service, Account, out _), "An empty lookup whose locked check found no keyring was not Unreachable.");

        calls.SearchError = new GlibError(SecretServiceKeyring.SecretErrors, 1);
        Assert.AreEqual(KeyringAnswer.Refused, keyring.TryGet(Service, Account, out _), "An empty lookup whose locked check failed was not Refused.");

        Assert.ThrowsExactly<InvalidOperationException>(() => Protector(keyring).Protect([1, 2, 3]));
        Assert.IsEmpty(calls.Offered, "A new master key was made although the keyring could not say whether one is there.");
    }

    [TestMethod]
    public void AnEmptyKeyringIsNotFoundAndKeepsTheNewMasterKey()
    {
        var calls = new FakeSecretServiceCalls();
        var keyring = new SecretServiceKeyring(calls);

        Assert.AreEqual(KeyringAnswer.NotFound, keyring.TryGet(Service, Account, out _), "An empty keyring was not NotFound.");

        string folder = NewFolder();
        string key = NewKey();
        new ProtectedKeyStore(folder, Protector(keyring)).Save(Name, key);

        Assert.HasCount(1, calls.Offered, "The new master key was not stored once.");
        Assert.AreEqual(KeyringAnswer.Found, keyring.TryGet(Service, Account, out byte[]? master), "The new master key was not found again.");
        Assert.AreEqual(KeyFileCipher.KeySize, master?.Length, "The keyring did not return a 256-bit master key.");
        Assert.IsTrue(new ProtectedKeyStore(folder, Protector(new SecretServiceKeyring(calls))).Load(Name) == key, "The key 'openalex' was not read by the next run.");
    }

    [TestMethod]
    public void TheKeyIsKeptAsTextAndReadBackAsTheSameBytes()
    {
        var calls = new FakeSecretServiceCalls();
        var keyring = new SecretServiceKeyring(calls);
        byte[] secret = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);

        Assert.AreEqual(KeyringAnswer.Found, keyring.TrySet(Service, Account, secret), "The store was not taken.");
        byte[] text = calls.Offered.Single();
        Assert.IsTrue(text.AsSpan().SequenceEqual(Encoding.ASCII.GetBytes(Convert.ToBase64String(secret))), "The secret was not offered as its base64 text.");
        Assert.IsFalse(text.Contains((byte)0), "The text offered holds a zero byte, which would end libsecret's string early.");

        Assert.AreEqual(KeyringAnswer.Found, keyring.TryGet(Service, Account, out byte[]? back), "The stored secret was not found.");
        Assert.IsTrue(back is not null && back.AsSpan().SequenceEqual(secret), "The secret read back is not the one stored.");
    }

    [TestMethod]
    public void TextThatIsNotAKeyIsFoundButUnusable()
    {
        var calls = new FakeSecretServiceCalls { LookupText = "not a key, not base64!"u8.ToArray() };
        var keyring = new SecretServiceKeyring(calls);

        Assert.AreEqual(KeyringAnswer.Found, keyring.TryGet(Service, Account, out byte[]? found), "An item that is there was not Found.");
        Assert.IsEmpty(found!, "Text that is not base64 was read as a key.");

        var protector = Protector(keyring);
        Assert.ThrowsExactly<CryptographicException>(() => protector.Unprotect(new byte[KeyFileCipher.Overhead + 4]));
        Assert.ThrowsExactly<InvalidOperationException>(() => Protector(new SecretServiceKeyring(calls)).Protect([1, 2, 3]));
        Assert.IsEmpty(calls.Offered, "A new master key replaced an item PaperRoute cannot read.");
    }

    [TestMethod]
    [DataRow(null, 0, false, KeyringAnswer.Refused, DisplayName = "Not stored, with no error: Refused")]
    [DataRow(SecretServiceKeyring.SecretErrors, 2, false, KeyringAnswer.Locked, DisplayName = "A locked collection: Locked")]
    [DataRow(SecretServiceKeyring.SecretErrors, 3, false, KeyringAnswer.Refused, DisplayName = "No default collection: Refused")]
    [DataRow(SecretServiceKeyring.IoErrors, 19, false, KeyringAnswer.Refused, DisplayName = "A dismissed prompt: Refused")]
    [DataRow(null, 0, true, KeyringAnswer.Found, DisplayName = "Stored: Found")]
    public void AStoreAnswersAsTheKeyringDid(string? domain, int code, bool takes, KeyringAnswer expected)
    {
        var calls = new FakeSecretServiceCalls
        {
            StoreTakes = takes,
            StoreError = domain is null ? null : new GlibError(domain, code),
        };

        Assert.AreEqual(expected, new SecretServiceKeyring(calls).TrySet(Service, Account, RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize)), "The store gave the wrong answer.");
    }

    // A keyring that answers but has no collection to keep the master key in:
    // the probe passes, the store fails, and the person reads that the keyring
    // refused, never that no keyring is running. No file is written.
    [TestMethod]
    public void AKeyringWithNoCollectionRefusesAndIsNotSaidToBeMissing()
    {
        var calls = new FakeSecretServiceCalls { StoreError = new GlibError(SecretServiceKeyring.SecretErrors, 3) };
        var protector = Protector(new SecretServiceKeyring(calls));
        string folder = NewFolder();

        Assert.IsTrue(protector.IsAvailable, "A keyring that answers was said not to keep keys.");
        InvalidOperationException refused = Assert.ThrowsExactly<InvalidOperationException>(() => new ProtectedKeyStore(folder, protector).Save(Name, NewKey()));
        Assert.AreEqual("The keyring refused PaperRoute's request.", refused.Message, "A keyring with no collection was not said to refuse.");
        Assert.DoesNotContain("no keyring is running", refused.Message, "A running keyring was said not to run.");
        Assert.IsEmpty(FilesIn(folder), "A refused store left a file.");
    }

    [TestMethod]
    public void ARemovalSaysWhetherAnItemWentAway()
    {
        var calls = new FakeSecretServiceCalls();
        var keyring = new SecretServiceKeyring(calls);
        keyring.TrySet(Service, Account, RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize));

        Assert.AreEqual(KeyringAnswer.Found, keyring.TryDelete(Service, Account), "Removing a stored item was not Found.");
        Assert.AreEqual(KeyringAnswer.NotFound, keyring.TryGet(Service, Account, out _), "A removed item was still found.");
        Assert.AreEqual(KeyringAnswer.NotFound, keyring.TryDelete(Service, Account), "Removing an item that is not there was not NotFound.");

        calls.ClearError = new GlibError(SecretServiceKeyring.SecretErrors, 2);
        Assert.AreEqual(KeyringAnswer.Locked, keyring.TryDelete(Service, Account), "Removing from a locked collection was not Locked.");
    }

    // No exception of the keyring, its native calls or the protector over it
    // carries a key: not the key a person saves, not the master key, in no
    // form (text, base64, hexadecimal), in the message or anywhere in
    // ToString (inner exceptions and data included).
    [TestMethod]
    public void NoExceptionOfTheStoreCarriesTheKey()
    {
        byte[] master = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
        string key = NewKey();
        var thrown = new List<Exception>();
        void Collect(Action action)
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                thrown.Add(ex);
            }
        }

        // Arguments refused by the keyring and the native calls.
        var calls = new FakeSecretServiceCalls();
        var keyring = new SecretServiceKeyring(calls);
        Collect(() => keyring.TrySet(string.Empty, Account, master));
        Collect(() => keyring.TrySet(Service, null!, master));
        Collect(() => keyring.TrySet(Service, Account, null!));
        var missing = new LibsecretCalls(NoSuchLibrary);
        Collect(() => missing.Store(Service, Account, "label", master, out _));
        Collect(() => missing.Lookup(Service, Account, out _));

        // Every way the keyring fails, through the protector, with the master
        // key held where a lookup could find it.
        GlibError[] errors =
        [
            new(SecretServiceKeyring.SecretErrors, 2),
            new(SecretServiceKeyring.SecretErrors, 3),
            new(SecretServiceKeyring.DbusErrors, 2),
            new(SecretServiceKeyring.IoErrors, 19),
            new("none", 0),
        ];
        foreach (GlibError error in errors)
        {
            foreach (var failing in new[]
            {
                new FakeSecretServiceCalls { ConnectError = error },
                new FakeSecretServiceCalls { LookupError = error },
                new FakeSecretServiceCalls { StoreError = error },
                new FakeSecretServiceCalls { ItemsLocked = true },
                new FakeSecretServiceCalls { StoreTakes = false },
            })
            {
                failing.Hold(Service, Account, Encoded(master));
                var protector = Protector(new SecretServiceKeyring(failing));
                Collect(() => protector.Protect(Encoding.UTF8.GetBytes(key)));
                Collect(() => protector.Unprotect(KeyFileCipher.Encrypt(master, Encoding.UTF8.GetBytes(key))));
                var empty = new FakeSecretServiceCalls { StoreTakes = false, StoreError = failing.StoreError };
                Collect(() => new ProtectedKeyStore(NewFolder(), Protector(new SecretServiceKeyring(empty))).Save(Name, key));
            }
        }

        Assert.IsTrue(thrown.Count > 20, "Too few failures were provoked to show anything.");
        string[] forms =
        [
            key,
            Convert.ToBase64String(master),
            Convert.ToHexString(master),
            Convert.ToHexString(master).ToLowerInvariant(),
            Convert.ToBase64String(Encoding.UTF8.GetBytes(key)),
        ];
        foreach (Exception ex in thrown)
        {
            string text = ex.ToString() + string.Join(' ', ex.Data.Values.Cast<object?>());
            foreach (string form in forms)
            {
                Assert.IsFalse(text.Contains(form, StringComparison.OrdinalIgnoreCase), $"A {ex.GetType().Name} carries a key: \"{ex.Message}\" (the key itself is not printed here).");
            }
        }
    }

    // DesktopPlatform's registration itself, which Program calls at start-up:
    // reached by reflection, as the program calls it.
    // Each system asserts its own form and none skips (start-up design 5).
    // Windows: today's WindowsPlatform (DPAPI, its launcher and file
    // identity), whatever the session. Linux: Register(), every session this
    // program starts today, gives the session-only protector, so the keyring
    // is never asked (the answer to question 4); the person's own library
    // (W1a passes false) gets the keyring protector; nothing else is set.
    // macOS: the keychain pull request's form (DesktopPlatform.MacSecrets,
    // K3), the session-only protector for every session until W1a opens the
    // own library (TheMacRegistrationGivesEveryStartTheSessionOnlyProtector);
    // nothing else is set. Every service is put back afterwards.
    [TestMethod]
    public void EachSystemRegistersItsOwnKeyProtector()
    {
        Type platform = typeof(SecretServiceKeyring).Assembly.GetType("PaperRoute.Desktop.Platform.DesktopPlatform", throwOnError: true)!;
        MethodInfo register = platform.GetMethod("Register", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes)
            ?? throw new AssertFailedException("DesktopPlatform.Register() was not found.");
        MethodInfo registerFor = platform.GetMethod("Register", BindingFlags.Public | BindingFlags.Static, [typeof(bool)])
            ?? throw new AssertFailedException("DesktopPlatform.Register(bool isolatedSession) was not found.");
        ISecretProtector secrets = PlatformServices.Secrets;
        ILauncher launcher = PlatformServices.Launcher;
        IFileIdentity fileIdentity = PlatformServices.FileIdentity;
        try
        {
            PlatformServices.SettingsPath = "Settings > Preferences";
            register.Invoke(null, null);
            Assert.AreEqual("Settings", PlatformServices.SettingsPath, "The core's sentences still name 1.0.x's Preferences window.");
            string today = PlatformServices.Secrets.GetType().Name;
            if (OperatingSystem.IsWindows())
            {
                Assert.AreEqual(nameof(DpapiSecretProtector), today, "Windows did not register today's DPAPI protector.");
                Assert.AreEqual(nameof(WindowsLauncher), PlatformServices.Launcher.GetType().Name, "Windows did not register today's launcher.");
                Assert.AreEqual(nameof(WindowsFileIdentity), PlatformServices.FileIdentity.GetType().Name, "Windows did not register today's file identity.");
            }
            else if (OperatingSystem.IsLinux())
            {
                Assert.IsInstanceOfType<SessionKeyProtector>(PlatformServices.Secrets, "Today's session on Linux did not get the session-only protector, so the example could reach the keyring.");
                Assert.AreSame(launcher, PlatformServices.Launcher, "Linux registered a launcher.");
                Assert.AreSame(fileIdentity, PlatformServices.FileIdentity, "Linux registered a file identity.");
            }
            else
            {
                Assert.IsTrue(OperatingSystem.IsMacOS(), "This test knows Windows, Linux and macOS only.");
                Assert.IsInstanceOfType<SessionKeyProtector>(PlatformServices.Secrets, "Today's session on macOS did not get the session-only protector, so the example could reach the keychain.");
                Assert.AreSame(launcher, PlatformServices.Launcher, "macOS registered a launcher.");
                Assert.AreSame(fileIdentity, PlatformServices.FileIdentity, "macOS registered a file identity.");
            }

            PlatformServices.Secrets = secrets;
            registerFor.Invoke(null, [false]);
            string own = PlatformServices.Secrets.GetType().Name;
            if (OperatingSystem.IsWindows())
            {
                Assert.AreEqual(nameof(DpapiSecretProtector), own, "Windows did not register today's DPAPI protector for the own library.");
            }
            else if (OperatingSystem.IsLinux())
            {
                Assert.IsInstanceOfType<KeyringSecretProtector>(PlatformServices.Secrets, "The own library on Linux did not get the keyring protector.");
            }
            else
            {
                Assert.IsInstanceOfType<SessionKeyProtector>(PlatformServices.Secrets, "macOS did not keep the session-only protector for the own library, which the keychain serves only from W1a (DesktopPlatform.MacSecrets).");
            }
        }
        finally
        {
            PlatformServices.Secrets = secrets;
            PlatformServices.Launcher = launcher;
            PlatformServices.FileIdentity = fileIdentity;
            PlatformServices.SettingsPath = DesktopPlatform.SettingsPath;
        }
    }

    // SecretServiceKeyring's choice for a session: the example and the check
    // modes get the session-only protector and never touch the keyring; the
    // person's own library gets the Secret Service, which nothing asks at
    // start. DesktopPlatform's call of it is EachSystemRegistersItsOwnKeyProtector.
    [TestMethod]
    public void TheOwnLibraryGetsTheSecretServiceAndTheExampleNeverAsksIt()
    {
        var calls = new FakeSecretServiceCalls();

        ISecretProtector example = SecretServiceKeyring.ProtectorForSession(isolatedSession: true, () => false, calls);
        Assert.IsInstanceOfType<SessionKeyProtector>(example, "An isolated session did not get the session-only protector.");
        example.Unprotect(example.Protect([1, 2, 3]));

        ISecretProtector own = SecretServiceKeyring.ProtectorForSession(isolatedSession: false, () => false, calls);
        Assert.IsInstanceOfType<KeyringSecretProtector>(own, "The own library did not get the keyring protector.");
        Assert.AreEqual(0, calls.LoadCalls + calls.Calls, "libsecret was loaded or asked before any key was needed.");

        ((KeyringSecretProtector)own).AllowMasterKeyCreation();
        own.Protect([1, 2, 3]);
        Assert.HasCount(1, calls.Offered, "The own library's protector did not keep its master key through the Secret Service.");
        Assert.IsInstanceOfType<KeyringSecretProtector>(SecretServiceKeyring.ProtectorForSession(isolatedSession: false, () => false), "The real registration did not build the keyring protector.");
    }

    // libsecret's SecretSchema as its header lays it out on a 64-bit system:
    // the name, the flags, then name and type pairs ended by a null name.
    [TestMethod]
    public void TheSchemaIsLaidOutAsLibsecretDeclaresIt()
    {
        Assert.AreEqual(8, IntPtr.Size, "The schema's layout is written for 64-bit systems only.");
        using var schema = new LibsecretCalls.SchemaBlock("PaperRoute.Test", ["service", "account"]);

        Assert.AreEqual(592, LibsecretCalls.SchemaBlock.Size, "The block is not the size of libsecret's SecretSchema.");
        Assert.AreEqual("PaperRoute.Test", Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(schema.Pointer, 0)), "The name is not first.");
        Assert.AreEqual(0, Marshal.ReadInt32(schema.Pointer, 8), "The flags are not SECRET_SCHEMA_NONE at offset 8.");
        Assert.AreEqual("service", Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(schema.Pointer, 16)), "The first attribute is not at offset 16.");
        Assert.AreEqual(0, Marshal.ReadInt32(schema.Pointer, 24), "The first attribute is not a string attribute.");
        Assert.AreEqual("account", Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(schema.Pointer, 32)), "The second attribute is not at offset 32.");
        Assert.AreEqual(IntPtr.Zero, Marshal.ReadIntPtr(schema.Pointer, 48), "The attributes are not ended by a null name.");
        for (int offset = 48; offset < LibsecretCalls.SchemaBlock.Size; offset += IntPtr.Size)
        {
            Assert.AreEqual(IntPtr.Zero, Marshal.ReadIntPtr(schema.Pointer, offset), $"The block is not zero at offset {offset}.");
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LibsecretCalls.SchemaBlock("PaperRoute.Test", [.. Enumerable.Range(0, 32).Select(i => $"a{i}")]));
    }

    // On a clock that never moves, so the probe's ten-second limit cannot fire
    // here however busy the machine is: the fake answers at once, and each
    // answer the tests read is the keyring's, never "did not answer".
    private static KeyringSecretProtector Protector(SecretServiceKeyring keyring)
    {
        var protector = new KeyringSecretProtector(keyring, () => false, Account, new ManualClock());
        protector.AllowMasterKeyCreation();
        return protector;
    }

    private static byte[] Encoded(byte[] secret) => Encoding.ASCII.GetBytes(Convert.ToBase64String(secret));

    private static string NewFolder() => Path.Combine(AssemblySetup.StorageRoot, "keys-" + Guid.NewGuid().ToString("N"));

    // A key made here: one word of printable characters, as the store asks.
    private static string NewKey() => "test-" + Guid.NewGuid().ToString("N");

    private static string[] FilesIn(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
}
