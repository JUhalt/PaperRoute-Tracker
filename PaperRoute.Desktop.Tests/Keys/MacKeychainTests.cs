using System.Security.Cryptography;
using System.Text;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;

namespace PaperRoute.Desktop.Tests.Keys;

// The macOS keyring (start-up design 2.7, pull request K3) on every runner:
// MacKeychain over FakeKeychainCalls, alone and under the keyring protector
// and the core's ProtectedKeyStore (its test constructor), for every path
// that does not need the Security framework: each status code with its
// answer, an item that is not there, a refused access, an add that finds the
// item there already, a framework that cannot be loaded. The real framework
// is called here only to load it, never to read or write an item; the real
// keychain is shown by MacKeychainRunnerTests in the macOS runners' keychain
// step. Every key is made here and never printed.
[TestClass]
public sealed class MacKeychainTests
{
    private const string Service = KeyringSecretProtector.Service;
    private const string Account = "PaperRoute-MacKeychainTest";
    private const string Name = ProtectedKeyStore.OpenAlex;

    [TestMethod]
    [DataRow(MacKeychain.Success, KeyringAnswer.Found)]
    [DataRow(MacKeychain.ItemNotFound, KeyringAnswer.NotFound)]
    [DataRow(MacKeychain.InteractionNotAllowed, KeyringAnswer.Locked)]
    [DataRow(MacKeychain.NotAvailable, KeyringAnswer.Unreachable)]
    [DataRow(MacKeychain.NoSuchKeychain, KeyringAnswer.Unreachable)]
    [DataRow(MacKeychain.InvalidKeychain, KeyringAnswer.Unreachable)]
    [DataRow(MacKeychain.NoDefaultKeychain, KeyringAnswer.Unreachable)]
    [DataRow(MacKeychain.AuthFailed, KeyringAnswer.Refused)]
    [DataRow(MacKeychain.UserCanceled, KeyringAnswer.Refused)]
    [DataRow(MacKeychain.MissingEntitlement, KeyringAnswer.Refused)]
    [DataRow(MacKeychain.ReadOnly, KeyringAnswer.Refused)]
    [DataRow(MacKeychain.WritePermission, KeyringAnswer.Refused)]
    [DataRow(MacKeychain.DuplicateItem, KeyringAnswer.Refused)]
    [DataRow(-50, KeyringAnswer.Refused)]
    [DataRow(-26275, KeyringAnswer.Refused)]
    public void EachKeychainStatusHasItsAnswer(int status, KeyringAnswer expected)
    {
        Assert.AreEqual(expected, MacKeychain.AnswerFor(status), $"Status {status} gave the wrong answer.");

        var calls = new FakeKeychainCalls { CopyStatus = status, CopyDataAnyway = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize) };
        KeyringAnswer answer = new MacKeychain(calls).TryGet(Service, Account, out byte[]? secret);

