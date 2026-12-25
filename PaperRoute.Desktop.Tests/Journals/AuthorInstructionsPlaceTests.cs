using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.Journals;

// Read Author Instructions... on the Journals page (#422, build 7,
// ASSISTBASE; JournalEditForm.vb:496-511, 860-925): there only while the AI
// assistant is on, off with its reason, open over changes not saved, and what
// it adds waiting for the journal's own Save.
[TestClass]
public sealed class AuthorInstructionsPlaceTests : KeyStoreDoubleTests
{
    private const string Beta = "Beta Journal";

    // With the assistant off, as it is until a person turns it on, nothing of
    // it shows, and no key store is read.
    [TestMethod]
    public async Task ItShowsOnlyWhileTheAssistantIsOn()
    {
        MemorySession session = Own(out _, on: false);
        OnlineAccess.KeyStoreFactory = () => throw new AssertFailedException("The key store was asked with the assistant off.");
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        harness.Select(Beta);
        Assert.IsFalse(page.IsReadInstructionsShown || page.ReadInstructionsCommand.CanExecute(null) || page.HasReadInstructionsLine, "The assistant is offered while it is off.");
        page.ReadInstructionsCommand.Execute(null);
        Assert.IsFalse(page.IsStageOpen);

        AuthorInstructionsSurfaces.TurnOn(session.Settings);
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.IsTrue(page.IsReadInstructionsShown && page.ReadInstructionsCommand.CanExecute(null), page.WhyNoReadInstructions);
        Assert.AreEqual("Paste part of the journal's instructions for authors, and the AI assistant proposes requirements. You check them before any is added.", page.ReadInstructionsHelp);

        // For a journal being added, too, as in its window; not with none open.
        page.SelectedRow = null;
        Assert.IsFalse(page.IsReadInstructionsShown);
        page.AddCommand.Execute(null);
        Assert.IsTrue(page.ReadInstructionsCommand.CanExecute(null));
        page.CancelCommand.Execute(null);
        harness.Select(Beta);

        session.Settings.OnlineServices.Assistant.Enabled = false;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.IsFalse(page.IsReadInstructionsShown);
    }

    [TestMethod]
    public async Task ItIsOffWithItsReason()
    {
        MemorySession session = Own(out _);
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        harness.Select(Beta);
        page.Editor.Requirements.AddCommand.Execute(null);
        Assert.AreEqual(("Keep or cancel the open requirement first.", true, false), (page.ReadInstructionsLine, page.IsReadInstructionsShown, page.ReadInstructionsCommand.CanExecute(null)));
        page.Editor.Requirements.Open!.CancelCommand.Execute(null);
        Assert.IsTrue(page.ReadInstructionsCommand.CanExecute(null), page.WhyNoReadInstructions);

        session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.StartsWith("Work offline is on, so PaperRoute didn't go online.", page.ReadInstructionsLine);
        Assert.EndsWith("turn off Work offline in Settings > Online services.", page.ReadInstructionsLine);
        Assert.AreEqual((page.ReadInstructionsLine, false), (page.ReadInstructionsHelp, page.ReadInstructionsCommand.CanExecute(null)));
        session.Settings.OnlineServices.WorkOffline = false;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());

        session.SetWorking(true);
        Assert.AreEqual((LibrarySaveReport.SavingText, string.Empty, false), (page.WhyNoReadInstructions, page.ReadInstructionsLine, page.ReadInstructionsCommand.CanExecute(null)));
        session.SetWorking(false);
        Assert.IsTrue(page.ReadInstructionsCommand.CanExecute(null));

