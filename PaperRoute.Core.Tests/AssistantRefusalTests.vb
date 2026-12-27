Imports System
Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Threading
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Models
Imports ManuscriptPipeline.Services
Imports PaperRoute.Tests.AssistantTestSupport

' What the assistant's core does when a service refuses, declines or cuts an
' answer short (#84): nothing is sent without a key, a refusal carries the
' service's own reason as one plain line, a cut answer says so, and a server
' that wants the length limit under its newer name is asked once more. The
' core's part of 1.0.x's ClaudeProblemsReadPlainlyAndChangeNothing and
' AServerThatNamesItsLimitDifferentlyIsAskedOnceMoreAndARefusalGivesItsReason;
' the words a person reads are AssistantWordsTests, in PaperRoute.Desktop.Tests.
' No test reaches the network or a model.
<TestClass>
<DoNotParallelize>
Public Class AssistantRefusalTests

    Private Const Server As String = "https://models.example.org/v1"

    Private _directory As String
    Private _keys As ProtectedKeyStore

    <TestInitialize>
    Public Sub Setup()
        OnlineAccess.ResetForTests()
        AssistantService.ProviderFactory = Nothing
        _directory = CoreTestSupport.CreateTemporaryRoot()
        _keys = New ProtectedKeyStore(Path.Combine(_directory, "keys"))
        OnlineAccess.KeyStoreFactory = Function() _keys
    End Sub

    <TestCleanup>
    Public Sub Cleanup()
        OnlineAccess.ResetForTests()
        AssistantService.ProviderFactory = Nothing
        CoreTestSupport.DeleteTemporaryRoot(_directory)
    End Sub


    <TestMethod>
    Public Sub WithoutAKeyNothingIsSentToClaude()

        Dim network As CapturingNetwork = UseNetwork(Function(sent) Answer(HttpStatusCode.OK, ClaudeAnswer("{}")), ClaudeSettings())

        Dim noKey As Exception = Failure(New ClaudeAssistantProvider("claude-opus-5-5"))

        Assert.IsInstanceOfType(Of AssistantException)(noKey)
        StringAssert.StartsWith(noKey.Message, "Add your Claude key")
        StringAssert.EndsWith(noKey.Message, "Nothing was sent.")
        Assert.AreEqual(0, network.Requests.Count, "Without a key, nothing is sent.")

    End Sub


    ' A refused request is one failure with the service's reason on it, such
    ' as billing, and is not sent again.
    <TestMethod>
    <DataRow(400, False)>
    <DataRow(401, False)>
    <DataRow(429, True)>
    <DataRow(500, False)>
    <DataRow(529, False)>
    Public Sub ClaudesRefusalCarriesItsOwnReason(status As Integer, busy As Boolean)

        _keys.Save(ProtectedKeyStore.Anthropic, "sk-ant-test-key-0001")
        Dim network As CapturingNetwork = UseNetwork(
            Function(sent) Answer(CType(status, HttpStatusCode), "{""type"":""error"",""error"":{""type"":""x"",""message"":""Your credit   balance is too low""}}"),
            ClaudeSettings())

        Dim refused As Exception = Failure(New ClaudeAssistantProvider("claude-opus-5-5"))

        If busy Then
            Assert.IsInstanceOfType(Of OnlineServiceBusyException)(refused)
        Else
            Assert.IsInstanceOfType(Of HttpRequestException)(refused)
            Assert.AreEqual(CType(status, HttpStatusCode), DirectCast(refused, HttpRequestException).StatusCode)
        End If
        Assert.AreEqual("Your credit balance is too low", AssistantErrorText.MessageOf(refused))
        Assert.AreEqual(1, network.Requests.Count, "The text is sent once.")

    End Sub


    <TestMethod>
    Public Sub ADeclinedAnswerIsNoAnswerAndACutOneSaysSo()

        _keys.Save(ProtectedKeyStore.Anthropic, "sk-ant-test-key-0001")
        Dim provider As New ClaudeAssistantProvider("claude-opus-5-5")

        UseNetwork(Function(sent) Answer(HttpStatusCode.OK, ClaudeAnswer("", "refusal")), ClaudeSettings())
        Dim declined As Exception = Failure(provider)
        Assert.IsInstanceOfType(Of AssistantException)(declined)
        Assert.AreEqual("Claude declined this request. Nothing was changed.", declined.Message)

        UseNetwork(Function(sent) Answer(HttpStatusCode.OK, ClaudeAnswer("A partial", "max_tokens")), ClaudeSettings())
        Dim cut As AssistantReply = Ask(provider)
        Assert.AreEqual("A partial", cut.Text)
        Assert.IsTrue(cut.Truncated, "An answer cut at the length limit was taken for a whole one.")

        UseNetwork(Function(sent) Answer(HttpStatusCode.OK, ClaudeAnswer("Whole")), ClaudeSettings())
        Assert.IsFalse(Ask(provider).Truncated)

    End Sub


    <TestMethod>
    Public Sub AServerThatNamesItsLimitDifferentlyIsAskedOnceMore()

        Dim network As CapturingNetwork = UseNetwork(
            Function(sent)
                If sent.Body.Contains("""max_tokens""") Then
                    Return Answer(HttpStatusCode.BadRequest, "{""error"":{""message"":""Unsupported parameter: 'max_tokens' is not supported with this model. Use 'max_completion_tokens' instead.""}}")
                End If
                Return Answer(HttpStatusCode.OK, CompatibleAnswer("Hello"))
            End Function,
            CompatibleSettings(Server))

        Assert.AreEqual("Hello", Ask(AssistantService.CurrentProvider()).Text)

        Assert.AreEqual(2, network.Requests.Count)
        StringAssert.Contains(network.Requests(1).Body, """max_completion_tokens"":4000")
        Assert.IsFalse(network.Requests(1).Body.Contains("""max_tokens"""))

    End Sub


    ' A server's reason in each shape servers use, as one plain line: no line
    ' break, control character or hidden formatting, and nothing made up when
    ' it gave none.
    <TestMethod>
    <DataRow(400, "{""error"":{""message"":""This model's maximum context length is 8192 tokens.""}}", "This model's maximum context length is 8192 tokens.")>
    <DataRow(400, "{""error"":""model requires more system memory""}", "model requires more system memory")>
    <DataRow(400, "{""message"":""first\n\nsecond\u0000third\u202e""}", "first second third")>
    <DataRow(400, "not json", "")>
    <DataRow(429, "{}", "")>
    <DataRow(429, "{""error"":{""message"":""You exceeded your current quota."",""type"":""insufficient_quota""}}", "You exceeded your current quota.")>
    Public Sub AServersReasonIsOnePlainLine(status As Integer, body As String, expected As String)

        UseNetwork(Function(sent) Answer(CType(status, HttpStatusCode), body), CompatibleSettings(Server))

        Dim refused As Exception = Failure(AssistantService.CurrentProvider())

        Assert.AreEqual(status = 429, TypeOf refused Is OnlineServiceBusyException, refused.GetType().Name)
        Assert.AreEqual(expected, AssistantErrorText.MessageOf(refused))

    End Sub


    <TestMethod>
    Public Sub ALongReasonIsCutToALine()

        Dim reason As String = AssistantErrorText.FromBody("{""error"":{""message"":""" & New String("x"c, 500) & """}}")

        Assert.AreEqual(New String("x"c, 240) & "...", reason)
        Assert.AreEqual(String.Empty, AssistantErrorText.MessageOf(Nothing))
        Assert.AreEqual(String.Empty, AssistantErrorText.MessageOf(New InvalidOperationException("No reason was attached.")))

    End Sub


    Private Shared Function Ask(provider As IAssistantProvider) As AssistantReply
        Return provider.CompleteAsync(AssistantService.BuildResponseRequest("Reviewer 1", "Clarify the sample.", ""), CancellationToken.None).GetAwaiter().GetResult()
    End Function

    ' The exception a request ended with.
    Private Shared Function Failure(provider As IAssistantProvider) As Exception
        Try
            Ask(provider)
        Catch ex As Exception
            Return ex
        End Try
        Throw New AssertFailedException("The request was answered.")
    End Function

    Private Function UseNetwork(respond As Func(Of SentRequest, HttpResponseMessage), settings As OnlineServicesSettings) As CapturingNetwork
        OnlineAccess.ResetForTests()
        OnlineAccess.KeyStoreFactory = Function() _keys
        Dim network As New CapturingNetwork With {.Respond = respond}
        OnlineAccess.InnerHandlerFactory = Function() network
        OnlineAccess.Configure(settings)
        Return network
    End Function

End Class
