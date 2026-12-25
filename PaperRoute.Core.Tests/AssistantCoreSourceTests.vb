Imports System.IO
Imports System.Linq
Imports Microsoft.VisualStudio.TestTools.UnitTesting
Imports ManuscriptPipeline.Services

' The part of the AI assistant's core tests (#84) that reads the core's
' source through the repository root. The rest is in AssistantCoreTests.
<TestClass>
Public Class AssistantCoreSourceTests

    <TestMethod>
    Public Sub TheGuideAndCatalogDescribeBothAssistantServices()
        Dim claude As OnlineService = OnlineServiceCatalog.Find(OnlineServiceCatalog.AssistantClaude)
        Dim compatible As OnlineService = OnlineServiceCatalog.Find(OnlineServiceCatalog.AssistantCompatible)
        Assert.IsTrue(claude.OffUntilTurnedOn AndAlso compatible.OffUntilTurnedOn)
        CollectionAssert.AreEqual({"api.anthropic.com"}, claude.Hosts.ToList())
        Assert.IsTrue(compatible.ConfiguredHost)
        Assert.AreEqual(0, compatible.Hosts.Count)
        StringAssert.Contains(compatible.Contacts, "http only on this computer")
        Dim source As String = File.ReadAllText(Path.Combine(TestRepository.Root(), "PaperRoute.Core", "Services", "AssistantProviders.vb"))
        StringAssert.Contains(source, ".HttpClient = http,", "The SDK always gets the gate's client.")
        StringAssert.Contains(source, "OnlineAccess.CreateClient(OnlineServiceCatalog.AssistantClaude", "...from the gate.")
        StringAssert.Contains(source, ".MaxRetries = 0", "...and never resends the text by itself.")
        ' Test Connection (#96) is listed with what it sends, and goes through the gate too.
        For Each item As OnlineService In {claude, compatible}
            StringAssert.Contains(item.Sends, "Test Connection in Preferences sends only the key, if you added one, to list the models and check the one you chose.")
            StringAssert.Contains(item.WhenUsed, "and Test Connection,")
        Next
        StringAssert.Contains(source, "OnlineAccess.CreateTrialClient(trial", "Test Connection uses the gate's client for the setup in the window.")
    End Sub

End Class
