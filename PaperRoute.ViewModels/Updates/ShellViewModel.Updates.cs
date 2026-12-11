using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.ViewModels;

// The shell's part of the update offer (#435, build 20, UPDATENOTICE), kept
// beside the offer: the offer itself, which start-up gives the window once it
// has an updater, and UpdateCommand, the offer's Download & Restart, which
// runs the window's own close step before anything downloads and again before
// the restart (the save question's site "The update offer", PageGuardSites;
// library save window design W-8).
public sealed partial class ShellViewModel : IUpdateOfferHost
{
    // The window's update offer, once start-up has given the shell an updater
    // (OfferUpdatesFrom); null in a window given none (a snapshot, the
    // trial's modes, a test's shell). The Settings page reaches it through
    // IUpdateOfferHost.
    public UpdateOfferViewModel? Updates { get; private set; }

    // Gives the window its update offer over the updater given. shutDown
    // ends the app once the updater waits for it to end. channelOf names the
    // channel of a track on this system (ReleaseChannels, unless a test gives
    // another system's row).
    public UpdateOfferViewModel OfferUpdatesFrom(IAppUpdates updates, Action shutDown, Func<AppUpdateChannel, string?>? channelOf = null)
    {
        ArgumentNullException.ThrowIfNull(updates);
        ArgumentNullException.ThrowIfNull(shutDown);
        if (Updates is not null)
        {
            throw new InvalidOperationException("The window already offers updates.");
        }

        ShellServices services = _navigator.Services;

        // Once the release is handed to the updater, the app's end is a
        // hand-over: the close it sends through the window asks nothing more.
        // The update's own close steps are the window's ordinary one, which
        // CloseAsync refuses while the update installs.
        var offer = new UpdateOfferViewModel(_session, this, services.Online, services.Dispatcher, updates,
            CloseWhenAllowedAsync, () =>
            {
                HandOver();
                shutDown();
            }, UpdateCommand, channelOf);
        offer.CanUpdateChanged += (_, _) => UpdateCommand.NotifyCanExecuteChanged();

        // No page changes while the update installs (IsWindowHeld).
        _navigator.Held = () => offer.IsInstalling;

        // An update that ends without its restart leaves the window to the
        // person: the next close asks again after a failed save.
        offer.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UpdateOfferViewModel.IsUpdating) && !offer.IsUpdating && !IsHandingOver)
            {
                _closeWithoutSaving = false;
            }
        };
        Updates = offer;
        UpdateCommand.NotifyCanExecuteChanged();
        return offer;
    }

    // Download & Restart: the offer's notice's button, and What's new's.
    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private Task UpdateAsync() => Updates?.DownloadAndRestartAsync() ?? Task.CompletedTask;

    private bool CanUpdate() => Updates?.CanDownloadAndRestart == true;
}
