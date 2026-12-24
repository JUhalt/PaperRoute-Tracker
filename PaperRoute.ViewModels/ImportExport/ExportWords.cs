using System.Globalization;

namespace PaperRoute.ViewModels.ImportExport;

// Today's words for the exports of the Import & Export page (#434, build 19,
// EXPORT): Publication & CV Export (PublicationExportForm.vb), Export Library
// as BibTeX and RIS (BibliographyExportSelectionForm.vb,
// Form1.Bibliography.vb:272-359), Export Library to Excel and Get Import
// Template (Form1.vb:3947-4109). Today's message boxes become lines in the
// window (the map's "in-window notice", rows 6, 7, 28 to 32, 156 to 160);
// each box's lines become one line, its blank lines a space.
public static class ExportWords
{
    // == Publication & CV Export (PublicationExportForm.vb) ==

    // The window's title (:71-72), now the panel's heading.
    public const string PublicationHeading = "Publication & CV Export";

    // The option labels (:117-221), the list's and the preview's names (:373, 395).
    public const string ScopeLabel = "Scope";
    public const string StyleLabel = "Style";
    public const string FormatLabel = "Format";
    public const string GroupByTypeText = "Group by type";
    public const string ListName = "Manuscripts to export";
    public const string PreviewName = "Export preview";

    // The choices, in today's order; the first of each is today's default (:60-62).
    public const string PublishedOnlyText = "Published only";
    public const string AcceptedAndPublishedText = "Accepted / In Press / Published";
    public const string AllManuscriptsText = "All manuscripts";
    public const string CvSectionText = "CV section";
    public const string PublicationListText = "Publication list";
    public const string PlainTextText = "Plain text";
    public const string MarkdownText = "Markdown";
    public const string HtmlText = "HTML";

    // The buttons (:228-236, 410-427).
    public const string SelectAllText = "Select All";
    public const string SelectNoneText = "Select None";
    public const string SaveExportText = "Save Export...";
    public const string CopyText = "Copy to Clipboard";
    public const string CloseText = "Close";

    // What a Save or a Copy with nothing chosen says (:620-626, 668-674).
    public const string SelectFirst = "Select at least one manuscript first.";

    // The save picker (:724-733).
    public const string PublicationPickerTitle = "Save Publication Export";
    public const string PublicationNameStart = "PaperRoute-Publications.";

    // After the save and after a failed one or a failed copy (:640-649, 749-771).
    public const string PublicationSaved = "Publication export saved successfully.";
    public const string CouldNotSavePublication = "PaperRoute could not save the publication export.";
    public const string CouldNotCopy = "PaperRoute could not copy the publication export to the clipboard.";

    // A record that has no publication date (:826-832).
    public const string NoDate = "n.d.";

    // == Export Library as BibTeX / RIS (BibliographyExportSelectionForm.vb, Form1.Bibliography.vb) ==

    // The window's title and the picker's ("Export " and the format, :44; :291).
    public const string ExportStart = "Export ";
    public const string BibTeXName = "BibTeX";
    public const string RisName = "RIS";

    // The buttons (:70-83, 138-149).
    public const string PublishedOnlyButtonText = "Published Only";
    public const string ExportSelectedText = "Export Selected";
    public const string CancelText = "Cancel";

    // An Export Selected with nothing chosen (:203-211).
    public const string SelectOneToExport = "Select at least one manuscript to export.";

    // After the export and after a failed one (Form1.Bibliography.vb:333-355).
    public const string CouldNotExportBibliography = "PaperRoute could not export the bibliography.";

    // == Export Library to Excel (Form1.vb:4019-4109) ==

    public const string NothingToExport = "There are no manuscripts to export.";
    public const string ExcelPickerTitle = "Export PaperRoute Library";
    public const string ExcelNameStart = "PaperRoute_Export_";
    public const string ExcelExported = "Your PaperRoute library was exported successfully.";
    public const string ExcelNote = "Note: The workbook contains correspondence metadata and file paths. It does not embed the actual document files.";
    public const string CouldNotExportLibrary = "PaperRoute could not export the library.";

    // == Get Import Template (Form1.vb:3947-4012) ==

    public const string TemplatePickerTitle = "Save PaperRoute Import Template";
    public const string TemplateName = "PaperRoute_Import_Template.xlsx";
    public const string TemplateCreated = "The PaperRoute import template was created successfully.";
    public const string CouldNotCreateTemplate = "PaperRoute could not create the Excel template.";

    // The pickers' file types (the filters' names, without their patterns).
    public const string ExcelType = "Excel workbook";
    public const string TextType = "Text file";
    public const string MarkdownType = "Markdown file";
    public const string HtmlType = "HTML file";

    // "<BibTeX|RIS> export complete. 3 manuscripts exported." (Form1.Bibliography.vb:333-344).
    public static string BibliographyExported(string formatName, int count) =>
        formatName + " export complete. " + count.ToString(CultureInfo.CurrentCulture) +
        (count == 1 ? " manuscript exported." : " manuscripts exported.");

    // While the workbook is written.
    public const string ExportingLibrary = "Exporting the library to Excel...";

    // "Your PaperRoute library was exported successfully. 3 manuscripts. <path>. Note: ..." (Form1.vb:4074-4090).
    public static string LibraryExported(int count, string path) =>
        ExcelExported + " " + count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " manuscript. " : " manuscripts. ") +
        path + ". " + ExcelNote;

    // The Excel picker's name, by the core's clock (Form1.vb:4053-4056).
    public static string ExcelName(DateTime now) =>
        ExcelNameStart + now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".xlsx";

    // A line and what follows it, as one line.
    public static string With(string line, string? more) =>
        string.IsNullOrWhiteSpace(more) ? line : line + " " + more;
}
