using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ImportExport;

// One command of the Import & Export page, as today's CommandList draws it
// (Form1.Shell.vb:1964-1976): the button's text and, beside it, what the
// command does and keeps, which was also the button's accessible description.
// A command a later build brings (BuiltBy) is in its place with today's words,
// off, and says which issue builds it, as a page being built does.
public sealed partial class ImportExportRow : ObservableObject
{
    // What a command a later build brings says when asked why it is off.
    public const string BeingBuiltStart = "This is being built in issue ";

    // Why the command is off now; empty while it can run.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWhyOff))]
    private string _whyOff;

    public ImportExportRow(string text, string description, string automationId, ICommand command)
        : this(text, description, automationId, command, builtBy: null)
    {
    }

    private ImportExportRow(string text, string description, string automationId, ICommand command, string? builtBy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(automationId);
        ArgumentNullException.ThrowIfNull(command);
        Text = text;
        Description = description;
        AutomationId = automationId;
        Command = command;
        BuiltBy = builtBy;
        _whyOff = builtBy is null ? string.Empty : BeingBuiltStart + builtBy + ".";
    }

    // A command that a later build brings: today's text and description,
    // off, naming the issue ("#422").
    public static ImportExportRow Later(string text, string description, string automationId, string issue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(issue);
        return new ImportExportRow(text, description, automationId, new RelayCommand(() => { }, () => false), issue);
    }

    // The button's text, today's, with its ellipsis.
    public string Text { get; }

    // Today's line beside the button.
    public string Description { get; }

    public string AutomationId { get; }

    public ICommand Command { get; }

    // The issue that builds this command, or null for one built here.
    public string? BuiltBy { get; }

    public bool IsBuilt => BuiltBy is null;

    public bool HasWhyOff => WhyOff.Length > 0;
}

// One section of the page: its heading, upper-case as today's list draws it
// (Form1.Shell.vb:1959-1962), and its commands in today's order.
public sealed class ImportExportSection
{
    public ImportExportSection(string heading, IReadOnlyList<ImportExportRow> rows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(heading);
        ArgumentNullException.ThrowIfNull(rows);
        Name = heading;
        Heading = heading.ToUpperInvariant();
        Rows = [.. rows];
    }

    // The heading as written ("Keep it safe"), the section's name for a screen reader.
    public string Name { get; }

    // The heading as shown ("KEEP IT SAFE").
    public string Heading { get; }

    public IReadOnlyList<ImportExportRow> Rows { get; }
}
