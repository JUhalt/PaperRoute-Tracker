using System.Diagnostics;
using System.Text;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;

namespace PaperRoute.Desktop.Tests.Keys;

// The real login-keychain form (start-up design 2.7 and its test table,
// pull request K3): MacKeychain over the Security framework itself. These run
// only in the keychain step of the macOS CI job (.github/scripts/
// Test-MacKeychain.ps1), which makes a keychain of its own with a generated
// password, makes it the user's default and only keychain for the step, runs
// this class and deletes the keychain. They are marked Manual, so no ordinary
// test run reaches them, and each fails, never skips, anywhere else: off a
// Mac, without the step's variables, or when the default keychain is not the
// step's own, so a run can never write to a login keychain.
//
// Each call's status code goes into the step's record (one line per store,
// read back, overwrite, delete and "not found"), which the step prints and
// checks. A value is printed only by its length: the test values are made-up
// strings and random master keys, never a real secret.
[TestClass]
public sealed class MacKeychainRunnerTests
{
    public const string Category = "MacKeychain";

    // The step's keychain file and the record it prints.
    public const string KeychainVariable = "PAPERROUTE_TEST_KEYCHAIN";
    public const string RecordVariable = "PAPERROUTE_KEYCHAIN_RECORD";

    private const string Service = KeyringSecretProtector.Service;
    private static readonly TimeSpan s_toolLimit = TimeSpan.FromSeconds(60);

