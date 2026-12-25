using Avalonia.Controls;
using PaperRoute.Desktop.Modal.Question;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Shell;

// The main window's own dialogs (IWindowDialogs), which the window gives the
// shell when it takes it as its data context (MainWindow): each opens a
// window owned by the main window, as today's dialogs are owned by Form1.
// While the main window is not shown, each answers as its Cancel does.
//
// A build adds its dialog's side only under its own line below, and the
// dialog's member in IWindowDialogs under the same line there.
public sealed class WindowDialogs(Window owner) : IWindowDialogs
{
    public Window Owner { get; } = Followed(owner);

    // The keyboard goes back where it was after each of these windows
    // (KeyboardReturn), which follows it from here on.
    private static Window Followed(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _ = KeyboardReturn.Of(owner);
        return owner;
    }

    // The owned question window (QuestionWindow), with the question's
    // caption, text, choices, default and cancel.
    public async Task<int> AskAsync(WindowQuestion question)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (!Owner.IsVisible)
        {
            return question.CancelChoice;
        }

        var asked = new AskedQuestion(
            question.Caption,
            question.Text,
            [.. question.Choices.Select(choice => new QuestionChoice(choice))],
            question.DefaultChoice,
            question.CancelChoice);
        return await QuestionWindow.AskAsync(Owner, asked);
    }

    // == Save again before closing (#422, build 7, SAVEEND) ==

    // == Delete Manuscript, the typed-word window (#423, build 8, CARDMENU) ==
    // The typed-word window (Modal/DeleteManuscript), owned by the main window.
    public Task<bool> ConfirmDeleteManuscriptAsync(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        return Owner.IsVisible ? Modal.DeleteManuscript.DeleteManuscriptWindow.ConfirmAsync(Owner, title) : Task.FromResult(false);
    }

    // == Restore and Backup (#434, build 19, IEBACKUP) ==

    // Today's pickers' titles (Form1.vb:4206, 4263).
    internal const string BackupPickerTitle = "Back Up PaperRoute Library";
    internal const string RestorePickerTitle = "Restore PaperRoute Backup";

    // A backup, as the system's pickers know a ZIP on each platform.
    private static Avalonia.Platform.Storage.FilePickerFileType ZipType(string name) => new(name)
    {
        Patterns = ["*.zip"],
        AppleUniformTypeIdentifiers = ["public.zip-archive"],
        MimeTypes = ["application/zip"],
    };

    // The system's save picker, which asks before it replaces a file, as
    // today's OverwritePrompt did (Form1.vb:4203-4235).
    public async Task<string?> ChooseBackupDestinationAsync(string suggestedName)
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        Avalonia.Platform.Storage.IStorageFile? file = await KeyboardReturn.Of(Owner).SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = BackupPickerTitle,
            SuggestedFileName = suggestedName,
            DefaultExtension = "zip",
            FileTypeChoices = [ZipType("ZIP archive")],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
    }

    // The system's open picker, with today's two filters (Form1.vb:4260-4270).
    public async Task<string?> ChooseBackupToRestoreAsync()
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> files = await KeyboardReturn.Of(Owner).OpenFilesAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = RestorePickerTitle,
            AllowMultiple = false,
            FileTypeFilter = [ZipType("PaperRoute backup"), ZipType("ZIP archives")],
        });
        return files.Count > 0 ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]) : null;
    }

    // The one Restore confirmation, owned by the main window.
    public async Task<bool> ConfirmRestoreAsync(PaperRoute.ViewModels.Startup.RestoreConfirmationViewModel confirmation)
    {
        ArgumentNullException.ThrowIfNull(confirmation);
        if (!Owner.IsVisible)
        {
            return false;
        }

        bool yes = await KeyboardReturn.Of(Owner).After(() => new PaperRoute.Desktop.Startup.RestoreConfirmationWindow(confirmation).ShowDialog<bool>(Owner));
        return yes && confirmation.IsConfirmed;
    }

    // == Deadlines: Export Calendar's save picker (#432, build 17, DEADLINEREMIND) ==

    // The system's save picker, which asks before it replaces a file, with
    // today's title, filter and name (Form1.Deadlines.vb:568-576).
    public async Task<string?> ChooseCalendarFileAsync(string suggestedName)
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        Avalonia.Platform.Storage.IStorageFile? file = await KeyboardReturn.Of(Owner).SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = ViewModels.Deadlines.Reminders.ReminderEditWords.PickerTitle,
            SuggestedFileName = suggestedName,
            DefaultExtension = "ics",
            FileTypeChoices =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.Deadlines.Reminders.ReminderEditWords.CalendarFileType)
                {
                    Patterns = ["*.ics"],
                    AppleUniformTypeIdentifiers = ["com.apple.ical.ics"],
                    MimeTypes = ["text/calendar"],
                },
            ],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
    }

    // == Reviewer Responses: Export Markdown's save picker (#427, build 12, REVIEWS) ==

    // The system's save picker, which asks before it replaces a file, with
    // today's title, two filters and name (ReviewerResponseExportForm.vb:55-62).
    public async Task<string?> ChooseReviewerResponsesFileAsync(string suggestedName)
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        Avalonia.Platform.Storage.IStorageFile? file = await KeyboardReturn.Of(Owner).SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = ViewModels.ManuscriptPage.Submissions.Responses.ResponseTexts.PickerTitle,
            SuggestedFileName = suggestedName,
            DefaultExtension = "md",
            FileTypeChoices =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Submissions.Responses.ResponseTexts.MarkdownFiles)
                {
                    Patterns = ["*.md"],
                    AppleUniformTypeIdentifiers = ["net.daringfireball.markdown"],
                    MimeTypes = ["text/markdown"],
                },
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Submissions.Responses.ResponseTexts.TextFiles)
                {
                    Patterns = ["*.txt"],
                    AppleUniformTypeIdentifiers = ["public.plain-text"],
                    MimeTypes = ["text/plain"],
                },
            ],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
    }

    // == Export: Publication & CV, BibTeX, RIS, Excel and the import template's save picker (#434, build 19, EXPORT) ==

    // The system's save picker, which asks before it replaces a file, with
    // today's title, name and one filter (ExportPicker); the file's type as
    // each system's picker knows it.
    public async Task<string?> ChooseExportFileAsync(ViewModels.ImportExport.ExportPicker picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        if (!Owner.IsVisible)
        {
            return null;
        }

        Avalonia.Platform.Storage.IStorageFile? file = await KeyboardReturn.Of(Owner).SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = picker.Title,
            SuggestedFileName = picker.SuggestedName,
            DefaultExtension = picker.Extension,
            FileTypeChoices =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(picker.TypeName)
                {
                    Patterns = [picker.Pattern],
                    AppleUniformTypeIdentifiers = picker.AppleType is null ? null : [picker.AppleType],
                    MimeTypes = [picker.MimeType],
                },
            ],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
    }

    // == Correspondence & Files: its open pickers (#427, build 12, CORRESPONDENCE) ==

    // The system's open picker for one file, with today's title and two
    // filters (AddCorrespondenceForm.vb:311-316); null for Cancel and for a
    // file with no local path.
    public async Task<string?> ChooseCorrespondenceFileAsync()
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> files = await KeyboardReturn.Of(Owner).OpenFilesAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = ViewModels.ManuscriptPage.Submissions.Correspondence.CorrespondenceTexts.BrowsePickerTitle,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Submissions.Correspondence.CorrespondenceTexts.CommonDocuments)
                {
                    Patterns = [.. ViewModels.ManuscriptPage.Submissions.Correspondence.CorrespondenceTexts.CommonPatterns],
                },
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Submissions.Correspondence.CorrespondenceTexts.AllFiles) { Patterns = [.. ViewModels.ManuscriptPage.Submissions.Correspondence.CorrespondenceTexts.AllPatterns] },
            ],
        });
        return files.Count > 0 ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]) : null;
    }

    // The system's open picker for several files, with the title given and
    // today's one filter (SubmissionDetailsForm.vb:2063-2116); files with no
    // local path are left out.
    public async Task<IReadOnlyList<string>> ChooseCorrespondenceFilesAsync(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (!Owner.IsVisible)
        {
            return [];
        }

        IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> files = await KeyboardReturn.Of(Owner).OpenFilesAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = true,
            FileTypeFilter =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Submissions.Correspondence.CorrespondenceTexts.AllFiles) { Patterns = [.. ViewModels.ManuscriptPage.Submissions.Correspondence.CorrespondenceTexts.AllPatterns] },
            ],
        });
        return [.. files.Select(file => Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file)).OfType<string>().Where(path => path.Length > 0)];
    }

    // == Reports: Save Report...'s save picker and the saved page opened (#433, build 18, REPORT) ==

    // The system's save picker, which asks before it replaces a file, with
    // the report's title, today's one file type and the name given
    // (ReportForm.vb:187-197).
    public async Task<string?> ChooseReportPageAsync(string title, string suggestedName)
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        Avalonia.Platform.Storage.IStorageFile? file = await KeyboardReturn.Of(Owner).SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = PaperRoute.ViewModels.Reports.ReportWords.Extension,
            FileTypeChoices =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(PaperRoute.ViewModels.Reports.ReportWords.WebPageFiles)
                {
                    Patterns = ["*.html"],
                    AppleUniformTypeIdentifiers = ["public.html"],
                    MimeTypes = ["text/html"],
                },
            ],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
    }

    // The system's launcher opens the saved page in the program it opens web
    // pages with, on Windows, Linux and macOS alike; false with no window
    // shown or when the system refuses it.
    public async Task<bool> OpenReportPageAsync(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (!Owner.IsVisible)
        {
            return false;
        }

        try
        {
            return await Avalonia.Platform.Storage.LauncherExtensions.LaunchFileInfoAsync(Owner.Launcher, new FileInfo(path));
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    // == Submission packets: the packet file's open picker (#428, build 13, PACKETS) ==

    // The system's open picker for one file of any kind, with 1.0.x's title
    // (SubmissionPacketFileEditForm.vb, BrowseForFile).
    public async Task<string?> ChoosePacketFileAsync()
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> files = await KeyboardReturn.Of(Owner).OpenFilesAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = ViewModels.ManuscriptPage.Readiness.Packets.PacketTexts.PickerTitle,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.ManuscriptPage.Readiness.Packets.PacketTexts.AllFiles) { Patterns = [.. ViewModels.ManuscriptPage.Readiness.Packets.PacketTexts.AllPatterns] },
            ],
        });
        return files.Count > 0 ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]) : null;
    }

    // == Submission packets: Export Submission Packet's save picker (#428, build 13, PACKETCHECK) ==

    // The system's save picker, which asks before it replaces a file, with
    // 1.0.x's title, one filter and name (PacketExportForm.vb, ChooseZipPath).
    public async Task<string?> ChoosePacketExportFileAsync(string suggestedName)
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        Avalonia.Platform.Storage.IStorageFile? file = await KeyboardReturn.Of(Owner).SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = ViewModels.ManuscriptPage.Readiness.Packets.PacketExportTexts.Heading,
            SuggestedFileName = suggestedName,
            DefaultExtension = "zip",
            FileTypeChoices = [ZipType(ViewModels.ManuscriptPage.Readiness.Packets.PacketExportTexts.ZipFile)],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
    }

    // == Help: a web link of the guide (#435, build 20, HELP) ==

    // The window's own launcher, as the pages' links open (WindowQuestions):
    // false when the window is not shown or the system refuses the address.
    public async Task<bool> OpenLinkAsync(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (!Owner.IsVisible)
        {
            return false;
        }

        try
        {
            return await Owner.Launcher.LaunchUriAsync(address);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // == Import BibTeX / RIS: its open picker (#434, build 19, IMPORTBIB) ==

    // The system's open picker for one file, with 1.0.x's title and four
    // filters in its order (Form1.Bibliography.vb:14-23); null for Cancel and
    // for a file with no local path.
    public Task<string?> ChooseBibliographyFileAsync() =>
        ChooseFileToImportAsync(ViewModels.ImportExport.BibliographyImportSource.PickerTitle, ViewModels.ImportExport.BibliographyImportSource.PickerTypes);

    // == Import Spreadsheet: its open picker (#434, build 19, IMPORTSHEET) ==

    // As above, with 1.0.x's title and two filters (Form1.vb, ImportExcelHistory).
    public Task<string?> ChooseSpreadsheetFileAsync() =>
        ChooseFileToImportAsync(ViewModels.ImportExport.SpreadsheetImportSource.PickerTitle, ViewModels.ImportExport.SpreadsheetImportSource.PickerTypes);

    // == Draft Cover Letter: Save As...'s save picker (#422, build 7, ASSISTCOVER) ==

    // The system's save picker, which asks before it replaces a file, with
    // 1.0.x's title, two types and name (CoverLetterForm.vb, SaveLetter).
    public async Task<string?> ChooseCoverLetterFileAsync(string suggestedName)
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        Avalonia.Platform.Storage.IStorageFile? file = await KeyboardReturn.Of(Owner).SaveFileAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
        {
            Title = ViewModels.Stage.Adapters.CoverLetterDraft.PickerTitle,
            SuggestedFileName = suggestedName,
            DefaultExtension = "txt",
            FileTypeChoices =
            [
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.Stage.Adapters.CoverLetterDraft.TextType)
                {
                    Patterns = ["*.txt"],
                    AppleUniformTypeIdentifiers = ["public.plain-text"],
                    MimeTypes = ["text/plain"],
                },
                new Avalonia.Platform.Storage.FilePickerFileType(ViewModels.Stage.Adapters.CoverLetterDraft.MarkdownType)
                {
                    Patterns = ["*.md"],
                    AppleUniformTypeIdentifiers = ["net.daringfireball.markdown"],
                    MimeTypes = ["text/markdown"],
                },
            ],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
    }

    private async Task<string?> ChooseFileToImportAsync(string title, IReadOnlyList<(string Name, IReadOnlyList<string> Patterns)> types)
    {
        if (!Owner.IsVisible)
        {
            return null;
        }

        IReadOnlyList<Avalonia.Platform.Storage.IStorageFile> files = await KeyboardReturn.Of(Owner).OpenFilesAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                .. types.Select(type =>
                    new Avalonia.Platform.Storage.FilePickerFileType(type.Name) { Patterns = [.. type.Patterns] }),
            ],
        });
        return files.Count > 0 ? Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(files[0]) : null;
    }
}
