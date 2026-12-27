using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace PaperRoute.Desktop.Modal.Question;

// One choice of a question: its label with the access key marked ("_Yes"),
// read as the label without the mark ("Yes").
public sealed record QuestionChoice(string Label)
{
    public string Name => Label.Replace("_", string.Empty, StringComparison.Ordinal);

    // The access key's letter: the one after the mark, upper case.
    public char Letter => Label.IndexOf('_', StringComparison.Ordinal) is int at and >= 0 && at + 1 < Label.Length
        ? char.ToUpperInvariant(Label[at + 1])
        : '\0';
}

// What the asker asks: the window's caption, the text, the choices in
// order, the one Enter presses and the one Esc and a close mean (indexes).
public sealed record AskedQuestion(string Caption, string Text, IReadOnlyList<QuestionChoice> Choices, int DefaultChoice, int CancelChoice);

// The owned question window (QuestionWindow.axaml): asked with AskAsync,
// which answers the index of the choice made.
public partial class QuestionWindow : Window
{
    private readonly AskedQuestion? _question;
    private readonly List<Button> _buttons = [];

    public QuestionWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDownFirst, RoutingStrategies.Tunnel);
    }

    public QuestionWindow(AskedQuestion question)
        : this()
    {
        ArgumentNullException.ThrowIfNull(question);
        if (question.Choices.Count == 0
            || question.DefaultChoice < 0 || question.DefaultChoice >= question.Choices.Count
            || question.CancelChoice < 0 || question.CancelChoice >= question.Choices.Count)
        {
            throw new ArgumentException("A question needs its choices, a default and a cancel among them.", nameof(question));
        }

        _question = question;
        Title = question.Caption;
        AutomationProperties.SetName(this, question.Caption);
        Message.Text = question.Text;
        for (int index = 0; index < question.Choices.Count; index++)
        {
            QuestionChoice choice = question.Choices[index];
            int answer = index;
            var button = new Button
            {
                Content = choice.Label,
                MinWidth = 88,
                IsDefault = index == question.DefaultChoice,
                IsCancel = index == question.CancelChoice,
            };
            if (button.IsDefault)
            {
                button.Classes.Add("primary");
                AutomationProperties.SetHelpText(button, question.Text);
            }

            AutomationProperties.SetName(button, choice.Name);
            AutomationProperties.SetAutomationId(button, "Question." + choice.Name);
            button.Click += (_, _) => Close(answer);
            _buttons.Add(button);
            Choices.Children.Add(button);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AppWindowAutomationPeer(this);

    // The question, shown as a dialog of its owner; the index of the choice
    // made, or the cancel choice for a close with no answer.
    public static async Task<int> AskAsync(Window owner, AskedQuestion question)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(question);
        var window = new QuestionWindow(question);
        int? answer = await Shell.KeyboardReturn.Of(owner).After(() => window.ShowDialog<int?>(owner));
        return answer ?? question.CancelChoice;
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_question is { } question)
        {
            Voice.SayOnOpening(question.Text);
            _buttons[question.DefaultChoice].Focus(NavigationMethod.Tab);
        }
    }

    // A plain letter answers as its access key does, and Esc is the cancel
    // choice, wherever the keyboard is in the window.
    private void OnKeyDownFirst(object? sender, KeyEventArgs e)
    {
        if (_question is not { } question || e.Handled)
        {
            return;
        }

        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Close(question.CancelChoice);
            return;
        }

        if (e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Alt) || e.Key < Key.A || e.Key > Key.Z)
        {
            return;
        }

        char letter = (char)('A' + (e.Key - Key.A));
        int found = -1;
        for (int index = 0; index < question.Choices.Count; index++)
        {
            if (question.Choices[index].Letter == letter)
            {
                found = index;
                break;
            }
        }

        if (found >= 0)
        {
            e.Handled = true;
            Close(found);
        }
    }
}
