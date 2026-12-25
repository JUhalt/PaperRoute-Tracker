using System.ComponentModel;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.ViewModels.Stage.Adapters;

// What a run of Draft Cover Letter found: the letter, who wrote it, and
// whether the answer was cut short.
public sealed record CoverLetterFound(string Letter, string ProviderName, string Model, bool Truncated);

// Draft Cover Letter (#95; build issue #422, build 7, ASSISTCOVER; target
// map row 89): the assistant drafts a starting point for a cover letter from
// the title, target journal and its facts, type of work, keywords and
// abstract the person sees in the panel. 1.0.x's window
// (Forms\CoverLetterForm.vb), in its words, order and rules, as a stage: the
// letter is edited, copied and saved to a file from its review
// (CoverLetterDraft). It has no rows and no Apply: nothing on the page or in
// the library changes.
//
// What is new: what will be sent is always in sight, not behind "Show what
// will be sent"; and Draft waits for a title instead of asking for it when
// it is pressed.
public sealed class CoverLetterStage : AssistantStage<CoverLetterSent, CoverLetterFound>
{
    public const string Title = "Draft Cover Letter";
    public const string RunText = "Draft";
    public const string AgainText = "Draft _Again";
    public const string AgainName = "Draft Again";

    public const string Stopped = "Stopped. Nothing was changed.";
    public const string CutShort = "The answer was cut short.";
    public const string AgainLine = "Change any details if you like, then choose Draft.";
    public const string NotKept = "Your changes to the letter are not copied or saved. Copy or save it, or choose Close to close it without them.";
    public const string NothingToApply = "The letter is copied or saved, not added to the manuscript.";

    private readonly Func<string, Task<bool>> _copy;
    private readonly Func<string, Task<string?>> _choose;
    private StageViewModel? _machine;
    private StageStep _step;

    // copy puts the letter on the clipboard; choose asks for its file.
    public CoverLetterStage(
        IOnlineServices services,
        CoverLetterInput input,
        Func<string, Task<bool>> copy,
        Func<string, Task<string?>> choose,
        Func<IAssistantProvider?>? provider = null)
        : base(services, provider)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentNullException.ThrowIfNull(choose);
        _copy = copy;
        _choose = choose;
        Input = input;
        Input.Changed += (_, _) => OnInputChanged();
    }

    public CoverLetterInput Input { get; }

    public override object InputPart => Input;

    // The letter in review; null in every other step.
    public CoverLetterDraft? Letter { get; private set; }

    public override StageTexts Texts => new(Title, RunText, Stopped, Stopped, string.Empty, _ => string.Empty, AgainText)
    {
        Lead = "Draft sends only these details to " + Recipient + ", with PaperRoute's instructions. Author names and your notes are never sent.",
        BackName = AgainName,
    };

    protected override string Feature => AssistantService.CoverLetterFeature;

    protected override string RunningLine => "Asking " + Recipient + " for a starting point...";

    // The machine of the panel: its line says what Copy and Save As... did,
    // and what Draft Again is for. Given by the place that opens the panel.
    public void Attach(StageViewModel machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        _machine = machine;
        _step = machine.Step;
        machine.PropertyChanged += OnMachineChanged;
    }

    public override IReadOnlyList<FieldProblem> CheckInput() =>
        Input.Problem is { } problem ? [new FieldProblem(CoverLetterInput.TitleName, problem)] : [];

    protected override CoverLetterSent CopyInput() => Input.Sent;

    protected override AssistantRequest RequestFor(CoverLetterSent input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return AssistantService.BuildCoverLetterRequest(input.Title, input.Journal, input.WorkType, input.Keywords, input.Abstract, input.Facts);
    }

    // An empty answer is a failure in the core's words, with the details kept.
    protected override CoverLetterFound Read(AssistantReply reply, CoverLetterSent input)
    {
        ArgumentNullException.ThrowIfNull(reply);
        return new(AssistantService.TextOf(reply), reply.ProviderName, reply.Model, reply.Truncated);
    }

    public override StageReview ReviewOf(CoverLetterFound result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Letter = new CoverLetterDraft(Intro(result), result.Letter, _copy, _choose, Say);
        return new StageReview(result, [], extraPart: Letter) { Line = result.Truncated ? CutShort : null };
    }

    // Never offered: the review has no row and no Apply button.
    public override Task<StageOutcome> ApplyAsync(StageReview review) => Task.FromResult(StageOutcome.Refused(NothingToApply));

    // The panel's line, while it is open.
    private void Say(string line)
    {
        if (_machine is { IsOpen: true } machine)
        {
            machine.StatusLine = line;
        }
    }

    // Draft Again: back at the details as they were left, with 1.0.x's line.
    private void OnMachineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StageViewModel.Step) || _machine is not { } machine)
        {
            return;
        }

        StageStep before = _step;
        _step = machine.Step;
        if (before == StageStep.Review && machine.Step == StageStep.Input)
        {
            Letter = null;
            Say(AgainLine);
        }
    }

    private static string Intro(CoverLetterFound found) =>
        "AI suggestion from " + (string.IsNullOrEmpty(found.ProviderName) ? AssistantWords.NoRecipient : found.ProviderName)
        + (string.IsNullOrEmpty(found.Model) ? string.Empty : " (" + found.Model + ")")
        + ": a starting point to rewrite. Fill in the [bracketed] parts.";
}
