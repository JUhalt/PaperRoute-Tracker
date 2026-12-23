using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Settings.About;

namespace PaperRoute.Desktop.Settings.About;

// What About and Diagnostics ask of the system (#435, build 20, ABOUTDIAG),
// through the window the page is in, on Windows, Linux and macOS alike: its
// clipboard, its save picker (StorageProvider) and its launcher, which opens
// a folder as the error and start-up windows open theirs
// (LauncherOpenActions). Never the core's launcher, which off Windows only
// says "PaperRoute can't open links or files here.".
public sealed class WindowAboutPlatform : IAboutPlatform
{
    // Today's picker (DiagnosticsForm.vb:334-339).
    internal static readonly FilePickerFileType TextFiles = new("Text files (*.txt)")
    {
        Patterns = ["*.txt"],
        AppleUniformTypeIdentifiers = ["public.plain-text"],
        MimeTypes = ["text/plain"],
    };

    internal static readonly FilePickerFileType AllFiles = new("All files (*.*)")
    {
        Patterns = ["*"],
        AppleUniformTypeIdentifiers = ["public.item"],
        MimeTypes = ["*/*"],
    };

    private readonly TopLevel _window;

    public WindowAboutPlatform(TopLevel window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _window = window;
    }

    public Task CopyTextAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return (_window.Clipboard ?? throw new InvalidOperationException("This window has no clipboard.")).SetTextAsync(text);
    }

    // The system's save picker, which asks before it replaces a file, as
    // today's SaveFileDialog does by default.
    public async Task<string?> ChooseReportFileAsync(string suggestedName)
    {
        IStorageFile? file = await Shell.KeyboardReturn.Of(_window).SaveFileAsync(new FilePickerSaveOptions
        {
            Title = DiagnosticsSectionViewModel.PickerTitle,
            SuggestedFileName = suggestedName,
            DefaultExtension = "txt",
            FileTypeChoices = [TextFiles, AllFiles],
            ShowOverwritePrompt = true,
        });
        return file is null ? null : file.TryGetLocalPath();
    }

    public Task<bool> OpenFolderAsync(string folder) => new LauncherOpenActions(_window).OpenFolderAsync(folder);
}
