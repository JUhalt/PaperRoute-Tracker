using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The files the import tests read (#434, build 19, IMPORTBIB): one BibTeX
// and one RIS, each with a record the library does not hold, one it holds by
// its DOI or its title ("Held Already"), and a third that is new; and the
// library they meet.
internal static class ImportSamples
{
    public const string HeldTitle = "Held Already";
    public const string HeldDoi = "10.1000/held";

    public const string Bib = """
        @article{new2021,
          title = {A New Finding},
          author = {Smith, Jane and Doe, John},
          journal = {Journal of Tests},
          year = {2021},
          volume = {4},
          doi = {10.1000/new}
        }

        @article{held2020,
          title = {Another Name for It},
          author = {Roe, Richard},
          journal = {Old Journal},
          year = {2020},
          doi = {10.1000/held}
        }

        @unpublished{working,
          title = {A Working Paper},
          author = {Smith, Jane}
        }
        """;

    public const string Ris = """
        TY  - JOUR
        TI  - A RIS Finding
        AU  - Smith, Jane
        AU  - Poe, Edgar
        JO  - Journal of Tests
        PY  - 2022
        DO  - 10.1000/ris
        ER  -

        TY  - JOUR
        TI  - Held Already
        AU  - Roe, Richard
        PY  - 2020
        ER  -

        TY  - CHAP
        TI  - A RIS Chapter
        AU  - Poe, Edgar
        ER  -
        """;

    // Two manuscripts, one of them the one both files hold; and an author
    // library with one person the files name (Jane Smith).
    public static List<Manuscript> Library()
    {
        Manuscript held = Papers.Paper(HeldTitle, PaperStage.Published, ManuscriptLocation.Published, "Old Journal");
        held.Metadata.Doi = HeldDoi;
        return [Papers.Paper("Something Else"), held];
    }

    public static AuthorLibraryData Authors()
    {
        var authors = new AuthorLibraryData();
        authors.Authors.Add(new AuthorRecord { Id = Guid.NewGuid(), GivenName = "Jane", FamilyName = "Smith" });
        return authors;
    }
}
