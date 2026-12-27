using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.ViewModels.Stage.Adapters;

// Where an import's records come from (#434, build 19, IMPORTBIB): one kind
// of file, with its own words. The review-and-import step (ImportReviewStage
// and its door) knows nothing of the kind: Import BibTeX / RIS brings
// ImportExport.BibliographyImportSource, and the spreadsheet import brings
// its own.
public interface IImportSource
{
    // The panel's words, the file's kind's own, from 1.0.x's window.
    StageTexts Texts { get; }

    // The run's line while the file is read.
    string ReadingText { get; }

    // The two buttons over the list: every record that is not a likely
    // duplicate, and none.
    string SelectNewLabel { get; }

    string SelectNoneLabel { get; }

    // The review's one check box and how it starts; an empty label for none.
    string OptionLabel { get; }

    bool OptionStartsChecked { get; }

    // The heading over what the file as a whole had to say.
    string FileWarningsHeading { get; }

    // What the panel says, before the reason, when adding the records fails.
    string CouldNotImport { get; }

    // == What a file may ask first (#434, build 19, IMPORTSHEET: a workbook whose columns the person maps) ==
    // The input part, one object for the panel's life, shown through a data
    // template of its host's; null for a kind that asks nothing.
    object? InputPart => null;

    // Run's label, and whether Enter presses it, for the input as it is now.
    string RunLabel => Texts.RunLabel;

    bool InputHasDefaultButton => true;

    // What stops the read, each shown under the input.
    IReadOnlyList<FieldProblem> CheckInput() => [];

    // On the interface thread as a read starts: a copy of what the person
    // chose, handed to Read; null for nothing chosen.
    object? TakeInput() => null;

    // On the interface thread, with a read's result before it is shown: the
    // panel's line when the file needs an answer first, which InputPart now
    // asks for; null when its records can be reviewed.
    string? Arrived(ImportRead read) => null;

    // Raised on the interface thread when the input changed.
    event EventHandler? InputChanged
    {
        add { }
        remove { }
    }

    // On a worker, from what the source was made with, what the person chose
    // (TakeInput) and library alone, which holds copies of the library's
    // manuscripts (rule 12): the file read, and each record with whether the
    // library seems to hold it. A file that cannot be read, or holds no
    // record, is an answer with no record that says so; it never throws for
    // that.
    ImportRead Read(IReadOnlyList<Manuscript> library, object? input, CancellationToken cancel);

    // The review's live line for the records checked now; empty for none.
    string Summarise(ImportRead read, IReadOnlyList<ImportRecord> chosen) => string.Empty;

    // Whether Add may add people; without them an author library that cannot
    // be read does not stop the import.
    bool AddsPeople => true;

    // On the interface thread, called by the door alone: adds the chosen
    // records to manuscripts and the people they name to authors, which are
    // the door's copies, and returns the line that says what was added,
    // given the folder of the copy kept before the import (empty for none).
    // Called again for each try, it adds new objects each time: a write that
    // failed may have changed the ones it was given.
    Func<string, string> Add(IReadOnlyList<ImportRecord> chosen, bool option, List<Manuscript> manuscripts, AuthorLibraryData authors);
}

// One record of the file as its review row shows it: the row's text, up to
// four facts, the line under them (why it is a likely duplicate, and what
// could not be mapped), and whether the library seems not to hold it yet.
// Record is the source's own record, which the source gets back in Add.
public sealed record ImportRecord(object Record, string Text, IReadOnlyList<RowFact> Facts, string Note, bool IsNew);

// What reading the file gave: its records, what the file as a whole had to
// say, and, with no record, why (Problem). CouldNotRead tells a file that
// could not be read at all, which is worth another try, from one that was
// read and holds nothing.
public sealed record ImportRead(IReadOnlyList<ImportRecord> Records, IReadOnlyList<string> FileWarnings, string Problem, bool CouldNotRead)
{
    // What kind of file it was, in words, for the review's summary; empty for none.
    public string Format { get; init; } = string.Empty;

    // The panel's line over a review that has records; empty for none.
    public string Line { get; init; } = string.Empty;

    // What the source needs to ask the person first (IImportSource.Arrived); null for a file read.
    public object? Asks { get; init; }

    public static ImportRead Nothing(string problem, bool couldNotRead) => new([], [], problem, couldNotRead);
}
