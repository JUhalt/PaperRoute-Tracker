using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Online;

namespace PaperRoute.ViewModels.Stage;

// The copy an assistant's run is made from, taken when Run is pressed: the
// panel's own input, the request built from it (what Before Sending shows and
// what goes out are both this one), and the provider for the assistant as it
// was set up then.
public sealed record AssistantSend<TInput>(TInput Input, AssistantRequest Request, IAssistantProvider? Provider, string RunningLine);

// The base of the four assistant panels (#422, build 7, ASSISTBASE): Read
// Author Instructions, Read Decision Letter, Draft Cover Letter and Suggest a
// Starting Point. It holds what 1.0.x's four windows did around a request
// (AuthorInstructionsForm.vb:593-665 and its three siblings): the service,
// Before Sending, the send through the core's own provider and gate, and the
// provider's and the model's names where the answer has none. A panel brings
// its input, its request (the core's builder), how its answer is read (the
// core's reader), its review and its apply.
//
// It sends nothing but Request, to the provider the core makes; the key is
// the gate's, and is never here.
public abstract class AssistantStage<TInput, TResult> : StageAdapter<AssistantSend<TInput>, TResult>
    where TInput : notnull
    where TResult : notnull
{
    private readonly IOnlineServices _services;
    private readonly Func<IAssistantProvider?> _provider;

    // provider gives who answers: the core's for the assistant as set up
    // (AssistantService.CurrentProvider); a test gives its own.
    protected AssistantStage(IOnlineServices services, Func<IAssistantProvider?>? provider = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        _provider = provider ?? AssistantService.CurrentProvider;
    }

    // The core's name of the feature (AssistantService.AuthorInstructionsFeature).
    protected abstract string Feature { get; }

    public sealed override string AssistantFeature => Feature;

    // Which of the two services runs it; while none is set up, Claude's,
    // whose block says that the assistant is off (AssistantRunner.Unavailable).
    public sealed override string ServiceId => _services.CurrentAssistant?.ServiceId ?? OnlineServiceCatalog.AssistantClaude;

    // "Claude at api.anthropic.com", "the server at localhost:11434 (on this
    // computer)": who the panel's words name.
    protected string Recipient => _services.CurrentAssistant?.Recipient ?? AssistantWords.NoRecipient;

    // The line while the request runs: "Reading the instructions with ...".
    protected abstract string RunningLine { get; }

    // On the interface thread: a copy of the input as it is now.
    protected abstract TInput CopyInput();

    // The core's request for that input, and nothing else.
    protected abstract AssistantRequest RequestFor(TInput input);

    // On the worker: the answer read and checked, from the copy alone.
    protected abstract TResult Read(AssistantReply reply, TInput input);

    public sealed override string WhatIsSent() => AssistantService.WhatIsSent(RequestFor(CopyInput()));

    public sealed override string WhatIsSent(AssistantSend<TInput> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return AssistantService.WhatIsSent(snapshot.Request);
    }

    public sealed override AssistantSend<TInput> TakeSnapshot()
    {
        TInput input = CopyInput();
        return new AssistantSend<TInput>(input, RequestFor(input), _provider(), RunningLine);
    }

    public sealed override async Task<TResult> RunAsync(AssistantSend<TInput> snapshot, StageRunContext run)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(run);
        run.Progress(snapshot.RunningLine);
        IAssistantProvider provider = snapshot.Provider ?? throw new AssistantException(AssistantWords.SetUpFirst);
        AssistantReply reply = await provider.CompleteAsync(snapshot.Request, run.Cancel).ConfigureAwait(false);
        run.Cancel.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(reply.ProviderName))
        {
            reply.ProviderName = provider.ProviderName ?? string.Empty;
        }

        if (string.IsNullOrEmpty(reply.Model))
        {
            reply.Model = provider.Model ?? string.Empty;
        }

        return Read(reply, snapshot.Input);
    }
}
