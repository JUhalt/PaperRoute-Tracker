namespace PaperRoute.ViewModels.ImportExport;

// What the system's save picker of an export asks with (#434, build 19,
// EXPORT): today's SaveFileDialog's title, file name, extension and filter
// (Form1.vb:3952-3970, 4039-4059; Form1.Bibliography.vb:290-306;
// PublicationExportForm.vb:689-733), and, so that each system's picker knows
// the file, the type's MIME type and, where it has one, its Apple type. The
// picker asks before it replaces a file, as today's OverwritePrompt did.
public sealed record ExportPicker(
    string Title,
    string? SuggestedName,
    string Extension,
    string TypeName,
    string MimeType,
    string? AppleType)
{
    // The filter's pattern ("*.bib").
    public string Pattern => "*." + Extension;

    // Publication & CV Export's picker for a format (PublicationExportForm.vb:692-733).
    public static ExportPicker ForPublication(ManuscriptPipeline.Models.PublicationExportFormat format) => format switch
    {
        ManuscriptPipeline.Models.PublicationExportFormat.Markdown => Publication("md", ExportWords.MarkdownType, "text/markdown", "net.daringfireball.markdown"),
        ManuscriptPipeline.Models.PublicationExportFormat.Html => Publication("html", ExportWords.HtmlType, "text/html", "public.html"),
        _ => Publication("txt", ExportWords.TextType, "text/plain", "public.plain-text"),
    };

    // Export Library as BibTeX or RIS: today's picker names no file (Form1.Bibliography.vb:290-306).
    public static ExportPicker ForBibliography(bool bibTeX) => bibTeX
        ? new ExportPicker(ExportWords.ExportStart + ExportWords.BibTeXName, null, "bib", ExportWords.BibTeXName, "application/x-bibtex", null)
        : new ExportPicker(ExportWords.ExportStart + ExportWords.RisName, null, "ris", ExportWords.RisName, "application/x-research-info-systems", null);

    // Export Library to Excel, named by the core's clock (Form1.vb:4039-4059).
    public static ExportPicker ForWorkbook(DateTime now) => Workbook(ExportWords.ExcelPickerTitle, ExportWords.ExcelName(now));

    // Get Import Template (Form1.vb:3952-3970).
    public static ExportPicker ForTemplate() => Workbook(ExportWords.TemplatePickerTitle, ExportWords.TemplateName);

    private static ExportPicker Publication(string extension, string typeName, string mimeType, string appleType) =>
        new(ExportWords.PublicationPickerTitle, ExportWords.PublicationNameStart + extension, extension, typeName, mimeType, appleType);

    private static ExportPicker Workbook(string title, string name) =>
        new(title, name, "xlsx", ExportWords.ExcelType, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "org.openxmlformats.spreadsheetml.sheet");
}
