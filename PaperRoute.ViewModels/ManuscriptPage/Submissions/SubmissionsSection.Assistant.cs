using PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions;

// The section's assistant panels (#422, build 7, ASSISTLETTERS), told by the
// frame when the page shows and hides: those made, so that a page that never
// showed one makes none.
public sealed partial class SubmissionsSection
{
    private IEnumerable<AssistantPlace> PlacesMade =>
        new[] { Decisions.LetterIfMade, Responses.LetterIfMade, Responses.StartingPointIfMade }.OfType<AssistantPlace>();

    internal void PageShown()
    {
        foreach (AssistantPlace place in PlacesMade)
        {
            place.PageShown();
        }
    }

    internal void PageHidden()
    {
        foreach (AssistantPlace place in PlacesMade)
        {
            place.PageHidden();
        }
    }
}
