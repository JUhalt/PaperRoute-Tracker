using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The review-and-import step of every import (#434, build 19, IMPORTBIB;
// target map rows 40 and 42, "one import review panel"): the file the person
// chose is read, its records are listed with a Use box each, the likely
// duplicates unchecked, and the checked ones are imported in one piece of
// library work (LibraryImportDoor). 1.0.x's review window
// (Forms\BibliographyImportForm.vb) as a stage: the file picker comes before
// the panel, as 1.0.x's came before its window, so the panel has no input of
// its own and its host starts the run as it opens (RunsOnOpen); the list,
// Select All New and Select None, the one check box, Import Selected and
// Cancel are the window's. What a record's row says in place of the window's
// details box is the source's (IImportSource), as are all the words: nothing
// here knows what kind of file it is.
//
// The run reads the file and compares its records with copies of the
// library's manuscripts taken when Run was pressed (rule 12). It uses no
// network. Back returns to the input, where the file can be read again.
//
// A file may need an answer before its records can be shown (#434, build 19,
// IMPORTSHEET: a workbook whose columns the person maps): the run that finds
// so ends at the input, where the source's own part asks (IImportSource
// InputPart, Arrived), and the next run reads the file with the answer. Back
// from the review leads to that part again, as the person left it.
public sealed class ImportReviewStage : StageAdapter<ImportSnapshot, ImportRead>
{
    private readonly ILibrarySession _session;
    private readonly IImportSource _source;
    private readonly LibraryImportDoor _door;

    public ImportReviewStage(ILibrarySession session, IImportSource source, LibraryImportDoor door)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(door);
        _session = session;
        _source = source;
        _door = door;
        Select = new SelectAction(source.SelectNewLabel, source.SelectNoneLabel, row => row.Id is ImportRecord { IsNew: true });
        source.InputChanged += (_, _) => OnInputChanged();
    }

    public override StageTexts Texts => _source.Texts;

    // No network: nothing to block, and nothing is sent.
    public override string? ServiceId => null;

    public override bool RunsOnOpen => true;

    public override SelectAction? Select { get; }

    public override object? InputPart => _source.InputPart;

    public override string RunLabel => _source.RunLabel;

    public override bool InputHasDefaultButton => _source.InputHasDefaultButton;

    public override string WhatIsSent() => string.Empty;

    // The copies are taken from the library's records, which no reader
    // touches while library work runs (ILibrarySession.IsWorking): the read
    // waits, saying so.
    public override IReadOnlyList<FieldProblem> CheckInput() =>
        _session.IsWorking ? [new FieldProblem(Texts.Title, LibrarySaveReport.SavingText)] : _source.CheckInput();

    // The page's word that library work began or ended: the input is checked again.
    public void CheckAgain() => OnInputChanged();

    public override ImportSnapshot TakeSnapshot() => new(
        [.. _session.Manuscripts.Where(record => record is not null).Select(ManuscriptCloneService.CloneManuscript)],
        _source.TakeInput());

    public override Task<ImportRead> RunAsync(ImportSnapshot snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(_source.ReadingText);
        return Task.FromResult(_source.Read(snapshot.Library, snapshot.Input, run.Cancel));
    }

    public override string? InputNeeded(ImportRead result) => _source.Arrived(result);

    public override StageReview ReviewOf(ImportRead result)
    {
        ArgumentNullException.ThrowIfNull(result);
        List<UseRow> rows =
        [
            .. result.Records.Select(record => new UseRow(record, record.Text, startsChecked: record.IsNew, facts: record.Facts, status: record.Note)),
        ];

        bool hasPart = (rows.Count > 0 && _source.OptionLabel.Length > 0) || result.FileWarnings.Count > 0;
        ImportReviewPart? part = hasPart
            ? new ImportReviewPart(rows.Count > 0 ? _source.OptionLabel : string.Empty, _source.OptionStartsChecked, _source.FileWarningsHeading, result.FileWarnings)
            : null;

        // With no record there is nothing to choose: the line says why, and
        // Back is offered only for a file that could not be read at all, or
        // that had something to say, which the part shows.
        if (rows.Count == 0)
        {
            return new StageReview(result, rows, part)
            {
                Line = result.Problem.Length > 0 ? result.Problem : Texts.NothingFound,
                EndedEarly = result.CouldNotRead,
            };
        }

        return new StageReview(result, rows, part, review => _source.Summarise(result, Chosen(review)))
        {
            Line = result.Line,
        };
    }

    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        IReadOnlyList<ImportRecord> chosen = Chosen(review);
        bool option = review.ExtraPart is ImportReviewPart { IsOptionChecked: true };
        return _door.ImportAsync((manuscripts, authors) => _source.Add(chosen, option, manuscripts, authors), _source.CouldNotImport, _source.AddsPeople);
    }

    private static IReadOnlyList<ImportRecord> Chosen(StageReview review) => [.. review.CheckedRows.Select(row => (ImportRecord)row.Id)];
}

// What a run reads from: copies of the library's manuscripts, and what the
// person chose in the source's input part (null for nothing).
public sealed record ImportSnapshot(IReadOnlyList<Manuscript> Library, object? Input);
