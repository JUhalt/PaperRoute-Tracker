using System.ComponentModel;
using PaperRoute.ViewModels.Settings.About;

namespace PaperRoute.ViewModels.Settings;

// The Settings page's About and Diagnostics sections (#435, build 20,
// ABOUTDIAG), the page's members that its anchors name. Both are on the
// General tab, so a link that names either section opens General (TabIndexFor
// gives General to a section no tab has). Each is made at its first read and
// lives as long as the page, which is made afresh on each visit: the report
// is built for each visit, as today's window built it on opening, and again
// after a save of the preferences, so it names the settings saved.
public sealed partial class SettingsPageViewModel
{
    // The sections a PageRequest may name for them (the Mac's app menu and
    // the rail's logo open About, macOS design 2.4; shell design B12).
    public const string AboutSection = "About";
    public const string DiagnosticsSection = "Diagnostics";

    private AboutSectionViewModel? _about;
    private DiagnosticsSectionViewModel? _diagnostics;

    public AboutSectionViewModel About => _about ??= new AboutSectionViewModel(AboutSectionViewModel.ProgramVersion(), _services.Session.Today.Year);

    public DiagnosticsSectionViewModel Diagnostics => _diagnostics ??= MakeDiagnostics();

    // A request that names About or Diagnostics (the rail's logo, the Mac's
    // application menu) opens that section on the tab General, as today's
    // About and Diagnostics windows opened in front. Any other leaves both
    // as they are.
    private void OpenTheSectionNamed(string? section)
    {
        if (string.Equals(section, AboutSection, StringComparison.OrdinalIgnoreCase))
        {
            About.IsOpen = true;
        }
        else if (string.Equals(section, DiagnosticsSection, StringComparison.OrdinalIgnoreCase))
        {
            Diagnostics.IsOpen = true;
        }
    }

    private DiagnosticsSectionViewModel MakeDiagnostics()
    {
        var diagnostics = new DiagnosticsSectionViewModel(() => _services.Session.Settings, workingOffline: () => _services.Online.IsWorkingOffline);
        PropertyChanged += RefreshAfterSave;
        return diagnostics;
    }

    // IsSaving falls before a save that failed puts the settings back
    // (SaveAsync's finally runs first), so the report is built again once
    // that has run, from the interface's queue: a failed save leaves it
    // naming the settings still saved, never the copy that was refused.
    private void RefreshAfterSave(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IsSaving) && !IsSaving)
        {
            _services.Dispatcher.Post(() => _diagnostics?.Refresh());
        }
    }
}
