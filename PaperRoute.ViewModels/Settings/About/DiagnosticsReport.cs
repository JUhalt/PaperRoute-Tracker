using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.ViewModels.Settings.About;

// The Diagnostics report (#435, build 20, ABOUTDIAG): today's
// DiagnosticsForm.BuildReport (DiagnosticsForm.vb:228-283), line for line in
// its order and words, with what changes:
//
// - "System:" names the system the copy runs on (Windows, macOS or Linux),
//   since "OS:" says "Darwin" on a Mac; "Runtime identifier:" is the platform
//   check's; on Linux the session's lines follow, as the platform check
//   reads them (PlatformFacts): the session type, whether WAYLAND_DISPLAY,
//   DISPLAY and APPIMAGE are set, never their values.
// - The paths are folders, as StorageLocations names them, not today's file
//   list: the file names stay with the code that writes them.
// - "Last error report:" names the newest report's time and file name, not
//   its path, and never its content.
// - The keys' lines say whether each key's file is there (DiagnosticsFacts).
// - The whole report goes through the privacy scrubber last, so no path
//   under the person's home, no user name and no computer name is left in
//   what a tester copies or saves (PrivacyScrubber).
public static partial class DiagnosticsReport
{
    public const string Heading = "PaperRoute Diagnostics";
    public const string NoneText = "None";
    public const string CouldNotBeReadText = "Could not be read";
    public const string NotKnownText = "Not known in this window";

    // Today's model when the setting holds none that is well formed
    // (DiagnosticsForm.vb:205-206).
    public const string DefaultClaudeModel = "claude-opus-5-5";

    // The system's name, for the report's "System:" line and Copy Version Info.
    public static string SystemName() =>
        OperatingSystem.IsWindows() ? "Windows"
        : OperatingSystem.IsMacOS() ? "macOS"
        : OperatingSystem.IsLinux() ? "Linux"
        : RuntimeInformation.OSDescription;

    // workingOffline: whether Work offline is on as the online gate holds it
    // now, today's OnlineAccess.IsWorkingOffline (DiagnosticsForm.vb:235);
    // null: as the settings say.
    public static string Build(DiagnosticsFacts facts, AppSettings? settings, bool? workingOffline = null)
    {
        ArgumentNullException.ThrowIfNull(facts);
        settings ??= new AppSettings();

        var builder = new StringBuilder();
        builder.AppendLine(Heading);
        builder.AppendLine(new string('=', Heading.Length));
        builder.AppendLine();
        builder.AppendLine("Version: " + facts.Version);
        builder.AppendLine("Update channel: " + UpdateOfferViewModel.ChannelDisplayName(settings.UpdateChannel));
        builder.AppendLine("Installed build: " + (facts.InstalledBuild switch { true => "Yes", false => "No (developer/portable)", null => NotKnownText }));
        builder.AppendLine("Storage profile: " + facts.StorageProfile);
        builder.AppendLine("Automatic update checks: " + OnOff(settings.CheckForUpdatesAutomatically));
        builder.AppendLine("Work offline: " + OnOff(workingOffline ?? settings.OnlineServices?.WorkOffline == true));
        builder.AppendLine("Online services turned off: " + TurnedOffServices(settings));
        builder.AppendLine("OpenAlex key: " + Added(facts.OpenAlexKeyStored));
        foreach (string line in AssistantLines(settings.OnlineServices?.Assistant, facts.ClaudeKeyStored, facts.ServerKeyStored))
        {
            builder.AppendLine(line);
        }

        builder.AppendLine("Storage schema: " + facts.SchemaVersion);
        builder.AppendLine();
        builder.AppendLine("System: " + SystemName());
        builder.AppendLine("OS: " + facts.System.OperatingSystem);
        builder.AppendLine("Runtime identifier: " + facts.System.RuntimeIdentifier);
        builder.AppendLine("Architecture: " + RuntimeInformation.OSArchitecture.ToString());
        builder.AppendLine("Process architecture: " + facts.System.ProcessArchitecture);
        builder.AppendLine("Runtime: " + RuntimeInformation.FrameworkDescription);
        builder.AppendLine("64-bit process: " + Environment.Is64BitProcess.ToString());
        if (OperatingSystem.IsLinux())
        {
            builder.AppendLine("Session type: " + (facts.System.SessionType ?? "Not set"));
            builder.AppendLine("WAYLAND_DISPLAY set: " + YesNo(facts.System.WaylandDisplaySet));
            builder.AppendLine("DISPLAY set: " + YesNo(facts.System.DisplaySet));
            builder.AppendLine("APPIMAGE set: " + YesNo(facts.System.AppImageSet));
        }

        builder.AppendLine();
        builder.AppendLine("Executable: " + facts.ExecutablePath);
        builder.AppendLine("Settings folder: " + facts.SettingsFolder);
        builder.AppendLine("Data folder: " + facts.DataFolder);
        builder.AppendLine("Managed library: " + facts.ManagedLibrary);
        builder.AppendLine("Error reports folder: " + facts.ErrorReportsFolder);
        builder.AppendLine("Last error report: " + facts.LastErrorReport);
        builder.AppendLine("Legacy data retained: " + YesNo(facts.LegacyDataRetained));
        builder.AppendLine("Legacy library retained: " + YesNo(facts.LegacyLibraryRetained));

        return facts.Scrubber.Scrub(builder.ToString());
    }

    // The services turned off, by name, in the catalog's order; the
    // assistant is off until turned on and is not named here
    // (DiagnosticsForm.vb:183-194).
    public static string TurnedOffServices(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        List<string> turnedOff = settings.OnlineServices?.TurnedOff ?? [];
        string[] names = [.. OnlineServiceCatalog.Services
            .Where(service => !service.OffUntilTurnedOn && turnedOff.Contains(service.Id))
            .Select(service => service.Name)];
        return names.Length == 0 ? NoneText : string.Join(", ", names);
    }

    // The AI assistant (#84): whether it is on, which kind of service, and
    // whether its keys are stored; never an address, host or key
    // (DiagnosticsForm.vb:197-224).
    public static string[] AssistantLines(AssistantSettings? assistant, bool claudeKeyStored, bool serverKeyStored)
    {
        string state;
        if (assistant is null || !assistant.Enabled)
        {
            state = "Off";
        }
        else if (assistant.Provider == AssistantProvider.Claude)
        {
            string model = (assistant.ClaudeModel ?? string.Empty).Trim();

            // Settings keep only a well-formed model id, but say nothing else.
            if (!ModelId().IsMatch(model))
            {
                model = DefaultClaudeModel;
            }

            state = "On (Claude, " + model + ")";
        }
        else
        {
            Uri? endpoint = OnlineAccess.ParseAssistantEndpoint(assistant.Endpoint);
            state = endpoint is null ? "On (OpenAI-compatible server, not set up)"
                : endpoint.IsLoopback ? "On (OpenAI-compatible server on this computer)"
                : "On (OpenAI-compatible server elsewhere, https)";
        }

        return
        [
            "AI assistant: " + state,
            "Claude key: " + Added(claudeKeyStored),
            "Server key: " + Added(serverKeyStored),
        ];
    }

    private static string OnOff(bool on) => on ? "On" : "Off";

    private static string YesNo(bool yes) => yes ? "Yes" : "No";

    private static string Added(bool stored) => stored ? "Added" : "Not added";

    [GeneratedRegex("^[A-Za-z0-9._:@-]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex ModelId();
}
