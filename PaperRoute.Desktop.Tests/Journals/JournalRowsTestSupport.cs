using System.Globalization;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// A library whose journal has a checklist and facts, for the rows' tests
// (JOURNALROWS): Delta Letters holds three requirements (one optional, one
// long, one from an AI suggestion) and four facts (two looked up, two entered),
// checked on the given dates.
internal static class JournalRowBooks
{
    public static readonly DateTimeOffset Instant = new(2026, 9, 3, 14, 30, 0, TimeSpan.Zero);

    public static readonly string LongText = string.Join(" ", Enumerable.Repeat("Anonymise   every\tfile.", 30));

    public static MemorySession Library(out JournalRecord delta, int checkedDaysAgo = 12)
    {
        MemorySession session = JournalBooks.Library(out AuthorLibraryData library).Writable();
        delta = library.Journals.Single(journal => journal.Name == "Delta Letters");
        DateTime checkedUtc = Instant.UtcDateTime.AddDays(-checkedDaysAgo);
        delta.ReadinessChecklistTemplate.AddRange(
        [
            new JournalChecklistTemplateItem { Title = "Data availability statement", SortOrder = 3, Category = "Compliance" },
            new JournalChecklistTemplateItem { Title = "Cover letter", SortOrder = 1 },
            new JournalChecklistTemplateItem
            {
                Title = "Anonymous manuscript",
                SortOrder = 2,
                IsRequired = false,
                Category = " Files ",
                Description = LongText,
                Suggestion = new AssistantSuggestion { Provider = "Claude", SuggestedUtc = checkedUtc },
            },
        ]);
        delta.Facts.AddRange(
        [
            new JournalFact { Key = JournalFactCatalog.CiteScore, Value = "3.1", Year = 2025, Source = "Scopus (Elsevier)", CheckedUtc = checkedUtc, EnteredByYou = true },
            new JournalFact { Key = JournalFactCatalog.OpenAlexHIndex, Value = "120", Source = JournalFactCatalog.OpenAlexSource, CheckedUtc = checkedUtc },
            new JournalFact { Key = JournalFactCatalog.Review, Value = "Double anonymous peer review", Source = JournalFactCatalog.DoajSource, CheckedUtc = checkedUtc },
            new JournalFact { Key = JournalFactCatalog.CiteScore, Value = "2.8", Year = 2024, Source = "Scopus (Elsevier)", CheckedUtc = checkedUtc, EnteredByYou = true },
        ]);
        return session;
    }

    // Runs a test's body in en-US, the culture today's tests are read in, so
    // the dates read alike on every runner.
    public static void InUsEnglish(Action body)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            body();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}

// The surface the sweeps show for the rows (TargetSurfaceCatalog,
// Page/Journals/Detail/ListRows): the Journals page on the example with the
// journal that has a checklist open, a new requirement row and one of its
// metrics open for editing.
internal static class JournalRowsSurfaces
{
    // The window's height for this surface: the panel's fields, the
    // checklist with a row open and the facts with a metric open, all drawn,
    // so the sweeps judge the rows and not only the fields above them.
    public const double Height = 2520;

    public static Desktop.Journals.JournalsView View(ILibrarySession? session)
    {
        JournalsViewModel page = JournalsSurfaces.Model(session ?? throw new InvalidOperationException("The Journals page needs a library."), detail: false);
        page.SelectedRow = page.Rows.FirstOrDefault(row => row.Text.EndsWith("Fictional Psychological Letters", StringComparison.Ordinal)) ?? page.Rows.FirstOrDefault();
        page.Editor.Requirements.AddCommand.Execute(null);
        page.Editor.Metrics.YourRows.FirstOrDefault()?.EditCommand.Execute(null);
        return new Desktop.Journals.JournalsView { DataContext = page };
    }
}
