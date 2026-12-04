namespace PaperRoute.ViewModels.Stage;

// The five steps of every Stage panel (build 7's design, 2.2), in order.
// TheStepsAreExactlyFive pins them: a surface's own steps are its adapter's
// input and review parts, never a sixth step here.
public enum StageStep
{
    // The adapter's input, what Run will send, Run and Close.
    Input,

    // Before Sending, for an assistant feature that asks first.
    Consent,

    // The run line, the elapsed time and Stop.
    Running,

    // The rows with their Use boxes, Apply, the review actions, Back, Close.
    Review,

    // An apply, a row action or a recording on arrival: input waits.
    Applying,
}
