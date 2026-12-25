using System.Globalization;
using System.Net;
using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Journals;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// Look Up Facts as a stage (#431, build 16, JOURNALFACTS; target map row
// 77), beside today's window (JournalFactsForm.vb): what is said and sent
// before the lookup, the lookup and each way it can end, the name search of
// a journal without an ISSN, the review beside what the record holds, and the
// save that keeps the checked facts with their source and date. The answers
// are FakeJournalFacts'; the machine is the app's, on the test's interface
// thread. A failure's words are the core's, which for a busy OpenAlex reads
// the key store: the gate has the test's own (KeyStoreDoubleTests).
[TestClass]
public sealed class LookUpFactsStageTests : KeyStoreDoubleTests
{
    private const string Service = OnlineServiceCatalog.JournalFacts;
    private const string With = " With each request goes PaperRoute's name, version, and web address, and to OpenAlex your OpenAlex key if you added one in Settings. Nothing else about you, and nothing else from your library, is sent.";

    [TestMethod]
    public void TheIntroductionNamesTheJournalAndItsIssn()
    {
        var flow = new Flow();
        Assert.AreEqual("Look Up Journal Facts", flow.Machine.Texts.Title);
        Assert.AreEqual(
            "PaperRoute will look up Open Letters in OpenAlex and DOAJ, two open indexes, and send them only its ISSN (1932-6203), and any other ISSN OpenAlex lists for it."
            + Environment.NewLine + Environment.NewLine
            + "You'll see what was found before anything is saved. Empty fields are filled; nothing you entered is replaced.",
            flow.Machine.Lead);
        Assert.AreEqual(("Look Up", "Cancel"), (flow.Machine.RunLabel, flow.Machine.CloseLabel));
        Assert.IsNull(flow.Adapter.InputPart, "A journal with an ISSN is asked for a name.");
        Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null));
    }

    // What the person reads before the start: to whom, exactly which ISSN,
    // and what goes with it. Nothing is asked before Look Up.
    [TestMethod]
    public void WhatWillBeSentIsTheIssnAndNothingIsAskedBeforeLookUp()
    {
        var flow = new Flow();
        Assert.AreEqual(
            "To OpenAlex (api.openalex.org) and DOAJ (doaj.org): this journal's ISSN (1932-6203), and any other ISSN OpenAlex lists for it." + With,
            flow.Machine.WhatIsSent);
        Assert.AreEqual("What Look Up will send", flow.Machine.WhatIsSentName);
        Assert.IsTrue(flow.Facts.Lookups.IsEmpty && flow.Facts.Searches.IsEmpty, "An index was asked before the lookup was started.");
    }

    [TestMethod]
    public void TheLookupSendsTheIssnsOffTheInterfaceThreadAndSavesNothing()
    {
        var flow = new Flow(journal => journal.Issns.Add(FakeJournalFacts.OtherIssn));
        var said = new List<string>();
        flow.Machine.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageViewModel.StatusLine))
            {
                said.Add(flow.Machine.StatusLine);
            }
        };
        flow.RunToReview();

        CollectionAssert.AreEqual(new[] { ("1932-6203,2050-084X", string.Empty) }, flow.Facts.Lookups.ToArray(), "Not the journal's ISSNs, once.");
        CollectionAssert.Contains(said, "Looking up in OpenAlex and DOAJ...");
        Assert.IsTrue(flow.Facts.Threads.All(at => at.Thread != Environment.CurrentManagedThreadId && at.Context is not InterfaceThread), "The lookup ran on the interface thread.");
        Assert.AreEqual(0, flow.Session.AuthorLibrarySavesAsked, "The lookup saved something.");
        Assert.AreEqual(flow.Before, JsonSerializer.Serialize(flow.Library), "The lookup changed the library.");
    }

    // A journal looked up by name before keeps the OpenAlex id it was found
    // under, and it goes with the ISSNs as today (JournalFactsForm.vb:337).
    [TestMethod]
    public void TheRecordsOpenAlexIdGoesWithItsIssns()
    {
        var flow = new Flow(journal => journal.OpenAlexId = "S42");
        flow.RunToReview();
        CollectionAssert.AreEqual(new[] { ("1932-6203", "S42") }, flow.Facts.Lookups.ToArray());
    }

    [TestMethod]
    public void EveryChangeIsARowBesideWhatTheRecordHolds()
    {
        var flow = new Flow();
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;

        CollectionAssert.AreEqual(
            new[] { "Publisher", "Homepage", "DOAJ listing", "Publication fee", "License", "Open access", "2-year mean citedness", "h-index (all years)", "i10-index (all years)" },
            rows.Select(row => row.Text).ToArray());
        Assert.IsTrue(rows.All(row => row.IsChecked && row.CanUse), "A fill or a new fact does not start checked.");
        Assert.AreEqual("Found: Open Press  ·  Now: empty  ·  Source: DOAJ  ·  What happens: Fill", rows[0].FactsLine);
        Assert.AreEqual("Publisher, Found: Open Press, Now: empty, Source: DOAJ, What happens: Fill", rows[0].AutomationName);
        Assert.AreEqual("Found: 2.46  ·  Now: empty  ·  Source: OpenAlex  ·  What happens: Add", rows[6].FactsLine);
        Assert.AreEqual("Checked rows fill empty fields and refresh looked-up facts. Nothing you entered is replaced.", flow.Machine.Lead);
        Assert.AreEqual("1 fact is unchanged.", flow.Machine.StatusLine, "The ISSN both indexes confirm is not counted.");
        Assert.AreEqual(
            "Data from DOAJ and OpenAlex, both public domain (CC0). Checked " + FakeJournalFacts.CheckedAt.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + ".",
            flow.Machine.SummaryLine);
        Assert.AreEqual(("Save", "Cancel"), (flow.Machine.ApplyLabel, flow.Machine.CloseLabel));
        Assert.IsTrue(flow.Machine.IsApplyShown && flow.Machine.ApplyCommand.CanExecute(null));
    }

    // A long value is shown whole, as today's tooltip did: what Save would
    // keep is seen before it is kept.
    [TestMethod]
    public void ALongValueIsShownWhole()
    {
        string name = string.Join(" ", Enumerable.Repeat("Society of Letters", 20));
        DoajJournal doaj = FakeJournalFacts.Doaj();
        doaj.Publisher = name;
        JournalFactsLookup lookup = FakeJournalFacts.Both();
        lookup.Doaj = doaj;
        var flow = new Flow();
        flow.Facts.LookupGives(lookup);
        flow.RunToReview();
        Assert.AreEqual("Found: " + name + "  ·  Now: empty  ·  Source: DOAJ  ·  What happens: Fill", flow.Machine.Review!.Rows.Single(row => row.Text == "Publisher").FactsLine);
    }

    // Today's Keep row: the person's own value is shown beside the one found,
    // its box cannot be checked, and Save leaves it.
    [TestMethod]
    public void AValueTypedByHandIsShownBesideTheNewOneAndNotReplaced()
    {
        var flow = new Flow(journal => journal.Publisher = "My Own Press");
        flow.RunToReview();
        UseRow row = flow.Machine.Review!.Rows.Single(item => item.Text == "Publisher");

        Assert.AreEqual("Found: Open Press  ·  Now: My Own Press  ·  Source: DOAJ  ·  What happens: Yours is kept", row.FactsLine);
        Assert.IsFalse(row.CanUse || row.IsChecked);
        Assert.AreEqual("Your own value is kept. To use the one found, change it in the journal's fields.", row.Note);
        row.IsChecked = true;
        Assert.IsFalse(row.IsChecked, "A kept value's box was checked.");

        flow.Save();
        Assert.IsNotNull(flow.Closed);
        Assert.AreEqual("My Own Press", flow.Saved.Publisher);
        Assert.IsFalse(flow.Saved.FieldSources.ContainsKey(JournalFactsService.PublisherField));
        Assert.AreEqual("https://journal.example.org/", flow.Saved.HomepageUrl, "The empty field beside it was not filled.");
    }

    // A value an earlier lookup filled is refreshed; one the person typed
    // over it since is theirs.
    [TestMethod]
    public void ALookedUpValueIsUpdatedButNotOnceItWasTypedOver()
    {
        var flow = new Flow(journal =>
        {
            journal.Publisher = "Old Press";
            journal.FieldSources[JournalFactsService.PublisherField] = new FieldSource { Source = "DOAJ", Value = "Old Press" };
        });
        flow.RunToReview();
        UseRow row = flow.Machine.Review!.Rows.Single(item => item.Text == "Publisher");
        Assert.AreEqual("Found: Open Press  ·  Now: Old Press  ·  Source: DOAJ  ·  What happens: Update", row.FactsLine);
        Assert.IsTrue(row.IsChecked);

        // Typed over while the review waited: planned again at Save, it is kept.
        flow.Journal.Publisher = "Typed Since";
        flow.Save();
        Assert.AreEqual("Typed Since", flow.Saved.Publisher, "A value typed after the lookup was replaced.");
    }

    // What 1.0.x records: the checked rows applied, each fact with its source
    // and the date checked, the fields' sources, and the ids of both indexes.
    [TestMethod]
    public void SaveKeepsTheCheckedFactsWithTheirSourceAndDateAsTodayRecordsThem()
    {
        var flow = new Flow(journal => journal.Facts.Add(new JournalFact { Key = JournalFactCatalog.CiteScore, Value = "4.2", Source = "Scopus (Elsevier)", Year = 2025, EnteredByYou = true }));
        string other = JsonSerializer.Serialize(flow.Library.Journals[0]);
        flow.RunToReview();
        flow.Machine.Review!.Rows.Single(row => row.Text == "License").IsChecked = false;

        // Today's own steps on a copy (JournalFactsForm.SaveChecked).
        JournalRecord expected = JournalFactsService.Clone(flow.Journal);
        JournalFactsPlan plan = JournalFactsService.Plan(expected, FakeJournalFacts.Both());
        plan.Changes.Single(change => change.Field == "License").Selected = false;
        JournalFactsService.Apply(expected, plan);

        flow.Save();
        Assert.IsNotNull(flow.Closed, flow.Machine.StatusLine);
        Assert.AreEqual(string.Empty, flow.Closed.Notice ?? string.Empty, "The save says its own line in the window.");
        Assert.AreEqual(1, flow.Session.AuthorLibrarySavesAsked);
        JournalRecord saved = flow.Saved;
        Assert.AreEqual(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(saved), "Not what 1.0.x records.");

        Assert.AreEqual("Open Press", saved.Publisher);
        FieldSource source = saved.FieldSources[JournalFactsService.PublisherField];
        Assert.AreEqual(("DOAJ", "Open Press", FakeJournalFacts.CheckedAt), (source.Source, source.Value, source.RetrievedUtc!.Value));
        JournalFact fee = saved.Facts.Single(fact => fact.Key == JournalFactCatalog.Apc);
        Assert.AreEqual(("No publication fee", "DOAJ", FakeJournalFacts.CheckedAt, FakeJournalFacts.Reviewed, false),
            (fee.Value, fee.Source, fee.CheckedUtc!.Value, fee.SourceUpdatedUtc!.Value, fee.EnteredByYou));
        JournalFact metric = saved.Facts.Single(fact => fact.Key == JournalFactCatalog.MeanCitedness);
        Assert.AreEqual(("2.46", "OpenAlex", FakeJournalFacts.CheckedAt), (metric.Value, metric.Source, metric.CheckedUtc!.Value));
        Assert.AreEqual((new string('a', 32), FakeJournalFacts.OpenAlexId), (saved.DoajId, saved.OpenAlexId));

        // What was not chosen, and what the lookup does not touch.
        Assert.IsFalse(saved.Facts.Any(fact => fact.Key == JournalFactCatalog.License), "A fact that was unchecked was kept.");
        JournalFact typed = saved.Facts.Single(fact => fact.EnteredByYou);
        Assert.AreEqual((JournalFactCatalog.CiteScore, "4.2", 2025), (typed.Key, typed.Value, typed.Year!.Value));
        Assert.AreEqual(other, JsonSerializer.Serialize(flow.Library.Journals[0]), "Another journal changed.");
    }

    // Today's Save is on whenever an index answered (JournalFactsForm.vb:
    // 395-410): with nothing left to change it marks the facts as checked
    // today, which is what takes the "checked over a year ago" mark away.
    [TestMethod]
    public void SaveWithNothingToChangeMarksTheFactsAsCheckedToday()
    {
        DateTime longAgo = FakeJournalFacts.CheckedAt.AddDays(-500);
        var flow = new Flow(journal =>
        {
            JournalFactsPlan first = JournalFactsService.Plan(journal, FakeJournalFacts.Both(longAgo));
            JournalFactsService.Apply(journal, first);
        });
        Assert.IsTrue(flow.Journal.Facts.All(fact => fact.CheckedUtc == longAgo));
        flow.RunToReview();

        Assert.IsEmpty(flow.Machine.Review!.Rows);
        Assert.AreEqual(
            "Everything found matches what's saved. Save marks the facts as checked today. 10 facts are unchanged. Data from DOAJ and OpenAlex, both public domain (CC0). Checked "
            + FakeJournalFacts.CheckedAt.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + ".",
            flow.Machine.StatusLine);
        Assert.IsTrue(flow.Machine.IsApplyShown && flow.Machine.ApplyCommand.CanExecute(null), "Save is not offered.");
        Assert.AreEqual(("Save", "Cancel"), (flow.Machine.ApplyLabel, flow.Machine.CloseLabel));
        Assert.IsFalse(flow.Machine.CanGoBack);

        flow.Save();
        Assert.IsNotNull(flow.Closed);
        Assert.IsTrue(flow.Saved.Facts.All(fact => fact.CheckedUtc == FakeJournalFacts.CheckedAt), "The facts were not marked as checked now.");
    }

    [TestMethod]
    public void SaveWithEveryRowUncheckedStillSavesAndChangesNoField()
    {
        var flow = new Flow();
        flow.RunToReview();
        foreach (UseRow row in flow.Machine.Review!.Rows)
        {
            row.IsChecked = false;
        }

        Assert.IsTrue(flow.Machine.ApplyCommand.CanExecute(null), "Today's Save does not need a checked row.");
        flow.Save();
        Assert.IsNotNull(flow.Closed);
        Assert.AreEqual((string.Empty, string.Empty, 0), (flow.Saved.Publisher, flow.Saved.HomepageUrl, flow.Saved.Facts.Count), "A fact that was not chosen was kept.");
        Assert.AreEqual(FakeJournalFacts.OpenAlexId, flow.Saved.OpenAlexId, "The index's id is recorded as today.");
    }

    // A save that does not go through leaves the library as it is on disk,
    // says so, and the review waits for another try.
    [TestMethod]
    [DataRow(true, DisplayName = "failed")]
    [DataRow(false, DisplayName = "refused")]
    public void ASaveThatDoesNotGoThroughPutsTheJournalBack(bool failed)
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Session.SaveAnswer = failed ? SaveOutcome.Failed("The disk is full.") : SaveOutcome.Refused;
        flow.Save();

        Assert.IsNull(flow.Closed, "The panel closed over a save that did not go through.");
        Assert.AreEqual(StageStep.Review, flow.Machine.Step);
        Assert.AreEqual(
            (failed ? "PaperRoute could not save your data: The disk is full." : "PaperRoute could not save your data.") + " Nothing was changed. Try again, or close this without changing anything.",
            flow.Machine.StatusLine);
        Assert.AreEqual(flow.Before, JsonSerializer.Serialize(flow.Library), "The library keeps what was not saved.");
        Assert.AreSame(flow.Journal, flow.Saved, "The record is not the one the pages hold.");

        flow.Session.SaveAnswer = SaveOutcome.Saved(null);
        flow.Save();
        Assert.IsNotNull(flow.Closed, "A second try did not save.");
        Assert.AreEqual("Open Press", flow.Saved.Publisher);
    }

    [TestMethod]
    [DataRow(true, LibraryWrites.ReadOnlyLine, DisplayName = "read-only")]
    [DataRow(false, LibrarySaveReport.SavingText, DisplayName = "busy")]
    public void AReadOnlyOrBusyLibrarySaysSoAndSavesNothing(bool readOnly, string line)
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Session.IsReadOnly = readOnly;
        flow.Session.IsWorking = !readOnly;
        flow.Save();

        Assert.AreEqual(line, flow.Machine.StatusLine);
        Assert.AreEqual((0, StageStep.Review), (flow.Session.AuthorLibrarySavesAsked, flow.Machine.Step));
        Assert.AreEqual(flow.Before, JsonSerializer.Serialize(flow.Library));
    }

    [TestMethod]
    public void CancelChangesNothing()
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Press(flow.Machine.CloseCommand);
        Assert.IsNotNull(flow.Closed);
        Assert.AreEqual((0, flow.Before), (flow.Session.AuthorLibrarySavesAsked, JsonSerializer.Serialize(flow.Library)));
    }

    [TestMethod]
    public void StopEndsTheLookupAndChangesNothing()
    {
        var flow = new Flow();
        flow.Facts.LookupWaits();
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => !flow.Facts.Lookups.IsEmpty, "The lookup did not start.");
        Assert.AreEqual(StageStep.Running, flow.Machine.Step);
        flow.Press(flow.Machine.StopCommand);

        Assert.AreEqual((StageStep.Input, "The lookup was stopped. Nothing was changed."), (flow.Machine.Step, flow.Machine.StatusLine));
        Assert.IsNull(flow.Machine.Review);
        Assert.AreEqual(flow.Before, JsonSerializer.Serialize(flow.Library));
        Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null), "The lookup cannot be started again.");
    }

    // Work offline turned on, or the service turned off, while the lookup
    // runs: the run stops, nothing is kept, and the panel says why Look Up
    // is off.
    [TestMethod]
    public void TurningWorkOfflineOnDuringALookupStopsIt()
    {
        var flow = new Flow();
        flow.Facts.LookupWaits();
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => !flow.Facts.Lookups.IsEmpty, "The lookup did not start.");
        string why = OnlineAccess.BlockedMessage(OnlineServiceCatalog.Find(Service), OnlineBlockReason.WorkOffline);
        flow.Ui.Do(() => flow.Services.Change(services => services.Blocked[Service] = why));

        Assert.AreEqual((StageStep.Input, "The lookup was stopped. Nothing was changed."), (flow.Machine.Step, flow.Machine.StatusLine));
        Assert.AreEqual(why, flow.Machine.BlockReason);
        Assert.StartsWith("Work offline is on, so PaperRoute didn't go online. To use Journal facts (DOAJ and OpenAlex), turn off Work offline in Settings", why);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
        Assert.AreEqual(flow.Before, JsonSerializer.Serialize(flow.Library));
    }

    [TestMethod]
    [DataRow(OnlineBlockReason.WorkOffline, "Work offline is on, so PaperRoute didn't go online.", DisplayName = "Work offline")]
    [DataRow(OnlineBlockReason.ServiceOff, "Journal facts (DOAJ and OpenAlex) is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.", DisplayName = "turned off")]
    public void ABlockedServiceSaysWhyAndWhatToDoAndSendsNothing(OnlineBlockReason reason, string start)
    {
        string why = OnlineAccess.BlockedMessage(OnlineServiceCatalog.Find(Service), reason);
        var flow = new Flow(blocked: why);
        Assert.StartsWith(start, flow.Machine.BlockReason);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
        flow.Press(flow.Machine.RunCommand);
        Assert.IsTrue(flow.Facts.Lookups.IsEmpty && flow.Facts.Searches.IsEmpty);
    }

    // A lookup that fails whole: today's sentence for the failure, by the
    // name today's window gives the two indexes, and that nothing was changed
    // (JournalFactsForm.vb:363-371). The panel is back at its input.
    [TestMethod]
    [DataRow("network", "PaperRoute couldn't reach the journal indexes. Check your internet connection, then try again.")]
    [DataRow("refused", "the journal indexes refused the request. If you added a key, check it in Settings > Preferences > Online services.")]
    [DataRow("slow", "the journal indexes didn't answer in time. Try again later.")]
    [DataRow("malformed", "OpenAlex sent an answer PaperRoute couldn't read. Try again later.")]
    [DataRow("server", "the journal indexes had a problem on its side (HTTP 503). Try again later.")]
    [DataRow("off", "Journal facts (DOAJ and OpenAlex) is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.")]
    public void ALookupThatFailsSaysWhyAndThatNothingWasChanged(string kind, string sentence)
    {
        var flow = new Flow();
        flow.Facts.LookupFails(Failure(kind));
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Input && flow.Machine.StatusLine.Length > 0, "The failed lookup did not come back to the input.");

        Assert.AreEqual(FakeOnlineServices.WordsPrefix + sentence + " Nothing was changed.", flow.Machine.StatusLine);
        Assert.IsTrue(flow.Services.WordThreads.All(thread => thread != Environment.CurrentManagedThreadId), "The failure was put into words on the interface thread.");
        Assert.AreEqual(flow.Before, JsonSerializer.Serialize(flow.Library));
        Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null), "The lookup cannot be tried again.");
    }

    // One index failing leaves the other's facts: the review says which was
    // not checked and why, and Save keeps what the other gave without
    // touching what the record holds from the one that failed.
    [TestMethod]
    public void OneIndexFailingLeavesTheOthersFacts()
    {
        const string noNetwork = "PaperRoute couldn't reach OpenAlex. Check your internet connection, then try again.";
        var flow = new Flow(journal => journal.Facts.Add(new JournalFact { Key = JournalFactCatalog.OpenAlexHIndex, Value = "35", Source = "OpenAlex", CheckedUtc = FakeJournalFacts.CheckedAt.AddDays(-40) }));
        flow.Facts.LookupGives(new JournalFactsLookup { CheckedUtc = FakeJournalFacts.CheckedAt, Issns = [FakeJournalFacts.Issn], Doaj = FakeJournalFacts.Doaj(), DoajChecked = true, OpenAlexError = noNetwork });
        flow.RunToReview();

        CollectionAssert.AreEqual(new[] { "Publisher", "Homepage", "DOAJ listing", "Publication fee", "License" }, flow.Machine.Review!.Rows.Select(row => row.Text).ToArray());
        Assert.AreEqual(noNetwork + " OpenAlex's facts weren't checked. 1 fact is unchanged.", flow.Machine.StatusLine);
        Assert.IsTrue(flow.Machine.ApplyCommand.CanExecute(null));

        flow.Save();
        Assert.IsNotNull(flow.Closed);
        JournalFact kept = flow.Saved.Facts.Single(fact => fact.Source == "OpenAlex");
        Assert.AreEqual(("35", FakeJournalFacts.CheckedAt.AddDays(-40)), (kept.Value, kept.CheckedUtc!.Value), "A fact of the index that failed was touched.");
        Assert.AreEqual(3, flow.Saved.Facts.Count(fact => fact.Source == "DOAJ"));
    }

    [TestMethod]
    public void BothIndexesFailingOffersNoSaveAndATryAgain()
    {
        var flow = new Flow();
        flow.Facts.LookupGives(new JournalFactsLookup
        {
            CheckedUtc = FakeJournalFacts.CheckedAt,
            Issns = [FakeJournalFacts.Issn],
            OpenAlexError = "OpenAlex didn't answer in time. Try again later.",
            DoajError = "DOAJ sent an answer PaperRoute couldn't read. Try again later.",
        });
        flow.RunToReview();

        Assert.IsEmpty(flow.Machine.Review!.Rows);
        Assert.AreEqual(
            "OpenAlex didn't answer in time. Try again later. OpenAlex's facts weren't checked. DOAJ sent an answer PaperRoute couldn't read. Try again later. DOAJ's facts weren't checked.",
            flow.Machine.StatusLine);
        Assert.IsFalse(flow.Machine.IsApplyShown || flow.Machine.ApplyCommand.CanExecute(null), "Save is offered though no index answered (JournalFactsForm.vb:410).");
        Assert.AreEqual("Close", flow.Machine.CloseLabel);
        Assert.IsTrue(flow.Machine.CanGoBack, "There is no way to try again.");
        flow.Press(flow.Machine.BackCommand);
        Assert.AreEqual(StageStep.Input, flow.Machine.Step);
    }

    [TestMethod]
    public void AJournalNoIndexHasSaysSo()
    {
        var flow = new Flow();
        flow.Facts.LookupGives(FakeJournalFacts.NoMatch());
        flow.RunToReview();

        Assert.AreEqual(
            "OpenAlex has no record for this journal's ISSN. This journal isn't listed in DOAJ. DOAJ lists fully open-access journals only, so this is expected for subscription and hybrid journals.",
            flow.Machine.StatusLine);
        UseRow row = flow.Machine.Review!.Rows.Single();
        Assert.AreEqual(("DOAJ listing", "Found: Not listed in DOAJ  ·  Now: empty  ·  Source: DOAJ  ·  What happens: Add"), (row.Text, row.FactsLine));
    }

    // == A journal without an ISSN: found by name first ==
    [TestMethod]
    public void AJournalWithoutAnIssnSaysSoAndAsksForItsName()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        Assert.AreEqual(
            "Open Letters has no ISSN yet, so first find it in OpenAlex by name. PaperRoute sends only the name you type, and then the ISSNs, or the OpenAlex id, of the journal you pick."
            + Environment.NewLine + Environment.NewLine
            + "Pick the journal from the list, then choose Look Up. You'll see what was found before anything is saved.",
            flow.Machine.Lead);
        LookUpFactsSearch search = flow.Search;
        Assert.AreSame(search, flow.Adapter.InputPart);
        Assert.AreEqual("Open Letters", search.Name, "The box does not start with the journal's name.");
        Assert.AreEqual(("Journal name", "Find", "Journals found in OpenAlex", 200),
            (LookUpFactsSearch.NameLabel, LookUpFactsSearch.FindText, LookUpFactsSearch.ListName, LookUpFactsSearch.LongestName));
        Assert.AreEqual("Choose Find to search OpenAlex.", flow.Machine.InputProblems.Single().Message);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null), "Look Up is on before a journal is picked.");
        Assert.AreEqual(
            "Find sends only the journal name you type, to OpenAlex (api.openalex.org). Look Up then sends the ISSNs, or the OpenAlex id, of the journal you pick, to OpenAlex and DOAJ (doaj.org)." + With,
            flow.Machine.WhatIsSent);
        Assert.IsTrue(flow.Facts.Searches.IsEmpty, "OpenAlex was searched before Find.");
    }

    [TestMethod]
    public void FindWithNoNameAsksForOneAndSendsNothing()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.Search.Name = "   ";
        flow.Find();
        Assert.AreEqual("Type the journal's name, then choose Find.", flow.Machine.StatusLine);
        Assert.IsTrue(flow.Facts.Searches.IsEmpty);
    }

    [TestMethod]
    public void FindSendsOnlyTheNameTypedAndListsTheJournalsFound()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.Search.Name = "  Open  Letters ";
        flow.FindToEnd();

        CollectionAssert.AreEqual(new[] { "Open  Letters" }, flow.Facts.Searches.ToArray(), "Not the name typed, once.");
        Assert.IsTrue(flow.Facts.Lookups.IsEmpty, "Find looked the journal up.");
        Assert.IsTrue(flow.Facts.Threads.All(at => at.Thread != Environment.CurrentManagedThreadId && at.Context is not InterfaceThread), "The search ran on the interface thread.");
        Assert.AreEqual("Pick the journal, then choose Look Up. Journals with the same name are told apart by publisher and ISSN.", flow.Machine.StatusLine);
        string works = 12345.ToString("N0", CultureInfo.CurrentCulture);
        CollectionAssert.AreEqual(
            new[] { "Open Letters, Open Press, ISSN 1932-6203, " + works + " works", "Open Letters, Another House" },
            flow.Search.Matches.Select(match => match.AutomationName).ToArray());
        Assert.AreEqual("Open Press  ·  ISSN 1932-6203  ·  " + works + " works", flow.Search.Matches[0].Details);
        Assert.IsNull(flow.Search.Picked, "A journal is picked for the person.");
        Assert.AreEqual("No journal is picked.", flow.Machine.InputProblems.Single().Message);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
        Assert.IsFalse(flow.Search.IsSearching);
    }

    [TestMethod]
    public void TheJournalPickedIsLookedUpByItsIssnsAndItsId()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.FindToEnd();
        flow.Ui.Do(() => flow.Search.Picked = flow.Search.Matches[0]);
        Assert.IsEmpty(flow.Machine.InputProblems);
        Assert.AreEqual(
            "Find sends only the journal name you type, to OpenAlex (api.openalex.org). Look Up sends, to OpenAlex and DOAJ (doaj.org), the ISSN of the journal you picked (1932-6203, 2050-084X), and any other ISSN OpenAlex lists for it." + With,
            flow.Machine.WhatIsSent);

        flow.RunToReview();
        CollectionAssert.AreEqual(new[] { ("1932-6203,2050-084X", FakeJournalFacts.OpenAlexId) }, flow.Facts.Lookups.ToArray());
        UseRow issns = flow.Machine.Review!.Rows.Single(row => row.Text == "ISSNs");
        Assert.AreEqual("Found: 1932-6203  ·  Now: empty  ·  Source: DOAJ  ·  What happens: Fill", issns.FactsLine);

        flow.Save();
        Assert.IsNotNull(flow.Closed);
        CollectionAssert.AreEqual(new[] { "1932-6203" }, flow.Saved.Issns.ToArray());
        Assert.AreEqual(FakeJournalFacts.OpenAlexId, flow.Saved.OpenAlexId);
    }

    [TestMethod]
    public void AJournalPickedWithoutAnIssnIsLookedUpByItsId()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.FindToEnd();
        flow.Ui.Do(() => flow.Search.Picked = flow.Search.Matches[1]);
        Assert.Contains("Look Up sends, to OpenAlex and DOAJ (doaj.org), the OpenAlex id of the journal you picked (S987) to OpenAlex, and to DOAJ any ISSN OpenAlex lists for it.", flow.Machine.WhatIsSent);
        flow.RunToReview();
        CollectionAssert.AreEqual(new[] { (string.Empty, "S987") }, flow.Facts.Lookups.ToArray());
    }

    [TestMethod]
    public void ANameOpenAlexDoesNotKnowSaysSo()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.Facts.SearchGives([]);
        flow.FindToEnd();
        Assert.AreEqual("OpenAlex found no journal by that name. Check the spelling, or add the journal's ISSN in its ISSNs box and look it up by ISSN.", flow.Machine.StatusLine);
        Assert.IsFalse(flow.Search.HasMatches);
        Assert.AreEqual("Choose Find to search OpenAlex.", flow.Machine.InputProblems.Single().Message);
    }

    // A new search drops the pick of the one before it.
    [TestMethod]
    public void ASecondSearchDropsThePick()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.FindToEnd();
        flow.Ui.Do(() => flow.Search.Picked = flow.Search.Matches[0]);
        flow.FindToEnd();
        Assert.IsNull(flow.Search.Picked);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
    }

    // Nor does a search that fails leave the journals of the one before it, to
    // be picked for another name (JournalFactsForm.vb:286-287).
    [TestMethod]
    public void ASecondSearchThatFailsLeavesNoJournalToPick()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.FindToEnd();
        flow.Ui.Do(() => flow.Search.Picked = flow.Search.Matches[0]);
        flow.Search.Name = "Another Name";
        flow.Facts.SearchFails(Failure("network"));
        flow.FindToEnd();
        Assert.IsFalse(flow.Search.HasMatches, "The journals of the first search are still listed.");
        Assert.IsNull(flow.Search.Picked);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null), "A journal of the first search would be looked up.");
    }

    [TestMethod]
    public void StopEndsTheSearch()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.Facts.SearchWaits();
        flow.Find();
        flow.WaitFor(() => !flow.Facts.Searches.IsEmpty, "The search did not start.");
        Assert.IsTrue(flow.Search.IsSearching && flow.Machine.IsSideRunning);
        flow.WaitFor(() => flow.Machine.StatusLine == "Searching OpenAlex...", "The search does not say that it runs.");
        flow.Press(flow.Machine.StopCommand);

        Assert.AreEqual("The search was stopped.", flow.Machine.StatusLine);
        flow.WaitFor(() => !flow.Search.IsSearching, "The stopped search did not end.");
        Assert.IsFalse(flow.Search.HasMatches);
        Assert.AreEqual("The lookup was stopped. Nothing was changed.", flow.Machine.Texts.Stopped, "The lookup's Stop keeps the search's words.");
    }

    [TestMethod]
    public void TurningWorkOfflineOnDuringASearchStopsIt()
    {
        var flow = new Flow(journal => journal.Issns.Clear());
        flow.Facts.SearchWaits();
        flow.Find();
        flow.WaitFor(() => !flow.Facts.Searches.IsEmpty, "The search did not start.");
        string why = OnlineAccess.BlockedMessage(OnlineServiceCatalog.Find(Service), OnlineBlockReason.WorkOffline);
        flow.Ui.Do(() => flow.Services.Change(services => services.Blocked[Service] = why));

        Assert.AreEqual(("The search was stopped.", why), (flow.Machine.StatusLine, flow.Machine.BlockReason));
        flow.WaitFor(() => !flow.Search.IsSearching, "The stopped search did not end.");

        // Blocked, Find sends nothing.
        flow.Find();
        Assert.HasCount(1, flow.Facts.Searches);
    }

    // A search that fails, in today's words by OpenAlex's name
    // (JournalFactsForm.vb:308). A busy OpenAlex names the free key only to a
    // person who has none; a stored key is never shown.
    [TestMethod]
    [DataRow("network", "PaperRoute couldn't reach OpenAlex. Check your internet connection, then try again.")]
    [DataRow("refused", "OpenAlex refused the request. If you added a key, check it in Settings > Preferences > Online services.")]
    [DataRow("slow", "OpenAlex didn't answer in time. Try again later.")]
    [DataRow("malformed", "OpenAlex sent an answer PaperRoute couldn't read. Try again later.")]
    [DataRow("busy", "OpenAlex is busy and asked PaperRoute to wait about 30 seconds. A free OpenAlex key, added in Settings > Preferences > Online services, raises the allowance.")]
    [DataRow("busy with a key", "OpenAlex is busy and asked PaperRoute to wait about 30 seconds.")]
    public void ASearchThatFailsSaysWhy(string kind, string sentence)
    {
        if (kind == "busy with a key")
        {
            Store().Save(ProtectedKeyStore.OpenAlex, MadeUpKeys.OpenAlex);
        }

        var flow = new Flow(journal => journal.Issns.Clear());
        flow.Facts.SearchFails(Failure(kind));
        flow.Find();
        flow.WaitFor(() => !flow.Search.IsSearching && flow.Machine.StatusLine.Length > 0, "The failed search did not end.");

        Assert.AreEqual(FakeOnlineServices.WordsPrefix + sentence, flow.Machine.StatusLine);
        Assert.IsTrue(flow.Services.WordThreads.All(thread => thread != Environment.CurrentManagedThreadId), "The failure was put into words on the interface thread.");
        Assert.IsFalse(flow.Machine.StatusLine.Contains(MadeUpKeys.OpenAlex, StringComparison.Ordinal) || flow.Machine.WhatIsSent.Contains(MadeUpKeys.OpenAlex, StringComparison.Ordinal), "A stored key is shown.");
        Assert.AreEqual("Choose Find to search OpenAlex.", flow.Machine.InputProblems.Single().Message);
    }

    // The journal left the library while its panel was open.
    [TestMethod]
    public void AJournalThatLeftTheLibraryIsNotLookedUpOrSaved()
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Library.Journals.Remove(flow.Journal);
        flow.Save();
        Assert.AreEqual((JournalSaveDoor.GoneText, 0), (flow.Machine.StatusLine, flow.Session.AuthorLibrarySavesAsked));

        flow.Press(flow.Machine.BackCommand);
        Assert.AreEqual("This journal is no longer in the journal library.", flow.Machine.InputProblems.Single().Message);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));
    }

    private static Exception Failure(string kind) => kind switch
    {
        "network" => new HttpRequestException("No such host is known."),
        "refused" => new HttpRequestException("Forbidden", null, HttpStatusCode.Forbidden),
        "slow" => new TaskCanceledException("The request timed out.", new TimeoutException()),
        "malformed" => new JournalFactsFormatException("OpenAlex"),
        "server" => new HttpRequestException("Unavailable", null, HttpStatusCode.ServiceUnavailable),
        "off" => new OnlineServiceBlockedException(OnlineServiceCatalog.Find(Service), OnlineBlockReason.ServiceOff),
        _ => new OnlineServiceBusyException("OpenAlex", TimeSpan.FromSeconds(30), dailyAllowanceUsed: false),
    };

    // One journal to look up ("Open Letters", with an ISSN and nothing
    // else) beside another, in a library that saves.
    private sealed class Flow
    {
        public Flow(Action<JournalRecord>? change = null, string? blocked = null)
        {
            var journal = new JournalRecord { Name = "Open Letters", Issns = [FakeJournalFacts.Issn] };
            change?.Invoke(journal);
            Library = new AuthorLibraryData();
            Library.Journals.Add(new JournalRecord { Name = "Another Journal", Publisher = "Another House", Issns = [FakeJournalFacts.OtherIssn] });
            Library.Journals.Add(journal);
            Id = journal.Id;
            Before = JsonSerializer.Serialize(Library);
            Session = new MemorySession([], Papers.Today, authorLibrary: Library) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own }.Writable();
            if (blocked is not null)
            {
                Services.Blocked[OnlineServiceCatalog.JournalFacts] = blocked;
            }

            Adapter = new LookUpFactsStage(Session, Id, new JournalSaveDoor(Session, Notices), () => Facts);
            Machine = Ui.Enter(() => new StageViewModel(Adapter, Services, new ManualTicker(), new ManualDebouncer()));
            Adapter.Attach(Machine);
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public AuthorLibraryData Library { get; }

        public Guid Id { get; }

        // The library as it was when the panel opened.
        public string Before { get; }

        public MemorySession Session { get; }

        public JournalNotices Notices { get; } = new();

        public FakeJournalFacts Facts { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public LookUpFactsStage Adapter { get; }

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        public LookUpFactsSearch Search => Adapter.Search ?? throw new AssertFailedException("The journal has no name search.");

        // The journal as the library holds it now.
        public JournalRecord Journal => Library.Journals.Single(journal => journal.Id == Id);

        public JournalRecord Saved => Journal;

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what + " " + Machine.StatusLine);

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review, "The lookup did not reach its review:");
        }

        public void Save()
        {
            Press(Machine.ApplyCommand);
            WaitFor(() => Closed is not null || (Machine.Step == StageStep.Review && !Machine.IsInputBlocked), "The save did not end:");
        }

        public void Find() => Press(Search.FindCommand);

        public void FindToEnd()
        {
            int before = Facts.Searches.Count;
            Find();
            WaitFor(() => Facts.Searches.Count > before && !Search.IsSearching && !Machine.IsSideRunning, "The search did not end:");
        }
    }
}
