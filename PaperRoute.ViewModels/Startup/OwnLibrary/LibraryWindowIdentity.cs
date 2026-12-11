using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Startup.OwnLibrary;

// What names the main window of a person's start (build 6 W1b): its title,
// which names the profile, and the example's banner with its way back, as
// today's Form1 has them (Form1.vb:294-303; Form1.Example.vb:36-82).
public sealed class LibraryWindowIdentity
{
    // Today's titles (Form1.vb:294-303).
    public const string OwnTitle = "PaperRoute Tracker";
    public const string DevelopmentTitle = "PaperRoute Tracker [Development]";

    // Today's button across the example's banner and what it says to a
    // screen reader (Form1.Example.vb:64-72).
    public const string ReturnText = "Return to My Library";
    public const string ReturnDescription = "Closes the example window. Your own PaperRoute window is unchanged.";

    private LibraryWindowIdentity(string title, bool showsBanner, bool offersReturn)
    {
        Title = title;
        ShowsBanner = showsBanner;
        OffersReturn = offersReturn;
    }

    public string Title { get; }

    // The banner across the top: the example's and a snapshot's; a person's
    // own library has none, as today.
    public bool ShowsBanner { get; }

    // "Return to My Library", which closes the example's window. Only the
    // example offers it: it opens as a copy of its own beside the person's
    // window (Form1.Example.vb:17-31; build 6 L1).
    public bool OffersReturn { get; }

    // The window of a library of this kind. developmentProfile is today's
    // StorageEnvironment.IsDevelopmentProfile, asked only for the own library.
    public static LibraryWindowIdentity For(LibraryKind kind, Func<bool> developmentProfile)
    {
        ArgumentNullException.ThrowIfNull(developmentProfile);
        return kind switch
        {
            LibraryKind.Own => new LibraryWindowIdentity(developmentProfile() ? DevelopmentTitle : OwnTitle, showsBanner: false, offersReturn: false),
            LibraryKind.Example => new LibraryWindowIdentity(ShellViewModel.ExampleWindowTitle, showsBanner: true, offersReturn: true),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "A snapshot's window is the trial's, named by the shell."),
        };
    }

    // The window of the library a person's start opened, with the core's
    // own answer for the profile.
    public static LibraryWindowIdentity For(LibraryKind kind) => For(kind, StorageEnvironment.IsDevelopmentProfile);
}
