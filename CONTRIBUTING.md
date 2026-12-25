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

PaperRoute is two apps over one core. PaperRoute 1.1, for Windows, Linux and macOS, is `PaperRoute.Desktop.slnx`: C# on Avalonia, and where new interface work goes. PaperRoute 1.0.x, for Windows, is `ManuscriptPipeline.slnx`: Visual Basic .NET on Windows Forms. The core they share, `PaperRoute.Core`, is Visual Basic .NET. All of it is on .NET 10.

The solution, `ManuscriptPipeline.slnx`, has six projects: the app in `ManuscriptPipeline` (the windows, and the few services that belong to the interface, such as the theme, the dialog scaling and the updater), its data model and other services in `PaperRoute.Core` (a .NET 10 library without Windows Forms), the Windows implementations the core asks for in `PaperRoute.Platform` (the DPAPI key protection, the launcher that opens links and files, and the file identity the packet export asks for, which the app registers at start-up, and single instance, which the app calls directly; the core never references this library), the tests in `PaperRoute.Tests` and, for the core's tests that need no Windows, `PaperRoute.Core.Tests`, and `PaperRoute.TestFixtures`, test data the tests share (the 500-manuscript library and the Board's checked-in sort orders), which nothing the app ships references. The app and the library share the root namespace `ManuscriptPipeline`, so a type keeps its name whichever of the two holds it.

`global.json` pins the .NET SDK at 10.0.405, so local and GitHub Actions builds bundle the same .NET runtime, the one `THIRD-PARTY-NOTICES.txt` names. Moving the SDK is a deliberate change, made together with the notices. The release scripts check them against the runtime pack the publish restores: its version, the source commit on line 1 of its `Microsoft.NETCore.App.versions.txt`, and its own `THIRD-PARTY-NOTICES.TXT`, which the notices reproduce ([#269](https://github.com/JUhalt/PaperRoute-Tracker/issues/269)).

```powershell
# On Windows, Linux or macOS
dotnet build PaperRoute.Desktop.slnx --configuration Release
# On Windows only
dotnet build ManuscriptPipeline.slnx --configuration Release
```

Before opening a pull request, confirm the solution builds in Release configuration, run the automated test suite, and describe how you tested the change.

```powershell
dotnet test PaperRoute.Tests/PaperRoute.Tests.vbproj --configuration Release --no-build
dotnet test PaperRoute.Core.Tests/PaperRoute.Core.Tests.vbproj --configuration Release --no-build
dotnet test PaperRoute.Desktop.Tests/PaperRoute.Desktop.Tests.csproj --configuration Release --no-build
```

Five tests in `PaperRoute.Core.Tests` (category `SameDataEverywhere`) compare the bytes a session stores with values recorded on the CI runners, which are on UTC with the en-US culture. On a computer in another time zone or culture they report themselves inconclusive and say why. CI runs them on Windows and on Ubuntu, where a test that did not run counts as not passing, and the two macOS runners run them too, in a job that only reports.

`PaperRoute.Core` must not call an API that exists only on Windows, so that it can run on Linux and macOS as well as Windows; CI builds and tests it on Ubuntu, as below. On macOS it runs its tests in a report-only job that never fails a pull request (see the Avalonia trial below). Windows code belongs in `PaperRoute.Platform`: behind one of the core's interfaces when the core needs it, or called by the app directly when only the app does, as single instance is. Two checks hold this, and either one fails a pull request: the core treats the platform warning CA1416 as a build error, and `.github/scripts/Get-WindowsOnlyApiInventory.ps1 -FailOnWindowsOnly`, which also finds what the compiler cannot see (a `DllImport`, a named kernel object), fails on any windows-only row. CI runs the inventory in the Windows job and again in **Core on Linux**, which builds the core on Ubuntu and requires every test in `PaperRoute.Core.Tests` to pass there too, none skipped. To run the inventory yourself:

```powershell
./.github/scripts/Get-WindowsOnlyApiInventory.ps1 -Root . -FailOnWindowsOnly
```

### The Avalonia trial and its build telemetry

The v1.1 interface is being built in C# on Avalonia, beside the Windows Forms app, in a second solution, `PaperRoute.Desktop.slnx`: `PaperRoute.ViewModels`, `PaperRoute.Desktop` and `PaperRoute.Desktop.Tests`, over the same `PaperRoute.Core`. CI builds and tests it on Windows and on Ubuntu, and on Ubuntu it also starts the trial in a real window under a virtual display. On macOS, **Avalonia Board trial (macOS, Apple silicon)** and **Avalonia Board trial (macOS, Intel)** build the trial, run the core's tests and the trial's headless tests, publish it for `osx-arm64` or `osx-x64`, and start it in a real window on the runner's desktop. These two jobs are report-only until the maintainer has read their first runs: every step records whether it worked, each job still ends green, and neither is a required check, so a macOS failure never blocks a merge. Each uploads its results, pictures and a summary as `PaperRoute-trial-macos-arm64` or `PaperRoute-trial-macos-x64`.

Avalonia's build package (`Avalonia.BuildServices`, which the Avalonia packages bring with them) sends anonymous build data to Avalonia every time one of these projects is compiled, unless the environment variable `AVALONIA_TELEMETRY_OPTOUT` is `1`. Its README says what is sent: the time of the build, the project's name as a hash, the output type, target framework and runtime identifier, the Avalonia version and licence tier, an anonymous identifier for the machine and the machine's name as a hash, the development environment, the operating system's version and architecture, and whether the build runs in CI. It says that no source code, file paths or personal information are sent. This project opts out: the CI jobs that build the trial set the variable, and the maintainer's development PC has it set for the user account. To opt out as well, set it once for your user before you build the trial:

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
