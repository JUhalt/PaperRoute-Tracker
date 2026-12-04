using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Online;

// A failed online call put into words for the new interface (Stage panel
// design 2.6, ST1; 3.1 row 7). One case comes first: a connection whose
// secure handshake failed, which today's words call a network fault ("couldn't
// reach ... Check your internet connection", OnlineAccess.vb:514), wrong advice
// when the cause is a certificate the system does not trust (change C9). Every
// other failure reads as today, through OnlineAccess.Describe. Only the new
// interface says this; the WinForms app keeps its words.
//
// Describe reads the key store for its OpenAlex hint (OnlineAccess.vb:479-485, 499),
// so a failure is put into words on the worker that ran the call, never on the
// interface thread (the machine's rule 3, ST2).
public static class FailureWords
{
    // A stop is not a failure: null, so the caller shows its own stop
    // sentence. A time-out is not a stop: the client's time-out cancels as
    // well, with a TimeoutException inside (OnlineAccess.vb:493), and reads
    // as today.
    public static string? For(Exception failure, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (failure is OperationCanceledException && failure.InnerException is not TimeoutException)
        {
            return null;
        }

        if (failure is HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError })
        {
            return SecureConnection(serviceName);
        }

        return OnlineAccess.Describe(failure, serviceName);
    }

    // Kept neutral: the same error also covers a handshake that failed for
    // another reason than the certificate.
    public static string SecureConnection(string serviceName) =>
        "PaperRoute couldn't make a secure connection to " + serviceName +
        ". A wrong date or time on this computer, or a network that checks secure connections, can cause this.";
}
