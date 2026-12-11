namespace PaperRoute.ViewModels.Updates;

// What holds the window's update offer (#435): the shell. The Settings page
// reaches it through the interactions it is given (the shell is the pages'
// IInteractions), so ShellServices does not change; with no shell (a test's
// NoticeLog) or no updater (a window start-up gave none) there is none.
public interface IUpdateOfferHost
{
    UpdateOfferViewModel? Updates { get; }
}