        Assert.AreEqual(expected, answer, $"A lookup that ended with status {status} gave the wrong answer.");
        Assert.AreEqual(expected == KeyringAnswer.Found, secret is not null, $"A lookup that ended with status {status} passed data on, or kept it back.");
    }

    [TestMethod]
    public void AMissingItemIsNotFoundAndMakesNoKey()
    {
        var calls = new FakeKeychainCalls();
        var keychain = new MacKeychain(calls);

        Assert.AreEqual(KeyringAnswer.NotFound, keychain.TryGet(Service, Account, out byte[]? secret), "A missing item was not NotFound.");
        Assert.IsNull(secret, "A missing item came back with data.");

        // Through the protector of a copy that holds no library yet: no key.
        string folder = NewFolder();
        var store = new ProtectedKeyStore(folder, new KeyringSecretProtector(keychain, () => false, Account));
        Assert.IsNull(store.Load(Name), "A key was read while the keychain holds no master key.");
        Assert.ThrowsExactly<InvalidOperationException>(() => store.Save(Name, NewKey()), "A copy that holds no library saved a key.");
        Assert.DoesNotContain("SecItemAdd", calls.Calls, "A copy that holds no library added a master key to the keychain.");
        Assert.IsEmpty(FilesIn(folder), "A key file was written with no master key in the keychain.");
    }

    [TestMethod]
    [DataRow(MacKeychain.UserCanceled)]
    [DataRow(MacKeychain.AuthFailed)]
    public void ARefusedKeychainReadsAsNoKeyAndMakesNoNewKey(int status)
    {
        byte[] master = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
        string folder = NewFolder();
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, Name + ".key"), KeyFileCipher.Encrypt(master, Encoding.UTF8.GetBytes(NewKey())));

        // The person answers Deny (or a wrong password) at the system's question.
        var calls = new FakeKeychainCalls { CopyStatus = status };
        calls.Hold(Service, Account, master);
        var protector = new KeyringSecretProtector(new MacKeychain(calls), () => false, Account, clock: new ManualClock());
        protector.AllowMasterKeyCreation();
        var store = new ProtectedKeyStore(folder, protector);

        Assert.IsNull(store.Load(Name), $"A key was read through a keychain that refused (status {status}).");
        Exception? saving = Catch(() => store.Save("semantic-scholar", NewKey()));
        Assert.DoesNotContain("SecItemAdd", calls.Calls, "A refused keychain was given a new master key, which would orphan every key file.");
        Assert.IsInstanceOfType<InvalidOperationException>(saving, "A save through a refused keychain did not say why.");
        Assert.AreEqual("The keyring refused PaperRoute's request.", saving?.Message, "A save through a refused keychain gave another reason.");
        Assert.AreEqual(1, FilesIn(folder).Length, "A save through a refused keychain wrote a key file.");
        Assert.IsTrue(calls.Held(Service, Account) is { } held && held.AsSpan().SequenceEqual(master), $"The master key of {master.Length} bytes in the keychain changed.");
    }

    [TestMethod]
    public void AnAddThatFindsTheItemUpdatesIt()
    {
        var calls = new FakeKeychainCalls();
        var keychain = new MacKeychain(calls);
        byte[] first = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
        byte[] second = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);

        Assert.AreEqual(KeyringAnswer.Found, keychain.TrySet(Service, Account, first), "The first store was not taken.");
        Assert.AreEqual(KeyringAnswer.Found, keychain.TrySet(Service, Account, second), "A store over an item that is there was not taken.");

        CollectionAssert.AreEqual(new[] { "SecItemAdd", "SecItemAdd", "SecItemUpdate" }, calls.Calls, "A duplicate add was not followed by one update.");
        Assert.AreEqual(KeyringAnswer.Found, keychain.TryGet(Service, Account, out byte[]? back), "The stored item was not found.");
        Assert.IsTrue(back is not null && back.AsSpan().SequenceEqual(second), $"The item does not hold the {second.Length} bytes stored last.");

        calls.UpdateStatus = MacKeychain.UserCanceled;
        Assert.AreEqual(KeyringAnswer.Refused, keychain.TrySet(Service, Account, first), "A refused update was taken as stored.");
        calls.UpdateStatus = null;
        calls.AddStatus = MacKeychain.InteractionNotAllowed;
        Assert.AreEqual(KeyringAnswer.Locked, keychain.TrySet(Service, Account, first), "An add to a locked keychain was taken as stored.");
    }

    [TestMethod]
    public void AMissingFrameworkIsUnreachable()
    {
        foreach (Exception missing in new Exception[] { new DllNotFoundException(), new EntryPointNotFoundException(), new PlatformNotSupportedException() })
        {
            var keychain = new MacKeychain(new FakeKeychainCalls { Throws = missing });
            string kind = missing.GetType().Name;

            Assert.AreEqual(MacSecurityFramework.NotLoadable, keychain.WhyNotReachable(), $"A load that threw {kind} did not say why.");
            Assert.AreEqual(KeyringAnswer.Unreachable, keychain.TryGet(Service, Account, out byte[]? secret), $"A lookup that threw {kind} was not Unreachable.");
            Assert.IsNull(secret, $"A lookup that threw {kind} came back with data.");
            Assert.AreEqual(KeyringAnswer.Unreachable, keychain.TrySet(Service, Account, new byte[KeyFileCipher.KeySize]), $"A store that threw {kind} was not Unreachable.");
        }
    }

    // The real framework: loaded on a Mac (without asking for any item), and
    // not loaded anywhere else, where every call is Unreachable and a save
    // through the protector says why. On a Mac no item is asked for here: the
    // runner's login keychain is never touched outside the keychain step.
    [TestMethod]
    public void TheKeychainIsReachableOnlyOnAMac()
    {
        var keychain = new MacKeychain();
        if (OperatingSystem.IsMacOS())
        {
            Assert.IsNull(keychain.WhyNotReachable(), "The Security framework could not be loaded on this Mac.");
            return;
        }

        Assert.AreEqual(MacSecurityFramework.NotLoadable, keychain.WhyNotReachable(), "Off a Mac the keychain did not say why it cannot be used.");
        Assert.AreEqual(KeyringAnswer.Unreachable, keychain.TryGet(Service, Account, out byte[]? secret), "Off a Mac a lookup was not Unreachable.");
        Assert.IsNull(secret, "Off a Mac a lookup came back with data.");
        Assert.AreEqual(KeyringAnswer.Unreachable, keychain.TrySet(Service, Account, new byte[KeyFileCipher.KeySize]), "Off a Mac a store was not Unreachable.");

        var protector = new KeyringSecretProtector(keychain, () => false, Account);
        protector.AllowMasterKeyCreation();
        Assert.AreEqual(MacSecurityFramework.NotLoadable, protector.WhyNotAvailable, "Off a Mac the protector did not give the keychain's reason.");
        Exception? saving = Catch(() => new ProtectedKeyStore(NewFolder(), protector).Save(Name, NewKey()));
        Assert.IsInstanceOfType<InvalidOperationException>(saving, "Off a Mac a save did not say why.");
        Assert.AreEqual(MacSecurityFramework.NotLoadable, saving?.Message, "Off a Mac a save gave another reason.");
    }

    [TestMethod]
    public void TheMacExampleNeverTouchesTheKeychain()
    {
        bool asked = false;
        ISecretProtector example = MacKeychain.SecretsFor(isolatedSession: true, () =>
        {
            asked = true;
            return false;
        });
        Assert.IsInstanceOfType<SessionKeyProtector>(example, "An isolated session on a Mac did not get the session-only protector.");

        var store = new ProtectedKeyStore(NewFolder(), example);
        string key = NewKey();
        store.Save(Name, key);
        Assert.IsTrue(store.Load(Name) == key, "The key 'openalex' did not round trip in the example's session.");
        Assert.IsFalse(asked, "The example's session asked whether it runs on the interface thread, which only the keyring protector does.");

        ISecretProtector own = MacKeychain.SecretsFor(isolatedSession: false, () => false);
        Assert.IsInstanceOfType<KeyringSecretProtector>(own, "The own library on a Mac did not get the keyring protector.");
        Assert.AreEqual(StorageEnvironment.DataFolderName(), ((KeyringSecretProtector)own).Account, "The master key is not kept under the profile's account.");
    }

    // What DesktopPlatform.Register gives the core on a Mac, tested on every
    // runner: until the own library opens (W1a), every start is an isolated
    // session (the maintainer's question 4), so it gets the session-only
    // protector and the keychain is never asked. The macOS branch of Register
    // is read as text (Source\, the app's sources copied to the test output),
    // since it runs only on a Mac: it must hand the core MacSecrets, and the
    // keychain's protector may be chosen nowhere else.
    [TestMethod]
    public void TheMacRegistrationGivesEveryStartTheSessionOnlyProtector()
    {
        bool asked = false;
        ISecretProtector registered = DesktopPlatform.MacSecrets(() =>
        {
            asked = true;
            return false;
        });
        Assert.IsInstanceOfType<SessionKeyProtector>(registered,
            "On a Mac, Register gives the core a protector over the keychain, though every start opens an isolated session until W1a opens the own library.");

        var store = new ProtectedKeyStore(NewFolder(), registered);
        string key = NewKey();
        store.Save(Name, key);
        Assert.IsTrue(store.Load(Name) == key, "The key 'openalex' did not round trip through the protector Register gives the core on a Mac.");
        Assert.IsFalse(asked, "The protector Register gives the core on a Mac asked whether it runs on the interface thread, which only the keyring protector does.");

        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Source", "Platform", "DesktopPlatform.cs"));
        int mac = source.IndexOf("OperatingSystem.IsMacOS()", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, mac, "DesktopPlatform.cs has no macOS branch.");
        int end = source.IndexOf('}', mac);
        string branch = source[mac..end];
        Assert.Contains("PlatformServices.Secrets = MacSecrets(", branch, $"The macOS branch of Register does not give the core MacSecrets: {branch}");

        string[] choices = [.. Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Source"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadAllLines(file).Where(line => line.Contains("MacKeychain.SecretsFor(", StringComparison.Ordinal)).Select(line => Path.GetFileName(file) + ": " + line.Trim()))];
        CollectionAssert.AreEqual(new[] { "DesktopPlatform.cs: MacKeychain.SecretsFor(isolatedSession: true, isInterfaceThread);" }, choices,
            $"The keychain's protector is chosen somewhere other than DesktopPlatform.MacSecrets, or for a session that is not isolated: {string.Join(" | ", choices)}");
    }

    // No exception the keychain or its protector raises carries a secret: not
    // as text, not in hexadecimal, not in Base64. Every failing path runs, and
    // every secret the calls were offered (the master keys the protector made)
    // and every key saved is looked for in each exception's full text.
    [TestMethod]
    public void NoKeychainExceptionCarriesAKey()
    {
        var exceptions = new List<Exception>();
        var secrets = new List<byte[]>();
        void Collect(Action action)
        {
            if (Catch(action) is { } ex)
            {
                exceptions.Add(ex);
            }
        }

        byte[] value = Encoding.UTF8.GetBytes("made-up-test-value-" + Guid.NewGuid().ToString("N"));
        secrets.Add(value);
        var bare = new MacKeychain(new FakeKeychainCalls());
        Collect(() => bare.TrySet(Service, Account, null!));
        Collect(() => bare.TrySet("", Account, value));
        Collect(() => bare.TrySet(Service, "", value));
        Collect(() => bare.TryGet("", Account, out _));
        if (!OperatingSystem.IsMacOS())
        {
            var framework = new MacSecurityFramework();
            Collect(() => framework.AddPassword(Service, Account, value));
            Collect(() => framework.UpdatePassword(Service, Account, value));
            Collect(() => framework.CopyPassword(Service, Account, out _));
        }

        int offered = 0;
        int[] failures = [MacKeychain.UserCanceled, MacKeychain.AuthFailed, MacKeychain.InteractionNotAllowed, MacKeychain.NoDefaultKeychain, MacKeychain.ItemNotFound, -50];
        foreach (int status in failures)
        {
            var calls = new FakeKeychainCalls { AddStatus = status };
            var protector = new KeyringSecretProtector(new MacKeychain(calls), () => false, Account, clock: new ManualClock());
            protector.AllowMasterKeyCreation();
            var store = new ProtectedKeyStore(NewFolder(), protector);
            string key = NewKey();
            secrets.Add(Encoding.UTF8.GetBytes(key));
            Collect(() => store.Save(Name, key));
            Collect(() => protector.Protect(Encoding.UTF8.GetBytes(key)));
            Collect(() => protector.Unprotect(KeyFileCipher.Encrypt(RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize), Encoding.UTF8.GetBytes(key))));
            offered += calls.Offered.Count;
            secrets.AddRange(calls.Offered);
        }

        Assert.IsGreaterThanOrEqualTo(4 + (3 * failures.Length), exceptions.Count, "Fewer failing paths raised an exception than this test runs.");
        Assert.AreEqual(failures.Length, offered, "The protector did not offer the keychain one master key a save, so there is no master key to look for.");
        foreach (Exception ex in exceptions)
        {
            string text = ex.ToString();
            foreach (byte[] secret in secrets)
            {
                Assert.IsFalse(
                    text.Contains(Encoding.UTF8.GetString(secret), StringComparison.Ordinal) ||
                    text.Contains(Convert.ToHexString(secret), StringComparison.OrdinalIgnoreCase) ||
                    text.Contains(Convert.ToBase64String(secret), StringComparison.Ordinal),
                    $"A {ex.GetType().Name} carries a secret of {secret.Length} bytes.");
            }
        }
    }

    private static string NewFolder() => Path.Combine(AssemblySetup.StorageRoot, "mac-keys-" + Guid.NewGuid().ToString("N"));

    // A key made here: one word of printable characters, as the store asks.
    private static string NewKey() => "test-" + Guid.NewGuid().ToString("N");

    private static string[] FilesIn(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder) : [];

    private static Exception? Catch(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
