using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.Desktop.Tests.Online;

// A failed online call in words (Stage panel design 2.6, ST1; change C9).
// The certificate case comes first; every other failure reads as today
// (OnlineAccess.Describe); a stop is not a failure. The last test makes a real
// secure connection fail on this system's own TLS: Schannel on Windows,
// OpenSSL on Linux, Apple's TLS on macOS. It writes what it got to the test
// output, so each runner's result file holds the sentence and the error. The
// core's gate is process-wide: each test resets it before and after. No
// request leaves the process.
[TestClass]
public sealed class FailureWordsTests
{
    private const string CrossrefHost = "api.crossref.org";
    private const string Doi = "10.1000/paperroute.test";

    private const string SecureConnectionSentence =
        "PaperRoute couldn't make a secure connection to Crossref. A wrong date or time on this computer, or a network that checks secure connections, can cause this.";

    // Every wait here only bounds a failure.
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(1);

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void Start() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void End() => OnlineAccess.ResetForTests();

    // HttpClient's time-out cancels too, with a TimeoutException inside
    // (as .NET throws it): it is a failure, in today's words.
    [TestMethod]
    public void ATimeOutReadsAsTodays()
    {
        var timeout = new TaskCanceledException(
            "The request was canceled due to the configured HttpClient.Timeout of 20 seconds elapsing.",
            new TimeoutException("The operation was canceled."));

        Assert.AreEqual("Crossref didn't answer in time. Try again later.", FailureWords.For(timeout, "Crossref"),
            "A time-out does not read as today's time-out sentence.");
    }

    // A lookup stopped by its token, through the gate and the real Crossref
    // client: no failure sentence, so the caller shows its stop sentence.
    [TestMethod]
    public async Task AStopIsNotAFailure()
    {
        var inner = new HoldingHandler();
        OnlineAccess.InnerHandlerFactory = () => inner;
        using var stop = new CancellationTokenSource();
        Task lookup = new CrossrefClient().LookupAsync(Doi, stop.Token);
        await inner.Started.Task.WaitAsync(s_limit);

        stop.Cancel();
        Exception? stopped = null;
        try
        {
            await lookup.WaitAsync(s_limit);
        }
        catch (OperationCanceledException ex)
        {
            stopped = ex;
        }

        Assert.IsNotNull(stopped, "The stopped lookup did not end in a cancellation.");
        Assert.IsNull(FailureWords.For(stopped, "Crossref"), "A stopped lookup reads as a failure: " + FailureWords.For(stopped, "Crossref"));
        Assert.IsNull(FailureWords.For(new OperationCanceledException(stop.Token), "Crossref"), "A cancellation reads as a failure.");
    }

    // The error .NET gives when the secure handshake fails reads as C9's
    // sentence, not as today's "couldn't reach ... check your internet
    // connection".
    [TestMethod]
    public void ACertificateFailureSaysSo()
    {
        var failure = new HttpRequestException(
            HttpRequestError.SecureConnectionError,
            "The SSL connection could not be established, see inner exception.",
            new AuthenticationException("The remote certificate is invalid according to the validation procedure: RemoteCertificateChainErrors"));

        string? words = FailureWords.For(failure, "Crossref");

        Assert.IsFalse(words?.Contains("couldn't reach", StringComparison.Ordinal) ?? false, "A certificate failure reads as a network failure: " + words);
        Assert.AreEqual(SecureConnectionSentence, words, "A certificate failure does not say the secure connection failed.");
    }

