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

    // Bounds a failure only: a prompt nobody can answer (to unlock a
    // collection, or to make one), or a keyring that never replies. Every
    // keyring call of these tests runs on a worker under it, so a test that
    // meets one ends with the step's name, and everything it printed before
    // reaches the job's log (dotnet test prints a test's output only when the
    // test ends).
    private static readonly TimeSpan s_callLimit = TimeSpan.FromMinutes(2);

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
            string? whyNot = Bounded("probe", keyring.WhyNotReachable);
            Report("probe", whyNot ?? "a keyring answers", keyring);
            Assert.IsNull(whyNot, "The probe says no keyring can be used.");

            byte[] first = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
            byte[] second = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
            Step("store", Bounded("store", () => keyring.TrySet(TestService, account, first)), KeyringAnswer.Found, keyring, $"a secret of {first.Length} bytes");
            (KeyringAnswer answer, byte[]? back) = Read("read back", keyring, TestService, account);
            Step("read back", answer, KeyringAnswer.Found, keyring, $"{back?.Length ?? 0} bytes");
            Assert.IsTrue(back is not null && back.AsSpan().SequenceEqual(first), "The secret read back is not the one stored.");

            Step("overwrite", Bounded("overwrite", () => keyring.TrySet(TestService, account, second)), KeyringAnswer.Found, keyring, $"another secret of {second.Length} bytes");
            (answer, byte[]? replaced) = Read("read back after overwrite", keyring, TestService, account);
            Step("read back after overwrite", answer, KeyringAnswer.Found, keyring, $"{replaced?.Length ?? 0} bytes");
            Assert.IsTrue(replaced is not null && replaced.AsSpan().SequenceEqual(second), "The overwritten secret did not come back as the new one.");

            Step("delete", Bounded("delete", () => keyring.TryDelete(TestService, account)), KeyringAnswer.Found, keyring, "one item removed");
            (answer, byte[]? gone) = Read("not found", keyring, TestService, account);
            Step("not found", answer, KeyringAnswer.NotFound, keyring, gone is null ? "no secret" : "a secret");
            Assert.IsNull(gone, "A removed item still returned a secret.");

            // The protector over the real keyring: its master key is stored and
            // read back before a key file is written, and the next run finds it.
            string value = "made-up-value-" + Guid.NewGuid().ToString("N");
            var protector = new KeyringSecretProtector(keyring, () => false, protectorAccount);
            protector.AllowMasterKeyCreation();
            Bounded("protector saves a key", () => new ProtectedKeyStore(folder, protector).Save(ProtectedKeyStore.OpenAlex, value));
            Report("protector saves a key", $"a made-up value of {value.Length} characters", keyring);

            var nextRun = new KeyringSecretProtector(new SecretServiceKeyring(), () => false, protectorAccount);
            string? read = Bounded("next run reads it", () => new ProtectedKeyStore(folder, nextRun).Load(ProtectedKeyStore.OpenAlex));
            Report("next run reads it", read is null ? "no key" : $"{read.Length} characters", keyring);
            Assert.IsTrue(read == value, "The next run did not read the key with the master key from the keyring.");

            (answer, byte[]? master) = Read("master key in the keyring", keyring, KeyringSecretProtector.Service, protectorAccount);
            Step("master key in the keyring", answer, KeyringAnswer.Found, keyring, $"{master?.Length ?? 0} bytes");
            Assert.AreEqual(KeyFileCipher.KeySize, master?.Length, "The keyring does not hold a 256-bit master key.");
            if (keep)
            {
                Console.WriteLine($"K2 keyring job: kept the master key item, labelled \"{SecretServiceKeyring.Label(protectorAccount)}\".");
                Console.WriteLine($"K2 keyring job: remove it with: secret-tool clear service {KeyringSecretProtector.Service} account {protectorAccount}");
            }
        }
        finally
        {
            // Bounded too, so a keyring that stopped answering above cannot
            // hold the test here; a clean-up that does not answer is printed.
            CleanUp("remove the test item", () => keyring.TryDelete(TestService, account));
            if (!keep)
            {
                CleanUp("remove the master key item", () => keyring.TryDelete(KeyringSecretProtector.Service, protectorAccount));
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
        Report("probe", Bounded("probe", keyring.WhyNotReachable) ?? "a keyring answers", keyring);
        byte[] secret = RandomNumberGenerator.GetBytes(KeyFileCipher.KeySize);
        Step("store", Bounded("store", () => keyring.TrySet(TestService, account, secret)), KeyringAnswer.Found, keyring, $"a secret of {secret.Length} bytes");

        // The default collection, locked through the Secret Service's own Lock
        // call, which needs no password.
        string alias = Gdbus("org.freedesktop.Secret.Service.ReadAlias", "default");
        Match path = Regex.Match(alias, @"objectpath '(/org/freedesktop/secrets/collection/[^']+)'");
        Assert.IsTrue(path.Success, $"The default collection's path was not read; gdbus said: {alias}");
        Gdbus("org.freedesktop.Secret.Service.Lock", $"['{path.Groups[1].Value}']");

        // libsecret may ask the keyring to unlock it; with no one at the
        // prompt the request ends dismissed, and the item stays locked.
        (KeyringAnswer answer, byte[]? found) = Read("read a locked item", keyring, TestService, account);
        Step("read a locked item", answer, KeyringAnswer.Locked, keyring, found is null ? "no secret" : "a secret");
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
        string? whyNot = Bounded("probe", keyring.WhyNotReachable);
        Report("probe", whyNot ?? "a keyring answers", keyring);
        Assert.AreEqual(reason, whyNot, "The probe gave another reason.");
        (KeyringAnswer answer, byte[]? found) = Read("read", keyring, TestService, NewAccount());
        Step("read", answer, KeyringAnswer.Unreachable, keyring, found is null ? "no secret" : "a secret");

        var protector = new KeyringSecretProtector(keyring, () => false, NewAccount());
        protector.AllowMasterKeyCreation();
        string folder = Path.Combine(AssemblySetup.StorageRoot, "keys-" + Guid.NewGuid().ToString("N"));
        InvalidOperationException refused = Bounded("protector saves a key", () => Assert.ThrowsExactly<InvalidOperationException>(() => new ProtectedKeyStore(folder, protector).Save(ProtectedKeyStore.OpenAlex, "made-up-value")));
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

    // One keyring call on a worker, waited for up to s_callLimit; a call that
    // does not answer fails the test with the step's name. What the call
    // throws is thrown here as it was.
    private static T Bounded<T>(string step, Func<T> call)
    {
        Task<T> task = Task.Run(call);
        if (!Answered(task))
        {
            Assert.Fail($"{step} did not answer in two minutes: a prompt may be waiting, or the keyring does not reply.");
        }

        return task.GetAwaiter().GetResult();
    }

    private static void Bounded(string step, Action call) => Bounded(step, () =>
    {
        call();
        return true;
    });

    // A lookup, with what it found.
    private static (KeyringAnswer Answer, byte[]? Secret) Read(string step, SecretServiceKeyring keyring, string service, string account) =>
        Bounded(step, () => (keyring.TryGet(service, account, out byte[]? secret), secret));

    // A clean-up after the test: bounded, and never thrown over the test's
    // own failure.
    private static void CleanUp(string step, Func<KeyringAnswer> call)
    {
        Task<KeyringAnswer> task = Task.Run(call);
        if (!Answered(task))
        {
            Console.WriteLine($"K2 keyring job: {step}: did not answer in two minutes; left as it is.");
        }
        else if (task.IsFaulted)
        {
            Console.WriteLine($"K2 keyring job: {step}: failed ({task.Exception?.InnerException?.GetType().Name}).");
        }
        else
        {
            Console.WriteLine($"K2 keyring job: {step}: {task.Result}");
        }
    }

    private static bool Answered(Task task)
    {
        try
        {
            return task.Wait(s_callLimit);
        }
        catch (AggregateException)
        {
            return true; // it answered by throwing; the caller reads it
        }
    }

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
