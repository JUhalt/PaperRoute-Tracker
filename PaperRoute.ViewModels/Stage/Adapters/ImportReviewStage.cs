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
public sealed class ImportReviewStage : StageAdapter<IReadOnlyList<Manuscript>, ImportRead>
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
    }

    public override StageTexts Texts => _source.Texts;

    // No network: nothing to block, and nothing is sent.
    public override string? ServiceId => null;

    public override bool RunsOnOpen => true;

    public override SelectAction? Select { get; }

    public override string WhatIsSent() => string.Empty;

    // The copies are taken from the library's records, which no reader
    // touches while library work runs (ILibrarySession.IsWorking): the read
    // waits, saying so.
    public override IReadOnlyList<FieldProblem> CheckInput() =>
        _session.IsWorking ? [new FieldProblem(Texts.Title, LibrarySaveReport.SavingText)] : [];

    public override IReadOnlyList<Manuscript> TakeSnapshot() =>
        [.. _session.Manuscripts.Where(record => record is not null).Select(ManuscriptCloneService.CloneManuscript)];

    public override Task<ImportRead> RunAsync(IReadOnlyList<Manuscript> snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(_source.ReadingText);
        return Task.FromResult(_source.Read(snapshot, run.Cancel));
    }

    public override StageReview ReviewOf(ImportRead result)
    {
        ArgumentNullException.ThrowIfNull(result);
        List<UseRow> rows =
        [
            .. result.Records.Select(record => new UseRow(record, record.Text, startsChecked: record.IsNew, facts: record.Facts, status: record.Note)),
        ];

        // With no record there is nothing to choose: the line says why, and
        // Back is offered only for a file that could not be read at all.
        if (rows.Count == 0)
        {
            return new StageReview(result, rows)
            {
                Line = result.Problem.Length > 0 ? result.Problem : Texts.NothingFound,
                EndedEarly = result.CouldNotRead,
            };
        }

        bool hasPart = _source.OptionLabel.Length > 0 || result.FileWarnings.Count > 0;
        return new StageReview(
            result,
            rows,
            hasPart ? new ImportReviewPart(_source.OptionLabel, _source.OptionStartsChecked, _source.FileWarningsHeading, result.FileWarnings) : null);
    }

    public override Task<StageOutcome> ApplyAsync(StageReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        List<ImportRecord> chosen = [.. review.CheckedRows.Select(row => (ImportRecord)row.Id)];
        bool option = review.ExtraPart is ImportReviewPart { IsOptionChecked: true };
        return _door.ImportAsync((manuscripts, authors) => _source.Add(chosen, option, manuscripts, authors), _source.CouldNotImport);
    }
}