    // An assistant's failed handshake, as the core's Claude provider hands it
    // on: its Translate wraps the client's failure in a new
    // HttpRequestException that carries no HttpRequestError. It still reads
    // as C9's sentence, with today's assistant ending; every other assistant
    // failure is left to today's words (null).
    [TestMethod]
    public void AnAssistantCertificateFailureSaysSoThroughTheProvidersWrapping()
    {
        var handshake = new HttpRequestException(
            HttpRequestError.SecureConnectionError,
            "The SSL connection could not be established, see inner exception.",
            new AuthenticationException("The remote certificate is invalid according to the validation procedure: RemoteCertificateChainErrors"));

        Exception translated = ClaudeAssistantProvider.Translate(handshake);

        Assert.IsInstanceOfType<HttpRequestException>(translated, "The Claude provider no longer hands a network failure on as an HttpRequestException.");
        Assert.AreNotEqual(HttpRequestError.SecureConnectionError, ((HttpRequestException)translated).HttpRequestError,
            "The provider's wrapping now keeps the reason; this test no longer shows the reason is found inside.");
        string expected = FailureWords.SecureConnection("Claude") + " Nothing was changed.";
        Assert.AreEqual(expected, FailureWords.SecureConnectionForAssistant(translated, "Claude"),
            "An assistant's certificate failure does not read as C9's sentence with today's ending.");
        Assert.AreEqual(FailureWords.SecureConnection("Claude"), FailureWords.For(translated, "Claude"),
            "A wrapped certificate failure reads as a network failure.");

        Exception unreachable = ClaudeAssistantProvider.Translate(new HttpRequestException(
            HttpRequestError.NameResolutionError, "No such host is known. (api.anthropic.com:443)"));
        Assert.IsNull(FailureWords.SecureConnectionForAssistant(unreachable, "Claude"),
            "An assistant that could not be reached reads as a secure connection failure.");
        Assert.IsNull(FailureWords.SecureConnectionForAssistant(ClaudeAssistantProvider.Translate(new TimeoutException()), "Claude"),
            "An assistant's time-out reads as a secure connection failure.");
    }

