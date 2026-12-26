using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Release;

// The notices of the new app on every system (release design NT1, build 22,
// #437). THIRD-PARTY-NOTICES.txt names every package the Desktop project
// restores, and the runtime and host packs of each release row, at its
// version, on a line that names the systems whose packages ship it; it
// carries the licence texts the new parts need; NOTICE.md names them; and the
// Desktop project copies the four documents beside the program, where each
// row's payload check (Get-PayloadProblems in ReleaseRules.psm1) looks for
// them. The restore graph is the Desktop project's project.assets.json: a
// restore without a runtime identifier lists every package of every system,
// with each native file under the runtime identifier it serves, so the
// systems of a package are read from it; a self-contained publish for a row
// adds only that row's runtime and host packs, at the bundled runtime's
// version (OpenSslProbe.BundledRuntime). Each check runs once more on a
// doctored copy held in memory that must report the fault (its teeth). The
// per-row check of the runtime packs' own notices waits for 1.1.0.
[TestClass]
public sealed partial class NoticesTests
{
    private const string NoticesFile = "THIRD-PARTY-NOTICES.txt";
    private const string LicenceNotice = "NOTICE.md";
    private const string DesktopProject = "PaperRoute.Desktop/PaperRoute.Desktop.csproj";
    private const string RulesFile = ".github/scripts/ReleaseRules.psm1";
    private const string NoSystem = "none";

    // The four documents, by their path in the output and in the repository.
    private static readonly string[] Documents = ["LICENSE.txt", "NOTICE.md", "THIRD-PARTY-NOTICES.txt", "docs/USER_GUIDE.md"];

    // The systems in the order the notices name them, by the operating
    // system part of a runtime identifier.
    private static readonly (string Os, string System)[] Systems = [("win", "Windows"), ("linux", "Linux"), ("osx", "macOS")];

    private static readonly TimeSpan s_pwshLimit = TimeSpan.FromMinutes(3);

