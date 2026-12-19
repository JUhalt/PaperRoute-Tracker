using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace PaperRoute.Desktop.Startup;

// Whether this system has an OpenSSL library that the bundled .NET runtime can
// load (issue #509; start-up's step "openssl", StartupSequence). On Linux .NET
// does all its cryptography through the system's OpenSSL, loaded at the first
// use of cryptography. When the runtime finds no library it can load, it
// writes "No usable version of libssl was found" and aborts the process
// (exit code 134) before PaperRoute can say a word (opensslshim.c in
// src/native/libs/System.Security.Cryptography.Native of dotnet/runtime,
// InitializeOpenSSLShim: lines 177-181 at the tag v10.0.14, 183-187 at
// v10.0.15 and v10.0.16). So start-up asks first, the same way the runtime
// will. Line numbers below are the same at the tags v10.0.14 and v10.0.15
// unless a tag is named. The SDK pin (global.json, SDK 10.0.405) bundles
// 10.0.16. At the tag v10.0.16 the four files cited here (opensslshim.c,
// System.Security.Cryptography.csproj, module.cpp and nativelibrary.cpp)
// are the same as at v10.0.15, line for line and byte for byte (the same
// git blobs; read on 2026-12-18), so every line cited at v10.0.15 holds at
// v10.0.16 too.
//
// Only Linux. On macOS the runtime's cryptography uses Apple's own libraries
// (System.Security.Cryptography.csproj, line 19: UseAppleCrypto for osx; line
// 1462: OpenSsl.NotSupported.cs for osx), and on Windows Windows' own (CNG:
// line 1586, BCryptGenRandom). OpenSSL is the Unix form only (line 20:
// UseOpenSsl for unix; lines 974 and 1107: the shim's initializer and the
// random numbers through it). All lines are the same at the tags v10.0.14,
// v10.0.15 and v10.0.16, and so are those of module.cpp and
// nativelibrary.cpp in the next paragraph.
//
// How the probe asks without changing what the runtime loads afterwards:
// - It never uses .NET cryptography. It asks the system's loader directly,
//   through NativeLibrary.TryLoad, which on Linux is dlopen(name, RTLD_LAZY)
//   (coreclr's pal/src/loader/module.cpp, line 1525, reached through
//   vm/nativelibrary.cpp, lines 187 and 257), the very call the runtime's
//   shim makes (opensslshim.c, line 58). NativeLibrary.Free is dlclose
//   (module.cpp, line 592). Both libraries lie in the runtime's one folder,
//   so the two calls search the same places.
// - It tries the runtime's own names in the runtime's own order and stops at
//   the first that loads. That is the library the runtime will load anyway,
//   so whether or not it stays loaded after Free, the runtime then gets the
//   same one. A name that fails to load leaves nothing loaded. It never tries
//   a name the runtime would not try, so it never brings a second OpenSSL
//   into the process.
//
// The names are kept here, one list for each runtime whose source was read,
// keyed by that runtime's version. The app looks up the runtime it runs on
// (Environment.Version). A runtime whose list was not read is not probed
// at all: the runtime then decides as before, and a start that would work is
// never stopped by a stale list. EveryBundledRuntimeHasItsListRead ties the
// table to the runtime the SDK pin bundles, so a move of the pin fails that
// test until someone has read the new runtime's list.
public static class OpenSslProbe
{
    // The runtime reads this variable first: a version such as "3" or "1.1",
    // tried as "libssl.so." plus the value before every other name, and only
    // when the value is at most 32 bytes long (opensslshim.c, lines 69-90,
    // MaxVersionStringLength at line 33). When that name does not load, the
    // runtime goes on with its own list (line 100).
    public const string OverrideVariable = "DOTNET_OPENSSL_VERSION_OVERRIDE";

    public const int LongestOverride = 32;

    // The metadata key under which the build records the runtime that a
    // self-contained publish bundles (PaperRoute.Desktop.csproj).
    public const string BundledRuntimeKey = "PaperRoute.BundledRuntime";

