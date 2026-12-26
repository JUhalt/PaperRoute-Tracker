namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions.Assistant;

// A fictional decision letter and what a model might answer to it: 1.0.x's
// own (PaperRoute.Tests, AssistantTestSupport.vb), read on October 1, 2026.
internal static class LetterText
{
    public static readonly DateTimeOffset Now = new(2026, 10, 1, 15, 0, 0, TimeSpan.Zero);

    public const string FirstComment = "The sample size justification is unclear;\r\nplease report the power analysis.";
    public const string SecondComment = "Report the preregistered exclusion criteria in the main text.";
    public const string ThirdComment = "The discussion should address how clinicians\u2019 experience might moderate anchoring.";
    public const string InventedComment = "Please add a figure showing the anchoring effect by experience.";
    public const string DecisionQuote = "Based on their comments, I would like to invite a major revision.";
    public const string DeadlineQuote = "Please submit your revised manuscript within 60 days.";

    public const string Letter =
        "Dear Dr. Example,\r\n\r\n" +
        "Thank you for submitting \u201cExample: anchoring effects in clinical risk estimates\u201d (FJP-2026-0142). " +
        DecisionQuote + " " + DeadlineQuote + "\r\n\r\n" +
        "Reviewer 1\r\n" +
        "1. " + FirstComment + "\r\n" +
        "2. " + SecondComment + "\r\n\r\n" +
        "Reviewer 2\r\n" +
        ThirdComment + "\r\n\r\n" +
        "Sincerely,\r\nRiley Placeholder, Editor";

    // A starting point for a reply, with a place left open.
    public const string StartingPoint = "We thank the reviewer for this helpful comment.\n\nWe have [describe the change] on [page and line].";

    // Three comments of the letter, one it does not have, and a repeat.
    public const string Answer = """
        {"decision":"major_revision",
        "decision_quote":"Based on their comments, I would like to invite a major revision.",
        "decision_date":"2026-09-15","deadline_date":"","deadline_days":60,
        "deadline_quote":"Please submit your revised manuscript within 60 days.",
        "comments":[
        {"reviewer":"Reviewer 1","text":"The sample size justification is unclear; please report the power analysis."},
        {"reviewer":"Reviewer 1","text":"Report the preregistered exclusion criteria in the main text."},
        {"reviewer":"Reviewer 2","text":"The discussion should address how clinicians\u2019 experience might moderate anchoring."},
        {"reviewer":"Reviewer 2","text":"Please add a figure showing the anchoring effect by experience."},
        {"reviewer":"Reviewer 1","text":"Report the preregistered exclusion criteria in the main text."}]}
        """;

    public const string NothingFound = """{"decision":"","decision_quote":"","decision_date":"","deadline_date":"","deadline_days":null,"deadline_quote":"","comments":[]}""";
}
