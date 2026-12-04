using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;
using Velopack;

namespace PaperRoute.Desktop.Updates;

// The update check (release design 2.7; build 22, U1), a check mode with no
// window and no library, run by start-up's step 7 once the copy holds its
// test root's data root. It shows on the packed program that an installed
// copy updates itself in place from a feed folder: CI packs version N-1 and
// version N of one publish into one feed, starts N-1 with --update-check, and
// reads the record (.github/scripts/Test-UpdateRehearsal.ps1).
//
// The record is a JSON array with one entry per copy, written whole each
// time through a temporary file in its folder:
//   first      (--update-check) what Velopack says this copy is, the version
//              the feed offers, the delta's base, how many deltas it offered,
//              which packages were downloaded, whether a delta was applied,
//              and the arguments the next copy gets; then Velopack's updater
//              is started, which waits for this process to end, puts the new
//              version in place of this copy and starts it. Exit code 0.
//   restarted  (--update-check-after) what Velopack says the copy it started
//              is, and whether the feed still offers anything newer (it must
//              not: exit code 0, else 1).
// Every entry names the copy, the time (UTC), the process id, whether
// Velopack installed the copy, its version (UpdateManager.CurrentVersion, the
// version an update changes), the program's own assembly version (the same
// in N-1 and N, which come from one publish), the package id, the track, the
// channel and where Velopack found the copy (startedFrom: the AppImage file,
// or the .app bundle). Its paths are all in the test root, or the copy's own.
// A copy Velopack did not install writes installed false and exits 2
// (UpdateCheckRules.NotInstalledExitCode); any other failure is written as
// the outcome, with exit code 1. The only source is the feed folder, so the
// check never reaches the network.
public static class UpdateCheckRun
{
    public const string FirstCopy = "first";
    public const string RestartedCopy = "restarted";

    public static int Run(TrialOptions options, VelopackUpdates updates, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(output);
        string record = Path.GetFullPath(options.UpdateRecordFile ?? throw new ArgumentException("The options name no update check record.", nameof(options)));
        bool first = options.UpdateCheck;
        JsonObject entry = Entry(first ? FirstCopy : RestartedCopy, updates);

        if (!updates.IsInstalled)
        {
            entry["outcome"] = "not installed: Velopack did not install this copy, so it cannot update itself";
            return Finish(record, entry, UpdateCheckRules.NotInstalledExitCode, output);
        }

        if (updates.Channel is null)
        {
            entry["outcome"] = "no channel: no release is built for this system and processor";
            return Finish(record, entry, UpdateCheckRules.FailedExitCode, output);
        }

        try
        {
            UpdateInfo? update = updates.CheckAsync().GetAwaiter().GetResult();
            entry["found"] = update?.TargetFullRelease.Version.ToString();
            if (!first)
            {
                entry["outcome"] = update is null
                    ? "restarted: the feed offers nothing newer"
                    : $"restarted, but the feed still offers {update.TargetFullRelease.Version}";
                return Finish(record, entry, update is null ? UpdateCheckRules.PassedExitCode : UpdateCheckRules.FailedExitCode, output);
            }

            if (update is null)
            {
                entry["outcome"] = "no update: the feed offers nothing newer on this channel";
                return Finish(record, entry, UpdateCheckRules.FailedExitCode, output);
            }

            entry["deltaBase"] = update.BaseRelease?.Version.ToString();
            entry["deltasOffered"] = update.DeltasToTarget.Length;
            updates.DownloadAsync(update).GetAwaiter().GetResult();
            IReadOnlyList<VelopackAsset> downloaded = updates.Downloaded;
            entry["downloaded"] = new JsonArray([.. downloaded.Select(asset => (JsonNode?)JsonValue.Create($"{asset.Type} {asset.Version}"))]);
            entry["deltaApplied"] = DeltaApplied(downloaded);
            string[] restart = UpdateCheckRules.RestartArguments(options);
            entry["restartArguments"] = new JsonArray([.. restart.Select(argument => (JsonNode?)JsonValue.Create(argument))]);
            entry["outcome"] = $"applying {update.TargetFullRelease.Version}: Velopack's updater waits for this copy to end";
            entry["exitCode"] = UpdateCheckRules.PassedExitCode;
            WriteRecord(record, entry);
            updates.ApplyAfterExitAndRestart(update.TargetFullRelease, restart);
            output.WriteLine($"Update check: {updates.CurrentVersion} hands {update.TargetFullRelease.Version} to Velopack's updater, which starts it with {TrialOptions.UpdateCheckAfterArgument}.");
            return UpdateCheckRules.PassedExitCode;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            entry["outcome"] = $"failed: {error.GetType().Name}: {error.Message}";
            return Finish(record, entry, UpdateCheckRules.FailedExitCode, output);
        }
    }

    // True when the update came through deltas alone: at least one delta and
    // no full package was downloaded.
    public static bool DeltaApplied(IReadOnlyList<VelopackAsset> downloaded)
    {
        ArgumentNullException.ThrowIfNull(downloaded);
        return downloaded.Any(asset => asset.Type == VelopackAssetType.Delta) && !downloaded.Any(asset => asset.Type == VelopackAssetType.Full);
    }

    private static JsonObject Entry(string copy, VelopackUpdates updates) => new()
    {
        ["copy"] = copy,
        ["time"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
        ["processId"] = Environment.ProcessId,
        ["installed"] = updates.IsInstalled,
        ["velopackVersion"] = updates.CurrentVersion,
        ["assemblyVersion"] = VelopackUpdates.AssemblyVersion,
        ["appId"] = updates.AppId,
        ["track"] = UpdateCheckRules.TrackName(updates.Track),
        ["channel"] = updates.Channel,
        ["startedFrom"] = updates.StartedFrom,
    };

    private static int Finish(string record, JsonObject entry, int exitCode, TextWriter output)
    {
        entry["exitCode"] = exitCode;
        WriteRecord(record, entry);
        output.WriteLine($"Update check ({entry["copy"]}): {entry["outcome"]}; exit code {exitCode}.");
        return exitCode;
    }

    // Adds the entry to the record's array, or puts it in place of this
    // copy's own earlier entry (written before Velopack's updater was asked
    // to start, if that then failed), through a temporary file in the
    // record's folder, so a reader never sees half a record.
    private static void WriteRecord(string record, JsonObject entry)
    {
        JsonArray entries = File.Exists(record) && JsonNode.Parse(File.ReadAllText(record)) is JsonArray existing ? existing : [];
        JsonNode? earlier = entries.FirstOrDefault(node =>
            node is JsonObject other && other["processId"]?.GetValue<int>() == Environment.ProcessId && other["copy"]?.GetValue<string>() == entry["copy"]?.GetValue<string>());
        if (earlier is not null)
        {
            entries.Remove(earlier);
        }

        entries.Add(entry.DeepClone());
        string temporary = record + ".partial";
        File.WriteAllText(temporary, entries.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, record, overwrite: true);
    }
}
