using System.Globalization;
using System.Net;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// Update from OpenAlex as a stage (#433, build 18, CITATIONS; build 7's
// design, ST15; target map row 48), beside today's window
// (Forms\CitationsUpdateForm.vb): what it says it will send and what it
// sends, the works to check under their groups, what a save keeps and what
// it leaves out, and each way a lookup or a save can fail, in today's
// words. The answers are made up (FakeCitationSource, or CitationsHandler
// under the core's own client); the gate reads a key store of the test's
// own (KeyStoreDoubleTests); no request leaves the process.
[TestClass]
public sealed class UpdateCitationsStageTests : KeyStoreDoubleTests
{
    private const string Reach = "PaperRoute couldn't reach ORCID or OpenAlex. Check your internet connection, then try again. Nothing was changed.";

    [TestMethod]
    public void ThePanelSpeaksInTodaysWindowsWords()
    {
        var flow = new Flow();
        StageTexts texts = flow.Adapter.Texts;
        Assert.AreEqual("Update Your Citations", texts.Title);
        Assert.AreEqual("Look Up", flow.Machine.RunLabel);
        Assert.AreEqual("Unpublished titles and abstracts are never sent. You confirm which works are yours before anything is saved.", texts.Lead);
        Assert.AreEqual("Cancel", texts.CloseLabel);
        Assert.AreEqual("Works found", texts.ReviewListName);
        Assert.AreEqual("Also ask OpenAlex which other works it links to my ORCID iD (sends your iD to OpenAlex)", flow.Adapter.Input.LinkedText);
        Assert.IsFalse(flow.Adapter.Input.IncludeLinked, "The option starts checked with nothing saved.");
        Assert.AreEqual(string.Empty, flow.Adapter.Input.Note);
        Assert.AreEqual(OnlineServiceCatalog.Citations, flow.Adapter.ServiceId);
        Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null));

        // The option is remembered from the last update, which this one replaces.
        var again = new Flow(new CitationSnapshot { Orcid = CitationAnswers.Orcid, IncludeOpenAlexLinked = true, RetrievedUtc = CitationAnswers.Retrieved });
        Assert.IsTrue(again.Adapter.Input.IncludeLinked);
        Assert.AreEqual(
            "This replaces the figures from " + CitationAnswers.Retrieved.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + ".",
            again.Adapter.Input.Note);
    }

    // What the person reads before the start: to whom, the iD, how many of
    // their manuscripts' DOIs, and the iD to OpenAlex only with its box
    // checked. Nothing is asked before Look Up.
    [TestMethod]
    public void WhatWillBeSentNamesTheIdAndTheDoisAndWhoGetsThem()
    {
        var flow = new Flow();
        string with = "With each request goes PaperRoute's name, version, and web address. If you added an OpenAlex key in Settings, it goes to OpenAlex only.";
        Assert.AreEqual(
            "PaperRoute will:" + Environment.NewLine
            + "\u2022 read the works on your public ORCID record (sends your iD, 0000-0002-1825-0097, to ORCID); and" + Environment.NewLine
            + "\u2022 look up those works, and your 1 published manuscript with a DOI, in OpenAlex (sends their DOIs)." + Environment.NewLine + Environment.NewLine + with,
            flow.Machine.WhatIsSent);

        flow.Ui.Do(() => flow.Adapter.Input.IncludeLinked = true);
        Assert.AreEqual(
            "PaperRoute will:" + Environment.NewLine
            + "\u2022 read the works on your public ORCID record (sends your iD, 0000-0002-1825-0097, to ORCID);" + Environment.NewLine
            + "\u2022 look up those works, and your 1 published manuscript with a DOI, in OpenAlex (sends their DOIs); and" + Environment.NewLine
            + "\u2022 ask OpenAlex which other works it links to your iD (sends your iD to OpenAlex)." + Environment.NewLine + Environment.NewLine + with,
            flow.Machine.WhatIsSent,
            "The option is not named in what will be sent.");

        var none = new Flow(library: [Papers.Paper("A Draft")]);
        Assert.Contains("\u2022 look up those works in OpenAlex (sends their DOIs).", none.Machine.WhatIsSent);
        var two = new Flow(library: [Published("One", "10.5555/made-up.one"), Published("Two", "10.5555/made-up.two")]);
        Assert.Contains("and your 2 published manuscripts with a DOI,", two.Machine.WhatIsSent);
        Assert.IsTrue(flow.Source.Asked.IsEmpty && none.Source.Asked.IsEmpty && two.Source.Asked.IsEmpty, "Something was asked before Look Up.");
    }

    [TestMethod]
    public void TheLookupAsksOffTheInterfaceThreadWithOnlyTheIdAndThePublishedDois()
    {
        var saved = new CitationSnapshot { Orcid = CitationAnswers.Orcid, RetrievedUtc = CitationAnswers.Retrieved };
        saved.Excluded.Add("doi:10.5555/made-up.left-out");
        var flow = new Flow(saved);
        var said = new List<string>();
        flow.Machine.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageViewModel.StatusLine))
            {
                said.Add(flow.Machine.StatusLine);
            }
        };
        flow.RunToReview();

        CitationsAsked asked = flow.Source.Asked.Single();
        Assert.AreEqual(CitationAnswers.Orcid, asked.Orcid);
        CollectionAssert.AreEqual(new[] { (CitationAnswers.MineDoi, "A Made-Up Study of Mine") }, asked.Manuscripts.ToArray(), "Not the published manuscripts with a DOI, each once.");
        Assert.IsFalse(asked.IncludeLinked);
        CollectionAssert.AreEqual(new[] { "doi:10.5555/made-up.left-out" }, asked.Excluded.ToArray());
        Assert.IsTrue(asked.Thread != Environment.CurrentManagedThreadId && asked.Context is not InterfaceThread, "The lookup ran on the interface thread.");
        CollectionAssert.IsSubsetOf(flow.Source.Says, said, "The core's progress sentences were not said.");
        Assert.IsEmpty(flow.Session.CitationSavesAsked, "The lookup saved something.");
    }

    [TestMethod]
    public void TheReviewListsTheWorksUnderTodaysGroups()
    {
        var flow = new Flow();
        flow.Ui.Do(() => flow.Adapter.Input.IncludeLinked = true);
        flow.RunToReview();
        StageViewModel machine = flow.Machine;

        Assert.AreEqual("Check the works that are yours. Only checked works count toward your figures; versions of one work on your ORCID record count once.", machine.Lead);
        CollectionAssert.AreEqual(
            new[] { "Somebody Else's Made-Up Study", "A Made-Up Study of Mine", "A Made-Up Study OpenAlex Links" },
            machine.Review!.Rows.Select(row => row.Text).ToArray());
        CollectionAssert.AreEqual(
            new[] { "On your ORCID record", "Your published manuscripts in PaperRoute", "Linked to your iD by OpenAlex only (check only works that are yours)" },
            machine.Review.Rows.Select(row => row.Group).ToArray());
        CollectionAssert.AreEqual(new[] { true, true, false }, machine.Review.Rows.Select(row => row.IsChecked).ToArray(), "A work only OpenAlex links to the iD starts checked.");
        Assert.AreEqual("Year: 2021  ·  Journal: Made-Up Letters  ·  Citations: 40", machine.Review.Rows[0].FactsLine);
        Assert.AreEqual("DOI " + CitationAnswers.OtherDoi, machine.Review.Rows[0].Note);
        Assert.AreEqual("Save", machine.ApplyLabel);
        Assert.AreEqual("Checked: 2 works · 52 citations · h-index 2 · i10-index 2 · g-index 2", machine.SummaryLine);

        // The line follows the boxes.
        flow.Ui.Do(() => machine.Review.Rows[0].IsChecked = false);
        Assert.AreEqual("Checked: 1 work · 12 citations · h-index 1 · i10-index 1 · g-index 1", machine.SummaryLine);
        Assert.IsEmpty(flow.Session.CitationSavesAsked, "Checking a box saved something.");
    }

    [TestMethod]
    public void TheReviewSaysWhatWasNotFoundAndWhatWasLeftOutBefore()
    {
        var saved = new CitationSnapshot { Orcid = CitationAnswers.Orcid, RetrievedUtc = CitationAnswers.Retrieved };
        saved.Works.Add(CitationAnswers.Linked);
        var flow = new Flow(saved);
        flow.Source.Answer = asked =>
        {
            CitationLookup lookup = CitationAnswers.Lookup(
                asked.Orcid,
                includeLinked: true,
                CitationAnswers.Candidate(CitationAnswers.Other, CitationSection.OrcidRecord, selected: false, excludedBefore: true),
                CitationAnswers.Candidate(CitationAnswers.Linked, CitationSection.OpenAlexOnly, selected: false));
            lookup.NotFound.AddRange(["One", "Two", "Three", "Four"]);
            lookup.OrcidWithoutDoi = 2;
            lookup.OpenAlexLinkedTotal = 250;
            lookup.OpenAlexLinkedRead = 200;
            return lookup;
        };
        flow.RunToReview();

        Assert.AreEqual(
            "Not found in OpenAlex: 4 (One; Two; Three; \u2026). On your ORCID record without a DOI: 2. PaperRoute looks works up by DOI only. "
            + "OpenAlex links 250 works to this iD; PaperRoute read the first 200. "
            + "OpenAlex links many more works to this iD than your ORCID record lists. Some may belong to someone else, so check only works that are yours.",
            flow.Machine.StatusLine);
        UseRow other = flow.Machine.Review!.Rows[0];
        Assert.IsFalse(other.IsChecked, "A work left out last time starts checked.");
        Assert.AreEqual("You left this out last time. DOI " + CitationAnswers.OtherDoi, other.Note);
        Assert.IsTrue(flow.Machine.Review.Rows[1].IsChecked, "A work only OpenAlex links, confirmed last time, starts unchecked.");
    }

    // A work OpenAlex gives neither a title nor a DOI is named by its id, so
    // that its box has a name.
    [TestMethod]
    public void AWorkWithNoTitleAndNoDoiIsNamedByItsId()
    {
        var flow = new Flow();
        CitedWork bare = CitationAnswers.Work(string.Empty, string.Empty, 2020, string.Empty, 1, id: "W104");
        CitedWork untitled = CitationAnswers.Work(CitationAnswers.LinkedDoi, string.Empty, 2020, string.Empty, 1, id: "W105");
        flow.Source.Answer = asked => CitationAnswers.Lookup(
            asked.Orcid,
            includeLinked: true,
            CitationAnswers.Candidate(bare, CitationSection.OpenAlexOnly, selected: false),
            CitationAnswers.Candidate(untitled, CitationSection.OpenAlexOnly, selected: false));
        flow.RunToReview();
        CollectionAssert.AreEqual(new[] { "W104", CitationAnswers.LinkedDoi }, flow.Machine.Review!.Rows.Select(row => row.Text).ToArray());
        Assert.StartsWith("W104, ", flow.Machine.Review.Rows[0].AutomationName);
    }

    // The done-when: the confirmed works' figures are saved, and a work the
    // person says is not theirs is not, and stays unchecked next time.
    [TestMethod]
    public void SaveKeepsTheCheckedWorksAndLeavesOutTheRest()
    {
        var flow = new Flow();
        flow.RunToReview();
        UseRow notMine = flow.Machine.Review!.Rows.Single(row => row.Text == "Somebody Else's Made-Up Study");
        flow.Ui.Do(() => notMine.IsChecked = false);
        Assert.IsEmpty(flow.Session.CitationSavesAsked);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The save did not close the panel: " + flow.Machine.StatusLine);

        Assert.AreEqual("Your citations were updated from OpenAlex.", flow.Closed!.Notice);
        CitationSnapshot saved = flow.Session.CitationSavesAsked.Single();
        Assert.AreSame(saved, flow.Session.Citations.Snapshot);
        CollectionAssert.AreEqual(new[] { CitationAnswers.MineDoi }, saved.Works.Select(work => work.Doi).ToArray(), "Not only the checked work was saved.");
        CollectionAssert.AreEqual(new[] { "doi:" + CitationAnswers.OtherDoi }, saved.Excluded.ToArray(), "The work left out is not remembered.");
        Assert.AreEqual((CitationAnswers.Orcid, "OpenAlex", CitationAnswers.Retrieved, false), (saved.Orcid, saved.Source, saved.RetrievedUtc!.Value, saved.IncludeOpenAlexLinked));

        // Next time the work left out goes with the lookup, and its box starts clear.
        var next = new Flow(saved);
        next.RunToReview();
        CollectionAssert.AreEqual(new[] { "doi:" + CitationAnswers.OtherDoi }, next.Source.Asked.Single().Excluded.ToArray());
    }

    // Today's window saves a confirmation with no work checked; so does this.
    [TestMethod]
    public void SaveWithNoWorkCheckedSavesTheFiguresOfNoWork()
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Ui.Do(() =>
        {
            foreach (UseRow row in flow.Machine.Review!.Rows)
            {
                row.IsChecked = false;
            }
        });
        Assert.AreEqual("Checked: 0 works · 0 citations · h-index 0 · i10-index 0 · g-index 0", flow.Machine.SummaryLine);
        Assert.IsTrue(flow.Machine.ApplyCommand.CanExecute(null), "Save is off with every work unchecked.");
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);
        CitationSnapshot saved = flow.Session.CitationSavesAsked.Single();
        Assert.IsEmpty(saved.Works);
        Assert.HasCount(2, saved.Excluded);
    }

    [TestMethod]
    public void ALookupThatFoundNoWorkOffersOnlyClose()
    {
        var flow = new Flow();
        flow.Source.Answer = asked => CitationAnswers.Lookup(asked.Orcid, includeLinked: false);
        flow.RunToReview();
        Assert.AreEqual("No work was found to check, so there is nothing to save. Nothing was changed.", flow.Machine.StatusLine);
        Assert.IsFalse(flow.Machine.HasRows || flow.Machine.ApplyCommand.CanExecute(null));
        Assert.AreEqual("Close", flow.Machine.CloseLabel);
        flow.Press(flow.Machine.CloseCommand);
        Assert.IsEmpty(flow.Session.CitationSavesAsked);
    }

    [TestMethod]
    public void CancelAndBackSaveNothing()
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Press(flow.Machine.BackCommand);
        Assert.AreEqual(StageStep.Input, flow.Machine.Step);
        flow.RunToReview();
        flow.Press(flow.Machine.CloseCommand);
        Assert.IsFalse(flow.Machine.IsOpen);
        Assert.IsNull(flow.Closed?.Notice, "A panel closed with nothing saved says something was done.");
        Assert.IsEmpty(flow.Session.CitationSavesAsked, "Cancel saved something.");
        Assert.AreSame(SavedCitations.None, flow.Session.Citations);
    }

    [TestMethod]
    public void StopMidwayDiscardsTheLookup()
    {
        var flow = new Flow();
        flow.Source.Waits();
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => !flow.Source.Asked.IsEmpty, "The lookup did not start.");
        Assert.AreEqual(StageStep.Running, flow.Machine.Step);
        Assert.IsFalse(flow.Machine.CloseCommand.CanExecute(null), "The panel can be closed over a run.");
        flow.Press(flow.Machine.StopCommand);
        Assert.AreEqual(StageStep.Input, flow.Machine.Step);
        Assert.AreEqual("The update was stopped. Nothing was changed.", flow.Machine.StatusLine);
        flow.Source.Release();
        flow.Ui.RunPosted(TimeSpan.FromMilliseconds(200));
        Assert.AreEqual(StageStep.Input, flow.Machine.Step, "A stopped lookup's answer was shown.");
        Assert.IsNull(flow.Machine.Review);
        Assert.IsEmpty(flow.Session.CitationSavesAsked);
        Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null), "Another lookup cannot be started.");
    }

    // No network, a refused answer, a slow one, a malformed one, a busy
    // service and an iD ORCID does not know: each in today's sentence
    // (OnlineAccess.Describe, CitationsUpdateForm.vb:216-219), back at the
    // input, with nothing saved and another try possible.
    [TestMethod]
    public void EachFailedLookupSaysWhatIsWrongAndWhatToDo()
    {
        (Exception Failure, string Line)[] cases =
        [
            (new HttpRequestException("No such host is known."), Reach),
            (new HttpRequestException("OpenAlex answered with HTTP 403.", null, HttpStatusCode.Forbidden),
                "ORCID or OpenAlex refused the request. If you added a key, check it in Settings > Preferences > Online services. Nothing was changed."),
            (new HttpRequestException("ORCID answered with HTTP 503.", null, HttpStatusCode.ServiceUnavailable),
                "ORCID or OpenAlex had a problem on its side (HTTP 503). Try again later. Nothing was changed."),
            (new TaskCanceledException("The request was canceled.", new TimeoutException()), "ORCID or OpenAlex didn't answer in time. Try again later. Nothing was changed."),
            (new JournalFactsFormatException("OpenAlex"), "OpenAlex sent an answer PaperRoute couldn't read. Try again later. Nothing was changed."),
            (new InvalidOperationException("ORCID sent an answer PaperRoute couldn't read. Try again later."), "ORCID sent an answer PaperRoute couldn't read. Try again later. Nothing was changed."),
            (new InvalidOperationException("ORCID did not find a public record for that iD."), "ORCID did not find a public record for that iD. Nothing was changed."),
            (new OnlineServiceBusyException("OpenAlex", TimeSpan.FromSeconds(30), dailyAllowanceUsed: false),
                "OpenAlex is busy and asked PaperRoute to wait about 30 seconds. A free OpenAlex key, added in Settings > Preferences > Online services, raises the allowance. Nothing was changed."),
        ];

        foreach ((Exception failure, string line) in cases)
        {
            var flow = new Flow(real: true);
            flow.Source.Failure = failure;
            flow.Press(flow.Machine.RunCommand);
            flow.WaitFor(() => flow.Machine.Step == StageStep.Input && flow.Machine.StatusLine.Length > 0, "The failed lookup did not come back: " + failure.Message);
            Assert.AreEqual(line, flow.Machine.StatusLine);
            Assert.IsNull(flow.Machine.Review, "A failed lookup shows a review.");
            Assert.IsEmpty(flow.Session.CitationSavesAsked, "A failed lookup saved something.");
            Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null), "After a failure the lookup cannot be tried again.");
        }
    }

    // With a key in the store the busy sentence names no key, and the key's
    // text is in nothing the panel says.
    [TestMethod]
    public void ABusyServiceWithAKeyAddedNeverShowsTheKey()
    {
        Store().Save(StoredKeys.OpenAlex, MadeUpKeys.OpenAlex);
        var flow = new Flow(real: true);
        flow.Source.Failure = new OnlineServiceBusyException("OpenAlex", TimeSpan.FromSeconds(1), dailyAllowanceUsed: false);
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Input && flow.Machine.StatusLine.Length > 0, "The failed lookup did not come back.");
        Assert.AreEqual("OpenAlex is busy and asked PaperRoute to wait about 1 second. Nothing was changed.", flow.Machine.StatusLine);
        Assert.DoesNotContain(MadeUpKeys.OpenAlex, flow.Machine.StatusLine + flow.Machine.WhatIsSent + flow.Machine.Lead);
    }

    // Work offline and the service's own switch keep Look Up off with the
    // gate's sentence, and Work offline turned on during a run stops it.
    [TestMethod]
    public async Task WorkOfflineAndTheServiceTurnedOffBlockTheLookup()
    {
        var flow = new Flow(real: true);
        flow.Session.SavesSettings = true;
        flow.Source.Waits();
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => !flow.Source.Asked.IsEmpty, "The lookup did not start.");

        flow.Session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await flow.Ui.Enter(() => flow.Gate.SaveSettingsAsync()));
        flow.WaitFor(() => flow.Machine.Step == StageStep.Input, "Work offline did not stop the run.");
        Assert.AreEqual("The update was stopped. Nothing was changed.", flow.Machine.StatusLine);
        Assert.AreEqual(
            "Work offline is on, so PaperRoute didn't go online. To use Your citations (ORCID and OpenAlex), turn off Work offline in Settings > Preferences > Online services.",
            flow.Machine.BlockReason);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null), "Look Up is on while Work offline is.");
        flow.Source.Release();
        flow.Ui.RunPosted(TimeSpan.FromMilliseconds(200));
        Assert.IsNull(flow.Machine.Review, "The stopped run's answer was shown.");

        flow.Session.Settings.OnlineServices.WorkOffline = false;
        flow.Session.Settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.Citations);
        Assert.IsTrue(await flow.Ui.Enter(() => flow.Gate.SaveSettingsAsync()));
        Assert.StartsWith("Your citations (ORCID and OpenAlex) is turned off", flow.Machine.BlockReason);
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));

        flow.Session.Settings.OnlineServices.TurnedOff.Clear();
        Assert.IsTrue(await flow.Ui.Enter(() => flow.Gate.SaveSettingsAsync()));
        Assert.AreEqual(string.Empty, flow.Machine.BlockReason);
        Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null));
        Assert.HasCount(1, flow.Source.Asked, "Something was asked while the service was off.");
        Assert.IsEmpty(flow.Session.CitationSavesAsked);
    }

    // A read-only library and a library at work refuse the save with the
    // rule's own line; the review stays for another try.
    [TestMethod]
    public void AReadOnlyOrBusyLibraryRefusesTheSaveAndKeepsTheReview()
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Session.IsReadOnly = true;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.StatusLine.Length > 0, "The refused save said nothing.");
        Assert.AreEqual("This library is read-only: nothing changed here is saved.", flow.Machine.StatusLine);
        Assert.AreEqual(StageStep.Review, flow.Machine.Step);
        Assert.AreSame(SavedCitations.None, flow.Session.Citations);

        flow.Session.IsReadOnly = false;
        flow.Session.IsWorking = true;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.StatusLine == LibraryWrites.WhyNotNow(flow.Session), "The busy library did not say why: " + flow.Machine.StatusLine);
        Assert.AreSame(SavedCitations.None, flow.Session.Citations);
        Assert.IsEmpty(flow.Session.CitationSavesAsked, "The session was asked to save over the rule.");

        flow.Session.IsWorking = false;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);
        Assert.HasCount(1, flow.Session.CitationSavesAsked);
    }

    // A save that cannot write: today's box (Form1.Citations.vb:372), the
    // figures as they were, the review kept.
    [TestMethod]
    public void AFailedSaveLeavesTheFiguresAsTheyWere()
    {
        var before = new CitationSnapshot { Orcid = CitationAnswers.Orcid, RetrievedUtc = CitationAnswers.Retrieved };
        var flow = new Flow(before);
        flow.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        flow.RunToReview();
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.StatusLine.StartsWith("PaperRoute couldn't save", StringComparison.Ordinal), "The failed save said nothing: " + flow.Machine.StatusLine);
        Assert.AreEqual("PaperRoute couldn't save your citations, so the figures weren't changed. The disk is full.", flow.Machine.StatusLine);
        Assert.AreEqual(StageStep.Review, flow.Machine.Step);
        Assert.AreSame(before, flow.Session.Citations.Snapshot);
        Assert.IsNull(flow.Closed);

        flow.Session.SaveAnswer = SaveOutcome.Saved(null);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, flow.Machine.StatusLine);
        Assert.AreNotSame(before, flow.Session.Citations.Snapshot);
    }

    // The core's own source under its guarded client: exactly what leaves,
    // and to whom. The iD goes to ORCID alone, the DOIs to OpenAlex, no
    // title and no unpublished manuscript anywhere, and a stored key only
    // to OpenAlex, never into the panel.
    [TestMethod]
    public void TheRealSourceSendsExactlyWhatThePanelSays()
    {
        Store().Save(StoredKeys.OpenAlex, MadeUpKeys.OpenAlex);
        var handler = new CitationsHandler();
        OnlineAccess.InnerHandlerFactory = () => handler;
        var flow = new Flow(real: true, ownSource: true);
        Assert.IsTrue(handler.Requests.IsEmpty, "A request was made before Look Up.");
        flow.RunToReview();

        (string Address, string Method, string Headers)[] sent = [.. handler.Requests];
        Assert.HasCount(2, sent);
        Assert.AreEqual(("GET", "https://pub.orcid.org/v3.0/0000-0002-1825-0097/works"), (sent[0].Method, sent[0].Address));
        Assert.AreEqual(
            new Uri(CitationsService.BatchUrl([CitationAnswers.OtherDoi, CitationAnswers.MineDoi])).AbsoluteUri,
            sent[1].Address,
            "Not the works' DOIs, and nothing else, to OpenAlex.");
        Assert.DoesNotContain(CitationAnswers.Orcid, sent[1].Address, "The iD went to OpenAlex without its box checked.");
        string[] toOrcid = sent[0].Headers.Split('|');
        string[] toOpenAlex = sent[1].Headers.Split('|');
        Assert.IsTrue(toOrcid.All(header => header.StartsWith("Accept: ", StringComparison.Ordinal) || header.StartsWith("User-Agent: ", StringComparison.Ordinal)), "More than the program's name went to ORCID: " + string.Join(", ", toOrcid.Select(header => header.Split(':')[0])));
        Assert.MatchesRegex(@"^User-Agent: PaperRoute-Tracker/\S+ \(\+https://github\.com/[^/ ]+/PaperRoute-Tracker\)$", toOrcid.Single(header => header.StartsWith("User-Agent: ", StringComparison.Ordinal)));
        Assert.DoesNotContain(MadeUpKeys.OpenAlex, sent[0].Headers + sent[0].Address + sent[1].Address, "The key went to ORCID, or into an address.");
        Assert.IsTrue(
            toOpenAlex.All(header => header.StartsWith("Accept: ", StringComparison.Ordinal) || header.StartsWith("User-Agent: ", StringComparison.Ordinal) || header == "Authorization: Bearer " + MadeUpKeys.OpenAlex),
            "More than the program's name and the key went to OpenAlex: " + string.Join(", ", toOpenAlex.Select(header => header.Split(':')[0])));
        Assert.Contains("Authorization: Bearer " + MadeUpKeys.OpenAlex, toOpenAlex, "The stored key did not go to OpenAlex.");
        foreach ((string address, _, _) in sent)
        {
            string plain = Uri.UnescapeDataString(address);
            Assert.IsFalse(plain.Contains("Made-Up Study", StringComparison.OrdinalIgnoreCase) || plain.Contains("unpublished", StringComparison.OrdinalIgnoreCase), "A title or an unpublished manuscript was sent: " + plain);
        }

        string shown = flow.Machine.StatusLine + flow.Machine.WhatIsSent + string.Join(" ", flow.Machine.Review!.Rows.Select(row => row.Text + row.Note + row.FactsLine));
        Assert.DoesNotContain(MadeUpKeys.OpenAlex, shown, "The key is shown.");
        CollectionAssert.AreEqual(new[] { "Somebody Else's Made-Up Study" }, flow.Machine.Review.Rows.Select(row => row.Text).ToArray());
        Assert.AreEqual("Not found in OpenAlex: 1 (A Made-Up Study of Mine).", flow.Machine.StatusLine);

        // With the box checked the iD goes to OpenAlex too, as the panel says.
        flow.Press(flow.Machine.BackCommand);
        flow.Ui.Do(() => flow.Adapter.Input.IncludeLinked = true);
        flow.RunToReview();
        Assert.HasCount(5, handler.Requests);
        Assert.Contains("filter=authorships.author.orcid:0000-0002-1825-0097", handler.Requests.Last().Address);
        Assert.IsEmpty(flow.Session.CitationSavesAsked);
    }

    // Answers the core cannot read, an iD ORCID does not know and a refusal,
    // from the wire up, in today's sentences.
    [TestMethod]
    public void MalformedAndRefusedAnswersFromTheWireAreSaidInTodaysWords()
    {
        (Action<CitationsHandler> Break, string Line)[] cases =
        [
            (handler => handler.OpenAlex = _ => CitationsHandler.Json("<html>not json</html>"), "OpenAlex sent an answer PaperRoute couldn't read. Try again later. Nothing was changed."),
            (handler => handler.Orcid = _ => CitationsHandler.Json("{\"works\":7}"), "ORCID sent an answer PaperRoute couldn't read. Try again later. Nothing was changed."),
            (handler => handler.Orcid = _ => CitationsHandler.Json("{}", HttpStatusCode.NotFound), "ORCID did not find a public record for that iD. Nothing was changed."),
            (handler => handler.OpenAlex = _ => CitationsHandler.Json("{}", HttpStatusCode.Forbidden),
                "ORCID or OpenAlex refused the request. If you added a key, check it in Settings > Preferences > Online services. Nothing was changed."),
            (handler => handler.OpenAlex = _ => CitationsHandler.Json("{\"retryAfter\": 12}", HttpStatusCode.TooManyRequests),
                "OpenAlex is busy and asked PaperRoute to wait about 12 seconds. A free OpenAlex key, added in Settings > Preferences > Online services, raises the allowance. Nothing was changed."),
            (handler => handler.Orcid = _ => throw new HttpRequestException("No such host is known."), Reach),
        ];

        // One handler for the gate's one client; each case breaks one answer.
        var handler = new CitationsHandler();
        Func<HttpRequestMessage, HttpResponseMessage> orcid = handler.Orcid;
        Func<HttpRequestMessage, HttpResponseMessage> openAlex = handler.OpenAlex;
        OnlineAccess.InnerHandlerFactory = () => handler;
        foreach ((Action<CitationsHandler> breakIt, string line) in cases)
        {
            handler.Orcid = orcid;
            handler.OpenAlex = openAlex;
            breakIt(handler);
            var flow = new Flow(real: true, ownSource: true);
            flow.Press(flow.Machine.RunCommand);
            flow.WaitFor(() => flow.Machine.Step == StageStep.Input && flow.Machine.StatusLine.Length > 0, "The failed lookup did not come back: " + line);
            Assert.AreEqual(line, flow.Machine.StatusLine);
            Assert.IsEmpty(flow.Session.CitationSavesAsked);
        }
    }

    private static Manuscript Published(string title, string doi)
    {
        Manuscript manuscript = Papers.Paper(title, PaperStage.Published, ManuscriptLocation.Published);
        manuscript.Metadata.Doi = doi;
        return manuscript;
    }

    private sealed class Flow
    {
        // real: the app's own words for a failure and its own gate, over the
        // session's settings. ownSource: the core's source, over the test's
        // handler.
        public Flow(CitationSnapshot? saved = null, IEnumerable<Manuscript>? library = null, bool real = false, bool ownSource = false)
        {
            Session = new MemorySession(library ?? Library(), Papers.Today) { Kind = LibraryKind.Own, SaveAnswer = SaveOutcome.Saved(null) }.Writable();
            if (saved is not null)
            {
                Session.Citations = new SavedCitations(saved, Unreadable: false);
            }

            Gate = new OnlineGate(Session);
            Adapter = new UpdateCitationsStage(Session, new CitationsDoor(Session), CitationAnswers.Orcid, ownSource ? null : () => Source);
            IOnlineServices services = real ? new CoreOnlineServices(Gate) : new FakeOnlineServices();
            Machine = Ui.Enter(() => new StageViewModel(Adapter, services, new ManualTicker(), new ManualDebouncer()));
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public MemorySession Session { get; }

        public OnlineGate Gate { get; }

        public FakeCitationSource Source { get; } = new();

        public UpdateCitationsStage Adapter { get; }

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review, "The lookup did not reach its review: " + Machine.StatusLine);
        }

        // One published manuscript with a DOI (written as a link, in capitals),
        // one published without, and one with a DOI that is not published.
        private static List<Manuscript> Library()
        {
            Manuscript unpublished = Papers.Paper("An Unpublished Study");
            unpublished.Metadata.Doi = "10.5555/made-up.unpublished";
            return
            [
                Published("A Made-Up Study of Mine", "https://doi.org/10.5555/MADE-UP.mine"),
                Papers.Paper("A Published Study With No DOI", PaperStage.Published, ManuscriptLocation.Published),
                unpublished,
            ];
        }
    }
}