    private readonly List<string> _made = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void RemoveTestRoots()
    {
        foreach (string root in _made)
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A file still held open; the temporary folder is cleared in time.
            }
        }
    }

    // Fails when a package of the Desktop project's restore graph, or a
    // runtime or host pack of a release row, is not named at its version, is
    // named at another version too, or has no single line "<name> <version>:
    // <systems>" whose systems are those its packages ship it on; and when the
    // notices have such a line for anything else.
    [TestMethod]
    public void TheNoticesNameEveryPackageTheNewAppRestores()
    {
        ReleaseMatrix matrix = ReleaseMatrix.Load();
        string[] rids = [.. matrix.Rows.Select(row => row.Rid)];
        string? bundled = OpenSslProbe.BundledRuntime();
        Assert.IsNotNull(bundled, $"The build recorded no {OpenSslProbe.BundledRuntimeKey} (PaperRoute.Desktop.csproj).");
        string notices = ReleaseMatrix.ReadRepositoryFile(NoticesFile);
        List<NamedPackage> packages = [.. RestoredPackages(File.ReadAllText(AssetsPath()), rids), .. RuntimePacks(rids, bundled)];

        Assert.IsTrue(packages.Any(package => package.Name == "Avalonia" && package.Systems.Count == Systems.Length), "The restore graph was not read: Avalonia does not ship on every system.");
        Assert.IsTrue(packages.Any(package => package.Name == "SkiaSharp.NativeAssets.Linux" && package.Systems.SequenceEqual(["Linux"])), "The restore graph's native files were not read: SkiaSharp.NativeAssets.Linux does not ship on Linux alone.");
        List<string> problems = NamingProblems(notices, packages);
        Assert.IsEmpty(problems, $"{NoticesFile} names what the new app ships, at its version and with its systems: " + string.Join(" ", problems));
        List<string> extra = UnshippedLines(notices, packages);
        Assert.IsEmpty(extra, $"{NoticesFile} names packages the new app does not restore: " + string.Join(", ", extra));
        Assert.AreEqual("Microsoft.WindowsDesktop.App.Runtime.win-x64", UnshippedLines(notices + "\n  Microsoft.WindowsDesktop.App.Runtime.win-x64 10.0.16: Windows\n", packages).Single(),
            "A package only the 1.0.x app ships is not reported.");
        TestContext.WriteLine($"Read {packages.Count} packages and packs for {string.Join(", ", rids)}; runtime {bundled}.");
        foreach (NamedPackage package in packages)
        {
            TestContext.WriteLine($"{package.Name} {package.Version}: {SystemsText(package.Systems)}");
        }

        // Teeth: another version, a missing line, other systems, a package the
        // notices do not know and a runtime that moved are each reported.
        NamedPackage skia = packages.Single(package => package.Name == "SkiaSharp.NativeAssets.Linux");
        string skiaLine = $"{skia.Name} {skia.Version}: Linux";
        string tmdsLine = Regex.Match(notices, @"(?m)^[ \t]+Tmds\.DBus\.Protocol \S+: [^\r\n]*\r?\n").Value;
        Assert.Contains(skiaLine, notices, "The notices have no SkiaSharp.NativeAssets.Linux line to doctor.");
        Assert.AreNotEqual("", tmdsLine, "The notices have no Tmds.DBus.Protocol line to doctor.");
        (string What, string Notices, List<NamedPackage> Packages)[] faults =
        [
            ("another version", notices.Replace(skiaLine, $"{skia.Name} 3.0.0: Linux", StringComparison.Ordinal), packages),
            ("a missing line", notices.Replace(tmdsLine, "", StringComparison.Ordinal), packages),
            ("other systems", notices.Replace(skiaLine, $"{skia.Name} {skia.Version}: Windows, Linux", StringComparison.Ordinal), packages),
            ("a package the notices do not name", notices, [.. packages, new NamedPackage("Avalonia.Controls.DataGrid", "12.1.6", ["Windows", "Linux", "macOS"])]),
            ("a runtime that moved", notices, [.. RestoredPackages(File.ReadAllText(AssetsPath()), rids), .. RuntimePacks(rids, "10.0.99")]),
        ];
        foreach ((string what, string doctoredNotices, List<NamedPackage> doctoredPackages) in faults)
        {
            Assert.IsNotEmpty(NamingProblems(doctoredNotices, doctoredPackages), $"{what} is not reported.");
        }

        // Teeth of the graph's reading: a library under "runtime", a native
        // file of one system, a file for the macOS family, a placeholder, a
        // build-only package and a file for unix-x64 each give the systems
        // they serve.
        const string Graph = """
            {
              "targets": { "net10.0": {
                "A/1.0.0": { "type": "package", "runtime": { "lib/net10.0/A.dll": {} } },
                "B/1.0.0": { "type": "package", "runtime": { "lib/net10.0/_._": {} }, "runtimeTargets": { "runtimes/win-x64/native/b.dll": { "assetType": "native", "rid": "win-x64" }, "runtimes/win-arm64/native/b.dll": { "assetType": "native", "rid": "win-arm64" } } },
                "C/1.0.0": { "type": "package", "runtimeTargets": { "runtimes/osx/native/c.dylib": { "assetType": "native", "rid": "osx" } } },
                "D/1.0.0": { "type": "package", "runtime": { "lib/net10.0/_._": {} }, "build": { "build/D.targets": {} } },
                "E/1.0.0": { "type": "package", "runtimeTargets": { "runtimes/unix/lib/net10.0/E.dll": { "assetType": "runtime", "rid": "unix" } } },
                "F/1.0.0": { "type": "package", "runtimeTargets": { "runtimes/unix-x64/native/f.so": { "assetType": "native", "rid": "unix-x64" } } },
                "P/1.0.0": { "type": "project", "runtime": { "bin/placeholder/P.dll": {} } }
              } },
              "libraries": { "A/1.0.0": { "type": "package" }, "B/1.0.0": { "type": "package" }, "C/1.0.0": { "type": "package" }, "D/1.0.0": { "type": "package" }, "E/1.0.0": { "type": "package" }, "F/1.0.0": { "type": "package" }, "P/1.0.0": { "type": "project" } }
            }
            """;
        Dictionary<string, string> read = RestoredPackages(Graph, rids).ToDictionary(package => package.Name, package => SystemsText(package.Systems), StringComparer.Ordinal);
        Assert.AreEqual("A, B, C, D, E, F", string.Join(", ", read.Keys.Order(StringComparer.Ordinal)), "A project, not a package, was read, or a package was missed.");
        Assert.AreEqual("Windows, Linux, macOS", read["A"]);
        Assert.AreEqual("Windows", read["B"]);
        Assert.AreEqual("macOS", read["C"]);
        Assert.AreEqual(NoSystem, read["D"]);
        Assert.AreEqual("Linux, macOS", read["E"]);
        Assert.AreEqual("Linux, macOS", read["F"], "A file for unix-x64 ships in the x64 rows of Linux and macOS, whose runtime identifiers fall back to it.");
    }

    // Fails when the notices lack the licence texts the new parts need: the
    // OFL-1.1 text after the Inter copyright, the LGPL-2.1 text with where
    // libfuse's source is, the AppImage type-2 runtime's copyright in the MIT
    // list above the MIT text, squashfuse's licence with its note on
    // squashfs_fs.h, ANGLE's licence, UpdateNix and UpdateMac, or
    // the notices of SkiaSharp and HarfBuzzSharp, of the Community Toolkit and
    // ANGLE's licence as their restored packages carry them.
    [TestMethod]
    public void TheNoticesCarryTheLicenceTextsTheNewAppNeeds()
    {
        string notices = ReleaseMatrix.ReadRepositoryFile(NoticesFile);
        Dictionary<string, string> carried = CarriedTexts(File.ReadAllText(AssetsPath()));
        List<string> problems = LicenceTextProblems(notices, carried);
        Assert.IsEmpty(problems, $"{NoticesFile} carries the licence texts the new app needs: " + string.Join(" ", problems));
        TestContext.WriteLine("Compared with the restored packages' files: " + string.Join(", ", carried.Keys));

        // Teeth: each text or line taken out is reported.
        (string What, string Text)[] removals =
        [
            ("the OFL's heading", "SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007"),
            ("the Inter copyright", "Copyright 2020 The Inter Project Authors (https://github.com/rsms/inter)"),
            ("the LGPL's heading", "GNU LESSER GENERAL PUBLIC LICENSE"),
            ("libfuse's source", "https://github.com/libfuse/libfuse/releases/tag/fuse-"),
            ("the type-2 runtime's copyright", "Copyright (c) 2004-23 probonopd"),
            ("the MIT text", "Permission is hereby granted, free of charge, to any person obtaining a copy\nof this software and associated documentation files (the \"Software\"), to deal\nin the Software without restriction"),
            ("UpdateMac", "UpdateMac from vpk"),
            ("squashfuse's note on squashfs_fs.h", "The file squashfs_fs.h is copyright Phillip Lougher"),
            ("a line of the SkiaSharp notices", "SkiaSharp and HarfBuzzSharp incorporate third party material from the projects"),
            ("a line of the Toolkit notices", "%% PedroLamas/DeferredEvents NOTICES AND INFORMATION BEGIN HERE"),
            ("a line of ANGLE's licence", "// Copyright 2018 The ANGLE Project Authors."),
        ];
        foreach ((string what, string text) in removals)
        {
            Assert.Contains(text, notices, $"The notices have no {what} to doctor.");
            Assert.IsNotEmpty(LicenceTextProblems(notices.Replace(text, "", StringComparison.Ordinal), carried), $"{what} taken out is not reported.");
        }

        Assert.IsNotEmpty(LicenceTextProblems(MoveBelow(notices, "AppImage type-2 runtime (the program", "Components under the Apache License, Version 2.0"), carried),
            "The type-2 runtime's entry below the MIT text is not reported.");
    }

    // Fails when the build output lacks one of the four documents or holds
    // one that differs from the repository's, or when the Desktop project does
    // not copy each to the output and to the publish under its own path.
    [TestMethod]
    public void TheDesktopOutputShipsTheFourDocuments()
    {
        string root = ReleaseMatrix.RepositoryRoot();
        foreach (string document in Documents)
        {
            string output = Path.Combine(AppContext.BaseDirectory, document);
            Assert.IsTrue(File.Exists(output), $"The build output lacks {document} ({output}).");
            CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(root, document)), File.ReadAllBytes(output), $"The build output's {document} differs from the repository's.");
        }

        string project = ReleaseMatrix.ReadRepositoryFile(DesktopProject);
        List<string> problems = DocumentItemProblems(project);
        Assert.IsEmpty(problems, $"{DesktopProject} copies the four documents to the output and the publish: " + string.Join(" ", problems));

        // Teeth: a document left out of the publish, one not copied, one under
        // another path and one not in the project are each reported.
        const string Publish = "<CopyToPublishDirectory>PreserveNewest</CopyToPublishDirectory>";
        int first = project.IndexOf(Publish, StringComparison.Ordinal);
        Assert.IsTrue(first >= 0, "The project has no publish copy to doctor.");
        string[] faults =
        [
            project.Remove(first, Publish.Length),
            project.Replace("<CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>", "<CopyToOutputDirectory>Never</CopyToOutputDirectory>", StringComparison.Ordinal),
            project.Replace("Link=\"docs\\USER_GUIDE.md\"", "Link=\"USER_GUIDE.md\"", StringComparison.Ordinal),
            project.Replace("Include=\"..\\NOTICE.md\"", "Include=\"..\\README.md\"", StringComparison.Ordinal),
        ];
        foreach (string fault in faults)
        {
            Assert.AreNotEqual(project, fault, "A doctored project equals the project.");
            Assert.IsNotEmpty(DocumentItemProblems(fault), "A doctored project is not reported: " + fault);
        }
    }

    // Fails when NOTICE.md does not name the new app's components and point
    // to the notices.
    [TestMethod]
    public void TheLicenceNoticeNamesTheNewAppsComponents()
    {
        string notice = ReleaseMatrix.ReadRepositoryFile(LicenceNotice);
        string[] names =
        [
            "Avalonia", "MicroCom.Runtime", "Tmds.DBus.Protocol", "SkiaSharp", "HarfBuzzSharp", "CommunityToolkit.Mvvm", "System.IO.Packaging",
            "System.Security.Cryptography.ProtectedData", "UpdateNix", "UpdateMac", "AppImage type-2 runtime", "musl", "Inter typeface",
            "SIL Open Font License 1.1", "ANGLE", "libfuse", "GNU Lesser General Public License 2.1", "squashfuse", "libzstd", "zlib",
            "[THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)",
        ];
        string[] missing = [.. names.Where(name => !notice.Contains(name, StringComparison.Ordinal))];
        Assert.IsEmpty(missing, $"{LicenceNotice} names the new app's components: missing " + string.Join(", ", missing));
    }

    // Fails when the payload check of ReleaseRules.psm1 does not name a
    // missing, empty or changed document, or names one in a publish that
    // holds all four, or when Get-PayloadProblems does not ask it. Runs
    // PowerShell 7 (pwsh, on every runner) in a temporary folder of its own.
    [TestMethod]
    public void ThePayloadCheckNamesAMissingOrChangedNoticeFile()
    {
        string root = ReleaseMatrix.RepositoryRoot();
        string folder = MakeTestRoot();
        foreach (string document in Documents)
        {
            string target = Path.Combine(folder, document);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(root, document), target);
        }

        string driver = $$"""
            $ErrorActionPreference = 'Stop'
            Import-Module {{Quote(Path.Combine(root, RulesFile))}} -Force
            $folder = {{Quote(folder)}}
            $root = {{Quote(root)}}
            $matrix = Read-ReleaseMatrix -Path (Join-Path $root 'packaging/release-matrix.json')
            function Show([string] $Case, [string[]] $Problems) { "$Case|$(@($Problems | Where-Object { $_ -like '*document*' }) -join ' ~ ')" }
            Show 'whole' (Get-NoticeFileProblems -Directory $folder -RepositoryRoot $root)
            Show 'payload whole' (Get-PayloadProblems -Matrix $matrix -Rid 'linux-x64' -Directory $folder -Version '1.1.0')
            Add-Content -LiteralPath (Join-Path $folder 'NOTICE.md') -Value 'changed'
            Show 'changed' (Get-NoticeFileProblems -Directory $folder -RepositoryRoot $root)
            Show 'changed, no root' (Get-NoticeFileProblems -Directory $folder)
            [IO.File]::WriteAllBytes((Join-Path $folder 'LICENSE.txt'), [byte[]] @())
            Show 'empty' (Get-NoticeFileProblems -Directory $folder)
            Remove-Item -LiteralPath (Join-Path $folder 'docs/USER_GUIDE.md')
            Show 'missing' (Get-NoticeFileProblems -Directory $folder)
            Show 'payload missing' (Get-PayloadProblems -Matrix $matrix -Rid 'linux-x64' -Directory $folder -Version '1.1.0')
            """;
        Dictionary<string, string> cases = RunDriver(folder, driver)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('|', 2))
            .ToDictionary(parts => parts[0], parts => parts.Length > 1 ? parts[1] : "", StringComparer.Ordinal);
        TestContext.WriteLine(string.Join("\n", cases.Select(entry => $"{entry.Key}: {entry.Value}")));

        Assert.AreEqual("", cases["whole"], "A publish with the four documents is reported.");
        Assert.AreEqual("", cases["payload whole"], "Get-PayloadProblems reports a document of a publish that holds all four.");
        Assert.AreEqual("The document 'NOTICE.md' differs from the repository's.", cases["changed"]);
        Assert.AreEqual("", cases["changed, no root"], "Without the repository, a changed document is judged against nothing, so it must not be reported.");
        Assert.AreEqual("The document 'LICENSE.txt' is empty.", cases["empty"]);
        Assert.AreEqual("The document 'LICENSE.txt' is empty. ~ The document 'docs/USER_GUIDE.md' is missing.", cases["missing"]);
        Assert.AreEqual(cases["missing"], cases["payload missing"], "Get-PayloadProblems does not report what Get-NoticeFileProblems finds.");
    }

    // A package or pack the new app restores, at its version, with the
    // systems whose packages ship it.
    internal sealed record NamedPackage(string Name, string Version, IReadOnlyList<string> Systems);

    // Every package of a restore graph (project.assets.json), with the
    // systems of the rows whose publish holds a file of it: a library or
    // native file of every runtime, or a file under a runtime identifier a
    // row's runtime takes (itself, its system, unix-<arch> and unix but on
    // Windows, any). A
    // package whose files are only placeholders (_._) or build files ships
    // on no system.
    internal static List<NamedPackage> RestoredPackages(string assetsJson, IReadOnlyList<string> rids)
    {
        using JsonDocument document = JsonDocument.Parse(assetsJson);
        JsonElement root = document.RootElement;
        var systems = new SortedDictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (JsonProperty library in root.GetProperty("libraries").EnumerateObject())
        {
            if (library.Value.GetProperty("type").GetString() == "package")
            {
                systems[library.Name] = [];
            }
        }

        foreach (JsonProperty target in root.GetProperty("targets").EnumerateObject())
        {
            string? targetRid = target.Name.Contains('/', StringComparison.Ordinal) ? target.Name[(target.Name.IndexOf('/', StringComparison.Ordinal) + 1)..] : null;
            foreach (JsonProperty package in target.Value.EnumerateObject())
            {
                if (!systems.TryGetValue(package.Name, out HashSet<string>? shipping))
                {
                    continue;
                }

                foreach (string rid in rids.Where(rid => targetRid is null || targetRid == rid))
                {
                    if (Ships(package.Value, rid))
                    {
                        shipping.Add(SystemOf(rid));
                    }
                }
            }
        }

        return [.. systems.Select(entry => new NamedPackage(
            entry.Key[..entry.Key.IndexOf('/', StringComparison.Ordinal)],
            entry.Key[(entry.Key.IndexOf('/', StringComparison.Ordinal) + 1)..],
            [.. Systems.Select(system => system.System).Where(entry.Value.Contains)]))];
    }

    // The runtime and host pack a self-contained publish for each row
    // restores, at the bundled runtime's version.
    internal static IEnumerable<NamedPackage> RuntimePacks(IEnumerable<string> rids, string version) =>
        rids.SelectMany(rid => new[]
        {
            new NamedPackage($"Microsoft.NETCore.App.Runtime.{rid}", version, [SystemOf(rid)]),
            new NamedPackage($"Microsoft.NETCore.App.Host.{rid}", version, [SystemOf(rid)]),
        });

    // What the notices name wrongly, one sentence a package: every mention
    // "<name> <version>" (not part of a longer name) has the package's
    // version, as 1.0.x's ThirdPartyNoticesTests asks, and
    // exactly one indented line "<name> <version>: <systems>" has its systems.
    internal static List<string> NamingProblems(string notices, IEnumerable<NamedPackage> packages)
    {
        List<string> problems = [];
        foreach (NamedPackage package in packages)
        {
            string name = Regex.Escape(package.Name);
            string[] versions = [.. Regex.Matches(notices, $@"(?<![\w.]){name} (\d+(?:\.\d+)+)").Select(found => found.Groups[1].Value).Distinct(StringComparer.Ordinal)];
            if (versions.Length != 1 || versions[0] != package.Version)
            {
                problems.Add($"{package.Name} {package.Version} is named at {(versions.Length == 0 ? "no version" : string.Join(", ", versions))}.");
                continue;
            }

            string[] lines = [.. Regex.Matches(notices, $@"(?m)^[ \t]+{name} {Regex.Escape(package.Version)}: (?<systems>[^\r\n]*?)[ \t]*\r?$").Select(found => found.Groups["systems"].Value)];
            string expected = SystemsText(package.Systems);
            if (lines.Length != 1)
            {
                problems.Add($"{package.Name} {package.Version} has {lines.Length} lines \"{package.Name} {package.Version}: <systems>\", not one.");
            }
            else if (lines[0] != expected)
            {
                problems.Add($"{package.Name} {package.Version} ships on {expected}, but its line says \"{lines[0]}\".");
            }
        }

        return problems;
    }

    // The packages of the notices' lines "<name> <version>: <systems>" that
    // are not among those given. A program vpk adds has a line "<name> from
    // vpk <version>" and is not a package.
    internal static List<string> UnshippedLines(string notices, IEnumerable<NamedPackage> packages)
    {
        HashSet<string> names = [.. packages.Select(package => package.Name)];
        return [.. Regex.Matches(notices, @"(?m)^[ \t]+(?<name>\S+) \d+(?:\.\d+)+: ")
            .Select(found => found.Groups["name"].Value)
            .Where(name => !names.Contains(name))];
    }

    // The files the notices reproduce, as the restored packages carry them,
    // by a short name; a package not in the graph or not in the packages
    // folder is left out, and the reading test then says so.
    internal static Dictionary<string, string> CarriedTexts(string assetsJson)
    {
        (string Key, string Package, string File)[] wanted =
        [
            ("SkiaSharp and HarfBuzzSharp notices", "SkiaSharp.NativeAssets.Linux", "THIRD-PARTY-NOTICES.txt"),
            ("Community Toolkit notices", "CommunityToolkit.Mvvm", "ThirdPartyNotices.txt"),
            ("ANGLE licence", "Avalonia.Angle.Windows.Natives", "LICENSE"),
        ];
        using JsonDocument document = JsonDocument.Parse(assetsJson);
        JsonElement root = document.RootElement;
        string[] folders = [.. root.GetProperty("packageFolders").EnumerateObject().Select(folder => folder.Name)];
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string key, string package, string file) in wanted)
        {
            JsonElement[] libraries = [.. root.GetProperty("libraries").EnumerateObject().Where(entry => entry.Name.StartsWith(package + "/", StringComparison.Ordinal)).Select(entry => entry.Value)];
            if (libraries.Length != 1)
            {
                continue;
            }

            string relative = libraries[0].GetProperty("path").GetString()!;
            string? path = folders.Select(folder => Path.Combine(folder, relative, file)).FirstOrDefault(File.Exists);
            if (path is not null)
            {
                texts[key] = File.ReadAllText(path);
            }
        }

        return texts;
    }

    internal static List<string> LicenceTextProblems(string notices, IReadOnlyDictionary<string, string> carried)
    {
        string text = Plain(notices);
        List<string> problems = [];
        void Need(bool holds, string problem)
        {
            if (!holds)
            {
                problems.Add(problem);
            }
        }

        int inter = text.IndexOf("Copyright 2020 The Inter Project Authors (https://github.com/rsms/inter)", StringComparison.Ordinal);
        int ofl = text.IndexOf("SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007", StringComparison.Ordinal);
        Need(inter >= 0, "The Inter copyright is missing.");
        Need(ofl > inter && inter >= 0, "The OFL-1.1 text does not follow the Inter copyright.");
        Need(ofl >= 0 && text.IndexOf("5) The Font Software, modified or unmodified, in part or in whole,", ofl, StringComparison.Ordinal) > ofl
            && text.IndexOf("OTHER DEALINGS IN THE FONT SOFTWARE.", ofl, StringComparison.Ordinal) > ofl, "The OFL-1.1 text is not whole.");

        Match libfuse = Regex.Match(text, @"(?m)^libfuse \d+(?:\.\d+)+, statically linked into the AppImage type-2 runtime \(GNU\nLesser General Public License, version 2\.1\)$");
        int lgpl = text.IndexOf("GNU LESSER GENERAL PUBLIC LICENSE\n\t\t       Version 2.1, February 1999", StringComparison.Ordinal);
        Need(libfuse.Success, "There is no libfuse entry under the LGPL-2.1.");
        Need(text.Contains("https://github.com/libfuse/libfuse/releases/tag/fuse-", StringComparison.Ordinal), "Where libfuse's source is, is not said.");
        Need(lgpl > libfuse.Index && libfuse.Success, "The LGPL-2.1 text does not follow the libfuse entry.");
        Need(lgpl >= 0 && text.IndexOf("END OF TERMS AND CONDITIONS", lgpl, StringComparison.Ordinal) > lgpl, "The LGPL-2.1 text is not whole.");

        int mitList = text.IndexOf("Components under the MIT License\n", StringComparison.Ordinal);
        int runtime = text.IndexOf("AppImage type-2 runtime (the program", StringComparison.Ordinal);
        int probonopd = text.IndexOf("  Copyright (c) 2004-23 probonopd\n", StringComparison.Ordinal);
        int mitText = text.IndexOf("The MIT License (MIT)\n\nPermission is hereby granted, free of charge, to any person obtaining a copy\nof this software and associated documentation files (the \"Software\"), to deal\nin the Software without restriction", StringComparison.Ordinal);
        Need(mitList >= 0 && runtime > mitList && probonopd > runtime && mitText > probonopd,
            "The AppImage type-2 runtime, with its copyright, is not in the MIT list above the MIT text.");
        Need(text.Contains("  UpdateNix from vpk 1.2.161: Linux\n", StringComparison.Ordinal), "UpdateNix is not named for Linux.");
        Need(text.Contains("  UpdateMac from vpk 1.2.161: macOS\n", StringComparison.Ordinal), "UpdateMac is not named for macOS.");
        Need(text.Contains("The file squashfs_fs.h is copyright Phillip Lougher and, with his permission,\nsubject to the same license.\n\n\nCopyright (c) 2012 Dave Vasilevsky <dave@vasilevsky.ca>\n                   Phillip Lougher <phillip@squashfs.org.uk>\n", StringComparison.Ordinal),
            "squashfuse's licence is not reproduced whole, with its note on squashfs_fs.h.");

        foreach (string key in new[] { "SkiaSharp and HarfBuzzSharp notices", "Community Toolkit notices", "ANGLE licence" })
        {
            if (!carried.TryGetValue(key, out string? original))
            {
                problems.Add($"The restored package that carries the {key} was not found.");
                continue;
            }

            string trimmed = string.Join("\n", Plain(original).TrimEnd('\n').Split('\n').Select(line => line.TrimEnd()));
            Need(text.Contains(trimmed, StringComparison.Ordinal), $"The {key} are not reproduced as the package carries them (spaces at the ends of lines aside).");
        }

        return problems;
    }

    // Which of the four documents the project does not copy to the output and
    // the publish under its own path.
    internal static List<string> DocumentItemProblems(string project)
    {
        XElement root = XElement.Parse(project);
        List<string> problems = [];
        foreach (string document in Documents)
        {
            string include = @"..\" + document.Replace('/', '\\');
            XElement[] items = [.. root.Descendants("None").Where(item => (string?)item.Attribute("Include") == include)];
            if (items.Length != 1)
            {
                problems.Add($"{document} is not one None item with Include=\"{include}\".");
                continue;
            }

            XElement item = items[0];
            if (((string?)item.Attribute("Link"))?.Replace('\\', '/') != document)
            {
                problems.Add($"{document} is not linked under its own path.");
            }

            foreach (string copy in new[] { "CopyToOutputDirectory", "CopyToPublishDirectory" })
            {
                string? value = item.Element(copy)?.Value.Trim();
                if (value is not ("PreserveNewest" or "Always"))
                {
                    problems.Add($"{document} has {copy} '{value}'.");
                }
            }
        }

        return problems;
    }

    private static bool Ships(JsonElement package, string rid)
    {
        static bool Real(string path) => !path.EndsWith("/_._", StringComparison.Ordinal);
        foreach (string kind in new[] { "runtime", "native", "resource" })
        {
            if (package.TryGetProperty(kind, out JsonElement files) && files.EnumerateObject().Any(file => Real(file.Name)))
            {
                return true;
            }
        }

        string os = rid[..rid.IndexOf('-', StringComparison.Ordinal)];
        string arch = rid[(rid.IndexOf('-', StringComparison.Ordinal) + 1)..];
        string[] taken = os == "win" ? [rid, os, "any"] : [rid, os, $"unix-{arch}", "unix", "any"];
        return package.TryGetProperty("runtimeTargets", out JsonElement targets)
            && targets.EnumerateObject().Any(file => Real(file.Name) && taken.Contains(file.Value.GetProperty("rid").GetString() ?? "", StringComparer.Ordinal));
    }

    private static string SystemOf(string rid)
    {
        string os = rid[..rid.IndexOf('-', StringComparison.Ordinal)];
        return Systems.Single(system => system.Os == os).System;
    }

    private static string SystemsText(IReadOnlyList<string> systems) => systems.Count == 0 ? NoSystem : string.Join(", ", systems);

    private static string Plain(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    // The notices with the paragraph that starts with the given text moved to
    // just below the line that starts with the other.
    private static string MoveBelow(string notices, string paragraphStart, string lineStart)
    {
        string text = Plain(notices);
        int start = text.IndexOf(paragraphStart, StringComparison.Ordinal);
        int end = text.IndexOf("\n\n", start, StringComparison.Ordinal) + 2;
        string paragraph = text[start..end];
        text = text.Remove(start, end - start);
        int line = text.IndexOf(lineStart, StringComparison.Ordinal);
        int after = text.IndexOf('\n', line) + 1;
        return text.Insert(after, "\n" + paragraph);
    }

    // The Desktop project's restore graph: in its obj folder, or in the
    // artifacts folder of a build with --artifacts-path, looked for from the
    // test output up to the repository.
    private static string AssetsPath()
    {
        string root = ReleaseMatrix.RepositoryRoot();
        string inProject = Path.Combine(root, "PaperRoute.Desktop", "obj", "project.assets.json");
        if (File.Exists(inProject))
        {
            return inProject;
        }

        string top = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            string candidate = Path.Combine(folder.FullName, "obj", "PaperRoute.Desktop", "project.assets.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            if (string.Equals(Path.TrimEndingDirectorySeparator(folder.FullName), top, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
        }

        throw new AssertFailedException($"The Desktop project has not been restored: neither {inProject} nor obj/PaperRoute.Desktop/project.assets.json in an artifacts folder above {AppContext.BaseDirectory} exists.");
    }

    private static string RunDriver(string root, string driver)
    {
        string file = Path.Combine(root, "driver.ps1");
        File.WriteAllText(file, driver, new UTF8Encoding(false));
        var start = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = root };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-File", file })
        {
            start.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new AssertFailedException("pwsh could not be started.");
        }
        catch (Win32Exception ex)
        {
            throw new AssertFailedException($"PowerShell 7 (pwsh) is not on PATH, and the payload check's test needs it: {ex.Message}");
        }

        using (process)
        {
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(s_pwshLimit))
            {
                process.Kill(entireProcessTree: true);
                throw new AssertFailedException($"pwsh did not end within {s_pwshLimit.TotalMinutes} minutes.");
            }

            string text = output.GetAwaiter().GetResult();
            string errors = error.GetAwaiter().GetResult();
            Assert.AreEqual(0, process.ExitCode, $"The driver failed:\n{text}\n{errors}");
            Assert.AreEqual("", errors.Trim(), $"The driver wrote errors:\n{errors}");
            return text;
        }
    }

    private static string Quote(string text) => "'" + text.Replace("'", "''", StringComparison.Ordinal) + "'";

    private string MakeTestRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(root);
        _made.Add(root);
        return root;
    }
}
