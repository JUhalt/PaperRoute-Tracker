using PaperRoute.ViewModels.ManuscriptPage.Readiness.Letters;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness;

// Draft Cover Letter... (#422, build 7, ASSISTCOVER): the section's part for
// it. It is made when first shown or read; its letter is typed text of the
// section once the person has changed it (HasPendingInput, Problems).
public sealed partial class ReadinessSection
{
    private CoverLetterDrafting? _coverLetter;

    public CoverLetterDrafting CoverLetter
    {
        get
        {
            if (_coverLetter is null)
            {
                _coverLetter = new CoverLetterDrafting(_frame);
                _coverLetter.UnkeptChanged += (_, _) => RaisePendingChanged();
            }

            return _coverLetter;
        }
    }

    // For the frame, which tells it when the page shows and hides.
    internal CoverLetterDrafting? CoverLetterIfMade => _coverLetter;

    private bool HasUnkeptLetter => _coverLetter is { HasUnkeptLetter: true };
}
