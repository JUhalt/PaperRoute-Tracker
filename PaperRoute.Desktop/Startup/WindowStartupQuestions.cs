using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Startup;

// The failure window's questions (IStartupQuestions; build 6 F2), asked over
// its window (Owner): which archive to restore, through the system's file
// picker as today's OpenFileDialog did (StartupFailureForm.vb:812-829), and
// whether to restore it, through the one Restore confirmation.
//
// The picker is not modal to the window: on the Intel macOS runner such a
// picker never returned (#451), so the window stays usable while it waits
// (start-up design 3.2 row 28). The tests give a picker stand-in
// (chooseBackup) and never open the system's.
public sealed class WindowStartupQuestions : IStartupQuestions
{
    private readonly Func<TopLevel, Task<string?>> _chooseBackup;
    private Window? _owner;

    public WindowStartupQuestions()
        : this(ChooseWithThePicker)
    {
    }

    public WindowStartupQuestions(Func<TopLevel, Task<string?>> chooseBackup)
    {
        ArgumentNullException.ThrowIfNull(chooseBackup);
        _chooseBackup = chooseBackup;
    }

    // The window the questions are asked over: the failure window, set once
    // it is made (StartupFailureWindow.For).
    public Window? Owner
    {
        get => _owner;
        set
        {
            _owner = value;
            if (value is not null)
            {
                // The keyboard goes back where it was after each window it asks with.
                _ = Shell.KeyboardReturn.Of(value);
            }
        }
    }

    public Task<string?> ChooseBackupAsync() => _chooseBackup(OwnerOrRefuse());

    public Task<bool> ConfirmRestoreAsync(BackupInspection backup)
    {
        Window owner = OwnerOrRefuse();
        return Shell.KeyboardReturn.Of(owner).After(() => new RestoreConfirmationWindow(new RestoreConfirmationViewModel(backup)).ShowDialog<bool>(owner));
    }

    // The system's picker, with today's title and filters; the archive's
    // path, or null when the person chose none or the choice has no path on
    // this computer.
    public static async Task<string?> ChooseWithThePicker(TopLevel owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        IReadOnlyList<IStorageFile> files = await Shell.KeyboardReturn.Of(owner).OpenFilesAsync(new FilePickerOpenOptions
        {
            Title = "Restore From Backup",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("PaperRoute backup")
                {
                    Patterns = ["*.zip"],
                    AppleUniformTypeIdentifiers = ["public.zip-archive"],
                    MimeTypes = ["application/zip"],
                },
                new FilePickerFileType("ZIP archives")
                {
                    Patterns = ["*.zip"],
                    AppleUniformTypeIdentifiers = ["public.zip-archive"],
                    MimeTypes = ["application/zip"],
                },
            ],
        });
        if (files.Count == 0)
        {
            return null;
        }

        using IStorageFile file = files[0];
        return file.TryGetLocalPath();
    }

    private Window OwnerOrRefuse() =>
        Owner ?? throw new InvalidOperationException("The failure window's questions have no window to be asked over.");
}
