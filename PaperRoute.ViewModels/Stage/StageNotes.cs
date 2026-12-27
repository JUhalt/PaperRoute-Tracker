namespace PaperRoute.ViewModels.Stage;

// The extra part of a review that lists what the run could not do and why
// ("Not looked up:", FillBlanksForm.vb:240), one line each.
public sealed class StageNotes
{
    public StageNotes(string heading, IReadOnlyList<string> lines)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(heading);
        ArgumentNullException.ThrowIfNull(lines);
        Heading = heading;
        Lines = lines;
    }

    public string Heading { get; }

    public IReadOnlyList<string> Lines { get; }

    // The lines as the panel shows them, each after a bullet as today's.
    public string Text => string.Join(Environment.NewLine, Lines.Select(line => "•  " + line));
}
