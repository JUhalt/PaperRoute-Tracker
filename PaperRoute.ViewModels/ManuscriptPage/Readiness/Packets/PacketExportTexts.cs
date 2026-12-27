using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// The words of Export Submission Packet (#428, build 13, PACKETCHECK),
// letter for letter as 1.0.x's window writes them (PacketExportForm.vb), but
// for "Close this window", which a panel of the page has none of.
public static class PacketExportTexts
{
    public const string OpenText = "Export Packet...";

    public const string OpenName = "Export selected packet as a zip file";

    public const string Heading = "Export Submission Packet";

    public const string Intro =
        "Makes a .zip of this packet's files with a summary page, a checksum list, and RO-Crate metadata that research tools can read. " +
        "Nothing is sent anywhere, and nothing in your library changes.";

    public const string Blinded =
        "This packet has an anonymized manuscript, so the package is anonymized: it names no authors, and the manuscript with author details, the title page, and the cover letter start unchecked.";

    public const string PackageNameLabel = "Package name";

    public const string FilesName = "Files in this packet";

    // The file list's columns.
    public const string Include = "Include";

    public const string NameLabel = "Name in package";

    public const string LabelLabel = "Label";

    public const string NoFile = "No file";

    public const string NotesHeading = "Notes";

    public const string NotesName = "Notes about these files";

    public const string DetailsHeading = "Package details";

    public const string IncludeAuthors = "Include authors (names, ORCID iDs, affiliations)";

    public const string IncludeAbstract = "Include the abstract and keywords";

    public const string Acknowledge =
        "I've checked the hidden information listed above. Files are copied exactly as they are; PaperRoute doesn't remove it.";

    public const string NothingToNote = "Nothing to note about these files.";

    public const string Checking = "Checking the packet's files on this computer...";

    public const string Exporting = "Exporting...";

    public const string CheckFailed = "PaperRoute couldn't check the packet's files. Choose Cancel, then Export Packet..., to try again.";

    public const string ExportFailed = "PaperRoute couldn't export the packet. Nothing was written.";

    public const string Export = "Export...";

    public const string ExportName = "Export the package as a zip file";

    public const string Cancel = "Cancel";

    // Stop during the check, which closes the panel.
    public const string CheckStopped = "The check was stopped. Nothing was exported.";

    // Cancel during the export, as the core says it for Stop.
    public const string ExportStopped = "The export was stopped. Nothing was written.";

    // Save while the export runs.
    public const string Unfinished = "Wait for the export to finish, or choose Stop, then save.";

    // The save picker: its title is the panel's heading.
    public const string ZipFile = "Zip file";

    // Most characters of a name in the package, of a label and of the package's name.
    public const int NameLength = 160;

    public const int LabelLength = 200;

    private const string UncheckedTypes = "PaperRoute couldn't look inside these files, which may still hold hidden information. ";

    private const string None = "—";

    public static string Size(PacketExportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return "Size: " + (row.Fingerprint == PacketExportFingerprint.NoFile ? None : PacketExportService.SizeText(row.SizeBytes));
    }

    public static string Fingerprint(PacketExportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return "Fingerprint: " + PacketExportService.FingerprintText(row.Fingerprint);
    }

    public static string Hidden(PacketExportRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return "Hidden information: " + (row.Hidden is { } report ? report.Summary()
            : row.Fingerprint == PacketExportFingerprint.Pending ? PacketExportService.FingerprintText(PacketExportFingerprint.Pending)
            : None);
    }

    // What the package says about the manuscript (DetailsText).
    public static string Details(PacketExportPlan plan, bool namesVersion)
    {
        ArgumentNullException.ThrowIfNull(plan);
        string version = plan.VersionLabel.Length > 0 ? plan.VersionLabel : namesVersion && !plan.VersionFound ? "Not found" : "Not recorded";
        string journal = plan.JournalName.Length == 0 ? "Not recorded"
            : plan.JournalIssns.Count > 0 ? plan.JournalName + ", ISSN " + string.Join(", ", plan.JournalIssns)
            : plan.JournalName;
        return string.Join(
            Environment.NewLine,
            "Title: " + plan.Title,
            "Version: " + version,
            "Journal: " + journal,
            "Submission: " + PacketExportPackage.SubmissionText(plan),
            PacketExportService.RightsLine,
            PacketExportPackage.PackageDateNote);
    }

    // Why files start unchecked or can't be included, then the warnings (NotesText).
    public static string Notes(PacketExportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        List<string> lines = [.. plan.Rows.Select(row => row.Note).Where(note => note.Length > 0), .. plan.AuthorNameWarnings()];
        if (plan.HasUncheckedTypes())
        {
            lines.Add(UncheckedTypes + string.Join("; ", plan.IncludedRows()
                .Where(row => row.Hidden is { State: HiddenMetadataState.NotChecked or HiddenMetadataState.CouldNotCheck })
                .Select(row => row.OutputName + ": " + UncheckedReason(row.Hidden))) + ".");
        }

        if (lines.Count == 0 && plan.FilesChecked)
        {
            lines.Add(NothingToNote);
        }

        return string.Join(Environment.NewLine, lines);
    }

    // The anonymized manuscript itself names a person (StrongWarningText).
    public static string StrongWarning(PacketExportPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        HiddenMetadataFinding? finding = plan.IncludedRows()
            .Where(row => row.Role == SubmissionPacketFileRole.BlindedManuscript && row.Hidden is not null)
            .SelectMany(row => row.Hidden.Findings)
            .FirstOrDefault(item => item.NamesPerson);
        return "The anonymized manuscript's hidden information names a person" +
            (finding is null ? string.Empty : " (" + finding.Label + ": " + finding.Value + ")") + ". " +
            "Anyone you send it to can see it. Remove it in the program that made the file, then add the cleaned file to the packet.";
    }

    // 1.0.x's line, then the .zip's whole path, which its window never said.
    public static string Exported(PacketExportResult result, string path)
    {
        ArgumentNullException.ThrowIfNull(result);
        return "Exported " + result.FileCount.ToString(CultureInfo.CurrentCulture) + (result.FileCount == 1 ? " file" : " files") +
            " to " + result.ZipFileName + "." + Environment.NewLine + path;
    }

    // The name chosen has no .zip at its end, and that .zip exists.
    public static string AlreadyThere(string fileName) =>
        fileName + " is already there. Choose Export... again and give another name, or choose that file to replace it.";

    private static string UncheckedReason(HiddenMetadataReport report) =>
        report.State == HiddenMetadataState.NotChecked ? "not checked"
        : report.Gap == HiddenMetadataGap.Encrypted ? "couldn't be checked, encrypted"
        : "couldn't be checked";
}
