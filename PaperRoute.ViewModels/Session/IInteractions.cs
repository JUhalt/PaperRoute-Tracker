using PaperRoute.ViewModels.Notices;

namespace PaperRoute.ViewModels.Session;

// The trial's form of the plan's dialog-and-notice service (d1 3.1): notices,
// and the window's dialogs. Notice gives a result, which replaces the status
// line; Show and Withdraw give and take back a notice that stays (shell
// design 2.4). Dialogs are the window's own (IWindowDialogs): a build adds
// its dialog there, under its own line, never here.
public interface IInteractions
{
    void Notice(string text);

    void Show(StandingNotice notice);

    void Withdraw(string key);

    // Opens the Help panel at a place of the guide (#435, build 20, HELP);
    // with no window (the tests' NoticeLog) there is none to open.
    void ShowHelp(Help.HelpPlace place)
    {
    }

    // The window's dialogs; with no window (the tests' NoticeLog), dialogs
    // that answer as their Cancel does. The shell gives its window's
    // (ShellViewModel.WindowDialogs).
    IWindowDialogs Dialogs => NoWindowDialogs.Instance;
}
