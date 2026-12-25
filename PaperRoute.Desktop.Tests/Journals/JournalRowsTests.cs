using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// The journal's Readiness Checklist and Facts and Metrics on the Journals
// page (#431, JOURNALROWS) over a library held in memory: the rows as today's
// tabs read them, each command of a requirement and of a metric with today's
// checks and words, what the journal's Save writes, Cancel, a save that did
// not go through, and a library that cannot be written now. Today's texts are
// asserted word for word (JournalEditForm.vb, JournalChecklistItemEditForm.vb,
// JournalMetricForm.vb, JournalFactsCard.vb).
[TestClass]
public sealed class JournalRowsTests : StorageCheckedTests
{
    // The checklist as today's tab lists it: by its order, the line's
    // importance, category ("General" when none) and title, "AI suggestion"
    // for one that began as one; the details shortened to 300 characters,
    // "No additional instructions." when none; the count.
    [TestMethod]
    public void TheChecklistReadsInTodaysOrderAndWords()
    {
        using var clock = new FixedClock(JournalRowBooks.Instant);
        var harness = new JournalsHarness(JournalRowBooks.Library(out _));
        harness.Select("Delta Letters");
        RequirementsEditor checklist = harness.Page.Editor.Requirements;

        CollectionAssert.AreEqual(
            new[]
            {
                "Required  •  General  —  Cover letter",
                "Optional  •  Files  —  Anonymous manuscript  •  AI suggestion",
                "Required  •  Compliance  —  Data availability statement",
            },
            checklist.Rows.Select(row => row.Line).ToArray());
        Assert.AreEqual("No additional instructions.", checklist.Rows[0].Detail);
        Assert.AreEqual(301, checklist.Rows[1].Detail.Length, "300 characters and the ellipsis.");
        StringAssert.StartsWith(checklist.Rows[1].Detail, "Anonymise every file. Anonymise");
        StringAssert.EndsWith(checklist.Rows[1].Detail, "…");
        StringAssert.StartsWith(checklist.Rows[1].Origin, "Began as an AI suggestion from the journal's author instructions (Claude, ");
        Assert.IsFalse(checklist.Rows[0].HasOrigin);
        Assert.AreEqual("3 reusable requirements.", checklist.CountLine);
        Assert.AreEqual("Edit Cover letter", checklist.Rows[0].EditName);
        Assert.AreEqual("Move Cover letter down", checklist.Rows[0].MoveDownName);
        Assert.IsFalse(checklist.Rows[0].MoveUpCommand.CanExecute(null), "The first row does not move up.");
        Assert.IsFalse(checklist.Rows[2].MoveDownCommand.CanExecute(null), "The last row does not move down.");
        Assert.IsFalse(harness.Page.Editor.IsEdited);
    }

    // Add Requirement, Edit, Remove, Move up and Move down, then the
    // journal's Save: the title check in today's words; a new requirement is
    // Required at first; texts trimmed; Remove asks today's question, No the
    // default, and only Yes removes; the template written in the rows' order,
    // numbered 10, 20, 30, ids and where each came from kept.
    [TestMethod]
    public void RequirementsAreAddedEditedRemovedAndMovedThenSaved()
    {
        MemorySession session = JournalRowBooks.Library(out JournalRecord delta);
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);
        harness.Select("Delta Letters");
        RequirementsEditor checklist = harness.Page.Editor.Requirements;
        Guid coverId = checklist.Rows[0].Item!.Id;

        checklist.AddCommand.Execute(null);
        RequirementRow added = checklist.Rows[^1];
        Assert.IsTrue(added.IsEditing);
        Assert.IsTrue(added.IsRequired, "A new requirement is Required.");
        Assert.IsFalse(checklist.AddCommand.CanExecute(null), "One row is open at a time.");
        Assert.IsFalse(checklist.Rows[0].EditCommand.CanExecute(null));
        Assert.IsTrue(harness.Page.Editor.IsEdited, "An open row is an edit.");
        added.KeepCommand.Execute(null);
        Assert.AreEqual(RequirementsEditor.TitleRequired, added.Problem);
        Assert.AreEqual("Enter a short requirement title, such as Anonymous manuscript or Cover letter.", added.Problem);
        Assert.IsTrue(added.IsEditing, "A missing title keeps the row open.");
        added.Title = "  Ethics statement ";
        added.Category = " Editorial ";
        added.Description = " Name the board. ";
        added.IsRequired = false;
        added.KeepCommand.Execute(null);
        Assert.IsFalse(added.IsEditing);
        Assert.AreEqual("Optional  •  Editorial  —  Ethics statement", added.Line);
        Assert.AreEqual("Name the board.", added.Detail);
        Assert.AreEqual("4 reusable requirements.", checklist.CountLine);

