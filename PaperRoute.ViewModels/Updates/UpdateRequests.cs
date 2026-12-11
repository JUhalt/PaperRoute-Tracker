using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Updates;

// The Online services gate for the update source's downloads (#86 in today's
// app; UpdateService.vb GatedDownloader, :394-433). Velopack's downloader
// lives in the Desktop, which may name no Friend item of the core (the Friend
// rule, start-up design 2.1), so the two calls it needs are made here. Every
// request through the client, and every redirect GitHub sends it through, is
// checked by the gate's handler: refused while Work offline is on or the
// update check is turned off, and sent only to the update service's GitHub
// hosts, over https. Admit refuses before Velopack starts, with the plain
// message. Nothing here sends anything.
public static class UpdateRequests
{
    // The service the update check is, in the gate's catalog.
    public const string ServiceId = OnlineServiceCatalog.Updates;

    // Throws OnlineServiceBlockedException when the gate refuses the update
    // service now.
    public static void Admit() => OnlineAccess.Check(ServiceId);

    // A client of its own for one of Velopack's downloads (a long one, a
    // package), through the gate's handler, with the time-out given.
    // Disposing it leaves the gate's shared connections open.
    public static HttpClient CreateClient(TimeSpan timeout) => OnlineAccess.CreateClient(ServiceId, timeout);
}
