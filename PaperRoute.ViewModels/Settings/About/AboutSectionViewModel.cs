using System.Globalization;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Settings.About;

// Settings' About section (#435, build 20, ABOUTDIAG): today's About
// PaperRoute window (AboutForm.vb) as a card on the General tab. Its words are
// today's: the name, the tagline, "PaperRoute Tracker  •  Version ...", the
// description and its motto, the licence line, and Copy Version Info, whose
// result is said on the card's note line instead of a message box
// (AboutForm.vb:137-154; the target map's "inline note"). The logo is not
// repeated: the rail above shows it. Close has no place on a page.
public sealed partial class AboutSectionViewModel : ObservableObject
{
    // Today's window's caption (AboutForm.vb:28), the card's title.
    public const string Title = "About PaperRoute";

    // Today's words (AboutForm.vb:79-104, 117-154).
    public const string Motto = "Open source • Local first • Built for academic publishing workflows.";
    public const string LicenseHolder = "Joshua Uhalt";
    public const string LicenseName = "GNU GPL v3.0";
    public const string CopyVersionInfoText = "Copy Version Info";
    public const string CopiedText = "Version information copied to the clipboard.";
    public const string CouldNotCopyText = "PaperRoute could not copy the version information.";

    // Today's separator between the parts of a line (AboutForm.vb:96, 112).
    public const string Separator = "  •  ";

    private string _note = string.Empty;
    private IAboutPlatform? _platform;

    // The section is open: today's window's whole content shows. Closed, the
    // card's line still names the version and the licence.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowText))]
    [NotifyPropertyChangedFor(nameof(ShowName))]
    private bool _isOpen;

    // version: this copy's version (ProgramVersion); year: the licence's
    // year, today's DateTime.Now.Year, taken from the session's day so that
    // a test's library fixes it.
    public AboutSectionViewModel(string version, int year)
    {
        VersionText = string.IsNullOrWhiteSpace(version) ? "unknown" : version.Trim();
        Year = year;
    }

    public string VersionText { get; }

    public int Year { get; }

    public string ShowText => IsOpen ? SectionToggle.HideText : SectionToggle.ShowText;

    // The button's name for a screen reader: "Show About PaperRoute".
    public string ShowName => ShowText + " " + Title;

    // The card's line while the section is closed: the version and the
    // licence ("PaperRoute Tracker  •  Version 1.1.0  •  GNU GPL v3.0").
    public string Summary => VersionLine + Separator + LicenseName;

    public static string ProductHeading => ProductInfo.DisplayName;

    public static string Tagline => ProductInfo.Tagline;

    // "PaperRoute Tracker  •  Version 1.1.0" (AboutForm.vb:96).
    public string VersionLine => ProductInfo.ProductName + Separator + "Version " + VersionText;

    // The description, a blank line, and the motto (AboutForm.vb:101-104).
    public static string Description => ProductInfo.Description + Environment.NewLine + Environment.NewLine + Motto;

    // "© 2026 Joshua Uhalt  •  GNU GPL v3.0" (AboutForm.vb:112).
    public string LicenseText => "© " + Year.ToString(CultureInfo.InvariantCulture) + " " + LicenseHolder + Separator + LicenseName;

    // What Copy Version Info puts on the clipboard (AboutForm.vb:131-134):
    // the product and version, the .NET runtime, and the system with its
    // version. Today's third line says "Windows"; here it names the system
    // the copy runs on.
    public string VersionInfo =>
        ProductInfo.ProductName + " " + VersionText + Environment.NewLine +
        ".NET " + Environment.Version.ToString() + Environment.NewLine +
        DiagnosticsReport.SystemName() + " " + Environment.OSVersion.Version.ToString();

    // What the last Copy Version Info said; empty until then.
    public string Note
    {
        get => _note;
        private set
        {
            if (SetProperty(ref _note, value))
            {
                OnPropertyChanged(nameof(HasNote));
            }
        }
    }

    public bool HasNote => Note.Length > 0;

    // The window's clipboard (the view gives it; tests give their own).
    public IAboutPlatform? Platform
    {
        get => _platform;
        set
        {
            if (SetProperty(ref _platform, value))
            {
                CopyVersionInfoCommand.NotifyCanExecuteChanged();
            }
        }
    }

    // This copy's version, as today's UpdateService.CurrentVersionText gives
    // it: the program's informational version without "+commit".
    public static string ProgramVersion()
    {
        string? version = typeof(AboutSectionViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(version))
        {
            return "unknown";
        }

        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    [RelayCommand]
    private void Toggle() => IsOpen = !IsOpen;

    // Copy Version Info: the note says it was copied, or why it was not.
    // Writes nothing to the library, so it is on in every library, a
    // read-only one too, and while library work runs. Never throws.
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyVersionInfoAsync()
    {
        if (Platform is not { } platform)
        {
            return;
        }

        Note = string.Empty;
        try
        {
            await platform.CopyTextAsync(VersionInfo);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Note = CouldNotCopyText + " " + ex.Message;
            return;
        }

        Note = CopiedText;
    }

    private bool CanCopy() => Platform is not null;
}