        checklist.Rows[0].EditCommand.Execute(null);
        checklist.Rows[0].Title = "Cover letter to the editor";
        checklist.Rows[0].KeepCommand.Execute(null);
        checklist.Rows[0].MoveDownCommand.Execute(null);
        Assert.AreEqual("Cover letter to the editor", checklist.Rows[1].Item!.Title);
        checklist.Rows[3].MoveUpCommand.Execute(null);
        checklist.Rows[2].MoveUpCommand.Execute(null);

        RequirementRow data = checklist.Rows.Single(row => row.Item!.Title == "Data availability statement");
        data.RemoveCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        WindowQuestion asked = harness.Notices.Asked.Single();
        Assert.AreEqual("Remove Readiness Requirement", asked.Caption);
        Assert.AreEqual("Remove 'Data availability statement' from this reusable journal template?" + Environment.NewLine + Environment.NewLine + "Existing manuscript readiness profiles keep their saved snapshot of this requirement.", asked.Text);
        Assert.AreEqual(1, asked.DefaultChoice, "No is the default.");
        Assert.HasCount(4, checklist.Rows, "No removes nothing.");
        harness.Notices.Answer = 0;
        data.RemoveCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.HasCount(3, checklist.Rows);
        Assert.HasCount(3, delta.ReadinessChecklistTemplate, "Nothing is written before Save.");

        harness.Save();

