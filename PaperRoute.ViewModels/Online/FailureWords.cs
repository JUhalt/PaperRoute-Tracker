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

        if (IsSecureConnectionFailure(failure))
        {
            return SecureConnection(serviceName);
        }

        return OnlineAccess.Describe(failure, serviceName);
    }

    // An assistant failure whose secure handshake failed, in C9's words with
    // today's assistant ending " Nothing was changed." (design 2.6), or null
    // for every other assistant failure, which reads as today (the port of
    // AssistantRunner.Describe, ST10's AssistantWords, which asks this first).
    // The Claude provider wraps the SDK's failure in a new
    // HttpRequestException ("PaperRoute couldn't reach Claude.") that carries
    // no HttpRequestError (AssistantProviders.vb:312-313), so the reason is
    // found inside it.
    public static string? SecureConnectionForAssistant(Exception failure, string serviceName)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return IsSecureConnectionFailure(failure) ? SecureConnection(serviceName) + " Nothing was changed." : null;
    }

    // Kept neutral: the same error also covers a handshake that failed for
    // another reason than the certificate.
    public static string SecureConnection(string serviceName) =>
        "PaperRoute couldn't make a secure connection to " + serviceName +
        ". A wrong date or time on this computer, or a network that checks secure connections, can cause this.";

    // The failure, or an exception inside it, is .NET's failed secure
    // handshake. Inner exceptions are read because a caller may wrap the
    // client's failure in its own.
    private static bool IsSecureConnectionFailure(Exception failure)
    {
        for (Exception? current = failure; current is not null; current = current.InnerException)
        {
            if (current is HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError })
            {
                return true;
            }
        }

        return false;
    }
}
