using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.ManuscriptPage.Readiness;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Every inline editor of the manuscript page whose text the page's Save does
// not keep, opened and typed in as the tests of the bar (OpenEditorBarTests)
// and of a save that stops (StoppedSaveViewTests) share it.
internal static class OpenEditors
{
    private const string Journal = "Journal of Careful Tests";

    // In Revision, with a submission that has a decision and a reviewer
    // comment, and a version with a submission packet.
    public static Manuscript Paper()
    {
        Manuscript paper = Papers.Paper("A Study of Open Editors", PaperStage.Revision, journal: Journal);
        var submission = new JournalSubmission { JournalName = Journal, SubmittedDate = new DateTime(2026, 3, 2) };
        var decision = new EditorialDecisionEvent { Decision = EditorialDecision.MajorRevision, DecisionDate = Papers.Today };
        submission.Decisions.Add(decision);
        submission.ReviewerResponses.Add(new ReviewerResponseItem
        {
            DecisionId = decision.Id,
            RevisionRoundNumber = 1,
            ReviewerLabel = "Reviewer 1",
            CommentText = "Report the effect sizes.",
        });
        paper.Submissions.Add(submission);
        var version = new ManuscriptVersion { Label = "Draft 1", CreatedDate = new DateTime(2026, 3, 1) };
        paper.Versions.Add(version);
        paper.SubmissionPackets.Add(new SubmissionPacket { JournalName = Journal, Label = "First round", ManuscriptVersionId = version.Id });
        return paper;
    }

    public static AuthorLibraryData People()
    {
        var library = new AuthorLibraryData();
        library.Authors.Add(new AuthorRecord { GivenName = "Casey", FamilyName = "Trial" });
        return library;
    }

    // Opens the editor and types in it; what comes back cancels it.
    public static Action Type(ManuscriptEditorViewModel frame, string kind)
    {
        SubmissionsSection submissions = frame.Sections.OfType<SubmissionsSection>().Single();
        OverviewSection overview = frame.Sections.OfType<OverviewSection>().Single();
        switch (kind)
        {
            case "decision":
                submissions.Decisions.AddCommand.Execute(null);
                submissions.Decisions.Editor!.Notes = "Typed.";
                return () => submissions.Decisions.Editor!.CancelCommand.Execute(null);

            case "reviewer comment":
                submissions.Responses.SelectedRow = submissions.Responses.Rows[0];
                submissions.Responses.EditCommand.Execute(null);
                submissions.Responses.Editor!.ReviewerLabel = "Reviewer 9";
                return () => submissions.Responses.Editor!.CancelCommand.Execute(null);

            case "correspondence item":
                submissions.Correspondence.AddCommand.Execute(null);
                submissions.Correspondence.Editor!.Title = "Typed.";
                return () => submissions.Correspondence.Editor!.CancelCommand.Execute(null);

            case "submission":
                submissions.EditCommand.Execute(null);
                submissions.Editor!.Notes = "Typed.";
                return () => submissions.Editor!.CancelCommand.Execute(null);

            case "submission's deadline":
                submissions.EditDeadlineCommand.Execute(null);
                submissions.Deadline!.IsSet = !submissions.Deadline.IsSet;
                return () => submissions.Deadline!.CancelCommand.Execute(null);

            case "revision deadline":
                overview.RevisionDeadline.OpenCommand.Execute(null);
                overview.RevisionDeadline.Editor!.Notes = "Typed.";
                return () => overview.RevisionDeadline.Editor!.CancelCommand.Execute(null);

            case "shortlisted journal":
                overview.Shortlist.AddCommand.Execute(null);
                overview.Shortlist.Editor!.JournalText = "Annals of Typing";
                return () => overview.Shortlist.Editor!.CancelCommand.Execute(null);

            case "related link":
                OpenLink(frame).UrlText = "https://osf.example.org/";
                return () => overview.Links.Editor!.CancelCommand.Execute(null);

            case "version with no label":
                VersionsSection versions = frame.Sections.OfType<VersionsSection>().Single();
                versions.AddVersionCommand.Execute(null);
                versions.Editor!.Notes = "Typed.";
                return () => versions.Editor!.CancelCommand.Execute(null);

            case "version with a date that is none":
                VersionsSection dated = frame.Sections.OfType<VersionsSection>().Single();
                dated.AddVersionCommand.Execute(null);
                dated.Editor!.Label = "Draft 2";
                dated.Editor.DateTyped.Type("no date at all");
                return () => dated.Editor!.CancelCommand.Execute(null);

            case "packet":
                PacketsList packets = frame.Sections.OfType<ReadinessSection>().Single().Packets;
                packets.NewPacketCommand.Execute(null);
                packets.Editor!.Notes = "Typed.";
                return () => packets.Editor!.CancelCommand.Execute(null);

            case "packet file":
                PacketsList filed = frame.Sections.OfType<ReadinessSection>().Single().Packets;
                filed.SelectedRow = filed.Rows[0];
                filed.AddFileCommand.Execute(null);
                filed.FileEditor!.Label = "Typed.";
                return () => filed.FileEditor!.CancelCommand.Execute(null);

            case "new journal":
                return Form(overview.Chooser);

            case "new journal of Readiness":
                return Form(frame.Sections.OfType<ReadinessSection>().Single().Chooser);

            case "new person":
                AuthorsSection authors = frame.Sections.OfType<AuthorsSection>().Single();
                authors.AddAuthorCommand.Execute(null);
                authors.Editor!.StartNewPersonCommand.Execute(null);
                authors.Editor.NewPerson!.GivenName = "Casey";
                return () =>
                {
                    authors.Editor!.NewPerson!.CancelCommand.Execute(null);
                    authors.Editor!.CancelCommand.Execute(null);
                };

            case "reviewer responses export":
                submissions.Responses.OpenExportCommand.Execute(null);
                submissions.Responses.Export!.Markdown += "Typed.";
                return () => submissions.Responses.Export!.CloseCommand.Execute(null);

            case "readiness notes":
                ReadinessSection readiness = frame.Sections.OfType<ReadinessSection>().Single();
                readiness.EditNotesCommand.Execute(null);
                readiness.Editor!.Notes = "Typed.";
                return () => readiness.Editor!.CancelCommand.Execute(null);

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "No such editor.");
        }
    }

    public static LinkEditor OpenLink(ManuscriptEditorViewModel frame)
    {
        ManuscriptLinks links = frame.Sections.OfType<OverviewSection>().Single().Links;
        links.AddCommand.Execute(null);
        return links.Editor ?? throw new AssertFailedException("Add Link opened no editor.");
    }

    private static Action Form(JournalChooserViewModel chooser)
    {
        chooser.OpenCommand.Execute(null);
        if (!chooser.IsAdding)
        {
            chooser.StartAddingCommand.Execute(null);
        }

        chooser.NewName = "Annals of Typing";
        return () => chooser.CloseCommand.Execute(null);
    }
}