    // The versions the runtime tries after the override, in its order, on
    // Linux (not Android, not FreeBSD), read in opensslshim.c,
    // OpenLibraryOnce:
    // - v10.0.14: lines 100-129: "3", "1.1", "1.0.2", "1.0.0", "10".
    // - v10.0.15: lines 100-135: the same five in the same order, OpenSSL 3
    //   still first ("Prefer OpenSSL 3.x", line 102), then "4" last, at line
    //   134 ("OpenSSL 4 is supported as a non-preferred fallback.", line 133;
    //   dotnet/runtime#135534). So where both are installed the runtime loads
    //   OpenSSL 3, and where only OpenSSL 4 is, as on Ubuntu 26.10, it loads
    //   that.
    // - v10.0.16, the runtime the SDK pin bundles: the file is v10.0.15's,
    //   unchanged (git blob e83f42d), so lines 100-135 try the same six in
    //   the same order, "4" last at line 134.
    // The older rows stay: a build of another runtime may run this code.
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> VersionsTriedByRuntime =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["10.0.14"] = ["3", "1.1", "1.0.2", "1.0.0", "10"],
            ["10.0.15"] = ["3", "1.1", "1.0.2", "1.0.0", "10", "4"],
            ["10.0.16"] = ["3", "1.1", "1.0.2", "1.0.0", "10", "4"],
        };

    // The file the runtime asks the loader for (opensslshim.c, lines 42-44).
    public static string FileName(string version) => "libssl.so." + version;

    // Every name the runtime would try, in its order, with the override
    // first when it is set and short enough; null when this runtime's list
    // was not read.
    public static IReadOnlyList<string>? NamesTried(string runtimeVersion, string? overrideValue)
    {
        ArgumentNullException.ThrowIfNull(runtimeVersion);
        if (!VersionsTriedByRuntime.TryGetValue(runtimeVersion, out IReadOnlyList<string>? versions))
        {
            return null;
        }

        var names = new List<string>();
        if (overrideValue is not null && Encoding.UTF8.GetByteCount(overrideValue) <= LongestOverride)
        {
            names.Add(FileName(overrideValue));
        }

        names.AddRange(versions.Select(FileName));
        return names;
    }

    // The probe itself, over any loader: on a system that is not Linux it
    // asks nothing; on Linux it tries the runtime's names in order and stops
    // at the first that loads.
    public static OpenSslAnswer Find(bool linux, string runtimeVersion, string? overrideValue, Func<string, bool> loads)
    {
        ArgumentNullException.ThrowIfNull(loads);
        if (!linux)
        {
            return new OpenSslAnswer(OpenSslState.NotLinux, runtimeVersion, null, []);
        }

        if (NamesTried(runtimeVersion, overrideValue) is not { } names)
        {
            return new OpenSslAnswer(OpenSslState.RuntimeNotRead, runtimeVersion, null, []);
        }

        var tried = new List<string>();
        foreach (string name in names)
        {
            tried.Add(name);
            if (loads(name))
            {
                return new OpenSslAnswer(OpenSslState.Found, runtimeVersion, name, tried);
            }
        }

        return new OpenSslAnswer(OpenSslState.NoneFound, runtimeVersion, null, tried);
    }

    // The probe for this process: this system, the runtime it runs on, the
    // override it was started with, and the system's loader.
    public static OpenSslAnswer ForThisProcess() => ForThisProcess(OperatingSystem.IsLinux(), RunningRuntime());

    // The same over the system and runtime given, so that a test on any
    // system sees the override this process reads.
    public static OpenSslAnswer ForThisProcess(bool linux, string runtimeVersion) =>
        Find(linux, runtimeVersion, Environment.GetEnvironmentVariable(OverrideVariable), Loads);

    // True only when the probe ran and found none. A probe that fails says
    // nothing: the runtime then decides as before, so the probe can never
    // stop a start that would have worked.
    public static bool Lacks(Func<OpenSslAnswer> probe)
    {
        ArgumentNullException.ThrowIfNull(probe);
        try
        {
            return probe().State == OpenSslState.NoneFound;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // The runtime this process runs on, as "major.minor.patch": in a
    // self-contained publish, the runtime it bundles.
    public static string RunningRuntime()
    {
        Version version = Environment.Version;
        return $"{version.Major}.{version.Minor}.{version.Build}";
    }

    // The runtime a self-contained publish of this build bundles, as the
    // build recorded it; null when it was not recorded.
    public static string? BundledRuntime() =>
        typeof(OpenSslProbe).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => attribute.Key == BundledRuntimeKey)?.Value;

    // The start of the line the self-check prints (Describe).
    public const string LinePrefix = "OpenSSL probe: ";

    // The line the self-check prints first (DesktopStartupSteps.RunApp): what
    // this start's probe answered, on which runtime, and which runtime this
    // build bundles. Two Linux jobs of build.yml read it from the published
    // program's self-check: the trial's requires "Found" on the bundled
    // runtime, and the one where only OpenSSL 4 is installed requires
    // "Found libssl.so.4".
    public static string Describe(OpenSslAnswer? answer, string? bundled)
    {
        string bundles = bundled ?? "a runtime it did not record";
        if (answer is null)
        {
            return $"{LinePrefix}no answer: the probe did not run or failed, so the runtime decides as before (this build bundles {bundles}).";
        }

        string found = answer.Found is { } name ? " " + name : "";
        string tried = answer.Tried.Count == 0 ? "nothing" : string.Join(", ", answer.Tried);
        return $"{LinePrefix}{answer.State}{found} with runtime {answer.RuntimeVersion} (this build bundles {bundles}); tried: {tried}.";
    }

    // The system's loader: dlopen, then dlclose (see above).
    public static bool Loads(string name)
    {
        if (!NativeLibrary.TryLoad(name, out IntPtr handle))
        {
            return false;
        }

        NativeLibrary.Free(handle);
        return true;
    }
}

// What the probe found.
public enum OpenSslState
{
    // Not Linux: nothing was asked.
    NotLinux,

    // Linux, but this runtime's list was not read: nothing was asked.
    RuntimeNotRead,

    // A library loaded: Found names it.
    Found,

    // None of the runtime's names loaded.
    NoneFound,
}

// The probe's answer: what it found, on which runtime, and the names it
// tried, in order.
public sealed record OpenSslAnswer(OpenSslState State, string RuntimeVersion, string? Found, IReadOnlyList<string> Tried);
