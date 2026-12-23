using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels;

// The rail's collapse and its Online button (#420, build 5, RAILLOOK; the
// shell design's B12), as today's (Form1.Shell.vb:196-208, 312-361;
// Form1.Online.vb:45-138).
//
// Collapse navigation shrinks the rail to its icons and Expand navigation
// brings it back. The choice is the settings file's NavigationCollapsed,
// which 1.0.x and 1.1 share: read from the settings the session loaded, and
// written through the session's settings save (the core's settings service,
// which writes every setting the file holds), with no line: "A layout
// preference never blocks work" (Form1.Shell.vb:354-360). A load replaces
// the settings it read (ILibrarySession.SaveSettingsAsync), so a choice made
// while one runs is written again into the settings it read.
//
// The Online button shows Online in green or Working offline in blue, and
// says which services are turned off and whether the AI assistant is on. A
// press opens its own menu, which holds Work Offline, today an item of the
// rail's Settings menu, which in 1.1 is a page, and Online Services..., the
// Settings page's tab, which a press opened in 1.0.x. Work offline is set in
// the session's settings and saved through the online gate, so OnlineAccess
// refuses every online feature at once, and the status line says so as
// today's does. The gate follows the choice even where it cannot be saved
// (a snapshot), and the line then says it lasts until PaperRoute closes.
public sealed partial class ShellViewModel
{
    // Collapsed: the rail shows its icons only (AppSettings.NavigationCollapsed).
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RailToggleName), nameof(RailToggleGlyph), nameof(ShowsRailSummary))]
    private bool _isRailCollapsed;

    // The settings object the rail last read; a load replaces it.
    private ManuscriptPipeline.Models.AppSettings? _railSettingsRead;

    // Collapse saves under way: while one runs, a load's settings do not
    // undo the person's choice.
    private int _collapseSaves;

    private RailItemViewModel? _onlineItem;

    private RailMenuItemViewModel? _workOfflineItem;

    // "Collapse navigation" or "Expand navigation": the toggle's name and tooltip.
    public string RailToggleName => IsRailCollapsed ? RailWords.Expand : RailWords.Collapse;

    // Its icon: "«" to collapse, "»" to expand (Form1.Shell.vb:345).
    public string RailToggleGlyph => IsRailCollapsed ? "ExpandRail" : "CollapseRail";

    // The library summary under the brand shows while the rail is expanded
    // and has one (Form1.Shell.vb:335).
    public bool ShowsRailSummary => !IsRailCollapsed && RailSummary.Length > 0;

    partial void OnRailSummaryChanged(string value) => OnPropertyChanged(nameof(ShowsRailSummary));

    // Each item draws its count as the rail is: a pill, or a dot when collapsed.
    partial void OnIsRailCollapsedChanged(bool value)
    {
        foreach (RailItemViewModel item in RailPages.Concat(RailCommands))
        {
            item.IsCompact = value;
        }
    }

    // The rail's Online button.
    public RailItemViewModel OnlineItem => _onlineItem ?? throw new InvalidOperationException("The rail has no Online button yet.");

    // Its menu's Work Offline.
    public RailMenuItemViewModel WorkOfflineItem => _workOfflineItem ?? throw new InvalidOperationException("The rail has no Work Offline yet.");

    // Whether Work offline is on, as the gate holds it.
    public bool IsWorkingOffline => Services.Online.IsWorkingOffline;

    // The Online button, made with the rail's commands. Its command opens
    // Settings at Online services (Form1.Online.vb:78-91), from its menu.
    private RailItemViewModel MakeOnlineItem()
    {
        IAsyncRelayCommand openServices = OpenCommand(new PageRequest(PageKey.Settings, Section: OnlineSection));
        _workOfflineItem = new RailMenuItemViewModel(RailWords.WorkOffline, RailWords.WorkOfflineToolTip, "Rail.Online.WorkOffline", ToggleWorkOfflineCommand) { IsChoice = true };
        _onlineItem = new RailItemViewModel(RailWords.Online, "Online", shortcut: null, openServices)
        {
            Tone = RailTone.Success,
            Menu = [_workOfflineItem, new RailMenuItemViewModel(RailWords.OnlineServices, string.Empty, "Rail.Online.Services", openServices)],
        };
        return _onlineItem;
    }

    // At the end of the constructor: the collapse as the settings hold it, and
    // the Online button as the gate holds it, then each again as they change.
    private void PrepareRail()
    {
        _railSettingsRead = _session.Settings;
        IsRailCollapsed = _railSettingsRead.NavigationCollapsed;
        Services.Online.Changed += (_, _) => ShowOnlineState();
        _session.LibraryChanged += (_, _) => ReadRailSettings();
        ShowOnlineState();
    }

    // A load has replaced the settings: the rail follows what it read, unless
    // a collapse is being saved, which writes the person's choice into them.
    private void ReadRailSettings()
    {
        ManuscriptPipeline.Models.AppSettings now = _session.Settings;
        if (ReferenceEquals(now, _railSettingsRead))
        {
            return;
        }

        _railSettingsRead = now;
        if (_collapseSaves == 0)
        {
            IsRailCollapsed = now.NavigationCollapsed;
        }
    }

    // Collapse navigation and Expand navigation (Form1.Shell.vb:201-204,
    // 314-361): the rail changes at once, and the choice is saved; a save
    // that fails or is refused leaves it for this session.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleRailAsync()
    {
        IsRailCollapsed = !IsRailCollapsed;
        _collapseSaves++;
        try
        {
            ManuscriptPipeline.Models.AppSettings target = _session.Settings;
            target.NavigationCollapsed = IsRailCollapsed;
            await _session.SaveSettingsAsync();

            // A load that ran meanwhile wrote the settings it read: the choice goes again.
            ManuscriptPipeline.Models.AppSettings now = _session.Settings;
            if (!ReferenceEquals(now, target))
            {
                _railSettingsRead = now;
                now.NavigationCollapsed = IsRailCollapsed;
                await _session.SaveSettingsAsync();
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A layout preference never blocks work (Form1.Shell.vb:356-360).
        }
        finally
        {
            _collapseSaves--;
        }
    }

    // Work Offline from the Online button's menu: on when off, off when on.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task ToggleWorkOfflineAsync() => SetWorkOfflineAsync(!Services.Online.IsWorkingOffline);

    // Today's SetWorkOffline (Form1.Online.vb:109-127): the choice in the
    // settings, the gate following it, the settings saved, and the line.
    public async Task SetWorkOfflineAsync(bool offline)
    {
        ManuscriptPipeline.Models.AppSettings target = _session.Settings;
        target.OnlineServices ??= new ManuscriptPipeline.Models.OnlineServicesSettings();
        target.OnlineServices.WorkOffline = offline;
        bool saved;
        try
        {
            saved = await Services.Online.SaveSettingsAsync();

            // A load that ran meanwhile wrote the settings it read: the choice goes again.
            ManuscriptPipeline.Models.AppSettings now = _session.Settings;
            if (!ReferenceEquals(now, target))
            {
                now.OnlineServices ??= new ManuscriptPipeline.Models.OnlineServicesSettings();
                now.OnlineServices.WorkOffline = offline;
                saved = await Services.Online.SaveSettingsAsync();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            saved = false;
        }

        NoticeStrip.Notice((offline ? RailWords.NowOffline : RailWords.NowOnline) + (saved ? string.Empty : RailWords.NotKept));
    }

    // Today's RefreshOnlineIndicators (Form1.Online.vb:45-75): the label,
    // icon, tone, description and tooltip of the Online button, and the check
    // on Work Offline, from the gate and the services turned off.
    private void ShowOnlineState()
    {
        if (_onlineItem is null || _workOfflineItem is null)
        {
            return;
        }

        bool offline = Services.Online.IsWorkingOffline;
        string state = RailWords.StateOf(offline, _session.Settings.OnlineServices?.TurnedOff, RailWords.AssistantProvider());
        _onlineItem.Label = offline ? RailWords.WorkingOffline : RailWords.Online;
        _onlineItem.Glyph = offline ? "Offline" : "Online";
        _onlineItem.Tone = offline ? RailTone.Info : RailTone.Success;
        _onlineItem.Description = state + RailWords.OpensMenu;
        _onlineItem.ToolTipText = state + RailWords.ChooseToReview;
        _workOfflineItem.IsChecked = offline;
        OnPropertyChanged(nameof(IsWorkingOffline));
    }
}
