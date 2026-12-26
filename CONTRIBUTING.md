# Contributing to PaperRoute

Thanks for helping improve PaperRoute Tracker.

## Good contributions

- Reproducible bug reports
- Spreadsheet importer edge cases
- Accessibility and DPI-scaling fixes
- Academic publishing workflow improvements
- Documentation corrections
- Small, focused pull requests

## Development setup

PaperRoute runs on Windows, Linux and macOS, on .NET 10. The solution, `PaperRoute.Desktop.slnx`, has seven projects:

- `PaperRoute.Desktop`: the windows, in C# on Avalonia, and what each system needs from the interface.
- `PaperRoute.ViewModels`: what the windows show and do, in C#, without a reference to Avalonia.
- `PaperRoute.Core`: the data model and the services, in Visual Basic .NET. Its namespace is `ManuscriptPipeline`, PaperRoute's first name. What the interface uses of it is `Public`; only test projects see its `Friend` items.
- `PaperRoute.Platform`: the Windows implementations the core asks for, in Visual Basic .NET (the DPAPI key protection, the launcher that opens links and files, and the file identity the packet export asks for, which the app registers at start-up), and single instance, which the app calls directly. The core never references this library.
- `PaperRoute.Desktop.Tests`: the interface's tests, which open no real window.
- `PaperRoute.Core.Tests`: the tests of the core and the platform library.
- `PaperRoute.TestFixtures`: test data the tests share (the 500-manuscript library and the Board's checked-in sort orders), which nothing the app ships references.

The 1.0.x app, Visual Basic .NET on Windows Forms, lives on the branch [`release/v1.0.x`](https://github.com/JUhalt/PaperRoute-Tracker/tree/release/v1.0.x) with its tests, and 1.0.x patches are made there. Comments such as "Form1.ManuscriptPage.vb:1431", and "today's app" in a comment, point to its source on that branch.

`global.json` pins the .NET SDK at 10.0.405, so local and GitHub Actions builds bundle the same .NET runtime, the one `THIRD-PARTY-NOTICES.txt` names. Moving the SDK is a deliberate change, made together with the notices. The release scripts check them against the runtime pack the publish restores: its version, the source commit on line 1 of its `Microsoft.NETCore.App.versions.txt`, and its own `THIRD-PARTY-NOTICES.TXT`, which the notices reproduce ([#269](https://github.com/JUhalt/PaperRoute-Tracker/issues/269)).

```powershell
dotnet build PaperRoute.Desktop.slnx --configuration Release
```

Before opening a pull request, confirm the solution builds in Release configuration, run the automated test suite, and describe how you tested the change.

```powershell
dotnet test PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj --configuration Release --no-build
dotnet test PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj --configuration Release --no-build
```

A test never touches the storage of the person who runs it. A class of `PaperRoute.Core.Tests` whose code asks for a default folder sets `StorageEnvironment.RootOverride` to a folder of its own, puts it back in its cleanup, and does not run in parallel; the run fails at its end when a default folder was asked for. A rule that is true only on Windows starts with `If Not OperatingSystem.IsWindows() Then Return`, because CI allows no skipped test.

Five tests in `PaperRoute.Core.Tests` (category `SameDataEverywhere`) compare the bytes a session stores with values recorded on the CI runners, which are on UTC with the en-US culture. On a computer in another time zone or culture they report themselves inconclusive and say why. CI runs them on Windows and on Ubuntu, where a test that did not run counts as not passing, and the two macOS runners run them too, in a job that only reports.

`PaperRoute.Core` must not call an API that exists only on Windows, so that it can run on Linux and macOS as well as Windows; CI builds and tests it on Ubuntu, as below. On macOS the two macOS jobs run its tests, and a failure there fails the job (see below). Windows code belongs in `PaperRoute.Platform`: behind one of the core's interfaces when the core needs it, or called by the app directly when only the app does, as single instance is. Two checks hold this, and either one fails a pull request: the core treats the platform warning CA1416 as a build error, and `.github/scripts/Get-WindowsOnlyApiInventory.ps1 -FailOnWindowsOnly`, which also finds what the compiler cannot see (a `DllImport`, a named kernel object), fails on any windows-only row. CI runs the inventory in the **Windows Build** job, which also scans the solution's packages for known vulnerabilities, checks the release scripts and runs the core's tests on Windows, and again in **Core on Linux**, which builds the core on Ubuntu and requires every test in `PaperRoute.Core.Tests` to pass there too, none skipped. To run the inventory yourself:

```powershell
./.github/scripts/Get-WindowsOnlyApiInventory.ps1 -Root . -FailOnWindowsOnly
```

### The interface in CI, and its build telemetry

The jobs that build and test the interface keep the name of its first trial, **Avalonia Board trial**. CI builds and tests the interface on Windows and on Ubuntu, and on Ubuntu it also starts the app in a real window under a virtual display. On macOS, **Avalonia Board trial (macOS, Apple silicon)** and **Avalonia Board trial (macOS, Intel)** build the app, run the core's tests and the interface's headless tests, publish it for `osx-arm64` or `osx-x64`, and start it in a real window on the runner's desktop. Each job runs to its end and records every step, and its last step then fails the job when a build or a test did not work. The steps that start the real window and take pictures are recorded only. Each uploads its results, pictures and a summary as `PaperRoute-trial-macos-arm64` or `PaperRoute-trial-macos-x64`.

Avalonia's build package (`Avalonia.BuildServices`, which the Avalonia packages bring with them) sends anonymous build data to Avalonia every time one of these projects is compiled, unless the environment variable `AVALONIA_TELEMETRY_OPTOUT` is `1`. Its README says what is sent: the time of the build, the project's name as a hash, the output type, target framework and runtime identifier, the Avalonia version and licence tier, an anonymous identifier for the machine and the machine's name as a hash, the development environment, the operating system's version and architecture, and whether the build runs in CI. It says that no source code, file paths or personal information are sent. This project opts out: the CI jobs that build the interface set the variable, and the maintainer's development PC has it set for the user account. To opt out as well, set it once for your user before you build:

```powershell
[Environment]::SetEnvironmentVariable('AVALONIA_TELEMETRY_OPTOUT', '1', 'User')
```

A terminal or an editor that is already open sees the variable after it is restarted. For one PowerShell session only, use `$env:AVALONIA_TELEMETRY_OPTOUT = '1'`; on Linux or macOS, `export AVALONIA_TELEMETRY_OPTOUT=1`.

## Data safety

Changes involving persistence, backup/restore, managed files, or import logic should preserve existing local data whenever possible. Avoid silently changing storage locations or destructive behavior without a migration path.

## Style

- Prefer clear, explicit code over clever compact syntax, in Visual Basic .NET and in C#.
- Keep UI changes DPI-aware.
- Preserve Light/Dark/System theme compatibility.
- Add user-facing validation before destructive actions.