    private string _keychain = "";
    private string _record = "";

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void RequireTheStepsOwnKeychain()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Fail("The real keychain is shown only on a Mac, in the keychain step of the macOS CI job (Test-MacKeychain.ps1).");
        }

        _keychain = Environment.GetEnvironmentVariable(KeychainVariable) ?? "";
        _record = Environment.GetEnvironmentVariable(RecordVariable) ?? "";
        if (_keychain.Length == 0 || _record.Length == 0)
        {
            Assert.Fail($"{KeychainVariable} and {RecordVariable} are not both set: these tests run only in the keychain step, which makes its own keychain.");
        }

        Assert.IsTrue(File.Exists(_keychain), $"The step's keychain {_keychain} does not exist.");
        string defaultKeychain = Tool("security", "default-keychain", "-d", "user").Output.Trim().Trim('"');
        Assert.AreEqual(Path.GetFullPath(_keychain), Path.GetFullPath(defaultKeychain),
            "The user's default keychain is not the step's own, so nothing is written: a store would land in that keychain.");
    }

    // The design's first test: the keyring protector over the real keychain
    // makes a master key, stores it, reads it back and seals a key file with
    // it; the next run reads the same master key and opens the file.
    [TestMethod]
    [TestCategory(BoardBudgetTests.ManualCategory)]
    [TestCategory(Category)]
    public void TheKeychainKeepsAndReturnsTheMasterKey()
    {
        string account = NewAccount();
        var calls = new RecordingCalls(new MacSecurityFramework());
        try
        {
            string folder = Path.Combine(AssemblySetup.StorageRoot, "mac-keychain-" + Guid.NewGuid().ToString("N"));
            const string Value = "made-up-k3-test-value-not-a-secret";
            var protector = new KeyringSecretProtector(new MacKeychain(calls), () => false, account);
            protector.AllowMasterKeyCreation();
            Assert.IsNull(protector.WhyNotAvailable, "The keychain was not reachable on this Mac.");

            new ProtectedKeyStore(folder, protector).Save(ProtectedKeyStore.OpenAlex, Value);
            Write("not found", calls.Take("SecItemCopyMatching", 1), "no master key before the first save");
            Write("store", calls.Take("SecItemAdd", 1), "the new master key");
            Write("read back", calls.Take("SecItemCopyMatching", 1), "the master key, before it is used");
            Assert.IsEmpty(calls.Pending, $"The protector made other calls: {string.Join(", ", calls.Pending)}.");
            WriteInTheStepsKeychain(account);

            var nextRun = new ProtectedKeyStore(folder, new KeyringSecretProtector(new MacKeychain(calls), () => false, account));
            Assert.IsTrue(nextRun.Load(ProtectedKeyStore.OpenAlex) == Value,
                $"The next run did not open the key file (a made-up value of {Value.Length} characters) with the master key from the keychain.");
            Write("read back", calls.Take("SecItemCopyMatching", 1), $"the master key in the next run, which opened the key file of a made-up value of {Value.Length} characters");
        }
        finally
        {
            Finish(calls, account);
        }
    }

    // The design's second test.
    [TestMethod]
    [TestCategory(BoardBudgetTests.ManualCategory)]
    [TestCategory(Category)]
    public void AMissingItemIsNotFound()
    {
        string account = NewAccount();
        var calls = new RecordingCalls(new MacSecurityFramework());
        var keychain = new MacKeychain(calls);
        try
        {
            Assert.AreEqual(KeyringAnswer.NotFound, keychain.TryGet(Service, account, out byte[]? secret), "An item never stored was not NotFound.");
            Assert.IsNull(secret, "An item never stored came back with data.");
            Call lookup = calls.Take("SecItemCopyMatching", 1)[0];
            Assert.AreEqual(MacKeychain.ItemNotFound, lookup.Status, "A lookup of an item never stored did not end with errSecItemNotFound.");
            Write("not found", [lookup], "an item never stored");
        }
        finally
        {
            Finish(calls, account);
        }
    }

    // The design's third test: a store over an item that is there (SecItemAdd
    // ends with errSecDuplicateItem) updates it, and the read gives back what
    // was stored last. Then the item is deleted and is not found again.
    [TestMethod]
    [TestCategory(BoardBudgetTests.ManualCategory)]
    [TestCategory(Category)]
    public void ADuplicateAddReadsBackTheStoredKey()
    {
        string account = NewAccount();
        var calls = new RecordingCalls(new MacSecurityFramework());
        var keychain = new MacKeychain(calls);
        byte[] first = Encoding.UTF8.GetBytes("made-up-k3-first-value");
        byte[] second = Encoding.UTF8.GetBytes("made-up-k3-second-value-longer");
        try
        {
            Assert.AreEqual(KeyringAnswer.Found, keychain.TrySet(Service, account, first), "The first store was not taken.");
            Write("store", calls.Take("SecItemAdd", 1), $"a made-up value of {first.Length} bytes");
            WriteInTheStepsKeychain(account);

            Assert.AreEqual(KeyringAnswer.Found, keychain.TryGet(Service, account, out byte[]? back), "The stored item was not found.");
            Assert.IsTrue(back is not null && back.AsSpan().SequenceEqual(first), $"The item read back is not the made-up value of {first.Length} bytes that was stored.");
            Write("read back", calls.Take("SecItemCopyMatching", 1), $"{back?.Length} bytes, the same as stored");

            Assert.AreEqual(KeyringAnswer.Found, keychain.TrySet(Service, account, second), "A store over the item was not taken.");
            Call[] overwrite = calls.Take("SecItemAdd", 1).Concat(calls.Take("SecItemUpdate", 1)).ToArray();
            Assert.AreEqual(MacKeychain.DuplicateItem, overwrite[0].Status, "A second add of the item did not end with errSecDuplicateItem.");
            Write("overwrite", overwrite, $"a made-up value of {second.Length} bytes over the first");

            Assert.AreEqual(KeyringAnswer.Found, keychain.TryGet(Service, account, out back), "The overwritten item was not found.");
            Assert.IsTrue(back is not null && back.AsSpan().SequenceEqual(second), $"The item read back is not the made-up value of {second.Length} bytes stored last.");
            Write("read back", calls.Take("SecItemCopyMatching", 1), $"{back?.Length} bytes, the value stored last");

            Assert.AreEqual(MacKeychain.Success, calls.DeletePassword(Service, account), "The item could not be deleted.");
            Write("delete", calls.Take("SecItemDelete", 1), "the item");

            Assert.AreEqual(KeyringAnswer.NotFound, keychain.TryGet(Service, account, out back), "A deleted item was still found.");
            Assert.IsNull(back, "A deleted item came back with data.");
            Write("not found", calls.Take("SecItemCopyMatching", 1), "the deleted item");
        }
        finally
        {
            Finish(calls, account);
        }
    }

    private static string NewAccount() => "PaperRoute-K3-" + Guid.NewGuid().ToString("N");

    // The item is in the step's keychain, and so not in any other: the
    // `security` tool finds it there by its attributes (no secret is read).
    private void WriteInTheStepsKeychain(string account)
    {
        (int code, _) = Tool("security", "find-generic-password", "-s", Service, "-a", account, _keychain);
        Assert.AreEqual(0, code, "The stored item is not in the step's own keychain.");
        Append($"{TestContext.TestName}: in the step's keychain: security find-generic-password exit code {code}");
    }

    private void Write(string operation, IReadOnlyList<Call> calls, string what) =>
        Append($"{TestContext.TestName}: {operation}: {string.Join(" then ", calls)} ({what})");

    private void Append(string line) => File.AppendAllText(_record, line + Environment.NewLine);

    // After a failure, the calls not yet written go into the record with
    // their status codes; then whatever the test stored is deleted (the step
    // deletes the keychain too).
    private void Finish(RecordingCalls calls, string account)
    {
        if (calls.Pending.Count > 0)
        {
            Append($"{TestContext.TestName}: calls before the failure: {string.Join(" then ", calls.Pending)}");
        }

        try
        {
            calls.DeletePassword(Service, account);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // The keychain goes at the end of the step anyway.
        }
    }

    private static (int Code, string Output) Tool(string file, params string[] arguments)
    {
        var start = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new AssertFailedException($"{file} could not be started.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(s_toolLimit))
        {
            process.Kill(entireProcessTree: true);
            throw new AssertFailedException($"{file} {arguments[0]} did not end within {s_toolLimit.TotalSeconds} s.");
        }

        _ = error.GetAwaiter().GetResult();
        return (process.ExitCode, output.GetAwaiter().GetResult());
    }

    // One call to the framework: its name, its status code and the length of
    // the data it was given or gave back. Never the data.
    private sealed record Call(string Name, int Status, int? Length)
    {
        public override string ToString() =>
            $"{Name} status {Status} ({StatusName(Status)}){(Length is int length ? $", {length} bytes" : "")}";

        private static string StatusName(int status) => status switch
        {
            MacKeychain.Success => "errSecSuccess",
            MacKeychain.ItemNotFound => "errSecItemNotFound",
            MacKeychain.DuplicateItem => "errSecDuplicateItem",
            MacKeychain.InteractionNotAllowed => "errSecInteractionNotAllowed",
            MacKeychain.AuthFailed => "errSecAuthFailed",
            MacKeychain.UserCanceled => "errSecUserCanceled",
            _ => "another status",
        };
    }

    // The real calls, each recorded as it returns.
    private sealed class RecordingCalls(IMacKeychainCalls inner) : IMacKeychainCalls
    {
        private readonly object _gate = new();
        private readonly List<Call> _calls = [];

        public IReadOnlyList<Call> Pending
        {
            get
            {
                lock (_gate)
                {
                    return [.. _calls];
                }
            }
        }

        // The next calls, which must be `count` calls of that name.
        public Call[] Take(string name, int count)
        {
            lock (_gate)
            {
                Call[] taken = [.. _calls.Take(count)];
                Assert.IsTrue(taken.Length == count && taken.All(call => call.Name == name),
                    $"Expected {count} call(s) of {name}; the calls made were: {(_calls.Count == 0 ? "none" : string.Join(", ", _calls))}.");
                _calls.RemoveRange(0, count);
                return taken;
            }
        }

        public string? WhyNotLoadable() => inner.WhyNotLoadable();

        public int CopyPassword(string service, string account, out byte[]? secret)
        {
            int status = inner.CopyPassword(service, account, out secret);
            Add(new Call("SecItemCopyMatching", status, secret?.Length));
            return status;
        }

        public int AddPassword(string service, string account, byte[] secret) =>
            Add(new Call("SecItemAdd", inner.AddPassword(service, account, secret), secret.Length));

        public int UpdatePassword(string service, string account, byte[] secret) =>
            Add(new Call("SecItemUpdate", inner.UpdatePassword(service, account, secret), secret.Length));

        public int DeletePassword(string service, string account) =>
            Add(new Call("SecItemDelete", inner.DeletePassword(service, account), null));

        private int Add(Call call)
        {
            lock (_gate)
            {
                _calls.Add(call);
            }

            return call.Status;
        }
    }
}