    // A real handshake: a listener in this process serves TLS with a
    // self-signed certificate made for the test, and the gate's inner handler
    // is a real SocketsHttpHandler whose connect step dials that listener for
    // api.crossref.org (no DNS, no proxy, nothing leaves the process). This
    // system's TLS refuses the certificate, and the real Crossref client's
    // failure reads as C9's sentence. A control handshake that accepts the
    // certificate shows first that the listener serves TLS here and that the
    // system's verdict is an untrusted chain.
    [TestMethod]
    public async Task AnUntrustedCertificateReadsAsASecureConnectionFailure()
    {
        using X509Certificate2 certificate = SelfSignedFor(CrossrefHost);
        await using var listener = new TlsListener(certificate);
        using var limit = new CancellationTokenSource(s_limit);
        TestContext.WriteLine($"System: {RuntimeInformation.OSDescription}; runtime {RuntimeInformation.FrameworkDescription} ({RuntimeInformation.RuntimeIdentifier}).");
        foreach (string library in TlsLibrariesLoaded())
        {
            TestContext.WriteLine($"TLS library mapped by this process: {library}");
        }

        (bool served, SslPolicyErrors verdict, string controlFailure) = await ControlHandshake(listener.EndPoint, limit.Token);
        TestContext.WriteLine($"Control handshake (the test accepts the certificate): {(served ? "completed" : "failed: " + controlFailure)}; the system's verdict on the certificate: {verdict}.");
        Assert.IsTrue(served, "The test's listener could not serve TLS on this system, so the test cannot judge the gate: " + controlFailure +
            Environment.NewLine + "Listener: " + string.Join(" | ", listener.ServerSide));
        Assert.IsTrue(verdict.HasFlag(SslPolicyErrors.RemoteCertificateChainErrors),
            $"This system did not find the self-signed certificate's chain untrusted (its verdict: {verdict}).");

        var dialled = new ConcurrentQueue<string>();
        OnlineAccess.InnerHandlerFactory = () => new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            UseCookies = false,
            ConnectCallback = async (context, token) =>
            {
                dialled.Enqueue(context.DnsEndPoint.Host + ":" + context.DnsEndPoint.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
                var socket = new Socket(listener.EndPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(listener.EndPoint, token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };

        Exception? failure = null;
        try
        {
            await new CrossrefClient().LookupAsync(Doi, limit.Token);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        var request = failure as HttpRequestException;
        string? words = failure is null ? null : FailureWords.For(failure, "Crossref");
        TestContext.WriteLine($"Dialled for the lookup: {string.Join(", ", dialled)}; connections the listener accepted in all: {listener.Connections}.");
        TestContext.WriteLine($"Exception: {failure?.GetType().FullName}: {failure?.Message}");
        TestContext.WriteLine($"Inner exception: {failure?.InnerException?.GetType().FullName}: {failure?.InnerException?.Message}");
        TestContext.WriteLine($"HttpRequestError: {request?.HttpRequestError.ToString() ?? "none (not an HttpRequestException)"}");
        TestContext.WriteLine($"Sentence: {words}");
        TestContext.WriteLine($"Listener: {string.Join(" | ", listener.ServerSide)}");

        Assert.IsNotEmpty(dialled, "The lookup never reached the test's connect step.");
        Assert.IsTrue(dialled.All(target => target == CrossrefHost + ":443"), "The lookup dialled another address than api.crossref.org:443: " + string.Join(", ", dialled));
        Assert.IsNotNull(request, $"The failed handshake did not reach the caller as an HttpRequestException: {failure?.GetType().FullName}: {failure?.Message}");
        Assert.AreEqual(HttpRequestError.SecureConnectionError, request.HttpRequestError, "The failed handshake is not a secure-connection error on this system.");
        Assert.AreEqual(SecureConnectionSentence, words, "The untrusted certificate does not read as a secure-connection failure.");
    }

    // A self-signed certificate for the host, with its key. The PFX round
    // trip (export and load again with the key) gives a key that Windows'
    // Schannel and macOS can serve with; an ephemeral key straight from
    // CreateSelfSigned is refused by Schannel.
    private static X509Certificate2 SelfSignedFor(string host)
    {
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + host, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using X509Certificate2 made = request.CreateSelfSigned(now.AddDays(-1), now.AddDays(1));
        string password = Guid.NewGuid().ToString("N");
        return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx, password), password);
    }

    // A handshake that accepts any certificate, recording this system's
    // verdict on it: true when the listener served TLS.
    private static async Task<(bool Served, SslPolicyErrors Verdict, string Failure)> ControlHandshake(IPEndPoint endPoint, CancellationToken cancel)
    {
        SslPolicyErrors verdict = SslPolicyErrors.None;
        using var client = new TcpClient(endPoint.AddressFamily);
        try
        {
            await client.ConnectAsync(endPoint, cancel);
            await using var tls = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
            await tls.AuthenticateAsClientAsync(
                new SslClientAuthenticationOptions
                {
                    TargetHost = CrossrefHost,
                    RemoteCertificateValidationCallback = (_, _, _, errors) =>
                    {
                        verdict = errors;
                        return true;
                    },
                },
                cancel);
            return (true, verdict, string.Empty);
        }
        catch (Exception ex)
        {
            // Said in the assertion's message, with the listener's side.
            return (false, verdict, ex.GetType().FullName + ": " + ex.Message + (ex.InnerException is null ? string.Empty : " (" + ex.InnerException.Message + ")"));
        }
    }

    // On Linux, the libssl files this process maps: which OpenSSL made the
    // handshake. Elsewhere the system's own TLS is used and nothing is listed.
    private static IEnumerable<string> TlsLibrariesLoaded()
    {
        const string Maps = "/proc/self/maps";
        if (!OperatingSystem.IsLinux() || !File.Exists(Maps))
        {
            return [];
        }

        return File.ReadLines(Maps)
            .Select(line => line[(line.IndexOf('/') is int slash and >= 0 ? slash : line.Length)..])
            .Where(path => Path.GetFileName(path).StartsWith("libssl", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    // Under the gate: holds each request until it is cancelled, and says when
    // the first has arrived.
    private sealed class HoldingHandler : HttpMessageHandler
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("A held request ended without being cancelled.");
        }
    }

    // A TLS server on the loopback address, serving the certificate it is
    // given to every connection until it is disposed. What each handshake
    // ended in, on the server's side, is kept for the test's output.
    private sealed class TlsListener : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly X509Certificate2 _certificate;
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentBag<Task> _served = [];
        private readonly Task _accepting;
        private int _connections;

        public TlsListener(X509Certificate2 certificate)
        {
            _certificate = certificate;
            _listener.Start();
            EndPoint = (IPEndPoint)_listener.LocalEndpoint;
            _accepting = Task.Run(AcceptAsync);
        }

        public IPEndPoint EndPoint { get; }

        public int Connections => Volatile.Read(ref _connections);

        public ConcurrentQueue<string> ServerSide { get; } = new();

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            await _accepting;
            await Task.WhenAll(_served);
            _stop.Dispose();
        }

        private async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(_stop.Token);
                }
                catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                Interlocked.Increment(ref _connections);
                _served.Add(ServeAsync(client));
            }
        }

        private async Task ServeAsync(TcpClient client)
        {
            try
            {
                using (client)
                {
                    await using var tls = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                    await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _certificate }, _stop.Token);
                    ServerSide.Enqueue("handshake completed");
                }
            }
            catch (Exception ex)
            {
                // Expected for the lookup, whose client refuses the
                // certificate; kept for the output, never thrown.
                ServerSide.Enqueue(ex.GetType().Name + ": " + ex.Message);
            }
        }
    }
}
