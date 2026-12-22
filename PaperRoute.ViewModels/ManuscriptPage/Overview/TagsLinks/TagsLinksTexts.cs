namespace PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

// The words of the Overview's Type and tags card and of its Links card, as
// 1.0.x has them (EditManuscriptForm.vb:2245-2292, Controls\TagChips.vb,
// Forms\ManuscriptLinksForm.vb, Forms\ExternalLinkEditForm.vb). The work
// types' names, a tag's normal form and colour, and the address and DOI
// checks come from PaperRoute.Core unchanged (WorkTypeService,
// UrlSafetyService, DoiNormalizer).
public static class TagsLinksTexts
{
    // The Type and tags card (BuildClassificationGroup, :2245-2292).
    public const string TypeCardTitle = "Type and tags";

    public const string TypeLabel = "Type";

    public const string TypeName = "Type of work";

    public const string TagsLabel = "Tags";

    // The box that adds a tag (TagEditor, TagChips.vb:179-183): its
    // placeholder and name, and what a screen reader says of it.
    public const string TagBoxName = "Add a tag";

    public const string TagBoxHelp = "Type a tag and press Enter. Backspace in an empty box removes the last tag.";

    // One tag (TagChipButton, TagChips.vb:316-329): what a screen reader
    // says of it, and its menu.
    public const string TagHelp = "Press Delete to remove. Open the context menu to choose a color.";

    public const string ColorMenuText = "Color";

    public const string RemoveTagText = "Remove Tag";

    // The Links card (target map 5c, row 62: "a Links card holds manuscript
    // URL, preprint DOI and URL, and related links"; 1.0.x labels the row
    // that opens the window "Links", EditManuscriptForm.vb:1307).
    public const string LinksCardTitle = "Links";

    // The manuscript's own address (ManuscriptLinksForm.vb:252-255, 296,
    // 782-794, 1085-1093).
    public const string ManuscriptUrlLabel = "Manuscript URL";

    public const string OpenManuscriptUrlText = "Open Manuscript URL";

    public const string NoManuscriptUrl = "Save a manuscript-specific URL first.";

    // The preprint (ManuscriptLinksForm.vb:305-369, 819-858, 1110-1143).
    public const string PreprintHeading = "Preprint";

    public const string PreprintDoiLabel = "Preprint DOI";

    public const string PreprintUrlLabel = "Preprint URL";

    public const string OpenPreprintText = "Open Preprint";

    public const string NoPreprintLink = "Save a preprint URL or DOI first.";

    public const string InvalidPreprintDoi = "Enter a valid preprint DOI or leave it blank.";

    // Where a DOI opens (ManuscriptLinksForm.vb:838-840).
    public const string DoiResolver = "https://doi.org/";

    // The related links (ManuscriptLinksForm.vb:376-453).
    public const string RelatedHeading = "Related Web Links";

    public const string RelatedListName = "Related web links";

    public const string AddLinkText = "Add Link";

    public const string EditText = "Edit";

    public const string DeleteText = "Delete";

    public const string OpenText = "Open";

    // One related link's editor (ExternalLinkEditForm.vb:43-48, 106-112,
    // 196-253). Done stands for the window's Save, which on the page is the
    // Save bar's word, as in the Authors section's editor.
    public const string AddHeading = "Add External Link";

    public const string EditHeading = "Edit External Link";

    public const string LabelLabel = "Label";

    public const string UrlLabel = "URL";

    public const string NotesLabel = "Notes";

    public const string LabelRequired = "Enter a short label such as OSF Project, Data, Preregistration, or Publisher Page.";

    public const string UrlRequired = "Enter a URL.";

    public const string DoneText = "Done";

    public const string CancelText = "Cancel";

    // Save stopped on an editor that holds typed values.
    public const string EditorUnfinished = "Choose Done to keep this link, or Cancel.";

    // The address check's words (UrlSafetyService.NormalizeOptionalHttpUrl,
    // :47-73, under the names ManuscriptLinksForm.vb:1092 and 1142 and
    // ExternalLinkEditForm.vb:220 give it).
    public const string InvalidManuscriptUrl = "Manuscript URL must be a valid http:// or https:// address.";

    public const string InvalidPreprintUrl = "Preprint URL must be a valid http:// or https:// address.";

    public const string InvalidExternalLink = "External link must be a valid http:// or https:// address.";

    public static string TagName(string tag) => "Tag " + tag;

    // The chip's remove sign, named for a screen reader.
    public static string RemoveTagName(string tag) => "Remove tag " + tag;

    public static string EditName(string link) => "Edit " + link;

    public static string DeleteName(string link) => "Delete " + link;

    public static string OpenName(string link) => "Open " + link;
}