        MemorySession readOnly = Own(out _);
        readOnly.IsReadOnly = true;
        var muted = new JournalsHarness(readOnly);
        muted.Select(Beta);
        Assert.AreEqual((LibraryWrites.ReadOnlyLine, string.Empty, false), (muted.Page.WhyNoReadInstructions, muted.Page.ReadInstructionsLine, muted.Page.ReadInstructionsCommand.CanExecute(null)));
    }

    // It opens over changes not saved and keeps them; what is added waits for
    // the journal's Save, whose Cancel is the undo.
    [TestMethod]
    public void WhatIsAddedWaitsForTheJournalsSave()
    {
        MemorySession session = Own(out AuthorLibraryData library);
        string before = JsonSerializer.Serialize(library);
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        harness.Select(Beta);
        page.Editor.Publisher = "Typed Society";
        page.Editor.AuthorInstructionsUrl = "https://journals.example.org/typed";

        Add(harness);
        Assert.AreEqual(("Typed Society", 4, true), (page.Editor.Publisher, page.Editor.Requirements.Rows.Count, page.Editor.IsEdited));
        Assert.AreSame(page.Editor.Requirements.Rows[0], page.FirstAdded);
        Assert.AreEqual((0, before), (session.AuthorLibrarySavesAsked, JsonSerializer.Serialize(library)), "The library changed before the journal's Save.");
        Assert.IsTrue(page.SaveJournalCommand.CanExecute(null));

        page.CancelCommand.Execute(null);
        Assert.IsEmpty(page.Editor.Requirements.Rows, "Cancel kept what was added.");
        Assert.AreEqual(before, JsonSerializer.Serialize(library));

        Add(harness);
        harness.Save();
        JournalRecord beta = library.Journals.Single(journal => journal.Name == Beta);
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        CollectionAssert.AreEqual(
            new[] { ("Main text of at most 8,000 words", 10), ("Structured abstract of at most 250 words", 20), ("Data availability statement", 30), ("Follow a reporting guideline", 40) },
            beta.ReadinessChecklistTemplate.Select(item => (item.Title, item.SortOrder)).ToArray());
        Assert.IsTrue(beta.ReadinessChecklistTemplate.All(item => item.Suggestion?.Provider == "OpenAI-compatible server"));
    }

    // The page's other parts wait while the panel is open; leaving with
    // changes not saved says to close it, and a library read again keeps both.
    [TestMethod]
    public async Task LeavingWithChangesSaysToCloseThePanelFirst()
    {
        MemorySession session = Own(out _);
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        page.AddCommand.Execute(null);
        page.Editor.Name = "New Letters";
        page.ReadInstructionsCommand.Execute(null);
        StageViewModel panel = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.WhyNoReadInstructions);
        AuthorInstructionsInput input = ((AuthorInstructionsStage)panel.Adapter).Input;
        Assert.AreEqual("Open the author instructions for New Letters", input.LinkText);
        input.Text = "Typed here.";
        Assert.IsFalse(page.SaveJournalCommand.CanExecute(null) || page.IsListEnabled || page.AreFieldsShown);

        Assert.IsFalse(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The page was left with changes not saved.");
        Assert.AreEqual(JournalsViewModel.CloseThePanelFirst, harness.Notices.Shown.Single().Text);
        Assert.IsEmpty(harness.Notices.Shown.Single().Actions, "The notice offers a Save that cannot run.");

        session.RaiseChanged();
        Assert.AreSame(panel, page.Stage.Panel, "A library read again closed a new journal's panel.");
        Assert.AreEqual(("Typed here.", "New Letters"), (input.Text, page.Editor.Name));

        panel.CloseCommand.Execute(null);
        Assert.HasCount(1, harness.Notices.Withdrawn);
        Assert.IsTrue(page.IsDetailOpen && page.IsAdding && page.Editor.Name == "New Letters" && page.FirstAdded is null);
    }

    // A model on this computer: the panel says so, and does not ask, because
    // nothing leaves the computer.
    [TestMethod]
    public void AModelOnThisComputerIsNamedAndNotAskedAbout()
    {
        MemorySession session = Own(out _);
        session.Settings.OnlineServices.Assistant.Endpoint = "http://localhost:11434/v1";
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        var assistant = new FakeAssistant();
        page.AssistantSource = () => assistant;
        harness.Select(Beta);
        var ui = new InterfaceThread();
        ui.Do(() => page.ReadInstructionsCommand.Execute(null));
        StageViewModel panel = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.WhyNoReadInstructions);
        Assert.Contains("to the server at localhost:11434 (on this computer), with PaperRoute's instructions. Nothing from your library is sent.", panel.Lead);
        ui.Do(() =>
        {
            ((AuthorInstructionsStage)panel.Adapter).Input.Text = FakeAssistant.Texts.Instructions;
            panel.RunCommand.Execute(null);
        });
        Assert.IsTrue(ui.RunUntil(() => panel.Step is StageStep.Review or StageStep.Consent, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreEqual((StageStep.Review, 1), (panel.Step, assistant.Asked.Count));
    }

    // Work offline turned on during a run stops it: nothing is added.
    [TestMethod]
    public void WorkOfflineDuringARunStopsIt()
    {
        MemorySession session = Own(out _);
        var harness = new JournalsHarness(session);
        JournalsViewModel page = harness.Page;
        var assistant = new FakeAssistant
        {
            Answer = async cancel =>
            {
                await Task.Delay(Timeout.Infinite, cancel);
                return new AssistantReply();
            },
        };
        page.AssistantSource = () => assistant;
        harness.Select(Beta);
        var ui = new InterfaceThread();
        StageViewModel panel = Start(page, ui);
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Running, StageMachineTests.Limit), panel.StatusLine);
        session.Settings.OnlineServices.WorkOffline = true;
        ui.Do(() => _ = harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Input, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreEqual("Stopped. Nothing was changed.", panel.StatusLine);
        Assert.StartsWith("Work offline is on, so PaperRoute didn't go online.", panel.BlockReason);
        Assert.AreEqual(FakeAssistant.Texts.Instructions, ((AuthorInstructionsStage)panel.Adapter).Input.Text);
    }

    private static void Add(JournalsHarness harness)
    {
        JournalsViewModel page = harness.Page;
        page.AssistantSource = () => new FakeAssistant { ProviderName = "OpenAI-compatible server", Model = "example-model" };
        var ui = new InterfaceThread();
        StageViewModel panel = Start(page, ui);
        Assert.IsTrue(ui.RunUntil(() => panel is { Step: StageStep.Review, IsInputBlocked: false }, StageMachineTests.Limit), panel.StatusLine);
        ui.Do(() => panel.ApplyCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => !page.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
    }

    // The panel opened on the page, the text pasted, and sent.
    private static StageViewModel Start(JournalsViewModel page, InterfaceThread ui)
    {
        ui.Do(() => page.ReadInstructionsCommand.Execute(null));
        StageViewModel panel = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.WhyNoReadInstructions);
        ui.Do(() =>
        {
            ((AuthorInstructionsStage)panel.Adapter).Input.Text = FakeAssistant.Texts.Instructions;
            panel.RunCommand.Execute(null);
        });
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Consent, StageMachineTests.Limit), panel.StatusLine);
        ui.Do(() => panel.SendCommand.Execute(null));
        return panel;
    }

    // The test's library of four journals, as a person's own that saves, with
    // the AI assistant on as a server that needs no key.
    private static MemorySession Own(out AuthorLibraryData library, bool on = true)
    {
        MemorySession session = JournalBooks.Library(out library).Writable();
        session.Kind = LibraryKind.Own;
        session.SavesSettings = true;
        session.SaveAnswer = SaveOutcome.Saved(null);
        if (on)
        {
            AuthorInstructionsSurfaces.TurnOn(session.Settings);
        }

        return session;
    }
}
