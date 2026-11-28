using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;

namespace PaperRoute.Desktop.Tests.Keys;

// The real Secret Service on Linux (start-up design 5.2, pull request K2),
// run only by CI's keys-linux job, which gives each test its own session
// (.github/scripts/Test-KeyringOnLinux.sh): no session bus; a bus with no
// keyring; a throwaway GNOME Keyring unlocked by a password made in the step.
// The job sets PAPERROUTE_KEYRING_JOB to the test's phase and runs one test
// at a time by its full name; a test run anywhere else fails and says so. The
// ordinary test runs leave the class out (TestCategory Manual).
//
// What each test did is printed for the job's log: the probe's answer, each
// answer of the keyring, the domain and code of libsecret's last error, and
// the length of each secret, never a secret. The secrets are random bytes and
// a made-up value made here. Items are kept under the account "K2-" and a
// random part, so none can be the person's own when this is run by hand, and
// each test removes its items (unless PAPERROUTE_KEYRING_KEEP=1, for a hand
// check that wants to see the item in the desktop's keyring window).
[TestClass]
[TestCategory(BoardBudgetTests.ManualCategory)]
[TestCategory(JobCategory)]
public sealed class SecretServiceJobTests
{
    public const string JobCategory = "LinuxKeyring";
    public const string PhaseVariable = "PAPERROUTE_KEYRING_JOB";
    public const string KeepVariable = "PAPERROUTE_KEYRING_KEEP";
    private const string TestService = "PaperRoute-K2-Test";

    // Bounds a failure only: an unlock prompt nobody can answer.
    private static readonly TimeSpan s_promptLimit = TimeSpan.FromMinutes(2);

    [TestMethod]
    public void TheSecretServiceKeepsAndReturnsTheMasterKey()
    {
        RequirePhase("keyring");
        var keyring = new SecretServiceKeyring();
        string account = NewAccount();
        string protectorAccount = NewAccount();
        string folder = Path.Combine(AssemblySetup.StorageRoot, "keys-" + Guid.NewGuid().ToString("N"));
        bool keep = Environment.GetEnvironmentVariable(KeepVariable) == "1";
        try
        {
            string? whyNot = keyring.WhyNotReachable();
            Report("probe", whyNot ?? "a keyring answers", keyring);
            Assert.IsNull(whyNot, "The probe says no keyring can be used.");

            byte[] first = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
            byte[] second = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
            Step("store", keyring.TrySet(TestService, account, first), KeyringAnswer.Found, keyring, $"a secret of {first.Length} bytes");
            Step("read back", keyring.TryGet(TestService, account, out byte[]? back), KeyringAnswer.Found, keyring, $"{back?.Length ?? 0} bytes");
            Assert.IsTrue(back is not null && back.AsSpan().SequenceEqual(first), "The secret read back is not the one stored.");

            Step("overwrite", keyring.TrySet(TestService, account, second), KeyringAnswer.Found, keyring, $"another secret of {second.Length} bytes");
            Step("read back after overwrite", keyring.TryGet(TestService, account, out byte[]? replaced), KeyringAnswer.Found, keyring, $"{replaced?.Length ?? 0} bytes");
            Assert.IsTrue(replaced is not null && replaced.AsSpan().SequenceEqual(second), "The overwritten secret did not come back as the new one.");

            Step("delete", keyring.TryDelete(TestService, account), KeyringAnswer.Found, keyring, "one item removed");
            Step("not found", keyring.TryGet(TestService, account, out byte[]? gone), KeyringAnswer.NotFound, keyring, gone is null ? "no secret" : "a secret");
            Assert.IsNull(gone, "A removed item still returned a secret.");

            // The protector over the real keyring: its master key is stored and
            // read back before a key file is written, and the next run finds it.
            string value = "made-up-value-" + Guid.NewGuid().ToString("N");
            var protector = new KeyringSecretProtector(keyring, () => false, protectorAccount);
            protector.AllowMasterKeyCreation();
            new ProtectedKeyStore(folder, protector).Save(ProtectedKeyStore.OpenAlex, value);
            Report("protector saves a key", $"a made-up value of {value.Length} characters", keyring);

            var nextRun = new KeyringSecretProtector(new SecretServiceKeyring(), () => false, protectorAccount);
            string? read = new ProtectedKeyStore(folder, nextRun).Load(ProtectedKeyStore.OpenAlex);
            Report("next run reads it", read is null ? "no key" : $"{read.Length} characters", keyring);
            Assert.IsTrue(read == value, "The next run did not read the key with the master key from the keyring.");

            Step("master key in the keyring", keyring.TryGet(KeyringSecretProtector.Service, protectorAccount, out byte[]? master), KeyringAnswer.Found, keyring, $"{master?.Length ?? 0} bytes");
            Assert.AreEqual(KeyFileCipher.KeySize, master?.Length, "The keyring does not hold a 256-bit master key.");
            if (keep)
            {
                Console.WriteLine($"K2 keyring job: kept the master key item, labelled \"{SecretServiceKeyring.Label(protectorAccount)}\".");
                Console.WriteLine($"K2 keyring job: remove it with: secret-tool clear service {KeyringSecretProtector.Service} account {protectorAccount}");
            }
        }
        finally
        {
            keyring.TryDelete(TestService, account);
            if (!keep)
            {
                keyring.TryDelete(KeyringSecretProtector.Service, protectorAccount);
            }

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [TestMethod]
    public void ALockedCollectionIsLockedNotNotFound()
    {
        RequirePhase("locked");
        var keyring = new SecretServiceKeyring();
        string account = NewAccount();
        Report("probe", keyring.WhyNotReachable() ?? "a keyring answers", keyring);
        Step("store", keyring.TrySet(TestService, account, RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize)), KeyringAnswer.Found, keyring, "a secret of 32 bytes");

        // The default collection, locked through the Secret Service's own Lock
        // call, which needs no password.
        string alias = Gdbus("org.freedesktop.Secret.Service.ReadAlias", "default");
        Match path = Regex.Match(alias, @"objectpath '(/org/freedesktop/secrets/collection/[^']+)'");
        Assert.IsTrue(path.Success, $"The default collection's path was not read; gdbus said: {alias}");
        Gdbus("org.freedesktop.Secret.Service.Lock", $"['{path.Groups[1].Value}']");

        // libsecret may ask the keyring to unlock it; with no one at the
        // prompt the request ends dismissed, and the item stays locked.
        KeyringAnswer answer = KeyringAnswer.Found;
        var lookup = Task.Run(() => answer = keyring.TryGet(TestService, account, out _));
        Assert.IsTrue(lookup.Wait(s_promptLimit), "The lookup in a locked collection did not answer in two minutes: an unlock prompt may be waiting.");
        Step("read a locked item", answer, KeyringAnswer.Locked, keyring, "no secret");
    }

    [TestMethod]
    public void NoSessionBusIsUnreachable()
    {
        RequirePhase("no-bus");
        Unreachable(SecretServiceKeyring.NoSessionBus);
    }

    [TestMethod]
    public void ABusWithoutAProviderIsUnreachable()
    {
        RequirePhase("no-provider");
        Unreachable(SecretServiceKeyring.NoProvider);
    }

    // The probe's reason, a lookup's answer, and a save through the protector
    // and the key store that keeps nothing and says why.
    private static void Unreachable(string reason)
    {
        var keyring = new SecretServiceKeyring();
        string? whyNot = keyring.WhyNotReachable();
        Report("probe", whyNot ?? "a keyring answers", keyring);
        Assert.AreEqual(reason, whyNot, "The probe gave another reason.");
        Step("read", keyring.TryGet(TestService, NewAccount(), out _), KeyringAnswer.Unreachable, keyring, "no secret");

        var protector = new KeyringSecretProtector(keyring, () => false, NewAccount());
        protector.AllowMasterKeyCreation();
        string folder = Path.Combine(AssemblySetup.StorageRoot, "keys-" + Guid.NewGuid().ToString("N"));
        InvalidOperationException refused = Assert.ThrowsExactly<InvalidOperationException>(() => new ProtectedKeyStore(folder, protector).Save(ProtectedKeyStore.OpenAlex, "made-up-value"));
        Report("protector saves a key", refused.Message, keyring);
        Assert.AreEqual(reason, refused.Message, "A save did not say why no key was kept.");
        Assert.IsFalse(Directory.Exists(folder) && Directory.EnumerateFiles(folder).Any(), "A save with no keyring left a file.");
    }

    private static void RequirePhase(string phase)
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Fail($"Runs on Linux only, in CI's keys-linux job (TestCategory {JobCategory}).");
        }