        JournalRecord saved = session.AuthorLibrary!.Journals.Single(journal => journal.Id == delta.Id);
        CollectionAssert.AreEqual(new[] { "Anonymous manuscript", "Ethics statement", "Cover letter to the editor" }, saved.ReadinessChecklistTemplate.Select(item => item.Title).ToArray());
        CollectionAssert.AreEqual(new[] { 10, 20, 30 }, saved.ReadinessChecklistTemplate.Select(item => item.SortOrder).ToArray());
        Assert.AreEqual(coverId, saved.ReadinessChecklistTemplate[2].Id, "An edited requirement keeps its id.");
        Assert.IsNotNull(saved.ReadinessChecklistTemplate[0].Suggestion, "Where a requirement came from is kept.");
        JournalChecklistTemplateItem ethics = saved.ReadinessChecklistTemplate[1];
        Assert.AreEqual("Editorial", ethics.Category);
        Assert.AreEqual("Name the board.", ethics.Description);
        Assert.IsFalse(ethics.IsRequired);
        Assert.AreNotEqual(Guid.Empty, ethics.Id);
        Assert.IsFalse(harness.Page.Editor.IsEdited, "The panel shows the saved journal.");
        Assert.HasCount(3, harness.Page.Editor.Requirements.Rows);
    }

    // Cancel drops what was typed: a new row goes, an edited one shows what
    // it held; the journal's Cancel drops every row's change.
    [TestMethod]
    public void CancelDropsWhatWasTypedInARow()
    {
        var harness = new JournalsHarness(JournalRowBooks.Library(out _));
        harness.Select("Delta Letters");
        RequirementsEditor checklist = harness.Page.Editor.Requirements;

        checklist.AddCommand.Execute(null);
        checklist.Rows[^1].Title = "Never kept";
        checklist.Rows[^1].CancelCommand.Execute(null);
        Assert.HasCount(3, checklist.Rows);
        Assert.IsFalse(harness.Page.Editor.IsEdited);

        checklist.Rows[0].EditCommand.Execute(null);
        checklist.Rows[0].Title = "Changed";
        checklist.Rows[0].CancelCommand.Execute(null);
        Assert.AreEqual("Required  •  General  —  Cover letter", checklist.Rows[0].Line);
        Assert.IsFalse(harness.Page.Editor.IsEdited);

        checklist.Rows[0].MoveDownCommand.Execute(null);
        harness.Page.Editor.Metrics.OpenRows[0].RemoveCommand.Execute(null);
        Assert.IsTrue(harness.Page.Editor.IsEdited);
        harness.Page.CancelCommand.Execute(null);
        Assert.AreEqual("Cover letter", checklist.Rows[0].Item!.Title);
        Assert.HasCount(2, harness.Page.Editor.Metrics.OpenRows);
        Assert.IsFalse(harness.Page.Editor.IsEdited);
    }

    // The journal's Save keeps an open row first, as Enter would; a row that
    // cannot be kept stops Save there, writing nothing, and names its field.
    [TestMethod]
    public void SaveKeepsAnOpenRowFirstOrStopsThere()
    {
        MemorySession session = JournalRowBooks.Library(out JournalRecord delta);
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);
        List<string> problems = [];
        harness.Page.ProblemShown += (_, field) => problems.Add(field);
        harness.Select("Delta Letters");

        harness.Page.Editor.Requirements.AddCommand.Execute(null);
        harness.Save();
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
        CollectionAssert.AreEqual(new[] { RequirementsEditor.ProblemField }, problems);
        Assert.AreEqual(RequirementsEditor.TitleRequired, harness.Page.Editor.Requirements.Open!.Problem);

        harness.Page.Editor.Requirements.Open!.Title = "Ethics statement";
        harness.Page.Editor.Metrics.AddCommand.Execute(null);
        MetricRow metric = harness.Page.Editor.Metrics.OpenRow!;
        metric.Source = string.Empty;
        harness.Save();
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked);
        Assert.AreEqual(MetricsEditor.ProblemField, problems[^1]);
        Assert.AreEqual(MetricsEditor.MetricIncomplete, metric.Problem);
        Assert.AreEqual(MetricsEditor.ValueLabel, metric.ProblemIn, "The first box that is missing.");
        Assert.IsNull(harness.Page.Editor.Requirements.Open, "The requirement was kept on the way.");

        metric.Value = "4.0";
        metric.Source = "Clarivate";
        harness.Save();
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        JournalRecord saved = session.AuthorLibrary!.Journals.Single(journal => journal.Id == delta.Id);
        Assert.AreEqual("Ethics statement", saved.ReadinessChecklistTemplate[^1].Title);
        Assert.IsTrue(saved.Facts.Any(fact => fact.Key == JournalFactCatalog.Jif && fact.Value == "4.0" && fact.EnteredByYou));
    }

    // The facts as today's tab lists them: looked up first, by the catalog's
    // order; then the person's, latest year first; the value, the source,
    // the year or the date checked; the catalog's definition as tooltip and
    // screen-reader description; Edit only for a metric the person entered.
    [TestMethod]
    public void FactsReadInTodaysGroupsWithSourceAndYearOrDate()
    {
        JournalRowBooks.InUsEnglish(() =>
        {
            var harness = new JournalsHarness(JournalRowBooks.Library(out _));
            harness.Select("Delta Letters");
            MetricsEditor facts = harness.Page.Editor.Metrics;

            CollectionAssert.AreEqual(new[] { "Peer review", "h-index (all years)" }, facts.OpenRows.Select(row => row.Label).ToArray());
            Assert.IsTrue(facts.HasFacts, "The columns' names show over the rows.");
            CollectionAssert.AreEqual(
                new[] { "Fact", "Value", "Source", "Year or checked" },
                new[] { MetricsEditor.FactColumn, MetricsEditor.ValueColumn, MetricsEditor.SourceColumn, MetricsEditor.YearColumn });
            CollectionAssert.AreEqual(new[] { "CiteScore", "CiteScore" }, facts.YourRows.Select(row => row.Label).ToArray());
            CollectionAssert.AreEqual(new[] { "2025", "2024" }, facts.YourRows.Select(row => row.YearOrChecked).ToArray());
            MetricRow hIndex = facts.OpenRows[1];
            Assert.AreEqual("120", hIndex.ShownValue);
            Assert.AreEqual("OpenAlex", hIndex.ShownSource);
            Assert.AreEqual(JournalRowBooks.Instant.UtcDateTime.AddDays(-12).ToLocalTime().ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture), hIndex.YearOrChecked);
            Assert.AreEqual("The largest number h such that h of the journal's works in OpenAlex have been cited at least h times each.", hIndex.Definition);
            Assert.IsFalse(facts.OpenRows[0].HasDefinition, "A publishing fact has no definition.");
            Assert.AreEqual("CiteScore, 3.1, Scopus (Elsevier), 2025", facts.YourRows[0].AutomationName);
            Assert.IsFalse(hIndex.EditCommand.CanExecute(null), "A looked-up fact is not edited.");
            Assert.IsTrue(hIndex.RemoveCommand.CanExecute(null), "Any fact can be removed.");
            Assert.IsTrue(facts.YourRows[0].EditCommand.CanExecute(null));
            Assert.AreEqual("Facts from DOAJ and OpenAlex, public domain (CC0), checked " + JournalRowBooks.Instant.UtcDateTime.AddDays(-12).ToLocalTime().ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture) + ".", facts.SourcesLine);
        });
    }

    // A fact and a metric with a web address open it, as on the facts card;
    // one without, or with an address that may not be opened, is text only.
    [TestMethod]
    public void AFactWithAnAddressOpensItsPage()
    {
        var harness = new JournalsHarness(JournalRowBooks.Library(out JournalRecord delta));
        delta.Facts.Single(fact => fact.Key == JournalFactCatalog.Review).Url = "https://delta.example/review";
        delta.Facts.Single(fact => fact.Year == 2025).Url = " https://scores.example/delta ";
        delta.Facts.Single(fact => fact.Year == 2024).Url = "file:///c:/scores.html";
        harness.Select("Delta Letters");
        MetricsEditor facts = harness.Page.Editor.Metrics;

        CollectionAssert.AreEqual(new[] { true, false }, facts.OpenRows.Select(row => row.HasLink).ToArray());
        CollectionAssert.AreEqual(new[] { true, false }, facts.YourRows.Select(row => row.HasLink).ToArray());
        Assert.AreEqual("Open CiteScore, 3.1, Scopus (Elsevier), 2025", facts.YourRows[0].LinkName);
        facts.OpenRows[0].OpenLinkCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        facts.YourRows[0].OpenLinkCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        facts.YourRows[1].OpenLinkCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        CollectionAssert.AreEqual(new[] { new Uri("https://delta.example/review"), new Uri("https://scores.example/delta") }, harness.Launcher.Opened);
        Assert.IsFalse(facts.HasMessage);

        harness.Launcher.Answer = false;
        facts.YourRows[0].OpenLinkCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(JournalsViewModel.CouldNotOpenLink, facts.Message);
        Assert.IsFalse(harness.Page.Editor.IsEdited, "Opening a page changes nothing.");
    }

    // Facts checked over a year ago, by the core's clock, are marked as
    // possibly out of date (FreshDays, 365); a year or less is not.
    [TestMethod]
    [DataRow(366, true, DisplayName = "366 days")]
    [DataRow(365, false, DisplayName = "365 days")]
    [DataRow(12, false, DisplayName = "12 days")]
    public void FactsCheckedOverAYearAgoAreMarked(int daysAgo, bool stale)
    {
        using var clock = new FixedClock(JournalRowBooks.Instant);
        var harness = new JournalsHarness(JournalRowBooks.Library(out _, daysAgo));
        harness.Select("Delta Letters");

        Assert.AreEqual(stale, harness.Page.Editor.Metrics.IsStale);
        Assert.AreEqual("Checked over a year ago; it may be out of date. Refresh Facts... checks again.", MetricsEditor.StaleLine);
    }

    // Add Metric, with today's metric window's rules: the first metric, last
    // year, its usual source; the source follows the metric until the
    // person types their own; Keep off until a value and a source (and a
    // name for another metric); the link checked in today's words; the
    // metric kept as entered, stamped by the core's clock.
    [TestMethod]
    public void AMetricIsEnteredWithTodaysRules()
    {
        using var clock = new FixedClock(JournalRowBooks.Instant);
        var harness = new JournalsHarness(JournalRowBooks.Library(out _));
        harness.Select("Delta Letters");
        MetricsEditor facts = harness.Page.Editor.Metrics;

        facts.AddCommand.Execute(null);
        MetricRow row = facts.OpenRow!;
        Assert.AreEqual(JournalFactCatalog.Jif, row.Choice!.Key);
        Assert.AreEqual("Clarivate Journal Citation Reports", row.Source);
        Assert.AreEqual(clock.Local.Year - 1, (int)row.Year!.Value);
        Assert.AreEqual(1900m, row.YearMinimum);
        Assert.AreEqual(clock.Local.Year + 1, (int)row.YearMaximum);
        Assert.IsTrue(row.HasWhere);
        Assert.IsFalse(row.KeepCommand.CanExecute(null), "Keep waits for a value.");

        row.Choice = MetricsEditor.Choices.Single(choice => choice.Key == JournalFactCatalog.CiteScore);
        Assert.AreEqual("Scopus (Elsevier)", row.Source, "The source follows the metric.");
        row.Source = "My library's copy";
        row.Choice = MetricsEditor.Choices.Single(choice => choice.Key == JournalFactCatalog.Sjr);
        Assert.AreEqual("My library's copy", row.Source, "A source the person typed stays.");
        row.Choice = MetricsEditor.Choices.Single(choice => choice.Key == JournalFactCatalog.Other);
        Assert.IsTrue(row.IsOther);
        Assert.IsFalse(row.HasWhere);
        row.Value = "18%";
        Assert.IsFalse(row.KeepCommand.CanExecute(null), "Another metric needs its name.");
        row.Name = " Desk rejection rate ";
        Assert.IsTrue(row.KeepCommand.CanExecute(null));

        row.Url = "ftp://example.org";
        row.KeepCommand.Execute(null);
        Assert.AreEqual("Where you found it must be a valid http:// or https:// address.", row.Problem);
        Assert.AreEqual(MetricsEditor.UrlLabel, row.ProblemIn);
        Assert.IsTrue(row.IsEditing);

        row.Url = " https://example.org/rates ";
        row.Year = 2024;
        row.KeepCommand.Execute(null);
        Assert.IsNull(facts.OpenRow);
        JournalFact kept = facts.YourRows.Single(item => item.Label == "Desk rejection rate").Fact!;
        Assert.AreEqual(JournalFactCatalog.Other, kept.Key);
        Assert.AreEqual("Desk rejection rate", kept.Label);
        Assert.AreEqual("18%", kept.Value);
        Assert.AreEqual(2024, kept.Year);
        Assert.AreEqual("My library's copy", kept.Source);
        Assert.AreEqual("https://example.org/rates", kept.Url);
        Assert.AreEqual(JournalRowBooks.Instant.UtcDateTime, kept.CheckedUtc);
        Assert.IsTrue(kept.EnteredByYou);
    }

    // Edit shows the metric as entered; an unknown metric is another metric
    // named as it shows; Keep replaces it; Remove takes any fact off with no
    // question; the journal's Save writes the facts.
    [TestMethod]
    public void MetricsAreEditedAndFactsRemovedThenSaved()
    {
        using var clock = new FixedClock(JournalRowBooks.Instant);
        MemorySession session = JournalRowBooks.Library(out JournalRecord delta);
        session.SaveAnswer = SaveOutcome.Saved(null);
        delta.Facts.Add(new JournalFact { Key = "retired-metric", Value = "7", Year = 1890, Source = "Somewhere", EnteredByYou = true });
        var harness = new JournalsHarness(session);
        harness.Select("Delta Letters");
        MetricsEditor facts = harness.Page.Editor.Metrics;

        MetricRow retired = facts.YourRows.Single(row => row.Label == "retired-metric");
        retired.EditCommand.Execute(null);
        Assert.AreEqual(JournalFactCatalog.Other, retired.Choice!.Key);
        Assert.AreEqual("retired-metric", retired.Name);
        Assert.AreEqual(1900m, retired.Year, "A year out of range is brought into it.");
        Assert.AreEqual("Somewhere", retired.Source);
        retired.CancelCommand.Execute(null);

        MetricRow cite = facts.YourRows.Single(row => row.Label == "CiteScore" && row.YearOrChecked == "2025");
        cite.EditCommand.Execute(null);
        Assert.AreEqual("3.1", cite.Value);
        Assert.AreEqual(2025m, cite.Year);
        Assert.AreEqual("Scopus (Elsevier)", cite.Source);
        cite.Value = "3.4";
        cite.KeepCommand.Execute(null);
        Assert.AreEqual("3.4", facts.YourRows.Single(row => row.Label == "CiteScore" && row.YearOrChecked == "2025").ShownValue);

        facts.OpenRows.Single(row => row.Label == "Peer review").RemoveCommand.Execute(null);
        Assert.IsEmpty(harness.Notices.Asked, "Remove asks nothing, as today.");
        Assert.HasCount(1, facts.OpenRows);
        Assert.HasCount(5, delta.Facts, "Nothing is written before Save.");

        harness.Save();

        JournalRecord saved = session.AuthorLibrary!.Journals.Single(journal => journal.Id == delta.Id);
        Assert.HasCount(4, saved.Facts);
        Assert.IsFalse(saved.Facts.Any(fact => fact.Key == JournalFactCatalog.Review));
        Assert.IsTrue(saved.Facts.Any(fact => fact.Key == JournalFactCatalog.CiteScore && fact.Value == "3.4" && fact.Year == 2025));
        Assert.IsTrue(saved.Facts.Any(fact => fact.Key == JournalFactCatalog.CiteScore && fact.Value == "2.8"), "The other year's metric stays.");
    }

    // A new journal gets its checklist and metrics with its first Save.
    [TestMethod]
    public void ANewJournalIsSavedWithItsRows()
    {
        MemorySession session = JournalRowBooks.Library(out _);
        session.SaveAnswer = SaveOutcome.Saved(null);
        var harness = new JournalsHarness(session);

        harness.Page.AddCommand.Execute(null);
        Assert.IsEmpty(harness.Page.Editor.Requirements.Rows);
        Assert.IsFalse(harness.Page.Editor.Metrics.HasOpenRows || harness.Page.Editor.Metrics.HasYourRows);
        Assert.IsFalse(harness.Page.Editor.Metrics.HasFacts, "No fact, no column names.");
        harness.Page.Editor.Name = "Epsilon Reports";
        harness.Page.Editor.Requirements.AddCommand.Execute(null);
        harness.Page.Editor.Requirements.Open!.Title = "Cover letter";
        harness.Page.Editor.Requirements.Open!.KeepCommand.Execute(null);
        harness.Save();

        JournalRecord saved = session.AuthorLibrary!.Journals.Single(journal => journal.Name == "Epsilon Reports");
        Assert.AreEqual("Cover letter", saved.ReadinessChecklistTemplate.Single().Title);
        Assert.AreEqual(10, saved.ReadinessChecklistTemplate.Single().SortOrder);
    }

    // A Save that changed only a field writes every requirement and every
    // fact as the journal held it: each field of each (a looked-up fact's link
    // and dates, where a requirement came from), the facts in the order they
    // were in; only the requirements' numbering becomes 10, 20, 30, as
    // today's Save numbers them.
    [TestMethod]
    public void ASaveOfAFieldAloneKeepsEveryRequirementAndFactWhole()
    {
        MemorySession session = JournalRowBooks.Library(out JournalRecord delta);
        session.SaveAnswer = SaveOutcome.Saved(null);
        delta.Facts[1].Url = "https://example.org/h-index";
        delta.Facts[1].SourceUpdatedUtc = JournalRowBooks.Instant.UtcDateTime.AddDays(-40);
        AssistantSuggestion origin = delta.ReadinessChecklistTemplate.Single(item => item.Suggestion is not null).Suggestion!;
        origin.Feature = "author-instructions";
        origin.Model = "a-model";
        origin.SourceText = "Remove author names from every file.";
        string facts = System.Text.Json.JsonSerializer.Serialize(delta.Facts);
        string checklist = Whole(delta.ReadinessChecklistTemplate.OrderBy(item => item.SortOrder));
        var harness = new JournalsHarness(session);
        harness.Select("Delta Letters");

        harness.Page.Editor.Publisher = "Delta Press, Ltd";
        harness.Save();

        JournalRecord saved = session.AuthorLibrary!.Journals.Single(journal => journal.Id == delta.Id);
        Assert.AreNotSame(delta, saved);
        Assert.AreEqual("Delta Press, Ltd", saved.Publisher);
        Assert.AreEqual(facts, System.Text.Json.JsonSerializer.Serialize(saved.Facts));
        Assert.AreEqual(checklist, Whole(saved.ReadinessChecklistTemplate));
        CollectionAssert.AreEqual(new[] { 10, 20, 30 }, saved.ReadinessChecklistTemplate.Select(item => item.SortOrder).ToArray());

        static string Whole(IEnumerable<JournalChecklistTemplateItem> items) =>
            System.Text.Json.JsonSerializer.Serialize(items.Select(item => new { item.Id, item.Title, item.Description, item.Category, item.IsRequired, item.Suggestion }));
    }

    // A save refused or failed writes nothing and keeps every row's edit in
    // the panel, with the save's line for a failure; Save again writes them.
    [TestMethod]
    [DataRow(false, DisplayName = "refused")]
    [DataRow(true, DisplayName = "failed")]
    public void ASaveThatDidNotGoThroughKeepsTheRows(bool failed)
    {
        MemorySession session = JournalRowBooks.Library(out JournalRecord delta);
        session.SaveAnswer = failed ? SaveOutcome.Failed("The disk is full.") : SaveOutcome.Refused;
        var harness = new JournalsHarness(session);
        harness.Select("Delta Letters");

        harness.Page.Editor.Requirements.Rows[0].RemoveCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        harness.Notices.Answer = 0;
        harness.Page.Editor.Requirements.Rows[0].RemoveCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        harness.Page.Editor.Metrics.OpenRows[0].RemoveCommand.Execute(null);
        harness.Save();

        JournalRecord inLibrary = session.AuthorLibrary!.Journals.Single(journal => journal.Id == delta.Id);
        Assert.AreSame(delta, inLibrary, "The change was taken back.");
        Assert.HasCount(3, inLibrary.ReadinessChecklistTemplate);
        Assert.HasCount(4, inLibrary.Facts);
        Assert.HasCount(2, harness.Page.Editor.Requirements.Rows, "The panel keeps the edit.");
        Assert.HasCount(1, harness.Page.Editor.Metrics.OpenRows);
        Assert.IsTrue(harness.Page.Editor.IsEdited);
        CollectionAssert.AreEqual(failed ? new[] { "PaperRoute could not save your data: The disk is full." } : Array.Empty<string>(), harness.Notices.Notices);

        session.SaveAnswer = SaveOutcome.Saved(null);
        harness.Save();
        JournalRecord saved = session.AuthorLibrary!.Journals.Single(journal => journal.Id == delta.Id);
        Assert.HasCount(2, saved.ReadinessChecklistTemplate);
        Assert.HasCount(3, saved.Facts);
    }

    // While the journal's save runs the panel waits: its fields take no
    // typing, the rows' commands and Cancel (the leave notice's Discard) are
    // off, so nothing typed is dropped by the saved journal shown after it,
    // and a save that then fails finds every edit still in the panel.
    [TestMethod]
    [DataRow(false, DisplayName = "the panel waits, then the save goes through")]
    [DataRow(true, DisplayName = "the panel waits, then the save fails")]
    public void WhileTheSaveRunsThePanelWaits(bool failed)
    {
        MemorySession session = JournalRowBooks.Library(out JournalRecord delta);
        session.SaveAnswer = failed ? SaveOutcome.Failed("The disk is full.") : SaveOutcome.Saved(null);
        var running = new TaskCompletionSource();
        session.AuthorLibrarySaveWaitsFor = running.Task;
        var harness = new JournalsHarness(session);
        harness.Select("Delta Letters");
        harness.Page.Editor.Notes = "Typed before Save.";
        harness.Page.Editor.Requirements.AddCommand.Execute(null);
        harness.Page.Editor.Requirements.Open!.Title = "Ethics statement";

        Task save = harness.Page.SaveJournalCommand.ExecuteAsync(null);
        Assert.IsFalse(save.IsCompleted);
        Assert.IsTrue(harness.Page.Editor.IsReadOnly, "The fields wait for the save.");
        AssertAllOff(harness.Page.Editor);
        Assert.IsFalse(harness.Page.CancelCommand.CanExecute(null), "Cancel waits for the save.");
        harness.Page.CancelCommand.Execute(null);
        Assert.AreEqual("Typed before Save.", harness.Page.Editor.Notes);
        Assert.HasCount(4, harness.Page.Editor.Requirements.Rows);

        running.SetResult();
        save.GetAwaiter().GetResult();

        Assert.IsFalse(harness.Page.Editor.IsReadOnly);
        Assert.IsTrue(harness.Page.CancelCommand.CanExecute(null));
        Assert.AreEqual(failed, harness.Page.Editor.IsEdited);
        Assert.AreEqual("Typed before Save.", harness.Page.Editor.Notes);
        Assert.HasCount(4, harness.Page.Editor.Requirements.Rows);
        Assert.HasCount(failed ? 3 : 4, session.AuthorLibrary!.Journals.Single(journal => journal.Id == delta.Id).ReadinessChecklistTemplate);
    }

    // An open row holds the page: leaving offers Save or Discard.
    [TestMethod]
    public void AnOpenRowKeepsThePageUntilSavedOrDiscarded()
    {
        var harness = new JournalsHarness(JournalRowBooks.Library(out _));
        harness.Select("Delta Letters");

        harness.Page.Editor.Metrics.AddCommand.Execute(null);
        Assert.IsFalse(harness.Page.CanLeaveAsync().AsTask().GetAwaiter().GetResult());
        Assert.AreEqual(JournalsViewModel.UnsavedNoticeKey, harness.Notices.Shown.Single().Key);
        Assert.IsFalse(harness.Page.IsListEnabled);
    }

    // A library that cannot be saved: the rows are shown and every command
    // that opens, moves or removes one is off, with the page's line.
    [TestMethod]
    public void ALibraryThatCannotBeSavedOnlyShowsTheRows()
    {
        MemorySession session = JournalRowBooks.Library(out _).Writable(false);
        session.Kind = LibraryKind.Snapshot;
        var harness = new JournalsHarness(session);
        harness.Select("Delta Letters");

        Assert.AreEqual(LibraryWrites.ReadOnlyLine, harness.Page.WhyNotLine);
        AssertAllOff(harness.Page.Editor);
        Assert.HasCount(3, harness.Page.Editor.Requirements.Rows, "The checklist is still shown.");
        Assert.HasCount(2, harness.Page.Editor.Metrics.OpenRows, "The facts are still shown.");
    }

    // While library work runs the rows wait, and the line says so; they take
    // input again when it ends. A row already open can still be kept or
    // cancelled (nothing is written until Save).
    [TestMethod]
    public void WhileTheLibraryIsBusyTheRowsWait()
    {
        MemorySession session = JournalRowBooks.Library(out _);
        var harness = new JournalsHarness(session);
        harness.Select("Delta Letters");
        harness.Page.Editor.Requirements.Rows[1].EditCommand.Execute(null);

        session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Page.WhyNotLine);
        Assert.IsFalse(harness.Page.Editor.Metrics.AddCommand.CanExecute(null));
        Assert.IsFalse(harness.Page.Editor.Metrics.YourRows[0].EditCommand.CanExecute(null));
        Assert.IsFalse(harness.Page.Editor.Metrics.OpenRows[0].RemoveCommand.CanExecute(null));
        harness.Page.Editor.Requirements.Rows[1].CancelCommand.Execute(null);
        Assert.IsNull(harness.Page.Editor.Requirements.Open);
        AssertAllOff(harness.Page.Editor);

        session.SetWorking(false);
        Assert.IsTrue(harness.Page.Editor.Requirements.AddCommand.CanExecute(null));
        Assert.IsTrue(harness.Page.Editor.Requirements.Rows[0].RemoveCommand.CanExecute(null));
        Assert.IsTrue(harness.Page.Editor.Metrics.AddCommand.CanExecute(null));
    }

    private static void AssertAllOff(JournalEditor editor)
    {
        Assert.IsFalse(editor.Requirements.AddCommand.CanExecute(null));
        Assert.IsFalse(editor.Metrics.AddCommand.CanExecute(null));
        foreach (RequirementRow row in editor.Requirements.Rows)
        {
            Assert.IsFalse(row.EditCommand.CanExecute(null));
            Assert.IsFalse(row.RemoveCommand.CanExecute(null));
            Assert.IsFalse(row.MoveUpCommand.CanExecute(null));
            Assert.IsFalse(row.MoveDownCommand.CanExecute(null));
        }

        foreach (MetricRow row in editor.Metrics.OpenRows.Concat(editor.Metrics.YourRows))
        {
            Assert.IsFalse(row.EditCommand.CanExecute(null));
            Assert.IsFalse(row.RemoveCommand.CanExecute(null));
        }
    }
}
