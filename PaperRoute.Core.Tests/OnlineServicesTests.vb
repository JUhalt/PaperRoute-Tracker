Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Net.Http
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services

' Online services and Work offline (#86). Every request passes one gate:
' refused before anything is sent while Work offline is on or its service is
' switched off, and never to a host its service doesn't list. No test here
' reaches the network; a scripted handler stands in for it.
<TestClass>
<DoNotParallelize>
Public Class OnlineServicesTests

    Private _directory As String

    <TestInitialize>
    Public Sub Setup()
        OnlineAccess.ResetForTests()
        _directory = Path.Combine(Path.GetTempPath(), "PaperRoute-OnlineTests-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(_directory)
        Dim keys As New ProtectedKeyStore(Path.Combine(_directory, "keys"))
        OnlineAccess.KeyStoreFactory = Function() keys
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        OnlineAccess.ResetForTests()
        Try
            If Directory.Exists(_directory) Then Directory.Delete(_directory, True)
        Catch ex As IOException
        End Try
    End Sub


    ' ---------------------------------------------------------------
    ' The gate
    ' ---------------------------------------------------------------

    <TestMethod>
    Public Sub WorkOfflineStopsEveryServiceBeforeAnythingIsSent()
        Dim network As ScriptedNetwork = UseNetwork()
        OnlineAccess.Configure(New OnlineServicesSettings With {.WorkOffline = True})

        For Each service As OnlineService In OnlineServiceCatalog.Services
            ' A compatible AI server has no fixed host; any address is refused first.
            Dim address As String = If(service.Hosts.Count > 0, "https://" & service.Hosts(0) & "/", "http://localhost:11434/v1/chat/completions")
            Dim blocked As OnlineServiceBlockedException = Refused(service.Id, address)
            Assert.AreEqual(OnlineBlockReason.WorkOffline, blocked.Reason, service.Name)
            Assert.AreEqual(service.Id, blocked.ServiceId)
            StringAssert.Contains(blocked.Message, "Work offline is on")
        Next

        Assert.AreEqual(0, network.Requests.Count, "Nothing reached the network.")
        Assert.IsTrue(OnlineAccess.IsWorkingOffline)
    End Sub

    <TestMethod>
    Public Sub ATurnedOffServiceStopsOnlyItself()
        Dim network As ScriptedNetwork = UseNetwork()
        OnlineAccess.Configure(New OnlineServicesSettings With {.TurnedOff = New List(Of String) From {OnlineServiceCatalog.Crossref}})

        Dim blocked As OnlineServiceBlockedException = Refused(OnlineServiceCatalog.Crossref, "https://api.crossref.org/works/10.5555/x")
        Assert.AreEqual(OnlineBlockReason.ServiceOff, blocked.Reason)
        Assert.AreEqual(0, network.Requests.Count)

        ' The publication check also reaches Crossref, as its own service.
        Using response As HttpResponseMessage = OnlineAccess.ClientFor(OnlineServiceCatalog.PublicationCheck).GetAsync("https://api.crossref.org/works/10.5555/x").GetAwaiter().GetResult()
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode)
        End Using
        Assert.AreEqual(1, network.Requests.Count)
        Assert.IsTrue(OnlineAccess.IsAllowed(OnlineServiceCatalog.PublicationCheck))
        Assert.IsFalse(OnlineAccess.IsAllowed(OnlineServiceCatalog.Crossref))
    End Sub

    <TestMethod>
    Public Sub RequestsReachOnlyTheirServicesHostsOverHttps()
        Dim network As ScriptedNetwork = UseNetwork()

        For Each address As String In {"https://example.org/works", "http://api.crossref.org/works/10.5555/x", "https://api.crossref.org.example.org/works", "https://orcid.org/0000-0002-1825-0097"}
            Dim blocked As OnlineServiceBlockedException = Refused(OnlineServiceCatalog.Crossref, address)
            Assert.AreEqual(OnlineBlockReason.UnexpectedHost, blocked.Reason, address)
            StringAssert.Contains(blocked.Message, "Nothing was sent.")
        Next

        Assert.AreEqual(0, network.Requests.Count)
    End Sub

    <TestMethod>
    Public Sub TheGateFollowsRedirectsAndChecksEveryHop()
        ' ORCID's public page redirects to its API host, which ORCID lists.
        Dim network As ScriptedNetwork = UseNetwork(
            Function(request)
                If request.RequestUri.Host = "orcid.org" Then Return Redirect("https://pub.orcid.org/v3.0/0000-0002-1825-0097")
                Return Ok("{}")
            End Function)

        Using response As HttpResponseMessage = OnlineAccess.ClientFor(OnlineServiceCatalog.OrcidImport).GetAsync("https://orcid.org/0000-0002-1825-0097").GetAwaiter().GetResult()
            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode)
        End Using
        CollectionAssert.AreEqual({"orcid.org", "pub.orcid.org"}, network.Requests.Select(Function(item) item.Uri.Host).ToList())

        ' A redirect anywhere else stops at the gate.
        network.Respond = Function(request) Redirect("https://tracker.example.net/collect")
        Dim blocked As OnlineServiceBlockedException = Refused(OnlineServiceCatalog.Crossref, "https://api.crossref.org/works/10.5555/x")
        Assert.AreEqual(OnlineBlockReason.UnexpectedHost, blocked.Reason)
        StringAssert.Contains(blocked.Message, "tracker.example.net")
        Assert.AreEqual(3, network.Requests.Count, "The redirect's target was never contacted.")

        ' Nor does a redirect down to plain http get through.
        network.Respond = Function(request) Redirect("http://api.crossref.org/works/10.5555/x")
        Assert.AreEqual(OnlineBlockReason.UnexpectedHost, Refused(OnlineServiceCatalog.Crossref, "https://api.crossref.org/works/10.5555/x").Reason)
    End Sub

    <TestMethod>
    Public Sub RequestsIdentifyPaperRouteAndNothingAboutTheUser()
        Dim network As ScriptedNetwork = UseNetwork()
        OnlineAccess.KeyStore().Save(ProtectedKeyStore.OpenAlex, "openalex-test-key-123")

        Using request As New HttpRequestMessage(HttpMethod.Get, "https://api.crossref.org/works/10.5555/x")
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer should-not-leave")
            OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).SendAsync(request).GetAwaiter().GetResult().Dispose()
        End Using

        Dim sent As SentRequest = network.Requests.Single()
        Assert.IsTrue(Text.RegularExpressions.Regex.IsMatch(sent.UserAgent, "^PaperRoute-Tracker/\d+\.\d+\.\d+(-[0-9A-Za-z.]+)? \(\+https://github\.com/JUhalt/PaperRoute-Tracker\)$"),
                      "The version, without build metadata, and nothing else: " & sent.UserAgent)
        Assert.IsNull(sent.Authorization, "No key, and nothing a caller set, goes to Crossref.")
        Assert.AreEqual(OnlineAccess.UserAgent(), sent.UserAgent)
    End Sub

    <TestMethod>
    Public Sub TheOpenAlexKeyGoesOnlyToOpenAlexInAHeader()
        Using noKey As New HttpRequestMessage(HttpMethod.Get, "https://api.openalex.org/sources?search=psychology")
            GatedHandler.Prepare(noKey)
            Assert.IsNull(noKey.Headers.Authorization, "Without a key, nothing is added.")
        End Using

        OnlineAccess.KeyStore().Save(ProtectedKeyStore.OpenAlex, "openalex-test-key-123")

        Using toOpenAlex As New HttpRequestMessage(HttpMethod.Get, "https://api.openalex.org/sources?search=psychology")
            GatedHandler.Prepare(toOpenAlex)
            Assert.AreEqual("Bearer", toOpenAlex.Headers.Authorization.Scheme)
            Assert.AreEqual("openalex-test-key-123", toOpenAlex.Headers.Authorization.Parameter)
            Assert.IsFalse(toOpenAlex.RequestUri.ToString().Contains("openalex-test-key-123", StringComparison.Ordinal), "Never in the address.")
        End Using

        For Each address As String In {"https://api.crossref.org/works", "https://openalex.org/sources", "https://api.openalex.org.example.net/sources"}
            Using elsewhere As New HttpRequestMessage(HttpMethod.Get, address)
                GatedHandler.Prepare(elsewhere)
                Assert.IsNull(elsewhere.Headers.Authorization, address)
            End Using
        Next
    End Sub

    <TestMethod>
    Public Sub TheNetworkBelowTheGateNeitherRedirectsNorKeepsCookies()
        Using handler As SocketsHttpHandler = OnlineAccess.DefaultInnerHandler()
            Assert.IsFalse(handler.AllowAutoRedirect, "Only the gate follows redirects, so every hop is checked.")
            Assert.IsFalse(handler.UseCookies, "No cookie links one service's requests to another's.")
        End Using
    End Sub

    <TestMethod>
    Public Sub FailuresAreDescribedInPlainWords()
        Assert.AreEqual("Crossref didn't answer in time. Try again later.",
                        OnlineAccess.Describe(New TaskCanceledException("x", New TimeoutException()), "Crossref"))
        Assert.AreEqual("PaperRoute couldn't reach Crossref. Check your internet connection, then try again.",
                        OnlineAccess.Describe(New HttpRequestException("No such host is known."), "Crossref"))
        StringAssert.Contains(OnlineAccess.Describe(New HttpRequestException("x", Nothing, CType(429, HttpStatusCode)), "ORCID"), "is busy")
        StringAssert.Contains(OnlineAccess.Describe(New HttpRequestException("x", Nothing, HttpStatusCode.Forbidden), "ORCID"), "refused the request")
        StringAssert.Contains(OnlineAccess.Describe(New HttpRequestException("x", Nothing, HttpStatusCode.BadGateway), "GitHub"), "HTTP 502")

        Dim offline As New OnlineServiceBlockedException(OnlineServiceCatalog.Find(OnlineServiceCatalog.Updates), OnlineBlockReason.WorkOffline)
        Assert.AreEqual(offline.Message, OnlineAccess.Describe(offline, "GitHub"))
        Assert.AreEqual(
            "Update check is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.",
            OnlineAccess.BlockedMessage(OnlineServiceCatalog.Find(OnlineServiceCatalog.Updates), OnlineBlockReason.ServiceOff))
    End Sub


    ' ---------------------------------------------------------------
    ' A dead connection (#339): after a computer or virtual machine
    ' resumes, the first request can go out on a pooled connection the
    ' network has forgotten. The gate sends a read once more.
    ' ---------------------------------------------------------------

    <TestMethod>
    Public Sub AGetThatFailsOnADeadConnectionIsSentOnceMore()
        Dim mark As New HttpRequestOptionsKey(Of String)("PaperRoute.Tests.Mark")
        Dim calls As Integer = 0
        Dim secondTry As String = Nothing
        Dim network As ScriptedNetwork = UseNetwork(
            Function(request)
                calls += 1
                If calls = 1 Then Throw DeadConnection()
                Dim value As String = Nothing
                request.Options.TryGetValue(mark, value)
                secondTry = String.Join(" ", request.Method.Method, request.Version.ToString(), request.VersionPolicy.ToString(), request.Headers.Accept.ToString(), value)
                Return Ok("{}")
            End Function)

        Using lookup As New HttpRequestMessage(HttpMethod.Get, "https://api.crossref.org/works/10.5555/x") With {.Version = HttpVersion.Version20, .VersionPolicy = HttpVersionPolicy.RequestVersionOrHigher}
            lookup.Headers.Accept.ParseAdd("application/json")
            lookup.Headers.TryAddWithoutValidation("Authorization", "Bearer should-not-leave")
            lookup.Options.Set(mark, "kept")
            Using response As HttpResponseMessage = OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).SendAsync(lookup).GetAwaiter().GetResult()
                Assert.AreEqual(HttpStatusCode.OK, response.StatusCode)
            End Using
        End Using

        Assert.AreEqual(2, network.Requests.Count, "Sent once more after the dead connection.")
        For Each sent As SentRequest In network.Requests
            Assert.AreEqual("https://api.crossref.org/works/10.5555/x", sent.Uri.AbsoluteUri)
            Assert.AreEqual(OnlineAccess.UserAgent(), sent.UserAgent, "Both tries identify PaperRoute.")
            Assert.IsNull(sent.Authorization, "No key, and nothing a caller set, goes to Crossref on either try.")
        Next
        Assert.AreEqual("GET 2.0 RequestVersionOrHigher application/json kept", secondTry, "The second try is the same request: version, headers and options.")
    End Sub

    <TestMethod>
    Public Sub AGetThatFailsTwiceSaysCouldntReachAfterExactlyTwoTries()
        Dim network As ScriptedNetwork = UseNetwork(
            Function(request)
                Throw DeadConnection()
            End Function)

        Dim failure As HttpRequestException = Assert.ThrowsExactly(Of HttpRequestException)(
            Sub() OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).GetAsync("https://api.crossref.org/works/10.5555/x").GetAwaiter().GetResult().Dispose())

        Assert.AreEqual(2, network.Requests.Count, "Two tries, never three.")
        Assert.AreEqual("PaperRoute couldn't reach Crossref. Check your internet connection, then try again.", OnlineAccess.Describe(failure, "Crossref"))

        ' HEAD is a read too: two tries.
        network.Requests.Clear()
        Using probe As New HttpRequestMessage(HttpMethod.Head, "https://api.crossref.org/works/10.5555/x")
            Assert.ThrowsExactly(Of HttpRequestException)(Sub() OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).SendAsync(probe).GetAwaiter().GetResult().Dispose())
        End Using
        Assert.AreEqual(2, network.Requests.Count, "HEAD is sent once more.")
    End Sub

    <TestMethod>
    Public Sub ARequestWithContentIsNeverSentTwice()
        ' The first may have arrived: the researcher's text never goes twice.
        Dim network As ScriptedNetwork = UseNetwork(
            Function(request)
                Throw DeadConnection()
            End Function)

        For Each method As HttpMethod In {HttpMethod.Post, HttpMethod.Get}
            network.Requests.Clear()
            Using withContent As New HttpRequestMessage(method, "https://api.crossref.org/works") With {.Content = New StringContent("{}")}
                Assert.ThrowsExactly(Of HttpRequestException)(Sub() OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).SendAsync(withContent).GetAwaiter().GetResult().Dispose())
            End Using
            Assert.AreEqual(1, network.Requests.Count, method.Method & " with content")
        Next

        ' Only GET and HEAD are tried again, even without content.
        For Each method As HttpMethod In {HttpMethod.Post, HttpMethod.Delete}
            network.Requests.Clear()
            Using bare As New HttpRequestMessage(method, "https://api.crossref.org/works")
                Assert.ThrowsExactly(Of HttpRequestException)(Sub() OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).SendAsync(bare).GetAwaiter().GetResult().Dispose())
            End Using
            Assert.AreEqual(1, network.Requests.Count, method.Method & " without content")
        Next

        ' A compatible server on this computer, and Claude.
        Dim draft As AssistantRequest = AssistantService.BuildResponseRequest("Reviewer 1", "Clarify the sample.", "")
        network.Requests.Clear()
        OnlineAccess.Configure(AssistantTestSupport.CompatibleSettings("http://localhost:11434/v1"))
        Dim compatible As HttpRequestException = Assert.ThrowsExactly(Of HttpRequestException)(
            Sub() AssistantService.CurrentProvider().CompleteAsync(draft, CancellationToken.None).GetAwaiter().GetResult())
        Assert.IsNull(compatible.StatusCode)
        Assert.AreEqual("http://localhost:11434/v1/chat/completions", network.Requests.Single().Uri.AbsoluteUri)

        network.Requests.Clear()
        OnlineAccess.Configure(AssistantTestSupport.ClaudeSettings())
        OnlineAccess.KeyStore().Save(ProtectedKeyStore.Anthropic, "sk-ant-test-key-0001")
        Dim claude As HttpRequestException = Assert.ThrowsExactly(Of HttpRequestException)(
            Sub() AssistantService.CurrentProvider().CompleteAsync(draft, CancellationToken.None).GetAwaiter().GetResult())
        Assert.IsNull(claude.StatusCode)
        Assert.AreEqual("https://api.anthropic.com/v1/messages", network.Requests.Single().Uri.AbsoluteUri)
    End Sub

    <TestMethod>
    Public Sub AnHttpAnswerOrATimeoutIsNotRetried()
        Const Address As String = "https://api.crossref.org/works/10.5555/x"
        Dim network As ScriptedNetwork = UseNetwork()

        For Each status As Integer In {500, 429, 404}
            network.Requests.Clear()
            Dim code As HttpStatusCode = CType(status, HttpStatusCode)
            network.Respond = Function(request) New HttpResponseMessage(code)
            Using response As HttpResponseMessage = OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).GetAsync(Address).GetAwaiter().GetResult()
                Assert.AreEqual(code, response.StatusCode)
            End Using
            Assert.AreEqual(1, network.Requests.Count, "HTTP " & status.ToString())
        Next

        For Each failure As Exception In {CType(New TaskCanceledException("x", New TimeoutException()), Exception),
                                          New HttpRequestException(HttpRequestError.NameResolutionError, "No such host is known."),
                                          New HttpRequestException("x", Nothing, HttpStatusCode.BadGateway),
                                          New OnlineServiceBusyException("Crossref", Nothing, False)}
            network.Requests.Clear()
            Dim thrown As Exception = failure
            network.Respond = Function(request)
                                  Throw thrown
                              End Function
            Assert.IsNotNull(FailureOf(Sub() OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).GetAsync(Address).GetAwaiter().GetResult().Dispose()))
            Assert.AreEqual(1, network.Requests.Count, failure.GetType().Name & ": " & failure.Message)
        Next

        ' Nor a request the caller cancelled while it failed.
        network.Requests.Clear()
        Using cancel As New CancellationTokenSource()
            network.Respond = Function(request)
                                  cancel.Cancel()
                                  Throw DeadConnection()
                              End Function
            Assert.IsNotNull(FailureOf(Sub() OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).GetAsync(Address, cancel.Token).GetAwaiter().GetResult().Dispose()))
        End Using
        Assert.AreEqual(1, network.Requests.Count, "Cancelled")
    End Sub

    <TestMethod>
    Public Sub WorkOfflineTurnedOnBetweenTheTwoTriesStopsTheSecond()
        Const Address As String = "https://api.crossref.org/works/10.5555/x"
        Dim network As ScriptedNetwork = UseNetwork(
            Function(request)
                OnlineAccess.Configure(New OnlineServicesSettings With {.WorkOffline = True})
                Throw DeadConnection()
            End Function)

        Assert.AreEqual(OnlineBlockReason.WorkOffline, Refused(OnlineServiceCatalog.Crossref, Address).Reason)
        Assert.AreEqual(1, network.Requests.Count, "The gate is checked again before the second try.")

        OnlineAccess.Configure(New OnlineServicesSettings())
        network.Requests.Clear()
        network.Respond = Function(request)
                              OnlineAccess.Configure(New OnlineServicesSettings With {.TurnedOff = New List(Of String) From {OnlineServiceCatalog.Crossref}})
                              Throw DeadConnection()
                          End Function
        Assert.AreEqual(OnlineBlockReason.ServiceOff, Refused(OnlineServiceCatalog.Crossref, Address).Reason)
        Assert.AreEqual(1, network.Requests.Count)
    End Sub

    <TestMethod>
    Public Sub TheRetryKeepsTheOpenAlexKeyOnOpenAlexOnly()
        OnlineAccess.KeyStore().Save(ProtectedKeyStore.OpenAlex, "openalex-test-key-123")
        Dim calls As Integer = 0
        Dim network As ScriptedNetwork = UseNetwork(
            Function(request)
                calls += 1
                If calls Mod 2 = 1 Then Throw DeadConnection()
                Return Ok("{}")
            End Function)

        OnlineAccess.ClientFor(OnlineServiceCatalog.Citations).GetAsync("https://api.openalex.org/works?filter=doi:10.5555/x").GetAwaiter().GetResult().Dispose()
        CollectionAssert.AreEqual({"Bearer openalex-test-key-123", "Bearer openalex-test-key-123"}, network.Requests.Select(Function(item) item.Authorization).ToList(), "The key on both tries to OpenAlex.")

        network.Requests.Clear()
        OnlineAccess.ClientFor(OnlineServiceCatalog.Crossref).GetAsync("https://api.crossref.org/works/10.5555/x").GetAwaiter().GetResult().Dispose()
        Assert.AreEqual(2, network.Requests.Count)
        Assert.IsTrue(network.Requests.All(Function(item) item.Authorization Is Nothing), "No key on either try to Crossref.")
    End Sub

    ' ---------------------------------------------------------------
    ' Features behind the gate
    ' ---------------------------------------------------------------

    <TestMethod>
    Public Sub APublicationCheckWhileOfflineStopsOnceAndSaysWhy()
        Dim network As ScriptedNetwork = UseNetwork()
        OnlineAccess.Configure(New OnlineServicesSettings With {.WorkOffline = True})
        Dim manuscripts As New List(Of Manuscript)()
        For index As Integer = 1 To 3
            Dim manuscript As New Manuscript With {.Title = "A preregistered replication of anchoring effects, study " & index.ToString(), .CurrentStage = PaperStage.UnderReview}
            manuscript.Metadata.Doi = "10.5555/example." & index.ToString()
            manuscripts.Add(manuscript)
        Next

        Dim result As PublicationCheckResult =
            PublicationCheckService.CheckAsync(manuscripts, "0000-0002-1825-0097", New OnlinePublicationSource()).GetAwaiter().GetResult()

        Assert.AreEqual("Work offline is on, so PaperRoute didn't go online. To use Publication check, turn off Work offline in Settings > Preferences > Online services.", result.StoppedReason)
        Assert.AreEqual(0, result.Failures.Count, "One explanation, not a failure per manuscript.")
        Assert.AreEqual(0, result.Checked)
        Assert.AreEqual(0, network.Requests.Count)
    End Sub

    ' The core and the platform library; the interface's C#, the updater's
    ' downloader among it, is SourceRuleTests' business, in
    ' PaperRoute.Desktop.Tests.
    <TestMethod>
    Public Sub EveryRequestOfTheCoreGoesThroughTheGate()
        Dim sources As List(Of String) = DeleteQuestionTests.SourceFiles()
        Assert.IsTrue(sources.Count > 50)

        For Each file As String In sources
            Dim name As String = Path.GetFileName(file)
            Dim code As String = String.Join(Environment.NewLine, IO.File.ReadAllLines(file).Where(Function(line) Not line.TrimStart().StartsWith("'"c)))
            If name <> "OnlineAccess.vb" Then
                Assert.IsFalse(code.Contains("New HttpClient(", StringComparison.Ordinal), name & " creates its own HttpClient.")
                Assert.IsFalse(code.Contains("New SocketsHttpHandler", StringComparison.Ordinal) OrElse code.Contains("New HttpClientHandler", StringComparison.Ordinal), name & " creates its own handler.")
            End If
            For Each banned As String In {"WebClient", "WebRequest.Create", "HttpWebRequest", "TcpClient", "New Socket("}
                Assert.IsFalse(code.Contains(banned, StringComparison.Ordinal), name & " uses " & banned & ".")
            Next
            Assert.IsFalse(code.Contains("GithubSource", StringComparison.Ordinal) OrElse code.Contains("HttpClientFileDownloader", StringComparison.Ordinal), name & " downloads outside the gate.")
        Next
    End Sub


    ' ---------------------------------------------------------------
    ' Settings and the key
    ' ---------------------------------------------------------------

    <TestMethod>
    Public Sub SettingsAreSavedAtomicallyWithThePreviousVersionKept()
        Dim service As New AppSettingsService(_directory)
        service.Save(New AppSettings With {.OnlineServices = New OnlineServicesSettings With {.WorkOffline = True}})
        service.Save(New AppSettings With {.OnlineServices = New OnlineServicesSettings With {.TurnedOff = New List(Of String) From {" crossref ", "crossref", "", "a-later-service"}}})

        Dim loaded As AppSettings = New AppSettingsService(_directory).Load()
        Assert.IsFalse(loaded.OnlineServices.WorkOffline)
        CollectionAssert.AreEqual({"crossref", "a-later-service"}, loaded.OnlineServices.TurnedOff, "Trimmed, once each, and a later version's ids kept.")
        Assert.IsTrue(IO.File.Exists(Path.Combine(_directory, "settings.bak")))
        StringAssert.Contains(IO.File.ReadAllText(Path.Combine(_directory, "settings.bak")), """WorkOffline"": true")
        Assert.IsFalse(IO.File.Exists(Path.Combine(_directory, "settings.json.tmp")))
    End Sub

    <TestMethod>
    Public Sub ADamagedSettingsFileMeansWorkingOfflineWithTheBackupsOtherPreferences()
        ' The backup is one save older: here, from before Work offline was
        ' turned on. Damage to the latest file must not turn it back off.
        Dim service As New AppSettingsService(_directory)
        service.Save(New AppSettings With {.RevisionWarningDays = 21})
        service.Save(New AppSettings With {.RevisionWarningDays = 21, .OnlineServices = New OnlineServicesSettings With {.WorkOffline = True}})
        IO.File.WriteAllText(Path.Combine(_directory, "settings.json"), "{ not json")

        Dim fromBackup As New AppSettingsService(_directory)
        Dim settings As AppSettings = fromBackup.Load()
        Assert.IsTrue(settings.OnlineServices.WorkOffline, "An unreadable settings file never turns online services on.")
        Assert.IsTrue(fromBackup.LoadFailed, "The damage is reported.")
        Assert.AreEqual(21, settings.RevisionWarningDays, "Other preferences come from the backup.")

        fromBackup.Save(settings)
        Assert.IsFalse(fromBackup.LoadFailed)
        Assert.AreEqual("{ not json", IO.File.ReadAllText(Path.Combine(_directory, "settings.unreadable.json")), "The damaged file is set aside, not kept as the backup.")
        StringAssert.Contains(IO.File.ReadAllText(Path.Combine(_directory, "settings.bak")), """RevisionWarningDays"": 21", "The good backup is kept.")
        Assert.IsTrue(New AppSettingsService(_directory).Load().OnlineServices.WorkOffline)

        IO.File.WriteAllText(Path.Combine(_directory, "settings.json"), "{ not json")
        IO.File.WriteAllText(Path.Combine(_directory, "settings.bak"), String.Empty)
        Dim unreadable As New AppSettingsService(_directory)
        Assert.IsTrue(unreadable.Load().OnlineServices.WorkOffline, "Neither file readable: offline, with defaults.")
        Assert.IsTrue(unreadable.LoadFailed)

        IO.File.Delete(Path.Combine(_directory, "settings.json"))
        IO.File.WriteAllText(Path.Combine(_directory, "settings.bak"), "{""RevisionWarningDays"":21}")
        Dim orphaned As New AppSettingsService(_directory)
        Assert.IsTrue(orphaned.Load().OnlineServices.WorkOffline, "A backup without its settings file is treated as damage too.")
        Assert.IsTrue(orphaned.LoadFailed)

        Dim missing As New AppSettingsService(Path.Combine(_directory, "fresh"))
        Assert.IsFalse(missing.Load().OnlineServices.WorkOffline, "A first run is online.")
        Assert.IsFalse(missing.LoadFailed)
    End Sub

    <TestMethod>
    Public Sub SettingsFromEarlierVersionsAreOnline()
        IO.File.WriteAllText(Path.Combine(_directory, "settings.json"), "{""UpdateChannel"":""Preview"",""OnlineServices"":null}")
        Dim settings As AppSettings = New AppSettingsService(_directory).Load()
        Assert.IsFalse(settings.OnlineServices.WorkOffline)
        Assert.AreEqual(0, settings.OnlineServices.TurnedOff.Count)
        Assert.AreEqual(AppUpdateChannel.Preview, settings.UpdateChannel)
    End Sub

    <TestMethod>
    Public Sub TheKeyIsEncryptedForThisAccountAndKeptOutOfTheLibrary()
        Dim folder As String = Path.Combine(_directory, "keys")
        Dim keys As New ProtectedKeyStore(folder)
        Assert.IsFalse(keys.HasKey(ProtectedKeyStore.OpenAlex))
        Assert.IsNull(keys.Load(ProtectedKeyStore.OpenAlex))

        keys.Save(ProtectedKeyStore.OpenAlex, "  openalex-test-key-123 ")
        Assert.AreEqual("openalex-test-key-123", keys.Load(ProtectedKeyStore.OpenAlex))
        Dim stored As Byte() = IO.File.ReadAllBytes(Path.Combine(folder, "openalex.key"))
        Assert.IsFalse(Encoding.UTF8.GetString(stored).Contains("openalex-test-key-123", StringComparison.Ordinal), "Encrypted on disk.")
        Assert.IsFalse(Encoding.Unicode.GetString(stored).Contains("openalex-test-key-123", StringComparison.Ordinal))

        IO.File.WriteAllBytes(Path.Combine(folder, "openalex.key"), {1, 2, 3})
        Assert.IsNull(keys.Load(ProtectedKeyStore.OpenAlex), "A key that can't be decrypted, as on another account, is no key.")

        keys.Save(ProtectedKeyStore.OpenAlex, "openalex-test-key-456")
        keys.Remove(ProtectedKeyStore.OpenAlex)
        Assert.IsFalse(keys.HasKey(ProtectedKeyStore.OpenAlex))

        For Each bad As String In {"", "short", "has a space in it", "line" & vbLf & "break-in-key", New String("x"c, 201), "ключ-не-ascii"}
            Assert.IsFalse(ProtectedKeyStore.IsPlausibleKey(bad), bad)
        Next
        Assert.ThrowsExactly(Of ArgumentException)(Sub() keys.Save(ProtectedKeyStore.OpenAlex, "has a space in it"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() keys.Save("..\escape", "openalex-test-key-789"))
        Assert.ThrowsExactly(Of ArgumentException)(Sub() keys.Save("../escape", "openalex-test-key-789"))
    End Sub

    <TestMethod>
    Public Sub TheExampleWindowKeepsTheUsersOnlineChoices()
        Dim choices As New OnlineServicesSettings With {.WorkOffline = True, .TurnedOff = New List(Of String) From {OnlineServiceCatalog.Crossref, "not an id!", OnlineServiceCatalog.OrcidImport}}
        Dim arguments As List(Of String) = ExampleLibraryService.OnlineArguments(choices)
        CollectionAssert.AreEqual({"--work-offline", "--services-off=crossref,orcid-import"}, arguments)

        Dim carried As OnlineServicesSettings = ExampleLibraryService.OnlineSettingsFrom({"--example"}.Concat(arguments).ToArray())
        Assert.IsTrue(carried.WorkOffline)
        CollectionAssert.AreEqual({OnlineServiceCatalog.Crossref, OnlineServiceCatalog.OrcidImport}, carried.TurnedOff)
        Assert.IsFalse(ExampleLibraryService.OnlineSettingsFrom({"--example"}).WorkOffline)
        Assert.AreEqual(0, ExampleLibraryService.OnlineArguments(New OnlineServicesSettings()).Count)
    End Sub

    <TestMethod>
    Public Sub TheGuideListsExactlyWhatTheAppSends()
        Dim guide As String = IO.File.ReadAllText(UserGuideService.GuideFilePath()).Replace(vbCrLf, vbLf)
        StringAssert.Contains(guide, "### What PaperRoute sends, and when" & vbLf & vbLf & OnlineServiceCatalog.ToMarkdownTable().Replace(vbCrLf, vbLf) & vbLf,
                              "The User Guide's table matches the services PaperRoute can contact.")
        For Each service As OnlineService In OnlineServiceCatalog.Services
            Assert.IsTrue((service.Hosts.Count > 0 OrElse service.ConfiguredHost) AndAlso service.Hosts.All(Function(host) host = host.ToLowerInvariant() AndAlso Not host.Contains("/"c)), service.Name)
            Assert.IsFalse(String.IsNullOrWhiteSpace(service.Contacts), service.Name)
        Next
        Assert.AreEqual(OnlineServiceCatalog.Services.Count, OnlineServiceCatalog.Services.Select(Function(item) item.Id).Distinct().Count())
    End Sub

    ' #128: the startup update check is the one request PaperRoute makes by
    ' itself. README.md and the guide both carry one pinned sentence saying
    ' so, and neither, nor ROADMAP.md, still says every request waits for
    ' the user. Both send the reader to the checkbox that turns it off in
    ' the card Preferences builds it in, Updates, not Online services.
    ' Plain Contains, so a failure doesn't print a whole file.
    <TestMethod>
    Public Sub TheReadmeAndTheGuideSayTheStartupUpdateCheckIsAutomatic()
        Const pinned As String = "The one request PaperRoute makes by itself is the update check when it starts: it reads the list of PaperRoute releases and sends nothing about you or your library."
        Const underUpdates As String = "**Check for updates when PaperRoute starts**, under **Updates**"
        Dim root As String = TestRepository.Root()
        Dim readme As String = IO.File.ReadAllText(Path.Combine(root, "README.md"))
        Dim guide As String = IO.File.ReadAllText(UserGuideService.GuideFilePath())
        Dim roadmap As String = IO.File.ReadAllText(Path.Combine(root, "ROADMAP.md"))

        Assert.IsTrue(readme.Contains(pinned, StringComparison.Ordinal), "README.md says the startup update check is automatic, in the pinned sentence.")
        Assert.IsTrue(guide.Contains(pinned, StringComparison.Ordinal), "docs/USER_GUIDE.md says the startup update check is automatic, in the pinned sentence.")
        Assert.IsTrue(readme.Contains(underUpdates, StringComparison.Ordinal), "README.md puts the startup-check checkbox in the Updates card, where Preferences builds it.")
        Assert.IsTrue(guide.Contains(underUpdates, StringComparison.Ordinal), "docs/USER_GUIDE.md puts the startup-check checkbox in the Updates card, where Preferences builds it.")
        Assert.IsFalse(readme.Contains("Every online feature is optional and starts only when you ask", StringComparison.Ordinal), "README.md no longer says every online feature waits for you.")
        Assert.IsFalse(guide.Contains("contact an online service, and only when you use them", StringComparison.Ordinal), "The guide no longer says every online service waits for you.")
        Assert.IsFalse(roadmap.Contains("the user starts it, lookups are read-only", StringComparison.Ordinal), "ROADMAP.md no longer says the user starts every online feature.")
        StringAssert.StartsWith(OnlineServiceCatalog.Find(OnlineServiceCatalog.Updates).WhenUsed, "At startup, if automatic checks are on", "The table's row, which the guide copies, says so too.")
    End Sub

    ' #152: PRIVACY.md sums up what the catalog describes. It says what the
    ' startup check sends in the words the pinned sentence uses, and its
    ' table has one row for each service, named as Online services names
    ' it, less a closing "(...)": Contacts says who. Rows are matched by
    ' their first cell, ignoring case. Each row's Sends starts with what
    ' the catalog says that service sends, less its full stop and ignoring
    ' case, so the policy can add words after it but can't be left behind
    ' when a service comes to send more. The configured-host row says it
    ' sends the same, only to that address.
    <TestMethod>
    Public Sub ThePrivacyPolicyNamesEachServiceTheAppCanContact()
        Dim privacy As String = IO.File.ReadAllText(Path.Combine(TestRepository.Root(), "PRIVACY.md")).Replace(vbCrLf, vbLf)
        Dim sectionOf As Func(Of String, String) =
            Function(heading)
                Dim start As Integer = privacy.IndexOf(vbLf & heading & vbLf, StringComparison.Ordinal)
                Assert.IsTrue(start >= 0, "PRIVACY.md has a section: " & heading)
                Dim finish As Integer = privacy.IndexOf(vbLf & "## ", start + 1, StringComparison.Ordinal)
                Return privacy.Substring(start, If(finish < 0, privacy.Length, finish) - start)
            End Function

        Dim startup As String = sectionOf("## The one request PaperRoute makes by itself")
        StringAssert.Contains(startup, "reads the list of PaperRoute releases and sends nothing about you or your library", "PRIVACY.md says what the startup check sends, as the README and the guide do.")
        StringAssert.Contains(startup, "**Work offline**", "PRIVACY.md says Work offline stops it.")

        Dim rows As List(Of String()) = sectionOf("## Online features you start").Split(ChrW(10)).
            Where(Function(line) line.StartsWith("| ", StringComparison.Ordinal) AndAlso Not line.StartsWith("| ---", StringComparison.Ordinal)).
            Skip(1).Select(Function(line) line.Split("|"c).Skip(1).Select(Function(cell) cell.Trim()).ToArray()).ToList()
        Dim named As List(Of String) = rows.Select(Function(cells) cells(0)).ToList()
        Dim rowName As Func(Of OnlineService, String) = Function(item) Text.RegularExpressions.Regex.Replace(item.Name, "\s*\([^)]*\)$", String.Empty)
        Dim catalogNames As List(Of String) = OnlineServiceCatalog.Services.Select(rowName).ToList()
        For Each service As String In catalogNames
            Assert.IsTrue(named.Any(Function(name) String.Equals(name, service, StringComparison.OrdinalIgnoreCase)), "PRIVACY.md's table has a row for " & service & ".")
        Next
        For Each name As String In named
            Assert.IsTrue(catalogNames.Any(Function(service) String.Equals(name, service, StringComparison.OrdinalIgnoreCase)), "PRIVACY.md's row " & name & " is a service the catalog lists.")
        Next

        For Each service As OnlineService In OnlineServiceCatalog.Services.Where(Function(item) Not item.ConfiguredHost)
            Dim name As String = rowName(service)
            Dim sends As String = service.Sends.TrimEnd("."c)
            Dim row As String() = rows.First(Function(cells) String.Equals(cells(0), name, StringComparison.OrdinalIgnoreCase))
            Assert.IsTrue(row(2).StartsWith(sends, StringComparison.OrdinalIgnoreCase), "PRIVACY.md's row " & name & " says what the catalog says it sends: " & sends & ".")
        Next
    End Sub


    ' ---------------------------------------------------------------
    ' Helpers
    ' ---------------------------------------------------------------

    Private Shared Function Refused(serviceId As String, address As String) As OnlineServiceBlockedException
        Try
            OnlineAccess.ClientFor(serviceId).GetAsync(address).GetAwaiter().GetResult().Dispose()
        Catch ex As OnlineServiceBlockedException
            Return ex
        End Try
        Assert.Fail("The request to " & address & " was not refused.")
        Return Nothing
    End Function

    Private Shared Function UseNetwork(Optional respond As Func(Of HttpRequestMessage, HttpResponseMessage) = Nothing) As ScriptedNetwork
        Dim network As New ScriptedNetwork With {.Respond = If(respond, Function(request) Ok("{}"))}
        OnlineAccess.InnerHandlerFactory = Function() network
        Return network
    End Function

    ' What a request on a connection the network has forgotten fails with:
    ' no answer, no status.
    Private Shared Function DeadConnection() As HttpRequestException
        Return New HttpRequestException(HttpRequestError.ConnectionError, "An existing connection was forcibly closed by the remote host.", New IOException("reset"))
    End Function

    Private Shared Function FailureOf(action As Action) As Exception
        Try
            action()
        Catch ex As Exception
            Return ex
        End Try
        Return Nothing
    End Function

    Private Shared Function Ok(body As String) As HttpResponseMessage
        Return New HttpResponseMessage(HttpStatusCode.OK) With {.Content = New StringContent(body)}
    End Function

    Private Shared Function Redirect(location As String) As HttpResponseMessage
        Dim response As New HttpResponseMessage(HttpStatusCode.Found)
        response.Headers.Location = New Uri(location)
        Return response
    End Function

    Private NotInheritable Class SentRequest
        Public Property Uri As Uri
        Public Property UserAgent As String
        Public Property Authorization As String
    End Class

    ' Stands in for the network under the gate.
    Private NotInheritable Class ScriptedNetwork
        Inherits HttpMessageHandler

        Public ReadOnly Requests As New List(Of SentRequest)()
        Public Property Respond As Func(Of HttpRequestMessage, HttpResponseMessage)

        Protected Overrides Function SendAsync(request As HttpRequestMessage, cancellationToken As CancellationToken) As Task(Of HttpResponseMessage)
            SyncLock Requests
                Requests.Add(New SentRequest With {
                    .Uri = request.RequestUri,
                    .UserAgent = request.Headers.UserAgent.ToString(),
                    .Authorization = request.Headers.Authorization?.ToString()
                })
            End SyncLock
            Dim response As HttpResponseMessage = Respond(request)
            response.RequestMessage = request
            Return Task.FromResult(response)
        End Function
    End Class

End Class