        string? actual = Environment.GetEnvironmentVariable(PhaseVariable);
        if (actual != phase)
        {
            Assert.Fail($"Runs only in the keys-linux job's session that sets {PhaseVariable}={phase}; here it is '{actual ?? "unset"}'.");
        }
    }

    private static string NewAccount() => "K2-" + Guid.NewGuid().ToString("N")[..12];

    private static void Step(string step, KeyringAnswer answer, KeyringAnswer expected, SecretServiceKeyring keyring, string what)
    {
        Report(step, $"{answer} ({what})", keyring);
        Assert.AreEqual(expected, answer, $"The keyring's answer to '{step}' is not {expected}.");
    }

    private static void Report(string step, string result, SecretServiceKeyring keyring)
    {
        string error = keyring.LastError is { } last ? $"; libsecret's last error so far: {last.Domain} {last.Code}" : string.Empty;
        Console.WriteLine($"K2 keyring job: {step}: {result}{error}");
    }

    // One call to the Secret Service through gdbus, with its output printed.
    private static string Gdbus(string method, string argument)
    {
        var start = new ProcessStartInfo("gdbus") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string part in new[] { "call", "--session", "--dest", "org.freedesktop.secrets", "--object-path", "/org/freedesktop/secrets", "--method", method, argument })
        {
            start.ArgumentList.Add(part);
        }

        using Process process = Process.Start(start) ?? throw new AssertFailedException("gdbus did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        Assert.IsTrue(process.WaitForExit(TimeSpan.FromSeconds(60)), $"gdbus {method} did not end in a minute.");
        string said = output.GetAwaiter().GetResult().Trim();
        Console.WriteLine($"K2 keyring job: gdbus {method} {argument}: exit {process.ExitCode}: {said} {errors.GetAwaiter().GetResult().Trim()}");
        Assert.AreEqual(0, process.ExitCode, $"gdbus {method} failed.");
        return said;
    }
}
